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

namespace Simitone.Client.Utils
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

        public bool Enabled = true;
        public float MinInterval = 6, MaxInterval = 20; //seconds between cars
        public float Speed = 6f;                         //tiles per second (real time)

        private VM VM;
        private Random Rand = new Random();
        private List<uint> Cars;
        private Road MyRoad;
        private float NextSpawn = 3;
        private List<Driving> Active = new List<Driving>();

        private class Road
        {
            public bool AlongY;        //the road runs along the y axis (columns)
            public float LaneA, LaneB; //lane centre lines, across the road (tiles)
            public int Length;         //lot size along the road
        }

        private class Driving
        {
            public VMMultitileGroup Group;
            public float Along;
            public float Lane;
            public int Dir;            //+1 or -1 along the road
            public float Speed;
        }

        public TrafficController(VM vm)
        {
            VM = vm;
            MyRoad = FindRoad(vm);
            Cars = FindCars();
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
                            var centre = runStart + width / 2f;
                            best = new Road { AlongY = alongY, LaneA = centre - width * 0.17f, LaneB = centre + width * 0.17f, Length = length };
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
            return entries.Where(x => x.FileName != null && CAR_FILES.Contains(
                Path.GetFileName(x.FileName.Replace('\\', '/').Split('\n').Last()).ToLowerInvariant()))
                .Select(x => (uint)x.ID);
        }

        public void Update(float seconds, bool paused)
        {
            KeepGameCarsDynamic(seconds);
            if (MyRoad == null || Cars.Count == 0) return;
            if (paused) return;

            if (Enabled)
            {
                NextSpawn -= seconds;
                if (NextSpawn <= 0)
                {
                    NextSpawn = MinInterval + (float)Rand.NextDouble() * (MaxInterval - MinInterval);
                    Spawn();
                }
            }

            foreach (var car in Active.ToList())
            {
                car.Along += car.Dir * car.Speed * seconds;
                if (car.Along < 0.5f || car.Along > MyRoad.Length - 0.5f || car.Group.Objects.Count == 0)
                {
                    Remove(car);
                    continue;
                }
                Place(car);
            }
        }

        private void Spawn()
        {
            var guid = Cars[Rand.Next(Cars.Count)];
            var dir = (Rand.Next(2) == 0) ? 1 : -1;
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
                return;
            }
            var car = new Driving
            {
                Group = group,
                Dir = dir,
                //drive on the right
                Lane = (dir > 0) ? MyRoad.LaneA : MyRoad.LaneB,
                Along = (dir > 0) ? 0.6f : MyRoad.Length - 0.6f,
                Speed = Speed * (0.85f + (float)Rand.NextDouble() * 0.3f)
            };
            //moving objects must be drawn every frame: in the static layer they would only move
            //when something else redraws it, in jumps
            foreach (var obj in group.Objects)
                if (obj.WorldUI is ObjectComponent comp) comp.ForceDynamic = true;
            Active.Add(car);
            Place(car);
        }

        private void Place(Driving car)
        {
            Direction facing;
            Vector3 pos;
            if (MyRoad.AlongY)
            {
                pos = new Vector3(car.Lane, car.Along, 0);
                facing = (car.Dir > 0) ? Direction.SOUTH : Direction.NORTH;
            }
            else
            {
                pos = new Vector3(car.Along, car.Lane, 0);
                facing = (car.Dir > 0) ? Direction.EAST : Direction.WEST;
            }
            car.Group.SetVisualPosition(pos, facing, VM.Context);
        }

        private void Remove(Driving car)
        {
            Active.Remove(car);
            try { car.Group.Delete(VM.Context); } catch (Exception) { }
        }

        public void SpawnNow() { if (MyRoad != null && Cars.Count > 0) Spawn(); }
        public string DebugInfo() => (MyRoad == null ? "no road" : "road alongY=" + MyRoad.AlongY) + " cars=" + string.Join(", ", Active.Select(c =>
            c.Along.ToString("0.0") + "/" + string.Join("", c.Group.Objects.Select(o => (o.WorldUI as ObjectComponent)?.RenderInfo.Layer.ToString()[0]))));

        public void Clear()
        {
            foreach (var car in Active.ToList()) Remove(car);
        }
    }
}
