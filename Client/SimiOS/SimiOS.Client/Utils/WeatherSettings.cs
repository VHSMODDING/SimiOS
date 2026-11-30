using FSO.Client;
using FSO.SimAntics;
using FSO.SimAntics.Utils;
using System;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Turns the weather settings into the engine's weather code (see the "weather" cheat).
    /// Bits: 0-7 intensity, 8 manual weather, 9-10 type (0 rain, 1 snow, 2 hail), 11 thunder.
    ///
    /// Automatic weather follows the shared game clock and SimiOS's seasons (VMSeasons: no months, four seasons of
    /// 3 to 28 days), so lots with the same climate agree. Vacation Island places keep their own climate.
    /// </summary>
    public static class WeatherSettings
    {
        public static readonly string[] Modes = { "auto", "off", "rain", "storm", "snow", "hail" };

        // Old test overrides are treated as automatic after the test selector is removed.
        private static string ActiveMode(GlobalSettings settings)
        {
            var mode = CityNet.Connected && CityNet.HostWeatherMode != null ? CityNet.HostWeatherMode : settings.WeatherMode;
            return mode == "off" ? "off" : "auto";
        }

        private const short CLEAR = 1 << 8;
        // Deterministic fronts follow the game's calendar or a manually selected season.
        private enum Climate { Seasonal, Mountain, Beach, Forest }

        public static string Label(string mode)
        {
            switch (mode)
            {
                case "off": return Lang.T("Désactivée", "Off");
                case "rain": return Lang.T("Pluie", "Rain");
                case "storm": return Lang.T("Orage", "Storm");
                case "snow": return Lang.T("Neige", "Snow");
                case "hail": return Lang.T("Grêle", "Hail");
                case "season-spring": return Lang.T("Printemps", "Spring");
                case "season-summer": return Lang.T("Été", "Summer");
                case "season-autumn": return Lang.T("Automne", "Autumn");
                case "season-winter": return Lang.T("Hiver", "Winter");
                default: return Lang.T("Saisons", "Seasons");
            }
        }

        /// <summary>
        /// The weather code for the lot "vm" right now.
        /// </summary>
        public static short Code(GlobalSettings settings, VM vm)
        {
            //multiplayer guest: the host's settings, so both players see the same sky
            var mode = ActiveMode(settings);
            var intensity = Math.Clamp(CityNet.Connected && CityNet.HostWeatherMode != null ? CityNet.HostWeatherIntensity : settings.WeatherIntensity, 0, 100);
            switch (mode)
            {
                case "off": return CLEAR;
                case "rain": return Rain(intensity, false);
                case "storm": return Rain(intensity, true);
                case "snow": return Snow(intensity);
                case "hail": return (short)((1 << 8) | (2 << 9) | intensity);
                default:
                    if (vm == null) return CLEAR;
                    if (SeasonsMod(vm)) return ModWeather(vm);
                    return Seasonal(vm, mode);
            }
        }

        /// <summary>
        /// "The Sims: Seasons" is installed and its Seasons Controller runs this lot: the controller's season, weather
        /// plan and ground (globals 38..42, see VMSeasons) replace SimiOS's own calendar, so objects and sky agree.
        /// </summary>
        /// <summary>The days of summer, autumn, winter and spring from the settings (0: off), for the lot's globals.</summary>
        public static short[] SeasonDays(GlobalSettings s)
        {
            Func<int, short> d = (v) => (short)(v <= 0 ? 0 : Math.Clamp(v, VMSeasons.MinDays, VMSeasons.MaxDays));
            var days = new[] { d(s.SeasonSummerDays), d(s.SeasonAutumnDays), d(s.SeasonWinterDays), d(s.SeasonSpringDays) };
            if (days[0] + days[1] + days[2] + days[3] == 0) days[0] = VMSeasons.DefaultDays; //(at least one season)
            return days;
        }

        /// <summary>
        /// The season lengths and the calendar shift for the save being played. The save keeps the lengths it was
        /// last played with and its shift ("SimiOSSeasons.txt" in the neighbourhood folder, next to the world clock):
        /// when the settings differ, the shift is worked out so that "today" (DaysRunning) stays in the same season, as
        /// in The Sims 3: Seasons. A save from before SimiOS's calendar had 90-day seasons from day 1.
        /// </summary>
        public static (short[] days, short shift) CalendarFor(GlobalSettings settings, int today)
        {
            var days = SeasonDays(settings);
            string path = null;
            try
            {
                var dir = FSO.Content.Content.Get().Neighborhood.UserPath;
                if (!string.IsNullOrEmpty(dir)) path = System.IO.Path.Combine(dir, "SimiOSSeasons.txt");
            }
            catch (Exception) { }
            var old = new[] { 90, 90, 90, 90, 0 };
            try
            {
                if (path != null && System.IO.File.Exists(path))
                {
                    var parts = System.IO.File.ReadAllText(path).Trim().Split(' ');
                    if (parts.Length >= 5)
                    {
                        for (int i = 0; i < 5; i++) old[i] = int.Parse(parts[i]);
                        if (old[0] == days[0] && old[1] == days[1] && old[2] == days[2] && old[3] == days[3]) return (days, (short)old[4]);
                    }
                }
            }
            catch (Exception) { old = new[] { 90, 90, 90, 90, 0 }; }
            var oldLen = new int[5];
            int year = 0;
            for (int i = 0; i < 4; i++) year += oldLen[i] = Math.Max(0, old[i]);
            if (year == 0) oldLen[0] = year = VMSeasons.DefaultDays;
            oldLen[4] = ((old[4] % year) + year) % year;
            var shift = (short)VMSeasons.ShiftKeeping(today, oldLen, new int[] { days[0], days[1], days[2], days[3] });
            try
            {
                if (path != null) System.IO.File.WriteAllText(path, string.Join(" ", days[0], days[1], days[2], days[3], shift) + "\n");
            }
            catch (Exception) { }
            return (days, shift);
        }

        /// <summary>The weathers turned off in the settings, as VMSeasons' bits.</summary>
        public static short WeatherOffFlags(GlobalSettings s) => (short)((s.WeatherRain ? 0 : VMSeasons.WeatherRainOff)
            | (s.WeatherSnow ? 0 : VMSeasons.WeatherSnowOff) | (s.WeatherHail ? 0 : VMSeasons.WeatherHailOff) | (s.WeatherFog ? 0 : VMSeasons.WeatherFogOff));

        /// <summary>A temperature in the player's unit, e.g. "18 °C".</summary>
        public static string FormatTemperature(int celsius)
        {
            if (GlobalSettings.Default.TemperatureFahrenheit) return (int)Math.Round(celsius * 9 / 5.0 + 32) + " °F";
            return celsius + " °C";
        }

        /// <summary>The seasons setting (the host's in multiplayer) is on.</summary>
        public static bool SeasonsOn(GlobalSettings settings) => ActiveMode(settings) != "off";

        public static bool SeasonsMod(VM vm) => vm != null && VMSeasons.Installed && VMSeasons.ControllerActive(vm);

        private static short ModWeather(VM vm)
        {
            var g = vm.GlobalState;
            int percent = Math.Clamp((int)g[VMSeasons.WeatherIntensity], 0, 100);
            switch ((int)g[VMSeasons.Weather])
            {
                case VMSeasons.WeatherRain: return percent > 0 ? Rain(percent, false) : CLEAR;
                case VMSeasons.WeatherStorm:
                    if (percent <= 0) return CLEAR;
                    if (g[VMSeasons.HailNow] == 1) return Hail(Math.Max(60, percent));
                    return Rain(Math.Max(60, percent), true);
                case VMSeasons.WeatherSnow: return percent > 0 ? Snow(percent) : CLEAR;
                default: return CLEAR;
            }
        }

        private static short Rain(int intensity, bool thunder) => (short)((1 << 8) | (thunder ? 1 << 11 : 0) | intensity);
        private static short Snow(int intensity) => (short)((1 << 8) | (1 << 9) | intensity);
        private static short Hail(int intensity) => (short)((1 << 8) | (2 << 9) | (1 << 11) | intensity);

        private static Climate ClimateFor(int house)
        {
            if (house >= 40 && house <= 42) return Climate.Mountain;
            if (house >= 46 && house <= 48) return Climate.Beach;
            if (house >= 40 && house <= 49) return Climate.Forest;
            return Climate.Seasonal;
        }

        private static int Day(VMClock clock) => VMSeasons.Days(clock);
        /// <summary>The season of a game day (SimiOS's calendar, the lot's season lengths).</summary>
        private static int Season(int day, string mode, int[] len)
        {
            switch (mode)
            {
                case "season-summer": return 0;
                case "season-autumn": return 1;
                case "season-winter": return 2;
                case "season-spring": return 3;
            }
            return VMSeasons.DayOf(day, len).Season;
        }

        /// <summary>
        /// The fog on the lot now (0-100): the morning fogs of SimiOS's seasons, on lots that follow the seasons.
        /// </summary>
        public static int Fog(GlobalSettings settings, VM vm)
        {
            if (vm == null || vm.GlobalState == null || vm.GlobalState.Length < VMSeasons.GlobalCount) return 0;
            if (ActiveMode(settings) == "off" || ClimateFor(vm.GetGlobalValue(10)) != Climate.Seasonal) return 0;
            if (!VMSeasons.IsSeasonalHouse(vm.GetGlobalValue(10))) return 0;
            if (SeasonsMod(vm)) return Math.Clamp((int)vm.GlobalState[VMSeasons.FogNow], 0, 100);
            return VMSeasons.FogNowPercent(vm);
        }

        private static double Smooth(double value)
        {
            value = Math.Clamp(value, 0, 1);
            return value * value * (3 - 2 * value);
        }

        private static (double start, double duration, double intensity, bool snow, bool storm, bool hail) Front(int day, Climate climate, string mode, int[] len, int off)
        {
            var random = new Random(unchecked(day * 31 + (int)climate * 7919));
            var season = Season(day, mode, len);
            var chance = climate == Climate.Mountain ? 0.55 : climate == Climate.Beach ? 0.15 :
                climate == Climate.Forest ? 0.25 : new[] { 0.18, 0.48, 0.43, 0.38 }[season];
            if (random.NextDouble() >= chance) return (0, 0, 0, false, false, false);
            var start = 1 + random.NextDouble() * 19;
            var duration = 4 + random.NextDouble() * 8;
            var intensity = 0.35 + random.NextDouble() * 0.55;
            // Temperate winters are mostly snow, but milder wet fronts can bring rain.
            var snow = season == 2 && (climate == Climate.Mountain ||
                (climate == Climate.Seasonal && random.NextDouble() < 0.78));
            var stormChance = climate == Climate.Beach ? 0.32 : climate == Climate.Mountain ? 0.02 :
                season == 0 ? 0.42 : season == 1 ? 0.18 : season == 3 ? 0.22 : 0.04;
            var storm = !snow && random.NextDouble() < stormChance;
            var hail = storm && climate == Climate.Seasonal && (season == 0 || season == 3) && random.NextDouble() < 0.3;
            //the weathers turned off give way: hail to a storm, snow to rain (or nothing), rain to nothing
            if (hail && (off & VMSeasons.WeatherHailOff) != 0) hail = false;
            if (snow && (off & VMSeasons.WeatherSnowOff) != 0) snow = false;
            else if (!snow && (off & VMSeasons.WeatherRainOff) != 0) return (0, 0, 0, false, false, false);
            if (hail) duration = 1 + duration / 6;
            return (start, duration, intensity, snow, storm, hail);
        }

        private static double Strength(double time, int day, Climate climate, string mode, int[] len, int off)
        {
            var front = Front(day, climate, mode, len, off);
            if (front.duration == 0) return 0;
            var elapsed = time - (day * 24.0 + front.start);
            return front.intensity * Math.Min(Smooth(elapsed / 1.5), Smooth((front.duration - elapsed) / 1.5));
        }

        private static short Seasonal(VM vm, string mode)
        {
            var clock = vm.Context.Clock;
            var day = Day(clock);
            var climate = ClimateFor(vm.GetGlobalValue(10));
            var len = VMSeasons.Lengths(vm.GlobalState);
            var off = VMSeasons.WeatherOffFlags(vm.GlobalState);
            var time = day * 24.0 + clock.Hours + clock.Minutes / 60.0;
            var today = Strength(time, day, climate, mode, len, off);
            var previous = Strength(time, day - 1, climate, mode, len, off);
            var front = Front(previous > today ? day - 1 : day, climate, mode, len, off);
            var intensity = (int)Math.Round(Math.Max(today, previous) * 100);
            if (intensity <= 0) return CLEAR;
            if (front.hail) return Hail(Math.Max(60, intensity));
            return front.snow ? Snow(intensity) : Rain(intensity, front.storm);
        }

        public static int FoliageSeason(GlobalSettings settings, VM vm)
        {
            if (vm == null || ClimateFor(vm.GetGlobalValue(10)) != Climate.Seasonal) return 0;
            var mode = ActiveMode(settings);
            if (mode == "off") return 0;
            if (SeasonsMod(vm))
            {
                var modSeason = vm.GlobalState[VMSeasons.Season];
                return modSeason == VMSeasons.SeasonWinter ? 2 : modSeason == VMSeasons.SeasonAutumn ? 1 : 0;
            }
            if (mode == "snow") return 2;
            var season = Season(Day(vm.Context.Clock), mode, VMSeasons.Lengths(vm.GlobalState));
            return season == 1 ? 1 : season == 2 ? 2 : 0;
        }

        // Reconstruct snow from recent deterministic fronts, so visiting a lot or reloading a save
        // does not reset accumulation. Mountain vacation lots retain their native snow.
        public static bool HasSnow(GlobalSettings settings, VM vm)
        {
            if (vm == null) return false;
            var mode = ActiveMode(settings);
            var climate = ClimateFor(vm.GetGlobalValue(10));
            if (climate == Climate.Mountain) return false; // preserve the lot's own terrain
            if (mode != "off" && SeasonsMod(vm)) return vm.GlobalState[VMSeasons.SnowCover] >= 12;
            if (mode != "auto" && !mode.StartsWith("season-")) return mode == "snow" && (Code(settings, vm) & 255) > 10;
            if (climate != Climate.Seasonal) return false;
            var clock = vm.Context.Clock;
            var day = Day(clock);
            var len = VMSeasons.Lengths(vm.GlobalState);
            var off = VMSeasons.WeatherOffFlags(vm.GlobalState);
            if (Season(day, mode, len) != 2) return false;
            var time = day * 24.0 + clock.Hours + clock.Minutes / 60.0;
            double snow = 0;
            // A bounded history is sufficient because snow melts completely within this window.
            for (var hour = (day - 28) * 24; hour <= (int)time; hour++)
            {
                var d = (int)Math.Floor(hour / 24.0);
                var a = Strength(hour, d, climate, mode, len, off);
                var b = Strength(hour, d - 1, climate, mode, len, off);
                var front = Front(b > a ? d - 1 : d, climate, mode, len, off);
                var precipitation = Math.Max(a, b);
                if (front.snow) snow += precipitation * 0.14;
                else snow -= precipitation * 0.10;
                snow -= Season(d, mode, len) == 2 ? 0.012 : 0.10;
                snow = Math.Clamp(snow, 0, 2);
            }
            return snow >= 0.12;
        }
    }
}
