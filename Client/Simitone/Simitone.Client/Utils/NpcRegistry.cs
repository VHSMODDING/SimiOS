using FSO.SimAntics;
using Simitone.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// Multiplayer: the same Sim is never on two lots at once. Each player tells the other which
    /// Sims they have (on their lot, plus their whole household), and a lot refuses to bring in a
    /// Sim the other player has: the game's scripts then pick someone else or give up, as when
    /// nobody is available.
    ///
    /// While a live visit links two computers, both run the same lot and must make the same
    /// choices, so the rule is paused on that lot.
    /// </summary>
    public static class NpcRegistry
    {
        private static DateTime NextSend;

        public static void Install()
        {
            FSO.SimAntics.VMContext.AllowPersonCreation = Allow;
        }

        public static bool Allow(uint guid)
        {
            if (!CityNet.Connected) return true;
            var screen = FSO.Client.GameFacade.Screens?.CurrentUIScreen as TS1GameScreen;
            if (screen == null || screen.RemoteVisit || LotNet.HasVisitors) return true;
            if (screen.ActiveFamily?.FamilyGUIDs.Contains(guid) == true) return true;
            var allowed = !CityNet.PeerBusy.Contains(guid);
            if (!allowed) TestMode.Log("npc registry: kept away " + guid + " (with " + CityNet.PeerName + ")");
            return allowed;
        }

        /// <summary>Called every frame: tells the other player our Sims every few seconds.</summary>
        public static void Update(TS1GameScreen screen)
        {
            if (!CityNet.Connected || DateTime.Now < NextSend) return;
            NextSend = DateTime.Now.AddSeconds(5);
            var mine = new HashSet<uint>();
            if (screen.ActiveFamily != null) foreach (var g in screen.ActiveFamily.FamilyGUIDs) mine.Add(g);
            if (screen.vm != null && screen.vm.Ready && !screen.RemoteVisit)
                foreach (var ava in screen.vm.Context.ObjectQueries.Avatars) mine.Add(ava.Object.OBJ.GUID);
            CityNet.SendBusy(mine);
        }
    }
}
