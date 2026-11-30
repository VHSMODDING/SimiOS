using FSO.Content;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics.Model;
using FSO.SimAntics.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// The households an expansion adds to the neighbourhood (Unleashed: the Goths' parents Cornelia and Gunther,
    /// the Burbs, the Charmings, the Hicks, the Kats and the stray pets). They come as family files (.FAM, the game's
    /// family export format) in the save's Patch folder, which the original game takes in when it loads the
    /// neighbourhood. SimiOS does the same, once per file and save: each Sim gets a character file (their looks, name
    /// and description), their personality, skills and relationships with the Sims already there (Mortimer...),
    /// and the household moves into its house if no one lives there, otherwise waits in the family bin.
    /// </summary>
    public static class PatchFamilies
    {
        private const string DONE_FILE = "SimiOSPatchFamilies.txt";

        public static void Import()
        {
            var neigh = Content.Get().Neighborhood;
            var userPath = neigh?.UserPath;
            if (userPath == null) return;
            FixNames(userPath);
            var patch = Path.Combine(userPath, "Patch");
            if (!Directory.Exists(patch)) return;
            FixPets(userPath);
            FixPetJobs(userPath);
            var donePath = Path.Combine(userPath, DONE_FILE);
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { if (File.Exists(donePath)) foreach (var l in File.ReadAllLines(donePath)) done.Add(l.Trim()); } catch { }

            var changed = false;
            foreach (var file in Directory.GetFiles(patch, "*.FAM").Concat(Directory.GetFiles(patch, "*.fam")).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x))
            {
                var name = Path.GetFileName(file);
                if (done.Contains(name)) continue;
                try
                {
                    var result = ImportFile(file);
                    TestMode.Log("patch family " + name + ": " + result);
                    Console.WriteLine("patch family " + name + ": " + result);
                    changed = true;
                }
                catch (Exception e)
                {
                    TestMode.Log("patch family " + name + " failed: " + e);
                    Console.WriteLine("patch family " + name + " failed: " + e.Message);
                }
                done.Add(name); //(once, even if it failed: never a half household twice)
                try { File.WriteAllLines(donePath, done.OrderBy(x => x)); } catch { }
            }
            if (changed) neigh.SaveNeighbourhood(true);
        }

        /// <summary>The file's chunks the engine doesn't read (uChr: a Sim's body strings), raw.</summary>
        private static Dictionary<ushort, byte[]> RawChunks(byte[] data, string type)
        {
            var result = new Dictionary<ushort, byte[]>();
            int p = 64;
            while (p + 76 <= data.Length)
            {
                var t = Encoding.ASCII.GetString(data, p, 4);
                var size = (data[p + 4] << 24) | (data[p + 5] << 16) | (data[p + 6] << 8) | data[p + 7];
                var id = (ushort)((data[p + 8] << 8) | data[p + 9]);
                if (size < 76 || p + size > data.Length) break;
                if (t == type)
                {
                    var body = new byte[size - 76];
                    Array.Copy(data, p + 76, body, 0, body.Length);
                    result[id] = body;
                }
                p += size;
            }
            return result;
        }

        /// <summary>A Sim's name and description in the family file: the translated table (2000 + n) first, else the short one.</summary>
        private static CTSS NameTable(IffFile iff, ushort id)
        {
            var full = iff.Get<CTSS>((ushort)(2000 + id));
            if (!string.IsNullOrWhiteSpace(full?.GetString(0))) return full;
            return iff.Get<CTSS>(id);
        }

        /// <summary>Names and descriptions of every Sim in the save's family files, by GUID.</summary>
        private static Dictionary<uint, (string name, string bio)> PatchNames(string userPath)
        {
            var result = new Dictionary<uint, (string, string)>();
            foreach (var t in PatchTables(userPath)) result[t.Key] = (t.Value.GetString(0) ?? "", t.Value.GetString(1) ?? "");
            return result;
        }

        /// <summary>Every Sim's name table (all languages) in the save's family files, by GUID.</summary>
        private static Dictionary<uint, CTSS> PatchTables(string userPath)
        {
            var result = new Dictionary<uint, CTSS>();
            try
            {
                foreach (var file in Directory.GetFiles(Path.Combine(userPath, "Patch"), "*.FAM"))
                {
                    var data = File.ReadAllBytes(file);
                    var iff = new IffFile(file);
                    var fam = iff.List<FAMI>()?.FirstOrDefault();
                    var nbrs = iff.List<NBRS>()?.FirstOrDefault();
                    var ids = RawChunks(data, "uChr").Keys.OrderBy(x => x).ToList();
                    if (fam == null) continue;
                    foreach (var guid in fam.FamilyGUIDs)
                    {
                        var src = nbrs?.Entries.FirstOrDefault(n => n.GUID == guid);
                        var digits = new string((src?.Name ?? "").Where(char.IsDigit).ToArray());
                        ushort id = 0;
                        if (digits.Length > 0 && ushort.TryParse(digits, out var n2) && ids.Contains(n2)) id = n2;
                        else if (ids.Count > 0) id = ids[0];
                        ids.Remove(id);
                        var t = NameTable(iff, id);
                        if (t != null) result[guid] = t;
                    }
                }
            }
            catch { }
            return result;
        }

        public const uint CAT_TEMPLATE = 0x7BEA0977, DOG_TEMPLATE = 0x4A70DF92;

        /// <summary>The template a Sim is made from: TS1's cat and dog templates for pets (they walk on four legs, eat
        /// from bowls...), the person template for everyone else.</summary>
        private static uint TemplateFor(Dictionary<int, string> body)
        {
            var kind = body.TryGetValue(0, out var k) ? (k ?? "").Trim().ToLowerInvariant() : "";
            if (kind == "kat" || kind == "cat") return CAT_TEMPLATE;
            if (kind == "dog") return DOG_TEMPLATE;
            return SimiOSNeighbourGenerator.TEMPLATE_GUID;
        }

        /// <summary>A character file for this Sim, from the right template (left as it was: it is shared with Create-a-Sim).</summary>
        private static void BuildCharacter(uint guid, SimTemplateCreateInfo info)
        {
            var templateGuid = TemplateFor(info.BodyStringReplace);
            info.CustomGUID = templateGuid;
            var template = Content.Get().WorldObjects.Get(templateGuid);
            if (template == null) throw new Exception("no template " + templateGuid.ToString("X8"));
            var templateBody = template.Resource.Get<STR>(200);
            var saved = templateBody?.LanguageSets.Select(set => set?.Strings?.Select(x => x.Value).ToArray()).ToArray();
            var savedLabel = template.OBJ.ChunkLabel;
            try
            {
                SimiOSNeighbourGenerator.PrepareTemplatePerson(guid, info);
            }
            finally
            {
                if (templateBody != null && saved != null)
                    for (int l = 0; l < saved.Length && l < templateBody.LanguageSets.Length; l++)
                    {
                        var set = templateBody.LanguageSets[l];
                        if (set?.Strings == null || saved[l] == null) continue;
                        for (int s = 0; s < set.Strings.Length && s < saved[l].Length; s++) set.Strings[s].Value = saved[l][s];
                    }
                template.OBJ.GUID = templateGuid;
                template.OBJ.ChunkLabel = savedLabel;
            }
        }

        private const string NAME_FIX_FILE = "SimiOSNameFix.txt";

        /// <summary>
        /// Pets made before SimiOS 1.1.2 had their name written in the game's language only: the other languages kept
        /// the cat and dog templates' name, "Luna" (every household pet was "Luna" once the game was in another
        /// language). The languages still on the template's name get the Sim's name from the language that has it;
        /// real translations, and a pet really called Luna, are left alone. Once per save.
        /// </summary>
        private static void FixNames(string userPath)
        {
            var marker = Path.Combine(userPath, NAME_FIX_FILE);
            var folder = Path.Combine(userPath, "Characters");
            if (File.Exists(marker) || !Directory.Exists(folder)) return;
            //the templates' own names, read from the game (TS1's are "Luna" in every language)
            var templateNames = new HashSet<string>();
            foreach (var t in new[] { CAT_TEMPLATE, DOG_TEMPLATE })
            {
                var tobj = Content.Get().WorldObjects.Get(t);
                var tctss = tobj?.Resource.Get<CTSS>(tobj.OBJ.CatalogStringsID);
                if (tctss == null) continue;
                foreach (var set in tctss.LanguageSets)
                    if (set?.Strings != null && set.Strings.Length > 0 && !string.IsNullOrEmpty(set.Strings[0].Value)) templateNames.Add(set.Strings[0].Value);
            }
            //the family files' names, with their accents (saved as "?" before SimiOS 1.1.2)
            var patchTables = Directory.Exists(Path.Combine(userPath, "Patch")) ? PatchTables(userPath) : new Dictionary<uint, CTSS>();
            bool LostAccents(string broken, string real) => broken != null && real != null && broken.Contains('?') && broken.Length == real.Length
                && broken.Zip(real, (a, b) => a == b || (a == '?' && b > 127)).All(x => x);
            //the family file's name (and description) this "?" name was, in whichever language it is
            (string name, string bio) Accented(uint guid, string broken)
            {
                if (broken == null || !broken.Contains('?') || !patchTables.TryGetValue(guid, out var table)) return (null, null);
                foreach (var set in table.LanguageSets)
                    if (set?.Strings != null && set.Strings.Length > 0 && LostAccents(broken, set.Strings[0].Value))
                        return (set.Strings[0].Value, set.Strings.Length > 1 ? set.Strings[1].Value : null);
                return (null, null);
            }
            var fixedNames = new List<string>();
            foreach (var file in Directory.GetFiles(folder, "*.iff"))
            {
                try
                {
                    var iff = new IffFile(file, true);
                    var objd = iff.List<OBJD>()?.FirstOrDefault();
                    var ctss = objd == null ? null : iff.Get<CTSS>(objd.CatalogStringsID);
                    if (ctss == null) continue;
                    var sets = ctss.LanguageSets.Where(x => x?.Strings != null && x.Strings.Length > 0).ToList();
                    var stale = sets.Where(x => templateNames.Contains(x.Strings[0].Value)).ToList();
                    var right = sets.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Strings[0].Value) && !templateNames.Contains(x.Strings[0].Value));
                    var accents = sets.Where(x => Accented(objd.GUID, x.Strings[0].Value).name != null).ToList();
                    if ((stale.Count == 0 || right == null) && accents.Count == 0) continue;
                    if (right != null)
                        foreach (var set in stale)
                            for (int i = 0; i < set.Strings.Length && i < right.Strings.Length; i++) set.Strings[i].Value = right.Strings[i].Value;
                    foreach (var set in sets)
                    {
                        var real = Accented(objd.GUID, set.Strings[0].Value);
                        if (real.name == null) continue;
                        set.Strings[0].Value = real.name;
                        if (set.Strings.Length > 1 && LostAccents(set.Strings[1].Value, real.bio)) set.Strings[1].Value = real.bio;
                    }
                    right = sets.First();
                    var temp = file + ".tmp";
                    using (var stream = new FileStream(temp, FileMode.Create)) iff.Write(stream);
                    File.Copy(temp, file, true);
                    File.Delete(temp);
                    fixedNames.Add(right.Strings[0].Value);
                }
                catch (Exception e) { TestMode.Log("name fix " + Path.GetFileName(file) + " failed: " + e.Message); }
            }
            TestMode.Log("name fix: " + fixedNames.Count + " Sims (" + string.Join(", ", fixedNames) + ")");
            if (fixedNames.Count > 0) Content.Get().Neighborhood.LoadCharacters(true);
            try { File.WriteAllText(marker, fixedNames.Count + " names fixed\n" + string.Join("\n", fixedNames) + "\n"); } catch { }
        }

        private const string AGNES_FILE = "SimiOSAgnesTownie.txt";
        private const uint AgnesGUID = 0xD0DCA5AE; //Hot Date's "NPC - Downtown - Prude - Female", Agnes Crumplebottom (Agnès Ladentelle)
        private const ushort TownieFamily = 2000;   //Hot Date's townies: downtown brings them as visitors, the phone can invite them

        /// <summary>
        /// Agnes Crumplebottom becomes a townie: her own neighbour entry (the one the downtown prude uses, so one person
        /// everywhere with the same relationships) joins the townie family 2000, made without a house if the city has
        /// none. Her object and its behaviour are unchanged (she inspects, checks for dirt and scolds the Sims who get
        /// too friendly in public); downtown checks she is not there already before bringing her. Once per save, after
        /// the expansions' NPCs are added to the neighbourhood (Neighborhood.AddMissingNeighbors).
        /// </summary>
        private const string HD_TOWNIES_FILE = "SimiOSHotDateTownies.txt";

        /// <summary>
        /// Hot Date's townies: TS1 keeps a character template for each (TemplateNPCs/HDT_*: the bombshells, Don Juans,
        /// femmes fatales, lounge lizards, party animals and wallflowers, in each skin tone), which become the
        /// neighbourhood's townie family 2000 - the people downtown brings as visitors. A city made by SimiOS had none:
        /// each template joins its Characters (same GUID, name, looks and behaviour), its neighbour entry and the
        /// townie family. Ones the city already has are left alone. Once per save.
        /// </summary>
        public static void HotDateTownies()
        {
            var neigh = Content.Get().Neighborhood;
            var userPath = neigh?.UserPath;
            if (userPath == null) return;
            var marker = Path.Combine(userPath, HD_TOWNIES_FILE);
            var characters = Path.Combine(userPath, "Characters");
            if (File.Exists(marker))
            {
                RepairHotDateTownies(neigh, userPath, characters);
                return;
            }
            var templates = Path.Combine(Content.Get().TS1BasePath, "TemplateNPCs");
            if (!Directory.Exists(templates) || !Directory.Exists(characters)) return;
            var objects = Content.Get().WorldObjects;
            var known = new HashSet<uint>(neigh.Neighbors.Entries.Select(n => n.GUID));
            var next = Directory.GetFiles(characters, "User*.iff").Select(f => int.TryParse(Path.GetFileNameWithoutExtension(f).Substring(4), out var n) ? n : -1).DefaultIfEmpty(-1).Max() + 1;
            var added = new List<uint>();
            foreach (var file in Directory.GetFiles(templates, "HDT_*.iff").Where(f => !Path.GetFileName(f).Equals("HDT_Generic.iff", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f))
            {
                try
                {
                    var objd = new IffFile(file).List<OBJD>()?.FirstOrDefault();
                    if (objd == null || known.Contains(objd.GUID) || objects.Entries.ContainsKey(objd.GUID)) continue;
                    var copy = Path.Combine(characters, "User" + next.ToString("00000") + ".iff");
                    File.Copy(file, copy);
                    MakePerson(copy);
                    next++;
                    added.Add(objd.GUID);
                }
                catch (Exception e) { TestMode.Log("Hot Date townie " + Path.GetFileName(file) + " failed: " + e.Message); }
            }
            try { File.WriteAllText(Path.Combine(userPath, HD_TOWNIES_REPAIR_FILE), "copies made as people\n"); } catch { }
            if (added.Count > 0)
            {
                neigh.LoadCharacters(true);
                neigh.AddMissingNeighbors();
                var fami = TownieFamilyOf(neigh);
                foreach (var guid in added)
                {
                    var nb = neigh.Neighbors.Entries.FirstOrDefault(n => n.GUID == guid);
                    if (nb?.PersonData != null) nb.PersonData[(int)VMPersonDataVariable.TS1FamilyNumber] = (short)TownieFamily;
                }
                fami.FamilyGUIDs = fami.FamilyGUIDs.Concat(added.Where(g => !fami.FamilyGUIDs.Contains(g))).ToArray();
                neigh.SaveNeighbourhood(true);
            }
            TestMode.Log("Hot Date townies: " + added.Count + " added");
            try { File.WriteAllText(marker, added.Count + " Hot Date townies added to family " + TownieFamily + "\n"); } catch { }
        }

        private const string HD_TOWNIES_REPAIR_FILE = "SimiOSHotDateTownies2.txt";

        /// <summary>
        /// The templates are character templates (OBJD type 1024), which the original game turns into people when it
        /// makes its townies. Copied as they were (SimiOS 1.1.8), the game took them for objects: no neighbour entry,
        /// so downtown never brought them. Their copies become people (type 2), get their neighbour entry and join the
        /// townie family. Once per save.
        /// </summary>
        private static void RepairHotDateTownies(FSO.Content.TS1.TS1NeighborhoodProvider neigh, string userPath, string characters)
        {
            var marker = Path.Combine(userPath, HD_TOWNIES_REPAIR_FILE);
            if (File.Exists(marker) || !Directory.Exists(characters)) return;
            var fixedGuids = new List<uint>();
            foreach (var file in Directory.GetFiles(characters, "User*.iff"))
            {
                try { if (MakePerson(file) is uint guid) fixedGuids.Add(guid); }
                catch (Exception e) { TestMode.Log("Hot Date townie repair " + Path.GetFileName(file) + " failed: " + e.Message); }
            }
            if (fixedGuids.Count > 0)
            {
                neigh.LoadCharacters(true);
                neigh.AddMissingNeighbors();
                var fami = TownieFamilyOf(neigh);
                foreach (var guid in fixedGuids)
                {
                    var nb = neigh.Neighbors.Entries.FirstOrDefault(n => n.GUID == guid);
                    if (nb?.PersonData != null) nb.PersonData[(int)VMPersonDataVariable.TS1FamilyNumber] = (short)TownieFamily;
                }
                fami.FamilyGUIDs = fami.FamilyGUIDs.Concat(fixedGuids.Where(g => !fami.FamilyGUIDs.Contains(g))).ToArray();
                neigh.SaveNeighbourhood(true);
            }
            TestMode.Log("Hot Date townies repaired: " + fixedGuids.Count);
            try { File.WriteAllText(marker, fixedGuids.Count + " Hot Date townies made people\n"); } catch { }
        }

        /// <summary>
        /// Makes a copied character template (OBJD type 1024) a person (type 2), in place: only that field changes, the
        /// rest of the file stays byte for byte. Returns its GUID if it was a template.
        /// </summary>
        private static uint? MakePerson(string path)
        {
            var data = File.ReadAllBytes(path);
            var p = 64;
            while (p + 76 <= data.Length)
            {
                var size = (data[p + 4] << 24) | (data[p + 5] << 16) | (data[p + 6] << 8) | data[p + 7];
                if (size < 76 || p + size > data.Length) break;
                if (data[p] == 'O' && data[p + 1] == 'B' && data[p + 2] == 'J' && data[p + 3] == 'D' && size >= 76 + 24)
                {
                    var body = p + 76;
                    var type = BitConverter.ToUInt16(data, body + 18);
                    if (type != 1024) return null;
                    data[body + 18] = 2; data[body + 19] = 0;
                    File.WriteAllBytes(path, data);
                    return BitConverter.ToUInt32(data, body + 28);
                }
                p += size;
            }
            return null;
        }

        /// <summary>The townie family (2000), made without a house if the city has none.</summary>
        private static FAMI TownieFamilyOf(FSO.Content.TS1.TS1NeighborhoodProvider neigh)
        {
            var fami = neigh.GetFamily(TownieFamily);
            if (fami != null) return fami;
            var families = neigh.MainResource.List<FAMI>() ?? new List<FAMI>();
            fami = new FAMI
            {
                ChunkLabel = "", ChunkID = TownieFamily, ChunkProcessed = true, ChunkType = "FAMI", ChunkParent = neigh.MainResource, AddedByPatch = true,
                HouseNumber = 0,
                FamilyNumber = (families.Count == 0 ? 0 : families.Max(x => x.FamilyNumber)) + 1,
                Unknown = 0, //(townies)
                FamilyGUIDs = new uint[0],
            };
            neigh.MainResource.AddChunk(fami);
            if (neigh.MainResource.Get<FAMs>(TownieFamily) == null)
            {
                var fams = new FAMs { ChunkLabel = "", ChunkID = TownieFamily, ChunkProcessed = true, ChunkType = "FAMs", ChunkParent = neigh.MainResource, AddedByPatch = true };
                fams.InsertString(0, new STRItem { Comment = "", Value = Lang.T("Habitants", "Townies") });
                neigh.MainResource.AddChunk(fams);
            }
            return fami;
        }

        public static void AgnesTownie()
        {
            var userPath = Content.Get().Neighborhood?.UserPath;
            if (userPath == null) return;
            var marker = Path.Combine(userPath, AGNES_FILE);
            if (File.Exists(marker)) return;
            var neigh = Content.Get().Neighborhood;
            var agnes = neigh?.Neighbors?.Entries.FirstOrDefault(n => n.GUID == AgnesGUID);
            if (agnes == null) return; //(no Hot Date: nothing to do yet, ask again next time)
            if (agnes.PersonData == null)
            {
                agnes.PersonData = new short[88];
                agnes.PersonData[(int)VMPersonDataVariable.PersonsAge] = 27;
                agnes.PersonData[(int)VMPersonDataVariable.Gender] = 1;
                if (agnes.PersonMode == 0) agnes.PersonMode = 9;
            }
            agnes.PersonData[(int)VMPersonDataVariable.TS1FamilyNumber] = (short)TownieFamily;

            var fami = TownieFamilyOf(neigh);
            if (!fami.FamilyGUIDs.Contains(AgnesGUID)) fami.FamilyGUIDs = fami.FamilyGUIDs.Concat(new[] { AgnesGUID }).ToArray();
            neigh.SaveNeighbourhood(true);
            TestMode.Log("Agnes townie: neighbour " + agnes.NeighbourID + " in family " + TownieFamily + " (" + fami.FamilyGUIDs.Length + " members)");
            try { File.WriteAllText(marker, "Agnes Crumplebottom (neighbour " + agnes.NeighbourID + ") joined the townies (family " + TownieFamily + ")\n"); } catch { }
        }

        private const string PET_FIX_FILE = "SimiOSPetFix.txt";

        /// <summary>
        /// SimiOS 1.0.9-1.1.0 made the households' pets from the person template (cats walking upright): they are made
        /// again from the cat or dog template, with the same GUID, name, description and looks. Once per save.
        /// </summary>
        private static void FixPets(string userPath)
        {
            var marker = Path.Combine(userPath, PET_FIX_FILE);
            if (File.Exists(marker) || !File.Exists(Path.Combine(userPath, DONE_FILE))) return;
            var fixedCount = 0;
            var names = PatchNames(userPath);
            foreach (var file in Directory.GetFiles(Path.Combine(userPath, "Characters"), "*.iff"))
            {
                try
                {
                    var iff = new IffFile(file);
                    var body = iff.Get<STR>(200);
                    var kind = body?.GetString(0, STRLangCode.EnglishUS)?.Trim().ToLowerInvariant() ?? "";
                    if (kind != "kat" && kind != "cat" && kind != "dog") continue;
                    var glob = iff.List<GLOB>()?.FirstOrDefault()?.Name ?? "";
                    if (glob.IndexOf("Cat", StringComparison.OrdinalIgnoreCase) >= 0 || glob.IndexOf("Dog", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    var objd = iff.List<OBJD>()?.FirstOrDefault();
                    if (objd == null) continue;
                    var ctss = iff.Get<CTSS>(2000);
                    var info = new SimTemplateCreateInfo("adult", false)
                    {
                        Name = ctss?.GetString(0) ?? "",
                        Bio = ctss?.GetString(1) ?? "",
                        BodyStringReplace = new Dictionary<int, string>()
                    };
                    if (names.TryGetValue(objd.GUID, out var nb) && !string.IsNullOrWhiteSpace(nb.name)) { info.Name = nb.name; if (!string.IsNullOrWhiteSpace(nb.bio)) info.Bio = nb.bio; }
                    for (int i = 0; i < body.Length; i++) { var v = body.GetString(i, STRLangCode.EnglishUS); if (v != null) info.BodyStringReplace[i] = v; }
                    BuildCharacter(objd.GUID, info);
                    File.Delete(file);
                    fixedCount++;
                    TestMode.Log("pet fix: " + info.Name + " (" + Path.GetFileName(file) + ") made again as a " + kind);
                }
                catch (Exception e) { TestMode.Log("pet fix " + Path.GetFileName(file) + " failed: " + e.Message); }
            }
            if (fixedCount > 0) Content.Get().Neighborhood.LoadCharacters(true);
            try { File.WriteAllText(marker, fixedCount + " pets made again\n"); } catch { }
        }

        private const string PET_JOB_FIX_FILE = "SimiOSPetJobFix.txt";

        /// <summary>A Sim's career in PersonData: the job data, its track, its level and its performance.</summary>
        private static readonly int[] JobFields =
        {
            (int)VMPersonDataVariable.JobData,       //24
            (int)VMPersonDataVariable.JobType,       //56
            (int)VMPersonDataVariable.JobPromotionLevel, //57
            (int)VMPersonDataVariable.JobPerformance,    //63
        };

        /// <summary>Clears a Sim's career; true if it had one.</summary>
        private static bool ClearJob(short[] pd)
        {
            if (pd == null) return false;
            var had = false;
            foreach (var i in JobFields)
                if (i < pd.Length && pd[i] != 0) { pd[i] = 0; had = true; }
            return had;
        }

        /// <summary>
        /// The Unleashed households' pets were imported with their owner's job: the family file writes a career into
        /// the pet's neighbour data (the Kat family's cat held the lady's job), which a cat or dog must never have.
        /// Every pet's career is cleared. Once per save.
        /// </summary>
        private static void FixPetJobs(string userPath)
        {
            var marker = Path.Combine(userPath, PET_JOB_FIX_FILE);
            if (File.Exists(marker) || !File.Exists(Path.Combine(userPath, DONE_FILE))) return;
            var neigh = Content.Get().Neighborhood;
            var folder = Path.Combine(userPath, "Characters");
            if (neigh?.Neighbors == null || !Directory.Exists(folder)) return;
            //the GUID of every pet (its character's body says "kat", "cat" or "dog")
            var pets = new HashSet<uint>();
            foreach (var file in Directory.GetFiles(folder, "*.iff"))
            {
                try
                {
                    var iff = new IffFile(file);
                    var kind = iff.Get<STR>(200)?.GetString(0, STRLangCode.EnglishUS)?.Trim().ToLowerInvariant() ?? "";
                    if (kind != "kat" && kind != "cat" && kind != "dog") continue;
                    var objd = iff.List<OBJD>()?.FirstOrDefault();
                    if (objd != null) pets.Add(objd.GUID);
                }
                catch { }
            }
            var fixedCount = 0;
            foreach (var nb in neigh.Neighbors.Entries)
                if (pets.Contains(nb.GUID) && ClearJob(nb.PersonData)) fixedCount++;
            if (fixedCount > 0) neigh.SaveNeighbourhood(true);
            TestMode.Log("pet job fix: " + fixedCount + " pets");
            try { File.WriteAllText(marker, fixedCount + " pet jobs cleared\n"); } catch { }
        }

        public static string ImportSelectedFamily(string path)
        {
            if (!string.Equals(Path.GetExtension(path), ".fam", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Select a .FAM file.");
            var result = ImportFile(path, true);
            if (result == "no household in it" || result == "members without looks" || result == "already in the neighbourhood")
                throw new InvalidDataException(result);
            Content.Get().Neighborhood.SaveNeighbourhood(true);
            return result;
        }

        private static string ImportFile(string path, bool familyBin = false)
        {
            var neigh = Content.Get().Neighborhood;
            var data = File.ReadAllBytes(path);
            var iff = new IffFile(path);
            var srcFam = iff.List<FAMI>()?.FirstOrDefault();
            if (srcFam == null) return "no household in it";
            var srcNames = iff.Get<FAMs>(srcFam.ChunkID);
            var srcNbrs = iff.List<NBRS>()?.FirstOrDefault();
            var bodies = RawChunks(data, "uChr");

            var families = neigh.MainResource.List<FAMI>() ?? new List<FAMI>();
            // Deleted families leave their former members in NBRS. For an explicit import,
            // only membership in an extant family means that the household is still present.
            var familyName = srcNames?.GetString(0) ?? Path.GetFileNameWithoutExtension(path);
            if (familyBin
                ? families.Any(f => f.FamilyGUIDs.Any(g => srcFam.FamilyGUIDs.Contains(g)))
                : srcFam.FamilyGUIDs.Any(g => neigh.Neighbors.Entries.Any(n => n.GUID == g)))
                return "already in the neighbourhood";

            //each member: its body strings (uChr), name and description (CTSS), by the number of its character file
            var members = new List<(uint guid, ushort id, Neighbour src)>();
            var freeIds = bodies.Keys.OrderBy(x => x).ToList();
            foreach (var guid in srcFam.FamilyGUIDs)
            {
                var src = srcNbrs?.Entries.FirstOrDefault(n => n.GUID == guid);
                ushort id = 0;
                var digits = new string((src?.Name ?? "").Where(char.IsDigit).ToArray());
                if (digits.Length > 0 && ushort.TryParse(digits, out var n2) && bodies.ContainsKey(n2)) id = n2;
                else if (freeIds.Count > 0) id = freeIds[0];
                freeIds.Remove(id);
                members.Add((guid, id, src));
            }
            if (members.Count == 0 || members.Any(m => !bodies.ContainsKey(m.id))) return "members without looks";

            //the household (its own number if free)
            var used = new HashSet<ushort>(families.Select(x => x.ChunkID));
            ushort famID = srcFam.ChunkID;
            if (familyBin && (famID == 0 || famID >= 1000 || used.Contains(famID)))
            {
                famID = 1;
                while (famID < 1000 && used.Contains(famID)) famID++;
                if (famID >= 1000) throw new InvalidOperationException("The family bin is full.");
            }
            else if (used.Contains(famID)) { famID = Math.Max((ushort)1, SimiOSNeighbourGenerator.FamilyIDFloor); while (used.Contains(famID)) famID++; }

            //the Sims keep their own GUIDs, unless one is taken
            var objects = Content.Get().WorldObjects;
            var guids = new List<uint>();
            foreach (var m in members)
            {
                var g = m.guid;
                if (objects.Entries.ContainsKey(g) || neigh.Neighbors.Entries.Any(n => n.GUID == g) || guids.Contains(g))
                {
                    do { g = SimiOSNeighbourGenerator.GenerateGUID(guids.ToArray()); }
                    while (neigh.Neighbors.Entries.Any(n => n.GUID == g));
                }
                guids.Add(g);
            }

            var fami = new FAMI
            {
                ChunkLabel = "", ChunkID = famID, ChunkProcessed = true, ChunkType = "FAMI", ChunkParent = neigh.MainResource, AddedByPatch = true,
                FamilyGUIDs = guids.ToArray(),
                FamilyNumber = (families.Count == 0 ? 0 : families.Max(x => x.FamilyNumber)) + 1,
                Unknown = srcFam.Unknown,
                Budget = srcFam.Budget,
                ValueInArch = srcFam.ValueInArch,
                FamilyFriends = srcFam.FamilyFriends,
            };
            neigh.MainResource.AddChunk(fami);
            var fams = new FAMs { ChunkLabel = "", ChunkID = famID, ChunkProcessed = true, ChunkType = "FAMs", ChunkParent = neigh.MainResource, AddedByPatch = true };
            if (srcNames != null) fams.LanguageSets = srcNames.LanguageSets;
            else fams.InsertString(0, new STRItem { Comment = "", Value = familyName });
            neigh.MainResource.AddChunk(fams);

            //the Sims: a character file each, and their neighbour data
            var added = new List<Neighbour>();
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                var body = new STR();
                using (var ms = new MemoryStream(bodies[m.id])) body.Read(null, ms);
                var ctss = NameTable(iff, m.id);
                var info = new SimTemplateCreateInfo("adult", false)
                {
                    Name = ctss?.GetString(0) ?? ("Sim " + (i + 1)),
                    Bio = ctss?.GetString(1) ?? "",
                    FamilyID = (short)famID,
                    BodyStringReplace = new Dictionary<int, string>()
                };
                for (int s = 0; s < body.Length; s++)
                {
                    var v = body.GetString(s, STRLangCode.EnglishUS);
                    if (v != null) info.BodyStringReplace[s] = v;
                }
                BuildCharacter(guids[i], info);
                var pd = m.src?.PersonData?.ToArray() ?? info.MakePersonData();
                if (pd.Length > 61) pd[61] = (short)famID;
                //a pet never keeps the career the family file copied onto it (the cat with its owner's job)
                if (TemplateFor(info.BodyStringReplace) != SimiOSNeighbourGenerator.TEMPLATE_GUID) ClearJob(pd);
                var n = SimiOSNeighbourGenerator.AddNeighbor(guids[i], m.src?.PersonMode ?? 9, pd);
                added.Add(n);
            }

            //relationships, with the Sims there are here too (by GUID): theirs and the others' towards them
            if (srcNbrs != null)
            {
                Func<short, short?> mapId = (srcId) =>
                {
                    if (!srcNbrs.NeighbourByID.TryGetValue(srcId, out var sn)) return null;
                    var idx = members.FindIndex(x => x.guid == sn.GUID);
                    if (idx >= 0) return added[idx].NeighbourID;
                    var here = neigh.Neighbors.Entries.FirstOrDefault(x => x.GUID == sn.GUID);
                    return here?.NeighbourID;
                };
                for (int i = 0; i < members.Count; i++)
                {
                    var src = members[i].src;
                    if (src?.Relationships == null) continue;
                    foreach (var rel in src.Relationships)
                    {
                        var to = mapId((short)rel.Key);
                        if (to != null) added[i].Relationships[to.Value] = rel.Value.ToList();
                    }
                }
                foreach (var sn in srcNbrs.Entries)
                {
                    if (sn.Relationships == null || members.Any(x => x.guid == sn.GUID)) continue;
                    var here = neigh.Neighbors.Entries.FirstOrDefault(x => x.GUID == sn.GUID);
                    if (here == null) continue;
                    foreach (var rel in sn.Relationships)
                    {
                        var idx = srcNbrs.NeighbourByID.TryGetValue((short)rel.Key, out var target) ? members.FindIndex(x => x.guid == target.GUID) : -1;
                        if (idx < 0) continue;
                        if (here.Relationships == null) here.Relationships = new Dictionary<int, List<short>>();
                        here.Relationships[added[idx].NeighbourID] = rel.Value.ToList();
                    }
                }
            }

            //home: their house if it is free and residential, otherwise the family bin
            var house = familyBin ? (short)0 : (short)srcFam.HouseNumber;
            string where = "family bin";
            if (house > 0 && neigh.GetFamilyForHouse(house) == null && neigh.GetHouse(house) != null
                && !(neigh.ZoningDictionary.TryGetValue(house, out var zone) && zone == 1))
            {
                neigh.SetFamilyForHouse(house, fami, false);
                where = "house " + house;
            }
            else if (!familyBin && (house < 0 || famID >= 1000)) { fami.HouseNumber = srcFam.HouseNumber; where = "townies (" + srcFam.HouseNumber + ")"; }
            return familyName + " (" + members.Count + " Sims) -> " + where;
        }
    }
}
