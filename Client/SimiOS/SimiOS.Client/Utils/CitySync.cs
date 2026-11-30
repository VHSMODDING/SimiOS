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
        public static string Apply(byte[] data, string playerName)
        {
            var neigh = Content.Get().Neighborhood;
            var save = neigh.UserPath;
            int familyID = -1, house = 0;
            IffFile guestNgbh = null;
            var files = new Dictionary<string, byte[]>();
            using (var mem = new MemoryStream(data))
            using (var zip = new ZipArchive(mem, ZipArchiveMode.Read))
            {
                if (zip.Entries.Count > 1000) throw new InvalidDataException("too many household files");
                long total = 0;
                foreach (var entry in zip.Entries)
                {
                    if (entry.Length > 64L * 1024 * 1024 || (total += entry.Length) > 256L * 1024 * 1024)
                        throw new InvalidDataException("household is too large");
                    if (files.ContainsKey(entry.FullName)) throw new InvalidDataException("duplicate household file");
                    using (var stream = entry.Open())
                    using (var copy = new MemoryStream())
                    {
                        stream.CopyTo(copy);
                        files[entry.FullName] = copy.ToArray();
                    }
                }
            }
            if (!files.TryGetValue("household.txt", out var header) || !files.ContainsKey("Neighborhood.iff")) throw new InvalidDataException("incomplete household");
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
            if (guestFamily == null) throw new InvalidDataException("household not found");

            if (familyID <= 0 || familyID > ushort.MaxValue || house <= 0 || house > short.MaxValue || guestFamily.HouseNumber != house)
                throw new InvalidDataException("invalid household or house");
            var existingFamily = neigh.MainResource.Get<FAMI>((ushort)familyID);
            var owner = SaveManager.GetOwner(familyID);
            var occupant = neigh.GetFamilyForHouse((short)house);
            var player = CityNet.PlayerNamed(playerName);
            if (string.IsNullOrEmpty(playerName) || player == null || player.House != house ||
                (owner != null && owner != playerName) || (occupant != null && occupant.ChunkID != familyID) ||
                (existingFamily != null && existingFamily.HouseNumber != house))
                throw new InvalidDataException("household does not belong to this player");

            var hostScreen = FSO.Client.GameFacade.Screens?.CurrentUIScreen as SimiOS.Client.UI.Screens.TS1GameScreen;
            var hostHouse = hostScreen?.vm?.GetGlobalValue(10) ?? 0;
            if (house == hostHouse) throw new InvalidDataException("house is active on the host");
            var own = new HashSet<string>(guestFamily.FamilyGUIDs
                .Select(guid => Content.Get().WorldObjects.Get(guid)?.Resource?.Name)
                .Where(x => x != null).Select(x => Path.GetFileName(x)), StringComparer.OrdinalIgnoreCase);
            var writes = new Dictionary<string, byte[]>();
            if (files.TryGetValue("house.iff", out var houseData)) writes[HouseFile(save, house)] = houseData;
            var chars = 0;
            foreach (var file in files.Where(x => x.Key.StartsWith("Characters/", StringComparison.Ordinal)))
            {
                var name = Path.GetFileName(file.Key);
                if (name != file.Key.Substring("Characters/".Length) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new InvalidDataException("invalid character filename");
                var existing = Path.Combine(save, "Characters", name);
                if (File.Exists(existing) && !own.Contains(name)) throw new InvalidDataException("character belongs to another household");
                writes[existing] = file.Value;
                chars++;
            }

            // Keep recoverable copies until every file is written. The neighbourhood is
            // committed last, so a failed house/character write never publishes its merge.
            var transaction = Path.Combine(save, ".household-backup-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(transaction);
            var neighborhoodPath = Path.Combine(save, "Neighborhood.iff");
            var originals = new Dictionary<string, string>();
            var targets = writes.Keys.Concat(new[] { neighborhoodPath }).ToArray();
            foreach (var target in targets)
            {
                if (File.Exists(target))
                {
                    var backup = Path.Combine(transaction, "original", Path.GetRelativePath(save, target));
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    File.Copy(target, backup);
                    originals[target] = backup;
                }
                else originals[target] = null;
            }
            try
            {
                Merge(neigh.MainResource, guestNgbh, guestFamily);
                foreach (var write in writes)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(write.Key));
                    var temp = write.Key + ".simios-tmp-" + Guid.NewGuid().ToString("N");
                    try { File.WriteAllBytes(temp, write.Value); File.Move(temp, write.Key, true); }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
                var stagedNeighborhood = Path.Combine(transaction, "Neighborhood.new");
                using (var output = File.Create(stagedNeighborhood)) neigh.MainResource.Write(output);
                File.Move(stagedNeighborhood, neighborhoodPath, true);
                neigh.FamilyForHouse[(short)house] = neigh.MainResource.Get<FAMI>((ushort)familyID);
                if (owner == null) SaveManager.SetOwner(familyID, playerName);
                Directory.Delete(transaction, true);
            }
            catch
            {
                foreach (var original in originals)
                {
                    if (original.Value == null) { if (File.Exists(original.Key)) File.Delete(original.Key); }
                    else File.Copy(original.Value, original.Key, true);
                }
                // Restore the in-memory neighbourhood as well as the files.
                neigh.InitFolder(save);
                Directory.Delete(transaction, true);
                throw;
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
