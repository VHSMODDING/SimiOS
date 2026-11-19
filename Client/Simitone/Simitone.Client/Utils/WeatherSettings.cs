using FSO.Client;
using FSO.SimAntics;
using System;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// Turns the weather settings into the engine's weather code (see the "weather" cheat).
    /// Bits: 0-7 intensity, 8 manual weather, 9-10 type (0 rain, 1 snow, 2 hail), 11 thunder.
    ///
    /// "Automatic" is Simitone's seasonal weather: random, but drawn from the in-game date and
    /// time only, so every lot and sub-neighbourhood showing the same date has the same weather.
    /// Vacation Island places keep their own climate whatever the month.
    /// </summary>
    public static class WeatherSettings
    {
        public static readonly string[] Modes = { "auto", "off", "rain", "storm", "snow", "hail" };

        private const short CLEAR = 1 << 8;
        private const int HOURS_PER_SPELL = 6; //weather changes every 6 in-game hours at most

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
                default: return Lang.T("Saisons", "Seasons");
            }
        }

        /// <summary>
        /// The weather code for the lot "vm" right now.
        /// </summary>
        public static short Code(GlobalSettings settings, VM vm)
        {
            //multiplayer guest: the host's settings, so both players see the same sky
            var mode = CityNet.Connected && CityNet.HostWeatherMode != null ? CityNet.HostWeatherMode : settings.WeatherMode;
            var intensity = Math.Clamp(CityNet.Connected && CityNet.HostWeatherMode != null ? CityNet.HostWeatherIntensity : settings.WeatherIntensity, 0, 100);
            switch (mode)
            {
                case "off": return CLEAR;
                case "rain": return Rain(intensity, false);
                case "storm": return Rain(intensity, true);
                case "snow": return Snow(intensity);
                case "hail": return (short)((1 << 8) | (2 << 9) | intensity);
                default: return vm == null ? CLEAR : Seasonal(vm);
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

        private static short Seasonal(VM vm)
        {
            var clock = vm.Context.Clock;
            var climate = ClimateFor(vm.GetGlobalValue(10)); //global 10: house number
            var month = ((clock.Month - 1) % 12 + 12) % 12;   //0 = January
            var spell = clock.Hours / HOURS_PER_SPELL;

            //same date, time and climate: same weather, on any lot
            var seed = ((clock.Year * 12 + month) * 31 + clock.DayOfMonth) * 8 + spell;
            var rand = new Random(seed * 4 + (int)climate);
            var roll = rand.NextDouble();
            var intensity = 30 + rand.Next(60);

            switch (climate)
            {
                case Climate.Mountain: //always winter up there
                    if (roll < 0.45) return Snow(intensity);
                    if (roll < 0.55) return Snow(Math.Min(100, intensity + 30));
                    return CLEAR;
                case Climate.Beach: //always summer: mostly sunny
                    if (roll < 0.08) return Rain(intensity, true);
                    if (roll < 0.15) return Rain(intensity, false);
                    return CLEAR;
                case Climate.Forest:
                    if (roll < 0.20) return Rain(intensity, false);
                    if (roll < 0.25) return Rain(intensity, true);
                    return CLEAR;
            }

            //Simville and the other neighbourhoods follow the seasons
            if (month == 11 || month <= 1) //winter
            {
                if (roll < 0.35) return Snow(intensity);
                if (roll < 0.45) return Rain(intensity, false);
            }
            else if (month <= 4) //spring
            {
                if (roll < 0.30) return Rain(intensity, false);
                if (roll < 0.35) return Rain(intensity, true);
                if (month == 2 && roll < 0.40) return Snow(Math.Max(20, intensity - 30));
            }
            else if (month <= 7) //summer
            {
                if (roll < 0.12) return Rain(intensity, true);
                if (roll < 0.20) return Rain(intensity, false);
            }
            else //autumn
            {
                if (roll < 0.35) return Rain(intensity, false);
                if (roll < 0.45) return Rain(intensity, true);
            }
            return CLEAR;
        }
    }
}
