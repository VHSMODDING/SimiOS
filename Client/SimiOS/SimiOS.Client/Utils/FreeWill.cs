using FSO.Client;
using FSO.SimAntics;
using FSO.SimAntics.NetPlay.Drivers;
using FSO.SimAntics.NetPlay.Model.Commands;
using SimiOS.Client.UI.Screens;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// The household Sims' free will: the player's setting, sent to the lot as a command so it lives in the lot's
    /// state and every player's game on a shared lot decides the same (the host's setting wins). The command also
    /// carries the needs' speed (GlobalSettings.TS1SlowNeeds, changed from the start menu only).
    /// </summary>
    public static class FreeWill
    {
        public static bool Enabled => VM.FreeWillEnabled;

        public static void Set(bool enabled)
        {
            VM.FreeWillEnabled = enabled;
            GlobalSettings.Default.TS1FreeWill = enabled;
            GlobalSettings.Default.Save();
            Apply(GameFacade.Screens.CurrentUIScreen as TS1GameScreen);
        }

        /// <summary>Tells the lot (only where this machine runs it: solo, or the host).</summary>
        public static void Apply(TS1GameScreen screen)
        {
            if (screen?.vm == null || screen.RemoteVisit || !(screen.Driver is VMServerDriver)) return;
            //the season lengths, with the shift that keeps today's season (see WeatherSettings.CalendarFor)
            var calendar = WeatherSettings.CalendarFor(GlobalSettings.Default, FSO.SimAntics.Utils.VMSeasons.Days(screen.vm.Context.Clock));
            screen.vm.SendCommand(new VMNetFreeWillCmd { Enabled = VM.FreeWillEnabled, SlowNeeds = GlobalSettings.Default.TS1SlowNeeds,
                SeasonsOff = GlobalSettings.Default.WeatherMode == "off",
                SeasonDays = calendar.days, CalendarShift = calendar.shift, WeatherOff = WeatherSettings.WeatherOffFlags(GlobalSettings.Default) });
            TestMode.Log("free will: " + (VM.FreeWillEnabled ? "on" : "off") + " for the lot");
        }
    }
}
