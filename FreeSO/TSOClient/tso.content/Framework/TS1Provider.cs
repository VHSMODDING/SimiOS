using FSO.Common.Content;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace FSO.Content.Framework
{
    public class TS1Provider
    {
        private FAR1Provider<object> FarProvider;
        private FileProvider<object> FileProvider;
        private Content Manager;
        private Dictionary<string, string[]> BareFoldersByExtension = new Dictionary<string, string[]>()
        {
            { ".bmp", new string[] { "GameData/Skins/", "ExpansionShared/SkinsBuy/" } },
            { ".cmx", new string[] { "GameData/Skins/", "ExpansionShared/SkinsBuy/", "Downloads/" } }, // downloads for animations
            { ".skn", new string[] { "GameData/Skins/", "ExpansionShared/SkinsBuy/" } },
            { ".iff", new string[] { "Downloads/" } },

            { ".bcf", new string[] { "Downloads/" } }, //for animations
            { ".cfp", new string[] { "GameData/Skins/", "Downloads/" } } //custom animations put their .cfp next to the .cmx in Skins, as TS1 reads them
        };

        /// <summary>
        /// Objects in an archive named *_overrides.far (shipped in Content/TS1Extra) replace the game's file of the same
        /// name, wherever that one is: "The Sims: Seasons" draws every tree, shrub and flower for each season, in new
        /// Trees.iff, Plants.iff... files (seasons_overrides.far).
        /// </summary>
        private static void ApplyOverrides(string ext, Dictionary<string, IContentReference> result)
        {
            if (ext != ".iff") return;
            var mine = new Dictionary<string, string>(); //short name -> key
            foreach (var item in result)
                if (item.Value is Far1ProviderEntry<object> far && (far.Archive?.FilePath ?? "").EndsWith("_overrides.far", StringComparison.OrdinalIgnoreCase))
                    mine[Path.GetFileName(far.FarEntry.Filename.Replace('\\', '/')).ToLowerInvariant()] = item.Key;
            if (mine.Count == 0) return;
            foreach (var key in new List<string>(result.Keys))
            {
                var entry = result[key];
                var name = Path.GetFileName((entry is Far1ProviderEntry<object> f ? f.FarEntry.Filename : entry.ToString()).Replace('\\', '/')).ToLowerInvariant();
                if (mine.TryGetValue(name, out var keep) && keep != key) result.Remove(key);
            }
        }

        private Dictionary<string, FileProvider<object>> FileProvidersByRegex = new Dictionary<string, FileProvider<object>>();

        public TS1Provider(Content contentManager)
        {
            FarProvider = new FAR1Provider<object>(contentManager, null, new Regex(@".*\.far", RegexOptions.IgnoreCase), true);
            Manager = contentManager;
            FileProvider = new FileProvider<object>(contentManager, null, new Regex(@".*"));
            //todo: files provider?
        }
        
        public void Init()
        {
            FarProvider.Init();
            FileProvider.UseTS1 = true;
            FileProvider.Init();
        }

        public Dictionary<string, IContentReference> BuildDictionary(string ext, string exclude)
        {
            var entries = FarProvider.GetEntriesForExtension(ext);
            var result = new Dictionary<string, IContentReference>();
            
            string[] folders = null;
            if (BareFoldersByExtension.TryGetValue(ext, out folders))
            {
                foreach (var folder in folders)
                {
                    var test = Manager.TS1AllFiles;
                    var regexStr = folder + ".*\\" + ext;
                    FileProvider<object> provider;
                    if (!FileProvidersByRegex.TryGetValue(regexStr, out provider))
                    {
                        var regex = new Regex(regexStr);
                        provider = new FileProvider<object>(Manager, null, regex);
                        provider.UseTS1 = true;
                        provider.Init();
                        FileProvidersByRegex[regexStr] = provider;
                    }
                    var entries2 = provider.List();
                    foreach (var entry in entries2)
                    {
                        result[entry.ToString()] = entry;
                    }
                }
            }

            if (entries == null)
            {
                ApplyOverrides(ext, result);
                return result;
            }
            foreach (var entry in entries)
            {
                var name = Path.GetFileName(entry.FarEntry.Filename.ToLowerInvariant().Replace('\\', '/'));
                if (name.Contains(exclude)) continue;
                // Two expansions can legally contain the same IFF filename.
                // Retain both; consumers which refer to an object need the
                // exact archive entry, rather than a last-wins filename.
                var archive = entry.Archive.FilePath.Replace('\\', '/').ToLowerInvariant();
                result[archive + "\n" + entry.FarEntry.Filename.ToLowerInvariant()] = entry;
            }
            ApplyOverrides(ext, result);

            /*
            var entries3 = FileProvider.GetEntriesForExtension(ext);
            foreach (var entry in entries3)
            {
                var name = Path.GetFileName(entry.Name.ToLowerInvariant().Replace('\\', '/'));
                if (name.Contains(exclude)) continue;
                result[name] = entry;
            }*/

            return result;
        }

        public object Get(string item) {
            return FarProvider.Get(item) ?? FileProvider.Get(item);
        }
    }

    public class TS1SubProvider<T> : IContentProvider<T>
    {
        private TS1Provider BaseProvider;
        private Dictionary<string, IContentReference> Entries;
        private string[] Extensions;
        private Func<object, T> Converter;

        /// <summary>
        /// Names that showed up in more than one extension pass, eg. a ".cmx.bcf" file is found by both ".bcf" and ".cmx".
        /// </summary>
        public List<string> DuplicateKeys { get; } = new List<string>();

        public TS1SubProvider(TS1Provider baseProvider, string extension, Func<object, T> converter) : this(baseProvider, extension)
        {
            Converter = converter;
        }

        public TS1SubProvider(TS1Provider baseProvider, string extension)
        {
            BaseProvider = baseProvider;
            Extensions = new string[] { extension };
            Converter = x => (T)x;
        }

        public TS1SubProvider(TS1Provider baseProvider, string[] extensions)
        {
            BaseProvider = baseProvider;
            Extensions = extensions;
            Converter = x => (T)x;
        }

        /// <summary>
        /// The short file names ("c001mclgt_ave.bmp"), as TS1 refers to them. The entries are keyed by
        /// archive for FAR files, which hid every texture kept in a FAR (Textures.far: most children's
        /// heads and outfits) from the code matching names, like Create-a-Sim.
        /// </summary>
        public IEnumerable<string> GetAllNames()
        {
            return ShortNames.Keys;
        }

        public virtual void Init()
        {
            Entries = BaseProvider.BuildDictionary(Extensions[0], "globals");

            for (int i=1; i<Extensions.Length; i++)
            {
                var ents = BaseProvider.BuildDictionary(Extensions[i], "globals");
                foreach (var item in ents)
                {
                    // last one wins, same as BuildDictionary. a duplicate shouldn't take the whole game down.
                    if (Entries.ContainsKey(item.Key)) DuplicateKeys.Add(item.Key);
                    Entries[item.Key] = item.Value;
                }
            }

            // last one wins, matching the original filename-keyed dictionary.
            ShortNames = new Dictionary<string, IContentReference>();
            foreach (var item in Entries) ShortNames[ShortName(item.Value.ToString())] = item.Value;
        }

        private Dictionary<string, IContentReference> ShortNames = new Dictionary<string, IContentReference>();
        private static string ShortName(string name)
        {
            return Path.GetFileName(name.Replace('\\', '/')).ToLowerInvariant();
        }

        public T Get(ulong id)
        {
            throw new NotImplementedException();
        }

        public virtual T Get(string name)
        {
            IContentReference result = null;
            if (Entries.TryGetValue(name, out result))
            {
                return Converter(result.GetGeneric());
            }

            // Appearance/mesh/texture/animation references in TS1 use the short
            // file name ("x.cmx.bcf"), while FAR entries carry their folder
            // ("Skins\x.cmx.bcf"). Object references use the archive-qualified
            // key above; resolve everything else by short name.
            if (ShortNames.TryGetValue(ShortName(name), out result))
            {
                return Converter(result.GetGeneric());
            }

            return default(T);
        }

        /// <summary>
        /// Gets the stable lookup key for a listed entry. This is intentionally
        /// archive-qualified for TS1 FAR files with duplicate internal names.
        /// </summary>
        public string GetKey(IContentReference entry)
        {
            foreach (var item in Entries)
            {
                if (ReferenceEquals(item.Value, entry)) return item.Key;
            }
            return entry.ToString();
        }

        public T Get(uint type, uint fileID)
        {
            throw new NotImplementedException();
        }

        public List<IContentReference<T>> List()
        {
            throw new NotImplementedException();
        }

        public List<IContentReference> ListGeneric()
        {
            return new List<IContentReference>(Entries.Values);
        }

        public T Get(ContentID id)
        {
            if (id.FileName != null) return Get(id.FileName);
            throw new NotImplementedException();
        }
    }
}
