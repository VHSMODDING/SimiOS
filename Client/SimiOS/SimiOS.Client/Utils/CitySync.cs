using FSO.Content;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.IFF.Chunks;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Multiplayer: the guest's household goes back into the host's city save.
    ///
    /// When the guest saves at home, they send their house file, their Sims' character files and
    /// their copy of the neighbourhood. The host takes only that household from it: its FAMI
    /// (money, members, house), its members' neighbour entries (personality, skills,
    /// relationships) and inventories. Other households are untouched, so both players can
    /// play at the same time.
    /// </summary>
    public static class CitySync
    {
        private static string HouseFile(string savePath, int house) =>
            Path.Combine(savePath, "Houses", "House" + house.ToString().PadLeft(2, '0') + ".iff");

        /// <summary>Guest: the household's files, zipped.</summary>
        public static byte[] Build(FAMI family, int house)
        {
            var save = Content.Get().Neighborhood.UserPath;
            using (var mem = new MemoryStream())
            {
                using (var zip = new ZipArchive(mem, ZipArchiveMode.Create, true))
                {
                    using (var w = new StreamWriter(zip.CreateEntry("household.txt").Open(), new UTF8Encoding(false)))
                        w.Write("family=" + family.ChunkID + "\nhouse=" + house + "\n");
                    zip.CreateEntryFromFile(Path.Combine(save, "Neighborhood.iff"), "Neighborhood.iff", CompressionLevel.Fastest);
                    var houseFile = HouseFile(save, house);
                    if (house > 0 && File.Exists(houseFile)) zip.CreateEntryFromFile(houseFile, "house.iff", CompressionLevel.Fastest);
                    foreach (var guid in family.FamilyGUIDs)
                    {
                        var path = Content.Get().WorldObjects.Get(guid)?.Resource?.Name;
                        if (path != null && File.Exists(path))
                            zip.CreateEntryFromFile(path, "Characters/" + Path.GetFileName(path), CompressionLevel.Fastest);
                    }
                }
                return mem.ToArray();
            }
        }

        /// <summary>Host: merges the guest's household into the city save (on disk and in memory).</summary>
        public static string Apply(byte[] data)
        {
            var neigh = Content.Get().Neighborhood;
            var save = neigh.UserPath;
            int familyID = -1, house = 0;
            IffFile guestNgbh = null;
            var files = new Dictionary<string, byte[]>();
            using (var mem = new MemoryStream(data))
            using (var zip = new ZipArchive(mem, ZipArchiveMode.Read))
            {
                foreach (var entry in zip.Entries)
                {
                    using (var stream = entry.Open())
                    using (var copy = new MemoryStream())
                    {
                        stream.CopyTo(copy);
                        files[entry.FullName] = copy.ToArray();
                    }
                }
            }
            if (!files.TryGetValue("household.txt", out var header) || !files.ContainsKey("Neighborhood.iff")) return "paquet incomplet";
            foreach (var line in Encoding.UTF8.GetString(header).Split('\n'))
            {
                var kv = line.Trim('\uFEFF', ' ', '\r').Split('=');
                if (kv.Length != 2) continue;
                if (kv[0] == "family") int.TryParse(kv[1], out familyID);
                if (kv[0] == "house") int.TryParse(kv[1], out house);
            }
            guestNgbh = new IffFile();
            guestNgbh.Read(new MemoryStream(files["Neighborhood.iff"]));
            var guestFamily = guestNgbh.Get<FAMI>((ushort)familyID);
            if (guestFamily == null) return "famille " + familyID + " introuvable";

            //the household into the neighbourhood in memory, then on disk
            Merge(neigh.MainResource, guestNgbh, guestFamily);
            neigh.SaveNeighbourhood(false);

            //its house and Sims (never the lot the host is playing right now)
            var hostScreen = FSO.Client.GameFacade.Screens?.CurrentUIScreen as SimiOS.Client.UI.Screens.TS1GameScreen;
            var hostHouse = hostScreen?.vm?.GetGlobalValue(10) ?? 0;
            if (files.TryGetValue("house.iff", out var houseData) && house > 0 && house != hostHouse)
                File.WriteAllBytes(HouseFile(save, house), houseData);
            var chars = 0;
            //only the household's own Sims' files (never another household's Sims)
            var own = new HashSet<string>(guestFamily.FamilyGUIDs
                .Select(guid => Content.Get().WorldObjects.Get(guid)?.Resource?.Name)
                .Where(x => x != null).Select(x => Path.GetFileName(x)), StringComparer.OrdinalIgnoreCase);
            foreach (var file in files.Where(x => x.Key.StartsWith("Characters/")))
            {
                var name = Path.GetFileName(file.Key);
                if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                var existing = Path.Combine(save, "Characters", name);
                if (File.Exists(existing) && !own.Contains(name)) continue;
                File.WriteAllBytes(Path.Combine(save, "Characters", name), file.Value);
                chars++;
            }
            TestMode.Log("household files: " + string.Join(", ", files.Keys) + " ; host house " + hostHouse);
            return "famille " + familyID + ", maison " + house + ", " + chars + " personnage(s)";
        }

        private static void Merge(IffFile host, IffFile guest, FAMI guestFamily)
        {
            var hostFamily = host.Get<FAMI>(guestFamily.ChunkID);
            if (hostFamily != null)
            {
                hostFamily.Budget = guestFamily.Budget;
                hostFamily.ValueInArch = guestFamily.ValueInArch;
                hostFamily.FamilyFriends = guestFamily.FamilyFriends;
                hostFamily.HouseNumber = guestFamily.HouseNumber;
                hostFamily.FamilyGUIDs = guestFamily.FamilyGUIDs.ToArray();
                hostFamily.RuntimeSubset = hostFamily.FamilyGUIDs;
            }
            else
            {
                //a household the guest created (moved in from Create-a-Sim): it joins the city
                guestFamily.RuntimeSubset = guestFamily.FamilyGUIDs.ToArray();
                guestFamily.AddedByPatch = true;
                host.AddChunk(guestFamily);
                var familyName = guest.Get<FAMs>(guestFamily.ChunkID);
                if (familyName != null && host.Get<FAMs>(guestFamily.ChunkID) == null) { familyName.AddedByPatch = true; host.AddChunk(familyName); }
            }

            var hostNbrs = host.List<NBRS>()?.FirstOrDefault();
            var guestNbrs = guest.List<NBRS>()?.FirstOrDefault();
            var hostNgbh = host.List<NGBH>()?.FirstOrDefault();
            var guestNgbh = guest.List<NGBH>()?.FirstOrDefault();
            if (hostNbrs == null || guestNbrs == null) return;
            //neighbour ids: a Sim the host already knows keeps its id; a new Sim keeps the guest's id unless the
            //host gave it to someone else meanwhile, then gets a free one (relationships follow)
            var ids = new Dictionary<int, short>();
            var guestOwn = guestFamily.FamilyGUIDs.Select(guid => guestNbrs.Entries.FirstOrDefault(x => x.GUID == guid)).Where(x => x != null).ToList();
            foreach (var g in guestOwn)
            {
                var known = hostNbrs.Entries.FirstOrDefault(x => x.GUID == g.GUID);
                if (known != null) ids[g.NeighbourID] = known.NeighbourID;
            }
            foreach (var g in guestOwn)
            {
                if (ids.ContainsKey(g.NeighbourID)) continue;
                Func<short, bool> taken = (id) => hostNbrs.Entries.Any(x => x.NeighbourID == id) || ids.Values.Contains(id);
                var to = g.NeighbourID;
                if (taken(to)) { to = 1; while (taken(to)) to++; }
                ids[g.NeighbourID] = to;
            }
            Func<Dictionary<int, List<short>>, Dictionary<int, List<short>>> remap = (rels) =>
                rels?.ToDictionary(x => ids.TryGetValue(x.Key, out var to) ? (int)to : x.Key, x => x.Value.ToList());
            foreach (var g in guestOwn)
            {
                var guestID = g.NeighbourID;
                var h = hostNbrs.Entries.FirstOrDefault(x => x.GUID == g.GUID);
                if (h == null)
                {
                    g.NeighbourID = ids[guestID];
                    g.Relationships = remap(g.Relationships);
                    hostNbrs.AddNeighbor(g);
                    h = g;
                }
                else
                {
                    h.Name = g.Name;
                    h.PersonMode = g.PersonMode;
                    h.PersonData = g.PersonData?.ToArray();
                    h.Relationships = remap(g.Relationships);
                }
                if (hostNgbh != null && guestNgbh != null)
                {
                    if (guestNgbh.InventoryByID.TryGetValue(guestID, out var inv))
                        hostNgbh.InventoryByID[h.NeighbourID] = inv.Select(x => x.Clone()).ToList();
                }
            }
            //relationships of the host's own Sims towards the guest's are the host's to keep
        }
    }
}
