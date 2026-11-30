using FSO.SimAntics;
using FSO.SimAntics.Utils;
using System;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// The Seasons Controller's status messages (the thermostat's "Status" and "Winter Lights/Status") were written
    /// for testing, in English, with the controller's inner calendar: SimiOS words them for the player, from its own
    /// calendar (VMSeasons).
    /// </summary>
    public static class SeasonDialogs
    {
        private static string[] Names => new[] { Lang.T("l'été", "summer"), Lang.T("l'automne", "autumn"), Lang.T("l'hiver", "winter"), Lang.T("le printemps", "spring") };

        public static void Register()
        {
            VMSeasons.DialogText = (vm, routine, locals) =>
            {
                try
                {
                    switch (routine)
                    {
                        case 4115: return Status(vm);
                        case 4256: return WinterLights(vm, locals);
                    }
                }
                catch (Exception) { }
                return null;
            };
        }

        private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        private static string Status(VM vm)
        {
            var cal = VMSeasons.GetCalendar(vm);
            var g = vm.GlobalState;
            var lines = new System.Collections.Generic.List<string>();
            var season = UI.Panels.UISeasonClock.NameOfSeason(cal.Season);
            lines.Add(cal.Forced
                ? Lang.T("Saison : " + season + " (réglée sur le thermostat).", "Season: " + season + " (set on the thermostat).")
                : Lang.T("Saison : " + season + ", jour " + cal.DayInSeason + " sur " + cal.Length + ".", "Season: " + season + ", day " + cal.DayInSeason + " of " + cal.Length + "."));
            if (!cal.Forced)
            {
                var next = Names[cal.NextSeason];
                if (cal.NextSeason == cal.Season) lines.Add(Lang.T("Une seule saison : elle dure toute l'année.", "One season only: it lasts all year."));
                else if (cal.DaysToNextSeason == 1) lines.Add(Lang.T(Capital(next) + " commence demain.", Capital(next) + " begins tomorrow."));
                else lines.Add(Lang.T(Capital(next) + " commence dans " + cal.DaysToNextSeason + " jours.", Capital(next) + " begins in " + cal.DaysToNextSeason + " days."));
            }
            var h = UI.Panels.UISeasonClock.HolidayName(cal.Season);
            if (cal.Holiday) lines.Add(Lang.T("Aujourd'hui, c'est " + h + " : ni école ni travail.", "It's " + h + " today: no school or work."));
            else if (cal.DaysToHoliday == 1) lines.Add(Lang.T("Demain, c'est " + h + ".", Capital(h) + " is tomorrow."));
            else if (cal.DaysToHoliday > 1) lines.Add(Lang.T(Capital(h) + " : dans " + cal.DaysToHoliday + " jours.", Capital(h) + " in " + cal.DaysToHoliday + " days."));
            else lines.Add(Lang.T("Plus de fête cette saison.", "No more holidays this season."));
            int kind = g[VMSeasons.Weather], percent = g[VMSeasons.WeatherIntensity];
            string sky = kind == VMSeasons.WeatherRain ? Lang.T("pluie", "rain") : kind == VMSeasons.WeatherSnow ? Lang.T("neige", "snow")
                : kind == VMSeasons.WeatherStorm ? (g[VMSeasons.HailNow] == 1 ? Lang.T("grêle", "hail") : Lang.T("orage", "thunderstorm")) : Lang.T("dégagé", "clear");
            if (kind != VMSeasons.WeatherClear && percent > 0) sky += " (" + percent + " %)";
            if (g[VMSeasons.FogNow] > 10) sky += Lang.T(", brouillard", ", fog");
            lines.Add(Lang.T("Météo : " + sky + ", " + WeatherSettings.FormatTemperature(VMSeasons.TemperatureNow(vm)) + ".",
                "Weather: " + sky + ", " + WeatherSettings.FormatTemperature(VMSeasons.TemperatureNow(vm)) + "."));
            lines.Add(Lang.T("Neige au sol : " + g[VMSeasons.SnowCover] + " %, feuilles mortes : " + g[VMSeasons.LeafCover] + " %.",
                "Snow on the ground: " + g[VMSeasons.SnowCover] + "%, fallen leaves: " + g[VMSeasons.LeafCover] + "%."));
            return string.Join("\n", lines);
        }

        private static string WinterLights(VM vm, short[] locals)
        {
            short L(int i) => locals != null && i < locals.Length ? locals[i] : (short)0;
            var text = Lang.T("Lumières d'hiver : " + L(0) + " points de décoration (bonus festif à partir de " + L(9) + ", chanteurs de Noël à partir de " + L(10)
                    + " ; sapin de Noël ou menorah 3, sapin en céramique 2, autre décoration 1).",
                "Winter Lights: " + L(0) + " decoration points (festive boost from " + L(9) + ", carolers from " + L(10)
                    + "; Christmas tree or menorah 3, ceramic tree 2, any other piece 1).");
            var days = VMSeasons.DaysToHolidayOf(vm, VMSeasons.SeasonWinter);
            string when = days < 0 ? Lang.T("L'hiver est désactivé : pas de Lumières d'hiver.", "Winter is off: no Winter Lights.")
                : days == 0 ? Lang.T("Les Lumières d'hiver, c'est aujourd'hui !", "Winter Lights is today!")
                : days == 1 ? Lang.T("Les Lumières d'hiver, c'est demain.", "Winter Lights is tomorrow.")
                : Lang.T("Les Lumières d'hiver : dans " + days + " jours.", "Winter Lights in " + days + " days.");
            return text + "\n" + when;
        }
    }
}
