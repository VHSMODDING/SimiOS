using FSO.Content.TS1;
using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics.Model;
using System.Collections.Generic;
using System.Linq;

namespace FSO.SimAntics.Utils
{
    /// <summary>
    /// Simitone: leaving the lot for another one from the client (visiting another household),
    /// the same way TS1's "change to lot" call does it: the household and the Sims leaving are
    /// remembered, with their motives in their inventory, and the lot switch is requested.
    /// </summary>
    public static class VMTS1Travel
    {
        /// <param name="lot">House number to go to, -1 for the household's home.</param>
        /// <param name="travellers">The Sims leaving, the controlled one first.</param>
        public static void Depart(VM vm, short lot, List<VMAvatar> travellers)
        {
            if (travellers == null || travellers.Count == 0) return;
            var cross = Content.Content.Get().Neighborhood.GameState;
            cross.ActiveFamily = vm.TS1State.CurrentFamily;
            cross.DowntownSimGUID = travellers[0].Object.OBJ.GUID;
            cross.TravelSubset = travellers.Select(x => x.Object.OBJ.GUID).ToArray();
            cross.LotTransitInfo = 1; //the chosen Sims arrive together (see TS1GameScreen)

            var first = true;
            foreach (var person in travellers)
            {
                var inv = Inventory(person.GetPersonData(VMPersonDataVariable.NeighborId));
                Save(inv, 0, person.GetMotiveData(VMMotive.Bladder));
                Save(inv, 1, person.GetMotiveData(VMMotive.Comfort));
                Save(inv, 2, person.GetMotiveData(VMMotive.Energy));
                Save(inv, 3, person.GetMotiveData(VMMotive.Fun));
                Save(inv, 4, person.GetMotiveData(VMMotive.Hunger));
                Save(inv, 5, person.GetMotiveData(VMMotive.Hygiene));
                Save(inv, 6, person.GetMotiveData(VMMotive.Social));
                if (first)
                {
                    Save(inv, 7, (short)vm.Context.Clock.Hours);
                    Save(inv, 8, (short)vm.Context.Clock.Minutes);
                    first = false;
                }
            }
            vm.SignalLotSwitch((uint)(ushort)lot);
        }

        /// <summary>On arrival: the motives the Sims left with.</summary>
        public static void RestoreMotives(VMAvatar person)
        {
            var inv = Content.Content.Get().Neighborhood.GetInventoryByNID(person.GetPersonData(VMPersonDataVariable.NeighborId));
            if (inv == null || inv.Count(x => x.Type == 2 && x.GUID < 7) == 0) return;
            person.SetMotiveData(VMMotive.Bladder, Get(inv, 0));
            person.SetMotiveData(VMMotive.Comfort, Get(inv, 1));
            person.SetMotiveData(VMMotive.Energy, Get(inv, 2));
            person.SetMotiveData(VMMotive.Fun, Get(inv, 3));
            person.SetMotiveData(VMMotive.Hunger, Get(inv, 4));
            person.SetMotiveData(VMMotive.Hygiene, Get(inv, 5));
            person.SetMotiveData(VMMotive.Social, Get(inv, 6));
            inv.RemoveAll(x => x.Type == 2 && x.GUID < 7);
        }

        private static List<InventoryItem> Inventory(short neighbour)
        {
            var neighbourhood = Content.Content.Get().Neighborhood;
            var inventory = neighbourhood.GetInventoryByNID(neighbour);
            if (inventory == null)
            {
                inventory = new List<InventoryItem>();
                neighbourhood.SetInventoryForNID(neighbour, inventory);
            }
            return inventory;
        }

        private static short Get(List<InventoryItem> inv, uint guid) => (short)(inv.FirstOrDefault(x => x.Type == 2 && x.GUID == guid)?.Count ?? 0);

        private static void Save(List<InventoryItem> inv, uint guid, short data)
        {
            var item = inv.FirstOrDefault(x => x.Type == 2 && x.GUID == guid);
            if (item == null) { item = new InventoryItem() { Type = 2, GUID = guid }; inv.Add(item); }
            item.Count = (ushort)data;
        }
    }
}
