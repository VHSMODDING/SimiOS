using FSO.Content;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.IFF.Chunks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Writes a household as TS1's portable .FAM format. The resulting file can be put in any
    /// neighbourhood's Patch folder and is understood by both SimiOS and the original game.
    /// </summary>
    public static class FamilyExporter
    {
        public static string Export(FAMI family, string destination)
        {
            if (family == null) throw new ArgumentNullException(nameof(family));
            if (string.IsNullOrWhiteSpace(destination)) throw new ArgumentException("No destination selected.", nameof(destination));

            var neighbourhood = Content.Get().Neighborhood;
            var familyName = family.ChunkParent.Get<FAMs>(family.ChunkID)?.GetString(0);
            if (string.IsNullOrWhiteSpace(familyName)) familyName = "Family " + family.ChunkID;

            var members = new HashSet<uint>(family.FamilyGUIDs);
            var allNeighbours = neighbourhood.Neighbors?.Entries ?? new List<Neighbour>();
            var sourceMembers = allNeighbours.Where(x => members.Contains(x.GUID)).ToList();
            if (sourceMembers.Count != members.Count) throw new InvalidOperationException("One or more family members could not be found.");

            // Keep just the Sims required to restore this household's relationships. Their
            // character files are not exported, only the household members' files are needed.
            var memberNeighbourIDs = new HashSet<short>(sourceMembers.Select(x => x.NeighbourID));
            var included = new HashSet<short>(memberNeighbourIDs);
            foreach (var sim in sourceMembers)
                if (sim.Relationships != null)
                    foreach (var id in sim.Relationships.Keys) included.Add((short)id);
            foreach (var sim in allNeighbours)
                if (sim.Relationships != null && sim.Relationships.Keys.Any(id => memberNeighbourIDs.Contains((short)id))) included.Add(sim.NeighbourID);

            var iff = new IffFile();
            var exportedFamily = new FAMI
            {
                ChunkID = family.ChunkID,
                ChunkType = "FAMI",
                ChunkLabel = family.ChunkLabel ?? "",
                ChunkProcessed = true,
                HouseNumber = 0, // exported households always arrive in the family bin
                FamilyNumber = family.FamilyNumber,
                Budget = family.Budget,
                ValueInArch = 0,
                FamilyFriends = family.FamilyFriends,
                Unknown = family.Unknown,
                FamilyGUIDs = family.FamilyGUIDs.ToArray()
            };
            iff.AddChunk(exportedFamily);

            var names = family.ChunkParent.Get<FAMs>(family.ChunkID);
            var exportedNames = new FAMs { ChunkID = family.ChunkID, ChunkType = "FAMs", ChunkLabel = "", ChunkProcessed = true };
            exportedNames.LanguageSets = CloneLanguages(names?.LanguageSets);
            if (exportedNames.Length == 0) exportedNames.InsertString(0, new STRItem(familyName));
            iff.AddChunk(exportedNames);

            var neighbours = new NBRS { ChunkID = 1, ChunkType = "NBRS", ChunkLabel = "", ChunkProcessed = true };
            foreach (var source in allNeighbours.Where(x => included.Contains(x.NeighbourID)))
            {
                var copy = CloneNeighbour(source);
                var memberIndex = Array.IndexOf(family.FamilyGUIDs, source.GUID);
                if (memberIndex >= 0) copy.Name = "User" + (memberIndex + 1).ToString("D5");
                neighbours.AddNeighbor(copy);
            }
            iff.AddChunk(neighbours);

            ushort characterID = 1;
            foreach (var member in sourceMembers.OrderBy(x => Array.IndexOf(family.FamilyGUIDs, x.GUID)))
            {
                var character = CharacterFile(neighbourhood.UserPath, member.GUID);
                var body = character?.Get<STR>(200);
                if (body == null) throw new InvalidOperationException("The character data for " + member.Name + " is unavailable.");

                var rawBody = new MemoryStream();
                body.Write(character, rawBody);
                iff.AddChunk(new RawChunk("uChr", characterID, rawBody.ToArray()));

                var objd = character.List<OBJD>()?.FirstOrDefault(x => x.GUID == member.GUID);
                var sourceName = objd == null ? null : character.Get<CTSS>(objd.CatalogStringsID);
                var characterName = new CTSS { ChunkID = characterID, ChunkType = "CTSS", ChunkLabel = "", ChunkProcessed = true };
                characterName.LanguageSets = CloneLanguages(sourceName?.LanguageSets);
                if (characterName.Length == 0) characterName.InsertString(0, new STRItem(member.Name ?? "Sim"));
                if (characterName.Length == 1) characterName.InsertString(1, new STRItem(""));
                iff.AddChunk(characterName);
                characterID++;
            }

            Directory.CreateDirectory(destination);
            var path = UniquePath(destination, SafeFileName(familyName) + ".FAM");
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) iff.Write(stream);
            return path;
        }

        private static IffFile CharacterFile(string userPath, uint guid)
        {
            var characters = Path.Combine(userPath, "Characters");
            if (!Directory.Exists(characters)) return null;
            foreach (var path in Directory.EnumerateFiles(characters, "*.iff"))
            {
                var iff = new IffFile(path);
                if (iff.List<OBJD>()?.Any(x => x.GUID == guid) == true) return iff;
            }
            return null;
        }

        private static Neighbour CloneNeighbour(Neighbour source) => new Neighbour
        {
            Unknown1 = source.Unknown1,
            Version = source.Version,
            Unknown3 = source.Unknown3,
            Name = source.Name ?? "",
            MysteryZero = source.MysteryZero,
            PersonMode = source.PersonMode,
            PersonData = source.PersonData?.ToArray(),
            NeighbourID = source.NeighbourID,
            GUID = source.GUID,
            UnknownNegOne = source.UnknownNegOne,
            Relationships = source.Relationships?.ToDictionary(x => x.Key, x => x.Value.ToList()) ?? new Dictionary<int, List<short>>()
        };

        private static STRLanguageSet[] CloneLanguages(STRLanguageSet[] languages)
        {
            var result = new STRLanguageSet[20];
            for (var i = 0; i < result.Length; i++)
            {
                var strings = languages != null && i < languages.Length && languages[i]?.Strings != null ? languages[i].Strings : new STRItem[0];
                result[i] = new STRLanguageSet { Strings = strings.Select(x => new STRItem { LanguageCode = x.LanguageCode, Value = x.Value ?? "", Comment = x.Comment ?? "" }).ToArray() };
            }
            return result;
        }

        private static string SafeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
            return string.IsNullOrEmpty(cleaned) ? "Family" : cleaned;
        }

        private static string UniquePath(string directory, string filename)
        {
            var path = Path.Combine(directory, filename);
            var number = 2;
            while (File.Exists(path)) path = Path.Combine(directory, Path.GetFileNameWithoutExtension(filename) + " (" + number++ + ").FAM");
            return path;
        }

        private sealed class RawChunk : IffChunk
        {
            public RawChunk(string type, ushort id, byte[] data)
            {
                ChunkType = type;
                ChunkID = id;
                ChunkLabel = "";
                ChunkProcessed = true;
                OriginalData = data;
            }

            public override void Read(IffFile iff, Stream stream) { }
        }
    }
}
