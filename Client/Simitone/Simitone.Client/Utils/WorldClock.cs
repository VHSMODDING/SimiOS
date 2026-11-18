using FSO.Content;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.IFF.Chunks;
using System.Linq;
using FSO.SimAntics;
using System;
using System.Globalization;
using System.IO;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// One continuous clock for the whole neighbourhood. In TS1 every lot keeps its own time;
    /// here every lot is set to the neighbourhood's time when it is entered, and the
    /// neighbourhood's time moves on when the game is saved, so it is part of the save.
    ///
    /// Stored in the neighbourhood folder as "SimitoneWorld.txt", next to Neighborhood.iff, so
    /// it travels with the save (this is what a multiplayer host will share).
    /// </summary>
    public static class WorldClock
    {
        private static string FilePath
        {
            get
            {
                var dir = Content.Get().Neighborhood.UserPath;
                return string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, "SimitoneWorld.txt");
            }
        }

        public static bool Exists
        {
            get
            {
                var path = FilePath;
                return Live != null || (path != null && File.Exists(path));
            }
        }

        /// <summary>
        /// The neighbourhood's time right now, while playing: it follows the Sims from lot to lot
        /// (trips downtown, back home) even before the game is saved.
        /// </summary>
        private static Time? Live;

        /// <summary>The lot being left: its time is the neighbourhood's time now.</summary>
        public static void Remember(VM vm)
        {
            if (vm?.Context?.Clock == null) return;
            var c = vm.Context.Clock;
            Live = new Time { Year = c.Year, Month = c.Month, Day = c.DayOfMonth, Hour = c.Hours, Minute = c.Minutes };
        }

        /// <summary>Another save was loaded: back to its saved time.</summary>
        public static void Forget() { Live = null; }

        /// <summary>
        /// Puts the lot at the neighbourhood's time. The first time (no saved time yet), the
        /// neighbourhood starts at the latest time saved in any of its houses.
        /// </summary>
        public static void Apply(VM vm)
        {
            var saved = Live ?? Read();
            if (saved == null)
            {
                //first time: start from the latest date among the houses, so no lot goes back in time
                saved = LatestHouseTime();
                if (saved == null) { Save(vm); return; }
                Write(saved.Value);
            }
            var clock = vm.Context.Clock;
            var t = saved.Value;
            clock.Year = t.Year;
            clock.Month = t.Month;
            clock.DayOfMonth = t.Day;
            clock.Hours = t.Hour;
            clock.Minutes = t.Minute;
            clock.MinuteFractions = 0;
        }

        /// <summary>The lot's time becomes the neighbourhood's (when the game is saved).</summary>
        public static void Save(VM vm)
        {
            var path = FilePath;
            if (path == null || vm == null) return;
            var c = vm.Context.Clock;
            Live = new Time { Year = c.Year, Month = c.Month, Day = c.DayOfMonth, Hour = c.Hours, Minute = c.Minutes };
            Write(Live.Value);
        }

        private static void Write(Time t)
        {
            var path = FilePath;
            if (path == null) return;
            try
            {
                File.WriteAllText(path, string.Join(" ", t.Year, t.Month, t.Day, t.Hour, t.Minute) + "\n");
            }
            catch (Exception e)
            {
                Console.WriteLine("Could not save the neighbourhood time: " + e.Message);
            }
        }

        /// <summary>The latest time saved in any house of the neighbourhood (TS1 globals 0, 1, 5, 7, 8).</summary>
        private static Time? LatestHouseTime()
        {
            Time? best = null;
            try
            {
                var dir = Path.Combine(Content.Get().Neighborhood.UserPath, "Houses");
                foreach (var file in Directory.GetFiles(dir, "House*.iff"))
                {
                    try
                    {
                        var simi = new IffFile(file).List<SIMI>()?.FirstOrDefault();
                        var g = simi?.GlobalData;
                        if (g == null || g.Length < 9 || g[8] <= 0) continue;
                        var t = new Time { Hour = g[0], Day = Math.Clamp((int)g[1], 1, 30), Minute = g[5], Month = Math.Clamp((int)g[7], 1, 12), Year = g[8] };
                        if (best == null || Key(t) > Key(best.Value)) best = t;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return best;
        }

        private static long Key(Time t) => ((((long)t.Year * 12 + t.Month) * 31 + t.Day) * 24 + t.Hour) * 60 + t.Minute;

        public struct Time
        {
            public int Year, Month, Day, Hour, Minute;
            public override string ToString() => $"{Day:00}/{Month:00}/{Year} {Hour:00}:{Minute:00}";
        }

        public static Time? Read()
        {
            var path = FilePath;
            if (path == null || !File.Exists(path)) return null;
            try
            {
                var parts = File.ReadAllText(path).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 5) return null;
                var v = new int[5];
                for (int i = 0; i < 5; i++) v[i] = int.Parse(parts[i], CultureInfo.InvariantCulture);
                //TS1 calendar: 30-day months
                return new Time
                {
                    Year = v[0],
                    Month = Math.Clamp(v[1], 1, 12),
                    Day = Math.Clamp(v[2], 1, 30),
                    Hour = Math.Clamp(v[3], 0, 23),
                    Minute = Math.Clamp(v[4], 0, 59)
                };
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
