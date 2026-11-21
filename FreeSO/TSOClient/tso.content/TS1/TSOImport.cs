using FSO.Common;
using FSO.Files.FAR1;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.OTF;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FSO.Content.TS1
{
    /// <summary>
    /// SimiOS: objects imported from The Sims Online, shipped with the engine in Content/TS1Extra.
    /// tso_objects*.far hold each object as TSO splits it: x.iff (code), x.spf (sprites), x.otf (tuning).
    /// tso_globals.far holds TSO's global.iff and semiglobals, which those objects call; their GLOB chunks
    /// were renamed "tso_..." when packed, so they never pick up the game's own semiglobals.
    /// </summary>
    public static class TSOImport
    {
        public const string Prefix = "tso_";

        /// <summary>
        /// SimiOS: imported objects that TSO's own files price at §0 or §1 (TSO set some prices in its catalog
        /// instead), with a price in line with TS1's similar objects. By GUID, from the object names.
        /// </summary>
        private static readonly Dictionary<uint, uint> PricesByGUID = new Dictionary<uint, uint>
        {
            { 0x1BC6159E, 875 }, //Sofa - Chaise Lounge
            { 0x2D43CFB8, 45 },  //Awning - French Post
            { 0x2DB9F2FE, 45 },  //Awning - French Post - Outer
            { 0xFC49430F, 120 }, //Pet - Food Bowl - Everfull
            { 0xCDBE5895, 75 },  //Sprinkler - Small
            { 0x6AE71918, 140 }, //Sprinkler - Large
            { 0x36262AB7, 60 },  //Pest Motel
            { CasinoCashier, 300 }, //Cash Register - Cheap (the casino's cashier)
        };

        /// <summary>
        /// SimiOS: TSO's cheap cash register, left out of the catalog when importing (it looks like TS1's own registers),
        /// is brought back as the casino's cashier: the only register selling casino chips (see the client's Casino),
        /// named so in buy mode so it can't be mistaken for the other registers.
        /// </summary>
        public const uint CasinoCashier = 0x72240EDB;

        public static uint FixedPrice(uint guid) => PricesByGUID.TryGetValue(guid, out var p) ? p : 0;
        /// <summary>The objects are split over tso_objects1.far, tso_objects2.far... (GitHub's 100 MB file limit).</summary>
        public const string ObjectsArchive = "tso_objects";
        public const string GlobalsArchive = "tso_globals.far";

        private static Dictionary<string, Dictionary<string, (FAR1Archive, FarEntry)>> Archives =
            new Dictionary<string, Dictionary<string, (FAR1Archive, FarEntry)>>();

        public static string ArchivePath(string name)
        {
            return Path.GetFullPath(Path.Combine(FSOEnvironment.ContentDir, "TS1Extra", name));
        }

        /// <summary>Is this object file key (archive-qualified, see TS1Provider) one of ours?</summary>
        public static bool IsImported(string fileKey)
        {
            return fileKey != null && fileKey.Replace('\\', '/').ToLowerInvariant().Contains("/ts1extra/" + ObjectsArchive);
        }

        public static byte[] Get(string archive, string entry)
        {
            lock (Archives)
            {
                if (!Archives.TryGetValue(archive, out var map))
                {
                    map = new Dictionary<string, (FAR1Archive, FarEntry)>();
                    //"tso_objects" means every tso_objects*.far
                    var dir = ArchivePath("");
                    var paths = archive.EndsWith(".far") ? new[] { ArchivePath(archive) }
                        : (Directory.Exists(dir) ? Directory.GetFiles(dir, archive + "*.far") : new string[0]);
                    foreach (var path in paths)
                    {
                        if (!File.Exists(path)) continue;
                        var far = new FAR1Archive(path, false);
                        foreach (var e in far.GetAllFarEntries()) map[e.Filename.ToLowerInvariant()] = (far, e);
                    }
                    Archives[archive] = map;
                }
                if (!map.TryGetValue(entry.ToLowerInvariant(), out var found)) return null;
                return found.Item1.GetEntry(found.Item2);
            }
        }

        public const string AnimationsArchive = "tso_anims";
        private static Dictionary<string, FSO.Vitaboy.Animation> AnimCache = new Dictionary<string, FSO.Vitaboy.Animation>();

        /// <summary>
        /// A TSO animation by name (no extension), from tso_anims*.far: only the ones TS1 lacks were packed,
        /// so TS1's own animations always win.
        /// </summary>
        public static FSO.Vitaboy.Animation GetAnimation(string name)
        {
            name = name.ToLowerInvariant();
            lock (AnimCache)
            {
                if (AnimCache.TryGetValue(name, out var cached)) return cached;
                FSO.Vitaboy.Animation anim = null;
                var data = Get(AnimationsArchive, name + ".anim");
                if (data != null)
                {
                    try
                    {
                        using (var stream = new MemoryStream(data))
                            anim = (FSO.Vitaboy.Animation)new Codecs.AnimationCodec().GenDecode(stream);
                    }
                    catch (Exception) { anim = null; }
                }
                AnimCache[name] = anim;
                Console.Error.WriteLine("TSO animation " + name + ": " + (anim != null ? "found" : "missing")); //once per name
                return anim;
            }
        }

        private static HashSet<uint> _Working;
        /// <summary>
        /// Objects for the buy mode "Working" subcategory (TSO job and skill objects, kept for later engine
        /// updates): tso_working.txt, one GUID per line.
        /// </summary>
        public static HashSet<uint> Working
        {
            get
            {
                if (_Working == null)
                {
                    var set = new HashSet<uint>();
                    try
                    {
                        foreach (var line in File.ReadAllLines(ArchivePath("tso_working.txt")))
                        {
                            var t = line.Trim();
                            if (t.StartsWith("0x")) t = t.Substring(2);
                            //(a bad line is skipped, not a crash at the first buy mode opening)
                            if (uint.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out var guid)) set.Add(guid);
                        }
                    }
                    catch (IOException) { }
                    _Working = set;
                }
                return _Working;
            }
        }

        public static IffFile GetIff(string archive, string entry)
        {
            var data = Get(archive, entry);
            if (data == null) return null;
            var iff = new IffFile();
            using (var stream = new MemoryStream(data)) iff.Read(stream);
            iff.SetFilename(entry);
            return iff;
        }

        public static OTFFile GetOtf(string archive, string entry)
        {
            var data = Get(archive, entry);
            if (data == null) return null;
            var otf = new OTFFile();
            using (var stream = new MemoryStream(data)) otf.Read(stream);
            return otf;
        }
    }
}
