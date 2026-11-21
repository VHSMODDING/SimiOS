using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// The expansions' welcome letters (vacation, Old Town, Studio Town, Magic Town, MagiCo...) come from the game's
    /// help system objects, which only count them for a couple of lot loads, and not at all when the game isn't saved.
    /// SimiOS shows each of them once per save: the ones already shown are noted in the save's folder.
    /// </summary>
    public static class ShownNotices
    {
        //the help system objects: TS1, Hot Date, Vacation, the neighbourhood (Old Town), Studio Town, Magic Town
        private static readonly HashSet<uint> HelpSystems = new HashSet<uint> { 0x8963D7C1, 0xF9EDB066, 0x48EEAD1C, 0x69347D77, 0x96149594, 0xD557147B };
        private static string LoadedFor;
        private static HashSet<string> Shown = new HashSet<string>();

        public static bool IsHelpSystem(uint guid) => HelpSystems.Contains(guid);

        private static string FilePath => Path.Combine(SaveManager.CurrentPath ?? "", "SimiOSNotices.txt");

        private static void Load()
        {
            var path = FilePath;
            if (path == LoadedFor) return;
            LoadedFor = path;
            Shown = new HashSet<string>();
            try { if (File.Exists(path)) Shown = new HashSet<string>(File.ReadAllLines(path)); } catch (Exception) { }
        }

        /// <summary>True the first time this letter comes in this save (and notes it), false after.</summary>
        public static bool FirstTime(string title, string message)
        {
            Load();
            //(a stable hash: .NET's string hash changes at every launch)
            uint h = 2166136261;
            foreach (var c in message ?? "") { h ^= c; h *= 16777619; }
            var key = (title ?? "").Replace("\n", " ") + "|" + h.ToString("x8");
            if (!Shown.Add(key)) return false;
            try { File.WriteAllLines(FilePath, Shown.OrderBy(x => x)); } catch (Exception) { }
            return true;
        }
    }
}
