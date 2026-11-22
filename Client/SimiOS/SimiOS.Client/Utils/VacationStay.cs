using FSO.Content;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics;
using FSO.SimAntics.Marshals;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Saving on vacation, as in TS1: the household stays at its hotel (Vacation Island, lots 40-49) until it
    /// goes home. The hotel lot is saved with the family in it, and the hotel is noted in the save's folder
    /// (family number, lot). Playing the household from its home then reopens the hotel; going home takes the
    /// family out of the hotel's save, and no other household can book that hotel meanwhile.
    /// </summary>
    public static class VacationStay
    {
        public static bool IsVacationLot(int house) => house >= 40 && house <= 49;

        private static string LoadedFor;
        private static Dictionary<int, int> Stays = new Dictionary<int, int>(); //family -> hotel lot

        private static string FilePath => Path.Combine(SaveManager.CurrentPath ?? "", "SimiOSVacations.txt");

        private static void Load()
        {
            var path = FilePath;
            if (path == LoadedFor) return;
            LoadedFor = path;
            Stays = new Dictionary<int, int>();
            try
            {
                if (!File.Exists(path)) return;
                foreach (var line in File.ReadAllLines(path))
                {
                    var parts = line.Split(' ');
                    if (parts.Length == 2 && int.TryParse(parts[0], out var family) && int.TryParse(parts[1], out var lot) && IsVacationLot(lot))
                        Stays[family] = lot;
                }
            }
            catch (Exception) { }
        }

        private static void Write()
        {
            try
            {
                if (Stays.Count == 0) { if (File.Exists(FilePath)) File.Delete(FilePath); }
                else File.WriteAllLines(FilePath, Stays.Select(x => x.Key + " " + x.Value));
            }
            catch (Exception) { }
        }

        /// <summary>The hotel this household is staying at, or null.</summary>
        public static int? LotOf(FAMI family)
        {
            if (family == null) return null;
            Load();
            return Stays.TryGetValue((int)family.ChunkID, out var lot) ? lot : (int?)null;
        }

        /// <summary>The household staying at this hotel, or null.</summary>
        public static int? FamilyAt(int lot)
        {
            Load();
            foreach (var stay in Stays) if (stay.Value == lot) return stay.Key;
            return null;
        }

        public static void Set(FAMI family, int lot)
        {
            Load();
            //(one hotel per household, one household per hotel)
            foreach (var other in Stays.Where(x => x.Value == lot && x.Key != (int)family.ChunkID).Select(x => x.Key).ToList()) Stays.Remove(other);
            Stays[(int)family.ChunkID] = lot;
            Write();
        }

        public static void Clear(FAMI family)
        {
            if (family == null) return;
            Load();
            if (Stays.Remove((int)family.ChunkID)) Write();
        }

        /// <summary>The hotels still free for this household (the primitive asks it before offering a vacation).</summary>
        public static short Available(FAMI family)
        {
            Load();
            var own = family == null ? -1 : (int)family.ChunkID;
            return (short)Math.Max(0, 9 - Stays.Count(x => x.Key != own)); //(TS1's count when none is taken)
        }

        /// <summary>Why this household can't stay at this hotel, or null.</summary>
        public static string Taken(int lot, FAMI family)
        {
            if (!IsVacationLot(lot)) return null;
            var at = FamilyAt(lot);
            if (at == null || (family != null && at.Value == (int)family.ChunkID)) return null;
            var name = Content.Get().Neighborhood.GetFamilyString((ushort)at.Value)?.GetString(0);
            name = string.IsNullOrEmpty(name) ? Lang.T("Une autre famille", "Another family") : Lang.T("La famille " + name, "The " + name + " family");
            return Lang.T(name + " séjourne déjà ici. Choisissez un autre endroit pour vos vacances.",
                          name + " is already staying here. Pick another place for your vacation.");
        }

        /// <summary>The lot as it was saved in its house file (null if it has none).</summary>
        public static VMMarshal ReadLot(int house)
        {
            try
            {
                var path = Content.Get().Neighborhood.GetHousePath(house);
                if (!File.Exists(path)) return null;
                var fsov = new IffFile(path).List<FSOV>()?.FirstOrDefault();
                if (fsov == null) return null;
                var marshal = new VMMarshal();
                using (var read = new BinaryReader(new MemoryStream(fsov.Data))) marshal.Deserialize(read);
                return marshal;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// Another household's Sims saved in a hotel (saves made before SimiOS kept track of stays): they are not
        /// there any more.
        /// </summary>
        public static int RemoveStrangers(VM vm, FAMI arriving)
        {
            var house = vm.GetGlobalValue(10);
            if (!IsVacationLot(house)) return 0;
            var stayer = FamilyAt(house);
            var others = new HashSet<uint>();
            foreach (var family in Content.Get().Neighborhood.FamilyForHouse.Values)
            {
                if (family == null || family == arriving || (arriving != null && family.ChunkID == arriving.ChunkID)) continue;
                if (stayer != null && family.ChunkID == stayer.Value) continue;
                foreach (var guid in family.FamilyGUIDs) others.Add(guid);
            }
            var removed = 0;
            foreach (var sim in vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>().ToList())
            {
                if (!others.Contains(sim.Object.OBJ.GUID)) continue;
                sim.Delete(true, vm.Context);
                removed++;
            }
            return removed;
        }
    }
}
