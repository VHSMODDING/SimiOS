using FSO.Client.UI.Framework;
using FSO.Content;
using FSO.LotView.Model;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using FSO.SimAntics.NetPlay.Model.Commands;
using FSO.SimAntics.Utils;
using SimiOS.Client.UI.Panels;
using SimiOS.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// SimiOS: going places in the household's own vehicle. Clicking a parked vehicle offers its
    /// destinations (the neighbourhood, Downtown, Vacation Island, Studio Town, Magic Town); the
    /// player picks the lot on that map and who comes along, the Sim walks to the car and they
    /// leave together. Away from home, clicking the Sim offers "Go home by car".
    /// </summary>
    public static class VehicleTravel
    {
        private class Destination
        {
            public ushort Mode; //UINeighborhoodSelectionPanel mode
            public string FR, EN;
            public string Name => Lang.T(FR, EN);
        }

        private static readonly Destination[] Destinations =
        {
            new Destination { Mode = 4, FR = "Aller dans le quartier…", EN = "Go around the neighbourhood…" },
            new Destination { Mode = 2, FR = "Aller au Centre-ville…", EN = "Go Downtown…" },
            new Destination { Mode = 3, FR = "Aller sur l'Île des Vacances…", EN = "Go to Vacation Island…" },
            new Destination { Mode = 5, FR = "Aller à Studio City…", EN = "Go to Studio Town…" },
            new Destination { Mode = 7, FR = "Aller à Magicland…", EN = "Go to Magic Town…" },
        };

        private static bool HouseholdSim(TS1GameScreen screen, VMEntity caller, out VMAvatar sim)
        {
            sim = caller as VMAvatar;
            if (sim == null || sim.IsPet || screen?.vm == null) return false;
            var family = screen.ActiveFamily ?? screen.vm.TS1State?.CurrentFamily;
            return family != null && family.FamilyGUIDs.Contains(sim.Object.OBJ.GUID);
        }

        /// <summary>The vehicle's destinations, or "go home by car" on the Sim away from home.</summary>
        public static void AddPieEntries(TS1GameScreen screen, List<VMPieMenuInteraction> menu, VMEntity obj, VMEntity caller)
        {
            if (!HouseholdSim(screen, caller, out var sim) || screen.RemoteVisit) return;
            if (obj != null && obj.MultitileGroup?.BaseObject is VMEntity car && car.IsParkedVehicle)
            {
                if (sim.IsChild) return; //only adults and elders drive
                var neighbourhoods = Content.Get().Neighborhood.LotLocations;
                foreach (var dest in Destinations.Reverse())
                {
                    if (neighbourhoods?.Get<FSO.Files.Formats.IFF.Chunks.STR>(dest.Mode) == null) continue; //expansion not installed
                    var d = dest;
                    menu.Insert(0, new VMPieMenuInteraction { Name = d.Name, ClientAction = () => PickLot(screen, sim, car, d.Mode) });
                }
                return;
            }
            //away from home after coming in the household's car, the phone takes them home or elsewhere
            if (CameByCar && VisitTravel.IsPhone(obj) && !sim.IsChild && (screen.Downtown || VisitTravel.Visiting))
            {
                menu.Clear();
                var neighbourhoods = Content.Get().Neighborhood.LotLocations;
                foreach (var dest in Destinations)
                {
                    if (neighbourhoods?.Get<FSO.Files.Formats.IFF.Chunks.STR>(dest.Mode) == null) continue;
                    var d = dest;
                    menu.Add(new VMPieMenuInteraction { Name = d.Name, ClientAction = () => PickLot(screen, sim, null, d.Mode) });
                }
                menu.Insert(0, new VMPieMenuInteraction { Name = Lang.T("Rentrer en voiture", "Go home by car"), ClientAction = () => GoHome(screen, sim) });
                return;
            }
            //away from home (a public lot, or visiting): clicking the Sim offers the way home
            if (CameByCar && obj == sim && !sim.IsChild && (screen.Downtown || VisitTravel.Visiting))
                menu.Insert(0, new VMPieMenuInteraction { Name = Lang.T("Rentrer en voiture", "Go home by car"), ClientAction = () => GoHome(screen, sim) });
        }

        /// <summary>
        /// The taxi trips from a visited house (the game's taxi menu is for home only): Downtown, Vacation Island,
        /// Studio Town, Magic Town, under the phone's taxi menu "prefix".
        /// </summary>
        public static List<VMPieMenuInteraction> TaxiDestinations(TS1GameScreen screen, VMAvatar sim, string prefix)
        {
            var result = new List<VMPieMenuInteraction>();
            var neighbourhoods = Content.Get().Neighborhood.LotLocations;
            foreach (var dest in Destinations)
            {
                if (dest.Mode == 4) continue; //(another house: "Visit…")
                if (neighbourhoods?.Get<FSO.Files.Formats.IFF.Chunks.STR>(dest.Mode) == null) continue;
                var d = dest;
                result.Add(new VMPieMenuInteraction { Name = prefix + d.Name, ClientAction = () => PickLot(screen, sim, null, d.Mode) });
            }
            return result;
        }

        private static void PickLot(TS1GameScreen screen, VMAvatar sim, VMEntity car, ushort mode)
        {
            var home = screen.ActiveFamily?.HouseNumber ?? -1;
            var picker = new UINeighborhoodSelectionPanel(mode) { TravelPicker = true };
            screen.Add(picker);
            screen.Bg.Visible = true;
            screen.LotControl.Visible = false;
            picker.OnHouseSelect += (house) =>
            {
                screen.Remove(picker);
                screen.LotControl.Visible = true;
                screen.Bg.Visible = false;
                if (house <= 0 || house == home) return;
                ChooseCompanions(screen, sim, car, (short)house);
            };
        }

        private static void ChooseCompanions(TS1GameScreen screen, VMAvatar sim, VMEntity car, short house)
        {
            var candidates = VisitTravel.Household(screen.vm, sim);
            Action<List<VMAvatar>> go = (chosen) =>
            {
                if (chosen == null) return;
                var travellers = new List<VMAvatar> { sim };
                travellers.AddRange(chosen);
                WalkThenLeave(screen, sim, car, travellers, house);
            };
            if (candidates.Count == 0) { go(new List<VMAvatar>()); return; }
            var dialog = new UITravelCompanionsDialog(sim, candidates);
            dialog.OnResult += go;
            UIScreen.GlobalShowDialog(dialog, true);
        }

        private class Trip
        {
            public TS1GameScreen Screen;
            public VMAvatar Sim;
            public LotTilePos Target;
            public List<VMAvatar> Travellers;
            public short House;
            public DateTime Start;
        }
        private static Trip Pending;

        /// <summary>The Sim walks to the car; once there (or after a while), everyone leaves.</summary>
        private static void WalkThenLeave(TS1GameScreen screen, VMAvatar sim, VMEntity car, List<VMAvatar> travellers, short house)
        {
            if (car == null) { Leave(screen, travellers, house); return; } //no car here (phone): straight away
            //beside the driver's side of the car: one tile off its first tile
            var basePos = car.Position;
            var target = new LotTilePos((short)(basePos.x - 16), basePos.y, basePos.Level);
            screen.vm.SendCommand(new VMNetGotoCmd { Interaction = 0, ActorUID = sim.PersistID, x = target.x, y = target.y, level = target.Level });
            Pending = new Trip { Screen = screen, Sim = sim, Target = target, Travellers = travellers, House = house, Start = DateTime.Now };
            TestMode.Log("vehicle trip: " + string.Join(", ", travellers.Select(x => x.Name)) + " to house " + house + ", walking to the car");
        }

        /// <summary>Test mode: the selected Sim drives the household on the lot to "house".</summary>
        public static bool TripNow(TS1GameScreen screen, short house)
        {
            var sim = screen.SelectedAvatar as VMAvatar;
            var car = screen.vm?.Entities.FirstOrDefault(x => x.IsParkedVehicle && x == x.MultitileGroup.BaseObject);
            if (sim == null || car == null) return false;
            var travellers = new List<VMAvatar> { sim };
            travellers.AddRange(VisitTravel.Household(screen.vm, sim));
            WalkThenLeave(screen, sim, car, travellers, house);
            return true;
        }

        /// <summary>Each frame: is the driver at the car yet?</summary>
        public static void Update(TS1GameScreen screen)
        {
            //back home some other way (a taxi...): the car trip is over
            if (CameByCar && !screen.Downtown && !VisitTravel.Visiting && (DateTime.Now - LeftByCarAt).TotalSeconds > 15) CameByCar = false;
            var trip = Pending;
            if (trip == null) return;
            if (trip.Screen != screen || trip.Sim.Dead || screen.vm == null) { Pending = null; return; }
            var pos = trip.Sim.Position;
            var dx = (pos.x - trip.Target.x) / 16f; var dy = (pos.y - trip.Target.y) / 16f;
            var close = pos.Level == trip.Target.Level && Math.Sqrt(dx * dx + dy * dy) < 2.5;
            var elapsed = (DateTime.Now - trip.Start).TotalSeconds;
            var gaveUp = elapsed > 25 || (elapsed > 3 && trip.Sim.Thread.Queue.Count == 0 && !close);
            if (!close && !gaveUp) return;
            Pending = null;
            Leave(screen, trip.Travellers, trip.House);
        }

        /// <summary>The household came here in its own car (only then "go home by car").</summary>
        public static bool CameByCar;
        private static DateTime LeftByCarAt;

        private static void Leave(TS1GameScreen screen, List<VMAvatar> travellers, short house)
        {
            CameByCar = true;
            LeftByCarAt = DateTime.Now;
            //someone else's house is a visit; public lots are trips downtown
            var neigh = Content.Get().Neighborhood;
            var family = neigh.GetFamilyForHouse(house);
            short zone;
            if (!neigh.ZoningDictionary.TryGetValue(house, out zone)) zone = 0;
            VisitTravel.VisitedHouse = (zone == 0 && family != null && family.FamilyGUIDs.Length > 0) ? house : (short)0;
            //the other player is there: join them live
            var occupant = VisitTravel.Visiting ? CityNet.PlayerAtHouse(house) : null;
            if (occupant != null && occupant.Address != null && travellers.Count > 0)
            {
                TestMode.Log("vehicle trip: joining " + occupant.Name + " live at house " + house);
                screen.StartRemoteVisit(occupant.Address, travellers[0], house, travellers.Skip(1).ToList(), occupant.UID);
                return;
            }
            TestMode.Log("vehicle trip: leaving for house " + house + (VisitTravel.Visiting ? " (visit)" : ""));
            VMTS1Travel.Depart(screen.vm, house, travellers);
        }

        /// <summary>Back home with the household Sims on the lot.</summary>
        private static void GoHome(TS1GameScreen screen, VMAvatar sim)
        {
            Action<List<VMAvatar>> go = (chosen) =>
            {
                if (chosen == null) return;
                var travellers = new List<VMAvatar> { sim };
                travellers.AddRange(chosen);
                VisitTravel.VisitedHouse = 0;
                CameByCar = false;
                TestMode.Log("vehicle trip: home with " + string.Join(", ", travellers.Select(x => x.Name)));
                VMTS1Travel.Depart(screen.vm, -1, travellers);
            };
            var candidates = VisitTravel.Household(screen.vm, sim);
            if (candidates.Count == 0) { go(new List<VMAvatar>()); return; }
            var dialog = new UITravelCompanionsDialog(sim, candidates);
            dialog.OnResult += go;
            UIScreen.GlobalShowDialog(dialog, true);
        }
    }
}
