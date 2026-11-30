using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Content;
using FSO.LotView.Model;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using FSO.SimAntics.Utils;
using SimiOS.Client.UI.Panels;
using SimiOS.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Visiting another household: by taxi or by the trolley then a house in Old Town (TS1GameScreen makes any trip to
    /// another family's house a visit: the player keeps their household). While visiting, the phone has
    /// Lang.T("Rentrer à la maison", "Go Home"). The household living there is at home and lives on by itself; the
    /// house cannot be saved, built or bought on while visiting.
    /// </summary>
    public static class VisitTravel
    {
        /// <summary>The house being visited (0: not visiting).</summary>
        public static short VisitedHouse;
        public static bool Visiting => VisitedHouse > 0;

        /// <summary>Phones: their semi-global holds the phone calls (taxi, services...).</summary>
        public static bool IsPhone(VMEntity obj)
        {
            if (obj?.Object == null) return false;
            var semi = obj.Object.Resource?.SemiGlobal?.Iff?.Filename ?? "";
            var label = obj.Object.OBJ?.ChunkLabel ?? "";
            return semi.IndexOf("phone", StringComparison.OrdinalIgnoreCase) >= 0
                || label.IndexOf("phone", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Adds the visit entries to a phone's pie menu.</summary>
        public static void AddPieEntries(TS1GameScreen screen, List<VMPieMenuInteraction> menu, VMEntity obj, VMEntity caller)
        {
            if (!(caller is VMAvatar sim) || screen?.vm == null || !IsPhone(obj)) return;
            //the player's household (on a visited lot, the lot's own household is the game's current family)
            var family = screen.ActiveFamily ?? screen.vm.TS1State?.CurrentFamily;
            if (family == null || !family.FamilyGUIDs.Contains(sim.Object.OBJ.GUID)) return;
            //a visit is a taxi ride: "Visit…" goes in the phone's taxi menu, next to the game's own trips (Old Town,
            //Downtown, vacation...). On a visited lot the game shows no taxi menu: SimiOS gives the same one, with the
            //way home.
            if (screen.Downtown && !Visiting) return; //(public lots: the game's taxi home)
            var taxi = TaxiMenu(menu);
            var at = menu.FindIndex(x => x.Name != null && x.Name.StartsWith(taxi));
            if (at < 0) at = 0;
            var entries = new List<VMPieMenuInteraction>();
            if (Visiting) entries.Add(new VMPieMenuInteraction { Name = taxi + Lang.T("Rentrer à la maison", "Go Home"), ClientAction = () => GoHome(screen, sim) });
            entries.Add(new VMPieMenuInteraction { Name = taxi + Lang.T("Rendre visite…", "Visit…"), ClientAction = () => PickHouse(screen, sim) });
            if (Visiting && !sim.IsChild) entries.AddRange(VehicleTravel.TaxiDestinations(screen, sim, taxi));
            menu.InsertRange(at, entries);
        }

        /// <summary>The phone's taxi menu ("Appeler taxi.../"), as the game names it in its language.</summary>
        private static string TaxiMenu(List<VMPieMenuInteraction> menu)
        {
            foreach (var entry in menu)
            {
                var slash = entry.Name?.IndexOf('/') ?? -1;
                if (slash > 0 && entry.Name.Substring(0, slash).IndexOf("taxi", StringComparison.OrdinalIgnoreCase) >= 0) return entry.Name.Substring(0, slash + 1);
            }
            return Lang.T("Appeler taxi.../", "Call Taxi.../");
        }

        /// <summary>A house where another household lives (a visit), not a public lot or an empty house.</summary>
        public static bool IsOtherHousehold(short house, FSO.Files.Formats.IFF.Chunks.FAMI family)
        {
            var neigh = Content.Get().Neighborhood;
            if (!neigh.ZoningDictionary.TryGetValue(house, out var zone)) zone = 0;
            if (zone != 0) return false;
            var living = neigh.GetFamilyForHouse(house);
            return living != null && living.FamilyGUIDs.Length > 0 && (family == null || living.ChunkID != family.ChunkID);
        }

        /// <summary>The household Sims on the lot who could go along.</summary>
        public static List<VMAvatar> Household(VM vm, VMAvatar leaving)
        {
            var family = (FSO.Client.GameFacade.Screens?.CurrentUIScreen as TS1GameScreen)?.ActiveFamily ?? vm.TS1State?.CurrentFamily;
            if (family == null) return new List<VMAvatar>();
            return vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>()
                .Where(x => x != leaving && !x.IsPet && family.FamilyGUIDs.Contains(x.Object.OBJ.GUID)
                    && x.GetPersonData(VMPersonDataVariable.IsGhost) == 0 && x.Position != LotTilePos.OUT_OF_WORLD)
                .ToList();
        }

        private static void PickHouse(TS1GameScreen screen, VMAvatar sim)
        {
            var home = screen.ActiveFamily?.HouseNumber ?? -1;
            var picker = new UINeighborhoodSelectionPanel(4) { TravelPicker = true };
            screen.Add(picker);
            screen.Bg.Visible = true;
            screen.LotControl.Visible = false;
            picker.OnHouseSelect += (house) =>
            {
                screen.Remove(picker);
                screen.LotControl.Visible = true;
                screen.Bg.Visible = false;
                if (house <= 0 || house == home) return;
                //the other player is there: join them live
                ChooseCompanions(screen, sim, (short)house);
            };
        }

        private static void ChooseCompanions(TS1GameScreen screen, VMAvatar sim, short house)
        {
            var candidates = Household(screen.vm, sim);
            Action<List<VMAvatar>> go = (chosen) =>
            {
                if (chosen == null) return;
                //the other player is there: join them live, with the Sims chosen
                var occupant = CityNet.PlayerAtHouse(house);
                if (occupant != null && occupant.Address != null)
                {
                    TestMode.Log("visit: joining " + occupant.Name + " live at house " + house + " with " + string.Join(", ", chosen.Select(x => x.Name)));
                    screen.StartRemoteVisit(occupant.Address, sim, house, chosen, occupant.UID);
                    return;
                }
                var travellers = new List<VMAvatar> { sim };
                travellers.AddRange(chosen);
                VisitedHouse = house;
                TestMode.Log("visit: " + string.Join(", ", travellers.Select(x => x.Name)) + " go to house " + house);
                VMTS1Travel.Depart(screen.vm, house, travellers);
            };
            if (candidates.Count == 0) { go(new List<VMAvatar>()); return; }
            var dialog = new UITravelCompanionsDialog(sim, candidates);
            dialog.OnResult += go;
            UIScreen.GlobalShowDialog(dialog, true);
        }

        /// <summary>Test mode: visit a house straight away, with every household Sim on the lot.</summary>
        public static void VisitNow(TS1GameScreen screen, short house, bool everyone)
        {
            var sim = screen.SelectedAvatar as VMAvatar;
            if (sim == null) return;
            var occupant = CityNet.PlayerAtHouse(house);
            if (occupant != null && occupant.Address != null)
            {
                var along = everyone ? Household(screen.vm, sim) : new List<VMAvatar>();
                TestMode.Log("visit: joining " + occupant.Name + " live at house " + house + " with " + string.Join(", ", along.Select(x => x.Name)));
                screen.StartRemoteVisit(occupant.Address, sim, house, along, occupant.UID);
                return;
            }
            var travellers = new List<VMAvatar> { sim };
            if (everyone) travellers.AddRange(Household(screen.vm, sim));
            VisitedHouse = house;
            VMTS1Travel.Depart(screen.vm, house, travellers);
        }

        /// <summary>Back home with the household Sims on the visited lot.</summary>
        public static void GoHome(TS1GameScreen screen, VMAvatar sim)
        {
            if (screen.RemoteVisit) { screen.GoHomeFromRemote(); return; }
            //already at home: "going home" would make the household leave its own lot and come back (and lose
            //whoever was at work or at school meanwhile)
            if (!screen.Downtown && VisitedHouse == 0) { TestMode.Log("visit: already home"); return; }
            var travellers = new List<VMAvatar> { sim };
            travellers.AddRange(Household(screen.vm, sim));
            TestMode.Log("visit: back home with " + string.Join(", ", travellers.Select(x => x.Name)));
            VisitedHouse = 0;
            VMTS1Travel.Depart(screen.vm, -1, travellers);
        }
    }
}
