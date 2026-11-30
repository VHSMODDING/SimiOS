using System;
using System.Collections.Generic;
using System.Linq;
using FSO.SimAntics.Engine;
using FSO.Files.Utils;
using FSO.SimAntics.Model;
using FSO.LotView.Model;
using System.IO;

namespace FSO.SimAntics.Primitives
{
    public class VMFindLocationFor : VMPrimitiveHandler
    {
        private static LotTilePos[] DirectionVectors = {
            new LotTilePos(0, 16, 0),
            new LotTilePos(-16, 16, 0),
            new LotTilePos(-16, 0, 0),
            new LotTilePos(-16, -16, 0),
            new LotTilePos(0, -16, 0),
            new LotTilePos(16, -16, 0),
            new LotTilePos(16, 0, 0),
            new LotTilePos(16, 16, 0),
        };

        public override VMPrimitiveExitCode Execute(VMStackFrame context, VMPrimitiveOperand args)
        {
            var operand = (VMFindLocationForOperand)args;
            var refObj = (operand.UseLocalAsRef) ? context.VM.GetObjectById((short)context.Locals[operand.Local]) : context.Caller;

            var obj = context.StackObject;
            var flags = VMPlaceRequestFlags.AcceptSlots;
            if (operand.UserEditableTilesOnly) flags |= VMPlaceRequestFlags.UserBuildableLimit;

            switch (operand.Mode)
            {
                case 0:
                    //default
                    if (FindLocationFor(obj, refObj, context.VM.Context, flags, operand.PreferNonEmpty)) return VMPrimitiveExitCode.GOTO_TRUE;
                    else return VMPrimitiveExitCode.GOTO_FALSE;
                case 1:
                    //out of world
                    obj.SetPosition(LotTilePos.OUT_OF_WORLD, Direction.NORTH, context.VM.Context, flags);
                    return VMPrimitiveExitCode.GOTO_TRUE;
                case 2:
                    //"smoke cloud" - halfway between callee and caller (is "caller" actually reference object?)
                    var smokePos = context.Callee.Position;
                    smokePos += context.Caller.Position;
                    smokePos /= 2;
                    smokePos -= new LotTilePos(8, 8, 0); //smoke is 2x2... offset to center it.
                    return (obj.SetPosition(smokePos, Direction.NORTH, context.VM.Context).Status == VMPlacementError.Success)?
                        VMPrimitiveExitCode.GOTO_TRUE : VMPrimitiveExitCode.GOTO_FALSE;
                case 3:
                case 4:
                    //along object vector
                    var intDir = (int)Math.Round(Math.Log((double)refObj.Direction, 2));
                    if (operand.Mode == 4) intDir = (intDir + 2) % 8; //lateral to object vector
                    if (FindLocationVector(obj, refObj, context.VM.Context, intDir, flags, operand.PreferNonEmpty)) return VMPrimitiveExitCode.GOTO_TRUE;
                    else return VMPrimitiveExitCode.GOTO_FALSE;
                case 5:
                    //random
                    var ctx = context.VM.Context;
                    for (int i=0; i<100; i++)
                    {
                        var loc = LotTilePos.FromBigTile((short)(ctx.NextRandom((ulong)ctx.Architecture.Width - 2) + 1), (short)(ctx.NextRandom((ulong)ctx.Architecture.Height - 2) + 1), refObj.Position.Level);
                        if (obj.SetPosition(loc, Direction.NORTH, ctx, flags).Status == VMPlacementError.Success)
                            return VMPrimitiveExitCode.GOTO_TRUE;
                    }
                    return VMPrimitiveExitCode.GOTO_FALSE;
                case 7:
                case 8:
                case 9:
                case 10:
                case 11:
                    //"The Sims: Seasons" (fan expansion): snow drifts, leaf piles and snow angels
                    return FindSnowLocation(obj, operand.UseLocalAsRef ? refObj : null, context.VM.Context, operand.Mode)
                        ? VMPrimitiveExitCode.GOTO_TRUE : VMPrimitiveExitCode.GOTO_FALSE;
            }

            return VMPrimitiveExitCode.GOTO_FALSE;
        }

        // ---- "The Sims: Seasons" modes, after its engine mod (SimsModLoader mods/seasons, Seasons_FindGoodLocation) ----
        //  7 OutdoorFloor: a random free outdoor tile with a floor (patio, path, sidewalk)
        //  8 OutdoorOffRoad: a free outdoor tile, floor or not; nearest to the reference object when given, else random
        //  9 / 10 OutdoorGround(Small): bare outdoor ground with a snow angel's footprint (adult / child) behind it
        // 11 OnRoad: no move, true when the object stands on the road
        // The road never gets snow (cars and the school bus drive there): asphalt (floors 9..11), or a floored tile of the
        // street strip outside the buildable area other than the sidewalk (12).
        private static readonly int[][] AdultFootprint = { new[] { 0, 0 }, new[] { -1, 1 }, new[] { 0, 1 }, new[] { 1, 1 }, new[] { -1, 2 }, new[] { 0, 2 }, new[] { 1, 2 } };
        private static readonly int[][] ChildFootprint = { new[] { 0, 0 }, new[] { -1, 1 }, new[] { 0, 1 }, new[] { 1, 1 }, new[] { 0, 2 } };
        // tile steps for TS1 directions 0..7 (north, north east, ...), as FSO's Direction flags 1 << dir
        private static readonly int[] DirX = { 0, 1, 1, 1, 0, -1, -1, -1 };
        private static readonly int[] DirY = { -1, -1, 0, 1, 1, 1, 0, -1 };

        private static bool IsRoadTile(VMArchitecture arch, int x, int y)
        {
            var floor = arch.GetFloor((short)x, (short)y, 1).Pattern;
            if (floor >= 9 && floor <= 11) return true;
            var area = arch.BuildableArea;
            var inside = x >= area.X && y >= area.Y && x < area.X + area.Width && y < area.Y + area.Height;
            return !inside && floor != 0 && floor != 12;
        }

        private static bool IsOutdoor(VMArchitecture arch, int x, int y)
        {
            var room = (ushort)arch.Rooms[0].Map[y * arch.Width + x];
            return room < arch.RoomData.Count && arch.RoomData[room].IsOutside;
        }

        private static bool IsBareOutdoorGround(VMArchitecture arch, int x, int y)
        {
            if (x < 1 || y < 1 || x >= arch.Width - 1 || y >= arch.Height - 1) return false;
            if (arch.GetFloor((short)x, (short)y, 1).Pattern != 0 || IsRoadTile(arch, x, y)) return false;
            if (arch.GetWall((short)x, (short)y, 1).Segments != 0) return false; //no walls or fences inside the imprint
            return IsOutdoor(arch, x, y);
        }

        private static void CellTile(int x, int y, int dir, int[] cell, out int cx, out int cy)
        {
            int back = (dir + 4) & 7, side = (dir + 2) & 7;
            cx = x + cell[1] * DirX[back] + cell[0] * DirX[side];
            cy = y + cell[1] * DirY[back] + cell[0] * DirY[side];
        }

        private static int DirIndex(Direction dir)
        {
            for (int i = 0; i < 8; i++) if ((int)dir == 1 << i) return i;
            return 0;
        }

        public static bool FindSnowLocation(VMEntity obj, VMEntity near, VMContext context, int mode)
        {
            var arch = context.Architecture;
            if (mode == 11)
            {
                var p = obj.Position;
                return p.Level == 1 && p.TileX >= 0 && p.TileY >= 0 && p.TileX < arch.Width && p.TileY < arch.Height && IsRoadTile(arch, p.TileX, p.TileY);
            }
            var floorOnly = mode == 7;
            var cells = mode == 9 ? AdultFootprint : mode == 10 ? ChildFootprint : new int[0][];
            var dir = DirIndex(obj.Direction);
            var guid = obj.Object.OBJ.GUID;
            var others = new List<VMEntity>();
            if (cells.Length > 0)
                foreach (var ent in context.VM.Entities)
                    if (ent != obj && ent.Object.OBJ.GUID == guid && ent.Position != LotTilePos.OUT_OF_WORLD) others.Add(ent);

            var candidates = new List<(int x, int y)>();
            for (int x = 1; x < arch.Width - 1; x++)
            {
                for (int y = 1; y < arch.Height - 1; y++)
                {
                    if (floorOnly && arch.GetFloor((short)x, (short)y, 1).Pattern == 0) continue;
                    var ok = true;
                    foreach (var cell in cells)
                    {
                        CellTile(x, y, dir, cell, out var cx, out var cy);
                        if (!IsBareOutdoorGround(arch, cx, cy)) { ok = false; break; }
                        foreach (var other in others)
                        {
                            //another imprint's footprint
                            var od = DirIndex(other.Direction);
                            foreach (var oc in AdultFootprint)
                            {
                                CellTile(other.Position.TileX, other.Position.TileY, od, oc, out var tx, out var ty);
                                if (tx == cx && ty == cy) { ok = false; break; }
                            }
                            if (!ok) break;
                        }
                        if (!ok) break;
                    }
                    if (!ok || IsRoadTile(arch, x, y) || !IsOutdoor(arch, x, y)) continue;
                    candidates.Add((x, y));
                }
            }
            if (candidates.Count == 0) return false;
            int start = 0;
            if (near != null)
            {
                int nx = near.Position.TileX, ny = near.Position.TileY;
                candidates = candidates.Select((c, i) => (c, i)).OrderBy(t => (t.c.x - nx) * (t.c.x - nx) + (t.c.y - ny) * (t.c.y - ny)).ThenBy(t => t.i).Select(t => t.c).ToList();
            }
            else start = (int)context.NextRandom((ulong)candidates.Count);
            var flags = VMPlaceRequestFlags.AcceptSlots;
            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[(start + i) % candidates.Count];
                if (obj.SetPosition(LotTilePos.FromBigTile((short)c.x, (short)c.y, 1), obj.Direction, context, flags).Status == VMPlacementError.Success)
                    return true;
            }
            return false;
        }

        private static bool TileOccupied(VMContext context, LotTilePos pos)
        {
            return (context.ObjectQueries.GetObjectsAt(pos)?.Count ?? 0) > 0;
        }

        public static bool FindLocationVector(VMEntity obj, VMEntity refObj, VMContext context, int dir, VMPlaceRequestFlags flags, bool preferNonEmpty = false)
        {
            LotTilePos step = DirectionVectors[dir];
            var dirf = (Direction)(1 << (dir));
            var deferred = new List<LotTilePos>();

            Func<LotTilePos, bool> evaluate = (LotTilePos pos) =>
            {
                if (preferNonEmpty && TileOccupied(context, pos))
                {
                    deferred.Add(pos);
                    return false;
                }
                else
                {
                    return obj.SetPosition(pos, dirf, context, flags).Status == VMPlacementError.Success;
                }
            };

            for (int i = 0; i < 32; i++)
            {
                if (evaluate(new LotTilePos(refObj.Position) + step * (i / 2))) return true;
                if (i%2 != 0)
                {
                    if (evaluate(new LotTilePos(refObj.Position) - step * (i / 2))) return true;
                }
            }

            foreach (var tile in deferred)
            {
                if (obj.SetPosition(tile, dirf, context, flags).Status == VMPlacementError.Success) return true;
            }
            return false;
        }

        public static bool FindLocationFor(VMEntity obj, VMEntity refObj, VMContext context, VMPlaceRequestFlags flags, bool preferNonEmpty = false)
        {
            var deferred = new List<Tuple<LotTilePos, Direction>>();

            Func<LotTilePos, Direction, bool> evaluate = (LotTilePos pos, Direction dir) =>
            {
                if (preferNonEmpty && TileOccupied(context, pos))
                {
                    deferred.Add(new Tuple<LotTilePos, Direction>(pos, dir));
                    return false;
                }
                else
                {
                    return obj.SetPosition(pos, dir, context, flags).Status == VMPlacementError.Success;
                }
            };

            for (int i = 0; i < 10; i++)
            {
                if (i == 0)
                {
                    var pos = new LotTilePos(refObj.Position);
                    for (int j = 0; j < 4; j++)
                    {
                        var dir = (Direction)(1 << (j * 2));
                        if (evaluate(pos, dir)) return true;
                    }
                }
                else
                {
                    LotTilePos bPos = refObj.Position;
                    for (int x = -i; x <= i; x++)
                    {
                        for (int j = 0; j < 8; j++)
                        {
                            var pos = LotTilePos.FromBigTile((short)(bPos.TileX + x), (short)(bPos.TileY + ((j % 2) * 2 - 1) * i), bPos.Level);
                            var dir = (Direction)(1 << ((j / 2) * 2));
                            if (evaluate(pos, dir)) return true;
                        }
                    }

                    for (int y = 1 - i; y < i; y++)
                    {
                        for (int j = 0; j < 8; j++)
                        {
                            var pos = LotTilePos.FromBigTile((short)(bPos.TileX + ((j % 2) * 2 - 1) * i), (short)(bPos.TileY + y), bPos.Level);
                            var dir = (Direction)(1 << ((j / 2) * 2));
                            if (evaluate(pos, dir)) return true;
                        }
                    }
                }
            }

            foreach (var tile in deferred)
            {
                if (obj.SetPosition(tile.Item1, tile.Item2, context, flags).Status == VMPlacementError.Success) return true;
            }
            return false;
        }
    }

    public class VMFindLocationForOperand : VMPrimitiveOperand
    {
        public byte Mode { get; set; }
        public byte Local { get; set; }
        public byte Flags { get; set; }

        #region VMPrimitiveOperand Members
        public void Read(byte[] bytes)
        {
            using (var io = IoBuffer.FromBytes(bytes, ByteOrder.LITTLE_ENDIAN))
            {
                Mode = io.ReadByte();
                Local = io.ReadByte();
                Flags = io.ReadByte();
            }
        }

        public void Write(byte[] bytes) {
            using (var io = new BinaryWriter(new MemoryStream(bytes)))
            {
                io.Write(Mode);
                io.Write(Local);
                io.Write(Flags);
            }
        }
        #endregion

        public bool UseLocalAsRef
        {
            get
            {
                return (Flags & 1) == 1;
            }
            set
            {
                if (value) Flags |= 1;
                else Flags &= unchecked((byte)~1);
            }
        }

        public bool PreferNonEmpty
        {
            get
            {
                return (Flags & 2) == 0;
            }
            set
            {
                if (!value) Flags |= 2;
                else Flags &= unchecked((byte)~2);
            }
        }

        public bool UserEditableTilesOnly
        {
            get
            {
                return (Flags & 4) == 4;
            }
            set
            {
                if (value) Flags |= 4;
                else Flags &= unchecked((byte)~4);
            }
        }
    }
}
