using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Content;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using FSO.SimAntics.NetPlay.Model.Commands;
using SimiOS.Client.UI.Panels;
using SimiOS.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// SimiOS: "Invite a Sim…" on the phone. A window shows the heads of the Sims the caller knows;
    /// picking one makes the game's own call (Call Neighbor, then Invite over), answered for the
    /// player. A Sim of the other player's household is invited over the network instead: their
    /// phone rings and, if they accept, they come with the Sims they choose.
    /// </summary>
    public static class PhoneInvite
    {
        private static short PendingNeighbour = -1;
        private static DateTime PendingAt, OptionsUntil;

        public static void AddPieEntries(TS1GameScreen screen, List<VMPieMenuInteraction> menu, VMEntity obj, VMEntity caller)
        {
            if (!(caller is VMAvatar sim) || sim.IsPet || screen?.vm == null || screen.RemoteVisit) return;
            if (!VisitTravel.IsPhone(obj) || screen.Downtown || VisitTravel.Visiting) return;
            var family = screen.ActiveFamily ?? screen.vm.TS1State?.CurrentFamily;
            if (family == null || !family.FamilyGUIDs.Contains(sim.Object.OBJ.GUID)) return;
            var phone = obj;
            menu.Insert(0, new VMPieMenuInteraction { Name = Lang.T("Inviter un Sim…", "Invite a Sim…"), ClientAction = () => ShowPicker(screen, sim, phone) });
        }

        private static void ShowPicker(TS1GameScreen screen, VMAvatar sim, VMEntity phone)
        {
            var dialog = new UIInviteDialog(screen, sim);
            dialog.OnPick += (nid, peerHousehold) =>
            {
                if (peerHousehold) InviteOtherPlayer(screen, sim);
                else Call(screen, sim, phone, nid);
            };
            UIScreen.GlobalShowDialog(dialog, true);
        }

        /// <summary>The game's call: Call Neighbor on this phone, the phone book and options answered for the player.</summary>
        private static void Call(TS1GameScreen screen, VMAvatar sim, VMEntity phone, short neighbour)
        {
            var vm = screen.vm;
            var call = phone.GetPieMenu(vm, sim, false, true)
                .FirstOrDefault(x => x.Name.IndexOf("Neighbor", StringComparison.OrdinalIgnoreCase) >= 0 || x.Name.IndexOf("voisin", StringComparison.OrdinalIgnoreCase) >= 0);
            if (call == null) { TestMode.Log("invite: no call interaction on " + phone); return; }
            PendingNeighbour = neighbour;
            PendingAt = DateTime.Now;
            TestMode.Log("invite: " + sim.Name + " calls neighbour " + neighbour);
            vm.SendCommand(new VMNetInteractionCmd { Interaction = call.ID, ActorUID = sim.PersistID, CalleeID = phone.ObjectID, Param0 = call.Param0, Global = call.Global });
        }

        /// <summary>Test mode: the selected Sim invites the first Sim they know, from the first phone.</summary>
        public static string CallFirstKnown(TS1GameScreen screen)
        {
            var sim = screen.SelectedAvatar as VMAvatar;
            var phone = screen.vm?.Entities.FirstOrDefault(x => VisitTravel.IsPhone(x) && !x.ToString().StartsWith("*"));
            if (sim == null || phone == null) return "no sim or phone";
            var neigh = Content.Get().Neighborhood;
            var me = neigh.GetNeighborByID(sim.GetPersonData(VMPersonDataVariable.NeighborId));
            var family = screen.ActiveFamily;
            var target = me?.Relationships?.Keys.Select(k => neigh.GetNeighborByID((short)k)).FirstOrDefault(n => n != null && n.GUID != 0 && (family == null || !family.FamilyGUIDs.Contains(n.GUID)));
            if (target == null) target = neigh.Neighbors.Entries.FirstOrDefault(n => n.GUID != 0 && n.PersonData != null && n.PersonData[(int)VMPersonDataVariable.TS1FamilyNumber] > 0
                && (family == null || !family.FamilyGUIDs.Contains(n.GUID)) && Content.Get().WorldObjects.Get(n.GUID) != null);
            if (target == null) return "knows nobody";
            Call(screen, sim, phone, target.NeighbourID);
            return "calling " + target.Name + " (" + target.NeighbourID + ")";
        }

        /// <summary>The phone book opened by our call: the Sim picked in the window.</summary>
        public static bool TakePending(out short neighbour)
        {
            neighbour = PendingNeighbour;
            if (neighbour < 0 || (DateTime.Now - PendingAt).TotalSeconds > 90) { PendingNeighbour = -1; return false; }
            PendingNeighbour = -1;
            OptionsUntil = DateTime.Now.AddSeconds(90);
            return true;
        }

        /// <summary>The call's options, right after our phone book answer: "Invite over".</summary>
        public static bool HandleDialog(VM vm, VMDialogInfo info)
        {
            if (DateTime.Now > OptionsUntil || !info.Block) return false;
            var buttons = new[] { info.Yes, info.No, info.Cancel };
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] == null || buttons[i].IndexOf("nvit", StringComparison.OrdinalIgnoreCase) < 0) continue;
                OptionsUntil = DateTime.MinValue;
                TestMode.Log("invite: answering \"" + buttons[i] + "\" to \"" + info.Title + "\"");
                vm.SendCommand(new VMNetDialogResponseCmd { ActorUID = info.Caller?.PersistID ?? 0, ResponseCode = (byte)i, ResponseText = "" });
                return true;
            }
            TestMode.Log("invite: call dialog \"" + info.Title + "\": " + string.Join(" / ", buttons.Where(x => x != null)));
            return false;
        }

        /// <summary>Multiplayer: the other player's phone rings.</summary>
        private static void InviteOtherPlayer(TS1GameScreen screen, VMAvatar sim)
        {
            CityNet.SendInvite(sim.Name);
            screen.Notifications?.Add(Lang.T("Invitation", "Invitation"), Lang.T("Vous avez invité " + CityNet.PeerName + " à venir.", "You invited " + CityNet.PeerName + " over."));
        }

        /// <summary>Multiplayer, the invited side: accept, then who comes along.</summary>
        public static void Invited(string simName, string playerName)
        {
            var screen = GameFacade.Screens.CurrentUIScreen as TS1GameScreen;
            try { FSO.HIT.HITVM.Get().PlaySoundEvent("phone_ring"); } catch (Exception) { }
            UIMobileAlert ask = null;
            ask = new UIMobileAlert(new UIAlertOptions()
            {
                Title = Lang.T("Le téléphone sonne", "The phone is ringing"),
                Message = Lang.T(simName + " (" + playerName + ") vous invite à venir. Voulez-vous rejoindre son terrain ?",
                                 simName + " (" + playerName + ") invites you over. Do you want to join their lot?"),
                Buttons = UIAlertButton.YesNo((b) =>
                {
                    ask.Close();
                    var sim = screen?.SelectedAvatar as VMAvatar;
                    var inviter = CityNet.PlayerNamed(playerName);
                    if (screen?.vm == null || sim == null || inviter?.Address == null || inviter.House <= 0) return;
                    var candidates = VisitTravel.Household(screen.vm, sim);
                    Action<List<VMAvatar>> go = (chosen) =>
                    {
                        if (chosen == null) return;
                        screen.StartRemoteVisit(inviter.Address, sim, (short)inviter.House, chosen, inviter.UID);
                    };
                    if (candidates.Count == 0) { go(new List<VMAvatar>()); return; }
                    var who = new UITravelCompanionsDialog(sim, candidates);
                    who.OnResult += go;
                    UIScreen.GlobalShowDialog(who, true);
                },
                (b) => ask.Close())
            });
            UIScreen.GlobalShowDialog(ask, true);
        }
    }
}
