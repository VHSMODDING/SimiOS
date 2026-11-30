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
    /// Automatic weather follows the shared game clock, so lots with the same climate agree.
    /// Vacation Island places keep their own climate whatever the month.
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
                case VMSeasons.WeatherStorm: return percent > 0 ? Rain(Math.Max(60, percent), true) : CLEAR;
                case VMSeasons.WeatherSnow: return percent > 0 ? Snow(percent) : CLEAR;
                default: return CLEAR;
            }
        }

        private static short Rain(int intensity, bool thunder) => (short)((1 << 8) | (thunder ? 1 << 11 : 0) | intensity);
        private static short Snow(int intensity) => (short)((1 << 8) | (1 << 9) | intensity);

        private static Climate ClimateFor(int house)
        {
            if (house >= 40 && house <= 42) return Climate.Mountain;
            if (house >= 46 && house <= 48) return Climate.Beach;
            if (house >= 40 && house <= 49) return Climate.Forest;
            return Climate.Seasonal;
        }

        private static int Day(VMClock clock) => (clock.Year * 360) + (clock.Month - 1) * 30 + clock.DayOfMonth - 1;
        // The game clock uses twelve months of thirty days.
        private static int Season(int day, string mode)
        {
            switch (mode)
            {
                case "season-summer": return 0;
                case "season-autumn": return 1;
                case "season-winter": return 2;
                case "season-spring": return 3;
            }
            var month = ((day % 360) + 360) % 360 / 30 + 1;
            if (month == 12 || month <= 2) return 2;
            if (month <= 5) return 3;
            if (month <= 8) return 0;
            return 1;
        }

        private static double Smooth(double value)
        {
            value = Math.Clamp(value, 0, 1);
            return value * value * (3 - 2 * value);
        }

        private static (double start, double duration, double intensity, bool snow, bool storm) Front(int day, Climate climate, string mode)
        {
            var random = new Random(unchecked(day * 31 + (int)climate * 7919));
            var season = Season(day, mode);
            var chance = climate == Climate.Mountain ? 0.55 : climate == Climate.Beach ? 0.15 :
                climate == Climate.Forest ? 0.25 : new[] { 0.18, 0.48, 0.43, 0.38 }[season];
            if (random.NextDouble() >= chance) return (0, 0, 0, false, false);
            var start = 1 + random.NextDouble() * 19;
            var duration = 4 + random.NextDouble() * 8;
            var intensity = 0.35 + random.NextDouble() * 0.55;
            // Temperate winters are mostly snow, but milder wet fronts can bring rain.
            var snow = season == 2 && (climate == Climate.Mountain ||
                (climate == Climate.Seasonal && random.NextDouble() < 0.78));
            var stormChance = climate == Climate.Beach ? 0.32 : climate == Climate.Mountain ? 0.02 :
                season == 0 ? 0.42 : season == 1 ? 0.18 : season == 3 ? 0.22 : 0.04;
            var storm = !snow && random.NextDouble() < stormChance;
            return (start, duration, intensity, snow, storm);
        }

        private static double Strength(double time, int day, Climate climate, string mode)
        {
            var front = Front(day, climate, mode);
            if (front.duration == 0) return 0;
            var elapsed = time - (day * 24.0 + front.start);
            return front.intensity * Math.Min(Smooth(elapsed / 1.5), Smooth((front.duration - elapsed) / 1.5));
        }

        private static short Seasonal(VM vm, string mode)
        {
            var clock = vm.Context.Clock;
            var day = Day(clock);
            var climate = ClimateFor(vm.GetGlobalValue(10));
            var time = day * 24.0 + clock.Hours + clock.Minutes / 60.0;
            var today = Strength(time, day, climate, mode);
            var previous = Strength(time, day - 1, climate, mode);
            var front = Front(previous > today ? day - 1 : day, climate, mode);
            var intensity = (int)Math.Round(Math.Max(today, previous) * 100);
            if (intensity <= 0) return CLEAR;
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
            var season = Season(Day(vm.Context.Clock), mode);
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
            if (Season(day, mode) != 2) return false;
            var time = day * 24.0 + clock.Hours + clock.Minutes / 60.0;
            double snow = 0;
            // A bounded history is sufficient because snow melts completely within this window.
            for (var hour = (day - 28) * 24; hour <= (int)time; hour++)
            {
                var d = (int)Math.Floor(hour / 24.0);
                var a = Strength(hour, d, climate, mode);
                var b = Strength(hour, d - 1, climate, mode);
                var front = Front(b > a ? d - 1 : d, climate, mode);
                var precipitation = Math.Max(a, b);
                if (front.snow) snow += precipitation * 0.14;
                else snow -= precipitation * 0.10;
                snow -= Season(d, mode) == 2 ? 0.012 : 0.10;
                snow = Math.Clamp(snow, 0, 2);
            }
            return snow >= 0.12;
        }
    }
}
