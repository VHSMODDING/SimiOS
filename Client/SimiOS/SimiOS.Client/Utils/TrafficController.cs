using FSO.Content;
using FSO.LotView.Components;
using FSO.LotView.Model;
using FSO.SimAntics;
using FSO.SimAntics.Entities;
using FSO.SimAntics.Model;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Ambient traffic: now and then a random car from any installed pack drives along the lot's
    /// road and leaves. Cars are ghost objects (no SimAntics scripts, nothing saved, nothing
    /// routable), moved smoothly every frame, so they cannot interfere with the simulation.
    /// </summary>
    public class TrafficController
    {
        //car objects that look right driving past. Junk cars, portals and globals are left out.
        private static readonly string[] CAR_FILES =
        {
            "carstd.iff", "carsuv.iff", "carbentley.iff", "carmjeep.iff", "carlimo.iff", "carsquad.iff",
            "carstaff.iff", "schoolbus.iff", "npccar.iff", "cartaxi.iff", "carlimoblack.iff",
            "carlimopink.iff", "carlimowhite.iff", "carpublictransit.iff", "carvisitortrolley.iff",
            "carvacationwagon.iff", "carvivan.iff", "carcircus.iff", "carclown.iff", "carstudio.iff",
        };

        //the game's other vehicles: not sent by the traffic, but driving on the road all the same
        private static readonly string[] OTHER_VEHICLE_FILES = { "carstudiocarpool.iff", "cartruck.iff", "carmagicwagon.iff" };

        public bool Enabled = true;
        //SimiOS: the traffic runs on the game's time, as the game's own cars (car pool, taxis, buses): measured, they
        //cruise at 2 to 3.3 tiles per second of game time (30 ticks); at speed 3 everything goes ten times as fast
        public float MinInterval = 8, MaxInterval = 24; //game seconds between cars
        public float Speed = 3f;                         //tiles per game second
        private const float TicksPerSecond = 30f;
        private double LastTick = -1;

        private VM VM;
        private Random Rand = new Random();
        private List<uint> Cars;
        private Road MyRoad;
        private float NextSpawn = 3;
        private List<Driving> Active = new List<Driving>();

        private class Road
        {
            public bool AlongY;        //the road runs along the y axis (columns)
            public float LaneA, LaneB; //lane centre lines, across the road (tiles): where a car's middle goes
            public float Centre;       //the road's centre line, across
            public int Length;         //lot size along the road
            /// <summary>The way the game's cars drive in their lane (from the car portal), +1 or -1 along the road.</summary>
            public int GameDir = 1;
            /// <summary>The lane the game's cars use (LaneA or LaneB) is the one for GameDir.</summary>
            public bool GameLaneIsB;
            public float LaneFor(int dir) => (dir == GameDir) != GameLaneIsB ? LaneA : LaneB;
        }

        private class Driving
        {
            public string Honk;        //the car's horn (HIT event)
            public float Blocked;      //seconds stopped by a Sim on the road
            public float HonkWait;
            public ushort Room; //the outdoors (for the light)
            public VMMultitileGroup Group;
            public float Along;
            public float Lane;
            public int Dir;            //+1 or -1 along the road
            public float Speed;        //cruising speed
            public float Velocity;     //current speed, lower when something is ahead
            public float HalfLength = 1.5f;
            public float AcrossFix;    //from the lane to where the car's lead tile goes, so the car's middle is on the lane
            public float CenterOffset;  //from the lead tile to the middle of the car, along the road
            public float Center => Along + CenterOffset;
        }

        /// <summary>A car of the traffic (driving by): it offers nothing when clicked, only the household's own cars do.</summary>
        public bool Owns(FSO.SimAntics.VMEntity obj)
        {
            if (obj == null) return false;
            var group = obj.MultitileGroup;
            return Active.Any(c => c.Group == group);
        }

        /// <summary>The traffic's cars on the road now (tests).</summary>
        public IEnumerable<VMMultitileGroup> ActiveGroups => Active.Select(c => c.Group);

        public TrafficController(VM vm)
        {
            VM = vm;
            MyRoad = FindRoad(vm);
            AlignToCarPortal(vm, MyRoad);
            Cars = FindCars();
        }

        /// <summary>
        /// The game's car portal stands on the lane its cars (car pool, taxi, visitors) drive in: that lane, and its
        /// mirror across the centre line for the other direction.
        /// </summary>
        //tiles between the two ways' lanes: vehicles are three tiles wide, so three keeps them apart. On a lot's edge the
        //other way runs partly past the lot, where the road goes on in the neighbourhood (the user's choice)
        private const float MinLaneGap = 3f;

        private static void AlignToCarPortal(VM vm, Road road)
        {
            if (road == null) return;
            foreach (var ent in vm.Entities)
            {
                var label = ent.Object.OBJ.ChunkLabel ?? "";
                if (label.IndexOf("Portal - Car", StringComparison.OrdinalIgnoreCase) < 0 || ent.Position == LotTilePos.OUT_OF_WORLD) continue;
                var lead = road.AlongY ? ent.VisualPosition.X : ent.VisualPosition.Y;
                if (Math.Abs(lead - road.Centre) > 3.5f) continue; //(not on the road)
                //the game's cars come out of the portal facing its way and drive on that way (measured: always)
                int dx = 0, dy = 0;
                switch (ent.Direction)
                {
                    case Direction.SOUTH: dy = 1; break;
                    case Direction.NORTH: dy = -1; break;
                    case Direction.EAST: dx = 1; break;
                    case Direction.WEST: dx = -1; break;
                    default: continue;
                }
                if ((road.AlongY && dy == 0) || (!road.AlongY && dx == 0)) continue; //(facing across the road)
                road.GameDir = road.AlongY ? dy : dx;
                //their lead tile is on the portal; a car is three tiles wide, its middle a tile to the side
                //(facing +y the tiles go to -x: the side is the way rotated a quarter turn, (-dy, dx))
                var side = road.AlongY ? -dy : dx;
                var game = lead + side;
                //the other way two tiles over, towards the rest of the road (cars are drawn wider than a tile)
                var other = game + (road.Centre >= game ? MinLaneGap : -MinLaneGap);
                road.LaneA = Math.Min(game, other);
                road.LaneB = Math.Max(game, other);
                road.GameLaneIsB = game > other;
                return;
            }
        }

        public static List<uint> FindCars()
        {
            var result = new List<uint>();
            var entries = Content.Get().WorldObjects.Entries.Values;
            foreach (var file in CAR_FILES)
            {
                var objs = entries.Where(x => x.FileName != null &&
                    Path.GetFileName(x.FileName.Replace('\\', '/').Split('\n').Last()).Equals(file, StringComparison.OrdinalIgnoreCase)).ToList();
                if (objs.Count == 0) continue; //pack not installed
                //multitile cars: create the master (SubIndex -1); single tile: the only object
                var pick = objs.FirstOrDefault(x => x.SubIndex == -1) ?? (objs.Count == 1 ? objs[0] : objs.FirstOrDefault(x => x.Group == 0));
                if (pick != null) result.Add((uint)pick.ID);
            }
            return result;
        }

        /// <summary>
        /// The road is the widest run of adjacent full-length lines of road floor (TS1 pattern 9,
        /// with the lane marking line alternating 9 and 11).
        /// </summary>
        private static Road FindRoad(VM vm)
        {
            var arch = vm.Context.Architecture;
            var floors = arch.Floors[0];
            Road best = null;
            int bestWidth = 0;
            foreach (var alongY in new[] { true, false })
            {
                var lines = alongY ? arch.Width : arch.Height;
                var length = alongY ? arch.Height : arch.Width;
                int runStart = -1;
                for (int line = 0; line <= lines; line++)
                {
                    var isRoad = false;
                    if (line < lines)
                    {
                        int road = 0;
                        for (int i = 0; i < length; i++)
                        {
                            var p = (alongY ? floors[i * arch.Width + line] : floors[line * arch.Width + i]).Pattern;
                            if (p == 9 || p == 11) road++;
                        }
                        isRoad = road >= length * 0.8f;
                    }
                    if (isRoad && runStart < 0) runStart = line;
                    if (!isRoad && runStart >= 0)
                    {
                        var width = line - runStart;
                        if (width >= 3 && width > bestWidth)
                        {
                            bestWidth = width;
                            //one lane each side of the centre line, on the middle of a row of tiles, as the game's cars drive
                            var centre = runStart + width / 2f;
                            best = new Road { AlongY = alongY, Centre = centre, Length = length,
                                LaneA = (float)Math.Floor(centre - 1f) + 0.5f, LaneB = (float)Math.Floor(centre + 1f) + 0.5f };
                        }
                        runStart = -1;
                    }
                }
            }
            return best;
        }

        private float GameCarScan;

        /// <summary>
        /// The game's own cars (car pool, school bus, visitors) are animated by their scripts.
        /// Keep them in the dynamic layer too, or they only move when the static layer is redrawn.
        /// </summary>
        private void KeepGameCarsDynamic(float seconds)
        {
            GameCarScan -= seconds;
            if (GameCarScan > 0) return;
            GameCarScan = 1;
            if (CarGUIDs == null) CarGUIDs = new HashSet<uint>(FindCarObjects());
            foreach (var ent in VM.Entities)
            {
                if (ent is VMGameObject && CarGUIDs.Contains(ent.Object.OBJ.GUID) && ent.WorldUI is ObjectComponent comp && !comp.ForceDynamic)
                    comp.ForceDynamic = true;
            }
        }
        private HashSet<uint> CarGUIDs;

        private static IEnumerable<uint> FindCarObjects()
        {
            var entries = Content.Get().WorldObjects.Entries.Values;
            return entries.Where(x => x.FileName != null && (CAR_FILES.Contains(Path.GetFileName(x.FileName.Replace('\\', '/').Split('\n').Last()).ToLowerInvariant())
                || OTHER_VEHICLE_FILES.Contains(Path.GetFileName(x.FileName.Replace('\\', '/').Split('\n').Last()).ToLowerInvariant())))
                .Select(x => (uint)x.ID);
        }

        private struct Obstacle
        {
            public float Lo, Hi;   //extent along the road (tiles)
            public float Across;   //position across the road
            public Driving Car;    //null for the game's own vehicles
            public bool Sim;       //a Sim walking on the road
        }
        private List<Obstacle> Obstacles = new List<Obstacle>();

        private float AlongOf(Vector3 p) => MyRoad.AlongY ? p.Y : p.X;
        private float AcrossOf(Vector3 p) => MyRoad.AlongY ? p.X : p.Y;

        /// <summary>
        /// Everything driving on the road: our cars and the game's own vehicles (car pool, school
        /// bus, taxi, trolley...), so that cars queue behind each other instead of driving through.
        /// </summary>
        private void FindObstacles()
        {
            Obstacles.Clear();
            foreach (var car in Active)
                Obstacles.Add(new Obstacle { Lo = car.Center - car.HalfLength, Hi = car.Center + car.HalfLength, Across = car.Lane, Car = car });
            //Sims crossing or walking on the road: the cars stop for them (and honk), as Superstar's traffic does
            foreach (var ava in VM.Context.ObjectQueries.Avatars)
            {
                if (ava.Position == LotTilePos.OUT_OF_WORLD || ava.Position.Level != 1) continue;
                var p = ava.VisualPosition;
                Obstacles.Add(new Obstacle { Lo = AlongOf(p) - 0.45f, Hi = AlongOf(p) + 0.45f, Across = AcrossOf(p), Sim = true });
            }
            if (CarGUIDs == null) return;
            foreach (var ent in VM.Entities)
            {
                if (!(ent is VMGameObject) || ent.MultitileGroup?.BaseObject != ent || !CarGUIDs.Contains(ent.Object.OBJ.GUID)) continue;
                if (ent.Position == LotTilePos.OUT_OF_WORLD) continue;
                float lo = float.MaxValue, hi = float.MinValue, across = 0;
                int n = 0;
                foreach (var part in ent.MultitileGroup.Objects)
                {
                    var p = part.VisualPosition;
                    lo = Math.Min(lo, AlongOf(p) - 0.5f);
                    hi = Math.Max(hi, AlongOf(p) + 0.5f);
                    across += AcrossOf(p);
                    n++;
                }
                if (n == 0) continue;
                Obstacles.Add(new Obstacle { Lo = lo, Hi = hi, Across = across / n });
            }
        }

        private bool SameLane(Obstacle o, float lane)
        {
            var laneGap = Math.Abs(MyRoad.LaneB - MyRoad.LaneA);
            return Math.Abs(o.Across - lane) < Math.Max(0.9f, laneGap * 0.5f);
        }

        /// <summary>Free road ahead of this car, in tiles (large when nothing is ahead).</summary>
        private float GapAhead(Driving car) => GapAhead(car, out _);

        private float GapAhead(Driving car, out Obstacle? nearest)
        {
            var front = car.Center + car.Dir * car.HalfLength;
            var gap = 999f;
            nearest = null;
            foreach (var o in Obstacles)
            {
                if (o.Car == car || !SameLane(o, car.Lane)) continue;
                var d = (car.Dir > 0) ? o.Lo - front : front - o.Hi;
                if (d > -car.HalfLength && d < gap) { gap = Math.Max(0, d); nearest = o; }
            }
            return gap;
        }

        public bool Sound = true;

        private void PlaySound(string evt)
        {
            if (!Sound || string.IsNullOrEmpty(evt)) return;
            //(a little quieter than the game's own sounds: passing cars stay in the background)
            try { FSO.HIT.HITVM.Get()?.PlaySoundEvent(evt)?.SetVolume(0.45f, 0, -1); } catch (Exception) { }
        }

        /// <summary>The horn of each kind of car, as the game's own cars.</summary>
        private static string HonkFor(string file)
        {
            file = (file ?? "").ToLowerInvariant();
            if (file.Contains("bentley")) return "car_bentley_honk";
            if (file.Contains("jeep")) return "car_jeep_honk";
            if (file.Contains("limo")) return "car_limo_honk";
            if (file.Contains("schoolbus")) return "car_schoolbus_honk";
            if (file.Contains("squad")) return "car_squad_honk";
            if (file.Contains("staff")) return "car_staffsedan_honk";
            if (file.Contains("suv")) return "car_suv_honk";
            if (file.Contains("carstd") || file.Contains("npccar")) return "car_standardsedan_honk";
            return "car_towncar_honk";
        }

        public void Update(float seconds, bool paused)
        {
            KeepGameCarsDynamic(seconds);
            //the game's time since the last frame (its ticks, and the part of the next one already shown)
            var tick = VM.Scheduler.CurrentTickID + (double)Math.Clamp(VM.TickFraction, 0f, 1f);
            var ticks = LastTick < 0 ? 0 : Math.Max(0, tick - LastTick);
            LastTick = tick;
            seconds = (float)Math.Min(ticks / TicksPerSecond, 2.0); //(game seconds; a long hitch doesn't teleport cars)
            if (MyRoad == null || Cars.Count == 0) return;
            if (paused || seconds <= 0) return;
            if (CarGUIDs == null) CarGUIDs = new HashSet<uint>(FindCarObjects());
            FindObstacles();

            //a scripted vehicle (real taxi, trolley, school bus...) overlapping an ambient car wins:
            //it moves on tile jumps and would otherwise drive straight through. Clear the ambient one.
            foreach (var car in Active.ToList())
            {
                var lo = car.Center - car.HalfLength;
                var hi = car.Center + car.HalfLength;
                foreach (var o in Obstacles)
                {
                    if (o.Car != null || o.Sim) continue; //only scripted vehicles here
                    if (!SameLane(o, car.Lane)) continue;
                    if (o.Hi > lo && o.Lo < hi) { Remove(car); break; }
                }
            }

            if (Enabled)
            {
                NextSpawn -= seconds;
                if (NextSpawn <= 0)
                {
                    NextSpawn = MinInterval + (float)Rand.NextDouble() * (MaxInterval - MinInterval);
                    if (!Spawn()) NextSpawn = 1; //the road entrance is busy: try again soon
                }
            }

            const float STOP_GAP = 0.8f, SLOW_GAP = 4.5f, ACCEL = 3f, BRAKE = 10f;
            foreach (var car in Active.ToList())
            {
                //slow down behind whatever is ahead in the lane, stop when close, then move off again
                var gap = GapAhead(car, out var ahead);
                var target = gap <= STOP_GAP ? 0 : gap >= SLOW_GAP ? car.Speed : car.Speed * (gap - STOP_GAP) / (SLOW_GAP - STOP_GAP);
                //held up by a Sim: a honk after a moment, then again now and then
                car.HonkWait -= seconds;
                if (ahead != null && ahead.Value.Sim && gap <= SLOW_GAP * 0.6f)
                {
                    car.Blocked += seconds;
                    if (car.Blocked > 1.2f && car.HonkWait <= 0) { PlaySound(car.Honk); car.HonkWait = 4f; }
                }
                else car.Blocked = 0;
                if (car.Velocity < target) car.Velocity = Math.Min(target, car.Velocity + ACCEL * seconds);
                else car.Velocity = Math.Max(target, car.Velocity - BRAKE * seconds);

                //(never past what is ahead, even in a big step at high speed)
                car.Along += car.Dir * Math.Min(car.Velocity * seconds, Math.Max(0, gap - STOP_GAP * 0.5f));
                if (car.Along < 0.5f || car.Along > MyRoad.Length - 0.5f || car.Group.Objects.Count == 0)
                {
                    Remove(car);
                    continue;
                }
                Place(car);
            }
        }

        /// <summary>Sends a car onto the road, unless its lane entrance is occupied.</summary>
        private bool Spawn(int forceDir = 0, uint forceCar = 0)
        {
            var guid = forceCar != 0 ? forceCar : Cars[Rand.Next(Cars.Count)];
            var dir = forceDir != 0 ? forceDir : (Rand.Next(2) == 0) ? 1 : -1;
            var lane = MyRoad.LaneFor(dir);
            var entry = (dir > 0) ? 0.6f : MyRoad.Length - 0.6f;
            foreach (var o in Obstacles)
            {
                if (SameLane(o, lane) && o.Hi > entry - 6 && o.Lo < entry + 6) return false;
            }
            VMMultitileGroup group;
            try
            {
                group = VM.Context.CreateObjectInstance(guid, LotTilePos.OUT_OF_WORLD, Direction.NORTH, true);
            }
            catch (Exception)
            {
                group = null;
            }
            if (group == null || group.Objects.Count == 0)
            {
                Cars.Remove(guid); //this one can't be created here: don't keep trying
                return true;
            }
            var entry2 = Content.Get().WorldObjects.Entries.Values.FirstOrDefault(x => (uint)x.ID == guid);
            var car = new Driving
            {
                Honk = HonkFor(entry2?.FileName),
                Group = group,
                Dir = dir,
                //the game's way in the game's lane (an extension of its traffic), the other way alongside
                Lane = MyRoad.LaneFor(dir),
                Along = (dir > 0) ? 0.6f : MyRoad.Length - 0.6f,
                Speed = Speed * (0.85f + (float)Rand.NextDouble() * 0.3f)
            };
            car.Velocity = car.Speed;
            //moving objects must be drawn every frame: in the static layer they would only move
            //when something else redraws it, in jumps
            foreach (var obj in group.Objects)
                if (obj.WorldUI is ObjectComponent comp) comp.ForceDynamic = true;
            Active.Add(car);
            Place(car);
            //its middle on the lane: the lead tile is not the middle of a wide vehicle, and the side it is on depends on
            //the way the car faces
            float acrossSum = 0; int parts = 0;
            foreach (var part in group.Objects) { acrossSum += AcrossOf(part.VisualPosition); parts++; }
            if (parts > 0)
            {
                car.AcrossFix = car.Lane - acrossSum / parts;
                if (Math.Abs(car.AcrossFix) > 0.001f) Place(car);
            }
            PlaySound("carpool_small_leave"); //(its engine, driving by)
            //its length on the road, from where its tiles ended up
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var part in group.Objects)
            {
                var p = part.VisualPosition;
                lo = Math.Min(lo, AlongOf(p) - 0.5f);
                hi = Math.Max(hi, AlongOf(p) + 0.5f);
            }
            if (hi > lo)
            {
                car.HalfLength = (hi - lo) / 2;
                car.CenterOffset = (hi + lo) / 2 - car.Along;
            }
            return true;
        }

        private void Place(Driving car)
        {
            Direction facing;
            Vector3 pos;
            var lane = car.Lane + car.AcrossFix;
            if (MyRoad.AlongY)
            {
                pos = new Vector3(lane, car.Along, 0);
                facing = (car.Dir > 0) ? Direction.SOUTH : Direction.NORTH;
            }
            else
            {
                pos = new Vector3(car.Along, lane, 0);
                facing = (car.Dir > 0) ? Direction.EAST : Direction.WEST;
            }
            car.Group.SetVisualPosition(pos, facing, VM.Context);
            //the outdoors' light (time of day), as the game's own cars: moved by hand, the car
            //would otherwise keep no room and stay lit as at noon
            if (car.Room == 0)
            {
                try { car.Room = VM.Context.GetRoomAt(LotTilePos.FromBigTile((short)pos.X, (short)pos.Y, 1)); } catch (Exception) { }
            }
            foreach (var part in car.Group.Objects)
                if (part.WorldUI != null && part.WorldUI.Room != car.Room) part.WorldUI.Room = car.Room;
        }

        private void Remove(Driving car)
        {
            Active.Remove(car);
            try { car.Group.Delete(VM.Context); } catch (Exception) { }
        }

        /// <summary>Test mode: sends the first car whose file name contains this text, and says which one it was.</summary>
        public string SpawnCar(string file)
        {
            if (MyRoad == null) return "no road";
            var entry = Content.Get().WorldObjects.Entries.Values.FirstOrDefault(x => Cars.Contains((uint)x.ID) && x.FileName != null
                && x.FileName.ToLowerInvariant().Contains(file.ToLowerInvariant()));
            if (entry == null) return "no car " + file + " among " + Cars.Count;
            if (CarGUIDs == null) CarGUIDs = new HashSet<uint>(FindCarObjects());
            FindObstacles();
            Spawn(1, (uint)entry.ID);
            return "spawned " + ((uint)entry.ID).ToString("X8") + " " + entry.Name;
        }

        public void SpawnNow(int dir = 0) { if (MyRoad != null && Cars.Count > 0) { if (CarGUIDs == null) CarGUIDs = new HashSet<uint>(FindCarObjects()); FindObstacles(); Spawn(dir); } }

        /// <summary>Test mode: a real (scripted) car standing in the middle of the first lane.</summary>
        public string PlaceTestBlocker()
        {
            if (MyRoad == null) return "no road";
            var guid = Cars.FirstOrDefault();
            var along = (short)(MyRoad.Length / 2);
            var across = (short)Math.Round(MyRoad.LaneA - 0.5f);
            var pos = MyRoad.AlongY ? LotTilePos.FromBigTile(across, along, 1) : LotTilePos.FromBigTile(along, across, 1);
            var group = VM.Context.CreateObjectInstance(guid, pos, MyRoad.AlongY ? Direction.SOUTH : Direction.EAST, false);
            return group == null ? "could not place" : "blocker at " + pos.TileX + "," + pos.TileY + " parts " + group.Objects.Count;
        }
        public string DebugInfo()
        {
            if (MyRoad == null) return "no road";
            if (CarGUIDs == null) CarGUIDs = new HashSet<uint>(FindCarObjects());
            FindObstacles();
            return "road alongY=" + MyRoad.AlongY + " lanes=" + MyRoad.LaneA.ToString("0.0") + "/" + MyRoad.LaneB.ToString("0.0")
                + " cars=" + string.Join(", ", Active.Select(c => "[dir " + c.Dir + " center " + c.Center.ToString("0.0") + " v " + c.Velocity.ToString("0.0") + " gap " + GapAhead(c).ToString("0.0") + "]"))
                + " game vehicles=" + string.Join(", ", Obstacles.Where(o => o.Car == null).Select(o => o.Lo.ToString("0.0") + "-" + o.Hi.ToString("0.0") + "@" + o.Across.ToString("0.0")));
        }

        public void Clear()
        {
            foreach (var car in Active.ToList()) Remove(car);
        }
    }
}
