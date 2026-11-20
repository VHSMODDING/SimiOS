using System.Linq;
using FSO.Content;
using FSO.Content.Model;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.IFF.Chunks;
using FSO.LotView.Model;
using FSO.SimAntics;
using FSO.SimAntics.Marshals;
using FSO.SimAntics.Marshals.Threads;
using FSO.SimAntics.Model;
using FSO.SimAntics.Model.TS1Platform;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// The fixed layout, generated lots and visual rules for Zarbville.
    /// </summary>
    public static class ZarbvilleNeighborhood
    {
        public const string CityID = "zarbville";
        public const float HouseScale = 3.65f;
        private const string LotsVersionFile = ".ZarbvilleLotsV5";
        private const short GeneratedLotMagic = 0x5A5B;

        /// <summary>
        /// The lots on Zarbville's map (800x600), as Simville shows them: rectangles along the roads, the front edge
        /// along the road they face (the main road or a side road), the sides parallel to the other road. The map's
        /// roads are not at the game's isometric angle (main road slope -0.535, side roads +0.72), so the lots follow
        /// the drawn roads. Placed from the map (clear of asphalt, rocks and the canyon), evenly spaced; corners in
        /// map pixels: front-left, front-right (along the road), back-right, back-left.
        /// </summary>
        private static readonly Dictionary<int, Vector2[]> LotCorners = new Dictionary<int, Vector2[]>
        {
            { 1, new[] { new Vector2(86.6f, 435.9f), new Vector2(139.5f, 407.6f), new Vector2(102.1f, 380.7f), new Vector2(49.2f, 409.0f) } },
            { 2, new[] { new Vector2(174.8f, 388.7f), new Vector2(227.7f, 360.4f), new Vector2(190.4f, 333.5f), new Vector2(137.5f, 361.8f) } },
            { 3, new[] { new Vector2(263.1f, 341.5f), new Vector2(316.0f, 313.1f), new Vector2(278.7f, 286.3f), new Vector2(225.8f, 314.6f) } },
            { 4, new[] { new Vector2(351.3f, 294.2f), new Vector2(404.3f, 265.9f), new Vector2(366.9f, 239.1f), new Vector2(314.0f, 267.4f) } },
            { 5, new[] { new Vector2(439.6f, 247.0f), new Vector2(492.5f, 218.7f), new Vector2(455.2f, 191.8f), new Vector2(402.3f, 220.1f) } },
            { 6, new[] { new Vector2(472.4f, 141.7f), new Vector2(521.1f, 176.8f), new Vector2(480.5f, 198.5f), new Vector2(431.8f, 163.4f) } },
            { 7, new[] { new Vector2(495.3f, 129.4f), new Vector2(544.0f, 164.5f), new Vector2(584.6f, 142.8f), new Vector2(535.9f, 107.7f) } },
            { 8, new[] { new Vector2(615.9f, 152.7f), new Vector2(668.8f, 124.4f), new Vector2(631.4f, 97.5f), new Vector2(578.5f, 125.8f) } },
            { 9, new[] { new Vector2(704.1f, 105.5f), new Vector2(757.0f, 77.2f), new Vector2(719.7f, 50.3f), new Vector2(666.8f, 78.6f) } },
            { 50, new[] { new Vector2(8.5f, 510.2f), new Vector2(61.4f, 481.9f), new Vector2(98.8f, 508.8f), new Vector2(45.9f, 537.1f) } },
            { 51, new[] { new Vector2(196.0f, 441.5f), new Vector2(244.7f, 476.6f), new Vector2(204.1f, 498.3f), new Vector2(155.4f, 463.2f) } },
            { 52, new[] { new Vector2(218.9f, 429.2f), new Vector2(267.6f, 464.3f), new Vector2(308.2f, 442.6f), new Vector2(259.5f, 407.5f) } },
            { 53, new[] { new Vector2(244.8f, 383.8f), new Vector2(297.7f, 355.5f), new Vector2(335.0f, 382.4f), new Vector2(282.1f, 410.7f) } },
            { 54, new[] { new Vector2(333.1f, 336.6f), new Vector2(386.0f, 308.3f), new Vector2(423.3f, 335.2f), new Vector2(370.4f, 363.5f) } },
            { 55, new[] { new Vector2(421.3f, 289.4f), new Vector2(474.2f, 261.1f), new Vector2(511.6f, 288.0f), new Vector2(458.6f, 316.3f) } },
            { 56, new[] { new Vector2(509.6f, 242.2f), new Vector2(562.5f, 213.9f), new Vector2(599.8f, 240.7f), new Vector2(546.9f, 269.0f) } },
            { 57, new[] { new Vector2(597.8f, 195.0f), new Vector2(650.7f, 166.6f), new Vector2(688.1f, 193.5f), new Vector2(635.2f, 221.8f) } },
            { 58, new[] { new Vector2(686.1f, 147.7f), new Vector2(739.0f, 119.4f), new Vector2(776.3f, 146.3f), new Vector2(723.4f, 174.6f) } },
        };

        /// <summary>The lots' centres, in map pixels.</summary>
        public static readonly Dictionary<int, Vector2> LotPositions =
            LotCorners.ToDictionary(x => x.Key, x => (x.Value[0] + x.Value[1] + x.Value[2] + x.Value[3]) / 4);

        /// <summary>The lot's corners relative to its centre (map pixels): front-left, front-right, back-right, back-left.</summary>
        public static Vector2[] Footprint(int lot)
        {
            var c = LotPositions[lot];
            return LotCorners[lot].Select(v => v - c).ToArray();
        }

        /// <summary>Six generated lots are initially zoned as community lots.</summary>
        public static readonly HashSet<int> CommunityLots = new HashSet<int>
        {
            7, 8, 9, 56, 57
        };

        public static bool IsCurrent => SaveManager.CurrentCity == CityID;

        /// <summary>Sets the initial zoning once, when a Zarbville save is first created.</summary>
        public static void ConfigureNewSave()
        {
            var neighborhood = Content.Get().Neighborhood;
            foreach (var lot in LotPositions.Keys)
                neighborhood.SetZoning((short)lot, CommunityLots.Contains(lot));
        }

        /// <summary>
        /// Generates 20 independent SimiOS lot files from architecture data. No Maxis house is
        /// used as a template. Existing Zarbville files are retained in a recoverable backup.
        /// </summary>
        public static bool EnsureFreshLots()
        {
            var neighborhood = Content.Get().Neighborhood;
            var root = neighborhood?.UserPath;
            if (string.IsNullOrEmpty(root) || File.Exists(Path.Combine(root, LotsVersionFile))) return false;

            var houses = Path.Combine(root, "Houses");

            try
            {
                var backup = Path.Combine(root, "ZarbvilleLegacyLots");
                Directory.CreateDirectory(backup);
                foreach (var lot in LotPositions.Keys)
                {
                    var name = "House" + lot.ToString("00") + ".iff";
                    var destination = Path.Combine(houses, name);
                    if (File.Exists(destination))
                    {
                        var old = Path.Combine(backup, name);
                        if (!File.Exists(old)) File.Copy(destination, old);
                    }
                    CreateLot((short)lot, destination);
                }
                File.WriteAllText(Path.Combine(root, LotsVersionFile), "20 generated SimiOS desert lots\n");
                return true;
            }
            catch (Exception e)
            {
                Console.WriteLine("Could not create Zarbville lots: " + e.Message);
                return false;
            }
        }

        private static void CreateLot(short lot, string path)
        {
            var size = 48 + (lot % 3) * 8;
            var cells = size * size;
            var terrain = new VMArchitectureTerrain(size, size)
            {
                LightType = TerrainType.TS1Desert,
                DarkType = TerrainType.TS1Desert
            };

            //A smooth, deterministic desert variation, generated by the same terrain system as
            //Simville's grass (but without grass blades). The road and building pad stay level.
            var random = new Random(0x5A8B000 + lot * 7919);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var i = y * size + x;
                    var edge = Math.Min(Math.Min(x, size - 1 - x), Math.Min(y, size - 1 - y));
                    terrain.Heights[i] = (short)(edge < 5 ? (random.Next(3) - 1) * 2 : 0);
                    var noise = VMArchitectureTerrain.TerrainXNoise[(y % 77) * 77 + (x % 77)] * 0.58f
                        + VMArchitectureTerrain.TerrainYNoise[(y % 77) * 77 + (x % 77)] * 0.42f;
                    terrain.GrassState[i] = (byte)Math.Clamp(28 + (int)(noise * 92), 0, 150);
                }
            terrain.RegenerateCenters();

            var walls = new WallTile[5][];
            var floors = new FloorTile[5][];
            for (int level = 0; level < 5; level++)
            {
                walls[level] = new WallTile[cells];
                floors[level] = new FloorTile[cells];
            }

            //Every parcel receives an original building footprint. Community lots are larger;
            //residential lots vary in proportions and wing placement from their deterministic seed.
            var community = CommunityLots.Contains(lot);
            var buildingW = community ? 22 + random.Next(0, 5) : 12 + random.Next(0, 7);
            var buildingH = community ? 17 + random.Next(0, 5) : 10 + random.Next(0, 7);
            var buildingX = (size - buildingW) / 2 + random.Next(-2, 3);
            //The street occupies the front seven rows, exactly as on original TS1 lots. Buildings
            //therefore sit behind it instead of floating in the centre of an unrelated parcel.
            var buildingY = Math.Clamp((size - 8 - buildingH) / 2 - 2 + random.Next(-2, 3), 5, size - buildingH - 10);
            AddBuilding(walls[0], floors[0], size, buildingX, buildingY, buildingW, buildingH,
                (ushort)(1 + Math.Abs(lot * 7) % 12));
            if (community || (lot & 1) == 0)
            {
                var wingW = Math.Max(7, buildingW / 2);
                var wingH = Math.Max(6, buildingH / 2);
                AddBuilding(walls[0], floors[0], size,
                    Math.Clamp(buildingX + buildingW - 2, 5, size - wingW - 5),
                    Math.Clamp(buildingY + buildingH / 3, 5, size - wingH - 5),
                    wingW, wingH, (ushort)(2 + Math.Abs(lot * 11) % 12));
            }

            AddTS1Road(floors[0], size, buildingX + buildingW / 2, buildingY + buildingH);
            var buildable = new bool[cells];
            for (int y = 4; y < size - 8; y++)
                for (int x = 4; x < size - 4; x++) buildable[y * size + x] = true;

            var architecture = new VMArchitectureMarshal
            {
                Width = size,
                Height = size,
                Stories = 5,
                Terrain = terrain,
                Walls = walls,
                Floors = floors,
                WallsDirty = true,
                FloorsDirty = true,
                FineBuildableArea = buildable,
                BuildBuyEnabled = true,
                RoofStyle = 16,
                RoofPitch = 0.66f
            };

            var globals = new short[256];
            globals[0] = 7;
            globals[1] = 1;
            globals[7] = 6;
            globals[8] = 1997;
            globals[10] = lot;
            globals[17] = 4;
            globals[20] = 255;
            globals[23] = (short)size;
            globals[25] = 4;
            globals[32] = 1;
            //Private signature used only while restoring these independently generated lots.
            globals[250] = GeneratedLotMagic;
            globals[251] = (short)(community ? 1 : 0);

            var simi = new SIMI
            {
                ChunkID = 1,
                ChunkLabel = "SimiOS Generated Lot",
                ChunkType = "SIMI",
                ChunkProcessed = true,
                AddedByPatch = true,
                Version = 0x3E,
                GlobalData = (short[])globals.Clone(),
                LotValue = 2000 + size * 20,
                BudgetDays = new SIMI.SIMIBudgetDay[]
                {
                    new SIMI.SIMIBudgetDay(), new SIMI.SIMIBudgetDay(), new SIMI.SIMIBudgetDay(),
                    new SIMI.SIMIBudgetDay(), new SIMI.SIMIBudgetDay(), new SIMI.SIMIBudgetDay()
                }
            };

            var marshal = new VMMarshal
            {
                TS1 = true,
                Context = new VMContextMarshal
                {
                    Architecture = architecture,
                    Clock = new VMClockMarshal
                    {
                        TicksPerMinute = 30,
                        Hours = 7,
                        DayOfMonth = 1,
                        Month = 6,
                        Year = 1997,
                        UTCStart = DateTime.UtcNow.Ticks
                    },
                    Ambience = new VMAmbientSoundMarshal(),
                    RandomSeed = ((ulong)(uint)lot << 32) | 0x5A8B2026u
                },
                Entities = new VMEntityMarshal[0],
                Threads = new VMThreadMarshal[0],
                MultitileGroups = new VMMultitileGroupMarshal[0],
                GlobalState = globals,
                PlatformState = new VMTS1LotState { SimulationInfo = simi },
                ObjectId = 1
            };

            var fsov = new FSOV
            {
                ChunkID = 1,
                ChunkLabel = "SimiOS Generated Lot Data",
                ChunkType = "FSOV",
                ChunkProcessed = true,
                AddedByPatch = true
            };
            using (var data = new MemoryStream())
            {
                marshal.SerializeInto(new BinaryWriter(data));
                fsov.Data = data.ToArray();
            }

            var iff = new IffFile();
            iff.AddChunk(fsov);
            iff.AddChunk(simi);
            using (var output = new FileStream(path, FileMode.Create, FileAccess.Write)) iff.Write(output);
        }

        /// <summary>
        /// Stamps the original TS1 global floor assets: asphalt 9, lane edge 10 and pavement 12.
        /// This is the same six-row street profile used by the stock neighbourhood lots.
        /// </summary>
        private static void AddTS1Road(FloorTile[] floors, int size, int entranceX, int buildingFrontY)
        {
            var pavementY = size - 7;
            for (int x = 1; x < size - 1; x++)
            {
                floors[pavementY * size + x].Pattern = 12;
                floors[(size - 5) * size + x].Pattern = 9;
                floors[(size - 4) * size + x].Pattern = 9;
                floors[(size - 3) * size + x].Pattern = 9;
                floors[(size - 2) * size + x].Pattern = (ushort)((x / 4) % 2 == 0 ? 10 : 9);
            }

            //A pavement path connects every generated building to its road frontage.
            var pathX = Math.Clamp(entranceX, 3, size - 4);
            for (int y = Math.Clamp(buildingFrontY, 3, pavementY); y <= pavementY; y++)
                for (int x = pathX - 1; x <= pathX + 1; x++) floors[y * size + x].Pattern = 12;
        }

        private static void AddBuilding(WallTile[] walls, FloorTile[] floors, int size,
            int x, int y, int width, int height, ushort floorPattern)
        {
            for (int yy = y + 1; yy < y + height; yy++)
                for (int xx = x + 1; xx < x + width; xx++)
                    floors[yy * size + xx].Pattern = floorPattern;

            for (int yy = y; yy <= y + height; yy++)
            {
                SetWall(walls, size, x, yy, WallSegments.TopLeft);
                SetWall(walls, size, x + width, yy, WallSegments.TopLeft);
            }
            for (int xx = x; xx <= x + width; xx++)
            {
                SetWall(walls, size, xx, y, WallSegments.TopRight);
                SetWall(walls, size, xx, y + height, WallSegments.TopRight);
            }
        }

        private static void SetWall(WallTile[] walls, int size, int x, int y, WallSegments segment)
        {
            var index = y * size + x;
            var wall = walls[index];
            wall.Segments |= segment;
            if (segment == WallSegments.TopLeft)
            {
                wall.TopLeftStyle = 1;
                wall.TopLeftPattern = 1;
            }
            else
            {
                wall.TopRightStyle = 1;
                wall.TopRightPattern = 1;
            }
            walls[index] = wall;
        }

        /// <summary>Overrides the stock green TS1 terrain with Zarbville's orange desert.</summary>
        public static void ApplyDesertTerrain(VM vm)
        {
            if (!IsCurrent || vm?.Context?.Architecture?.Terrain == null) return;
            var terrain = vm.Context.Architecture.Terrain;
            terrain.LightType = TerrainType.TS1Desert;
            terrain.DarkType = TerrainType.TS1Desert;
            vm.Context.Blueprint?.Terrain?.UpdateTerrain(
                TerrainType.TS1Desert, TerrainType.TS1Desert, terrain.Heights, terrain.GrassState);
        }
    }
}
