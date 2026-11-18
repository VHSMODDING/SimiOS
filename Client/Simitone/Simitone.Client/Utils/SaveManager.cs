using FSO.Client;
using FSO.Common;
using FSO.Content;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// Save slots. A save is a whole neighbourhood folder (what TS1 calls UserData: families,
    /// houses, characters, plus Simitone's neighbourhood clock), so a save can be copied,
    /// deleted or, later, shared by a multiplayer host as a unit.
    ///
    /// The original "UserData" folder is the first save; new ones go to "Saves/name/". Each
    /// save folder has a "SimitoneSave.txt" with its name and city.
    /// </summary>
    public static class SaveManager
    {
        public class SaveInfo
        {
            public string Path;
            public string Name;
            public string City = "simville";
            public DateTime LastPlayed;
            public bool Original;
        }

        private const string INFO_FILE = "SimitoneSave.txt";

        private static string OriginalPath => Normalize(System.IO.Path.Combine(FSOEnvironment.UserDir, "UserData/"));
        private static string SavesRoot => System.IO.Path.Combine(FSOEnvironment.UserDir, "Saves");

        private static string Normalize(string path) =>
            System.IO.Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/') + "/";

        /// <summary>The save being played.</summary>
        public static string CurrentPath
        {
            get
            {
                var current = GlobalSettings.Default.CurrentSave;
                return string.IsNullOrEmpty(current) ? OriginalPath : Normalize(current);
            }
        }

        public static bool IsCurrent(SaveInfo save) => Normalize(save.Path) == CurrentPath;

        public static List<SaveInfo> List()
        {
            var result = new List<SaveInfo>();
            if (Directory.Exists(OriginalPath)) result.Add(ReadInfo(OriginalPath, true));
            if (Directory.Exists(SavesRoot))
            {
                foreach (var dir in Directory.GetDirectories(SavesRoot))
                {
                    if (!File.Exists(System.IO.Path.Combine(dir, "Neighborhood.iff"))) continue;
                    result.Add(ReadInfo(Normalize(dir), false));
                }
            }
            return result.OrderByDescending(x => x.LastPlayed).ToList();
        }

        private static SaveInfo ReadInfo(string path, bool original)
        {
            var info = new SaveInfo { Path = path, Original = original, Name = original ? "Partie principale" : System.IO.Path.GetFileName(path.TrimEnd('/')) };
            try
            {
                var file = System.IO.Path.Combine(path, INFO_FILE);
                if (File.Exists(file))
                {
                    foreach (var line in File.ReadAllLines(file))
                    {
                        var split = line.IndexOf('=');
                        if (split < 0) continue;
                        var key = line.Substring(0, split).Trim();
                        var value = line.Substring(split + 1).Trim();
                        if (key == "name" && value != "") info.Name = value;
                        if (key == "city" && value != "") info.City = value;
                    }
                }
                var ngbh = System.IO.Path.Combine(path, "Neighborhood.iff");
                info.LastPlayed = File.Exists(ngbh) ? File.GetLastWriteTime(ngbh) : Directory.GetLastWriteTime(path);
            }
            catch (Exception) { }
            return info;
        }

        private static void WriteInfo(SaveInfo info)
        {
            try
            {
                File.WriteAllLines(System.IO.Path.Combine(info.Path, INFO_FILE), new[] { "name=" + info.Name, "city=" + info.City });
            }
            catch (Exception e) { Console.WriteLine("Could not write save info: " + e.Message); }
        }

        /// <summary>Makes the game use this save (reloads the neighbourhood).</summary>
        public static void Load(SaveInfo save)
        {
            GlobalSettings.Default.CurrentSave = save.Original ? "" : save.Path;
            GlobalSettings.Default.NeighbourhoodCity = save.City;
            GlobalSettings.Default.Save();
            WorldClock.Forget();
            Content.Get().Neighborhood.InitFolder(save.Path);
        }

        /// <summary>
        /// Makes sure the neighbourhood loaded is the current save (the game always starts with
        /// the original one). Returns false if the current save has gone, and switches back to
        /// the original save.
        /// </summary>
        public static bool EnsureCurrentLoaded()
        {
            var neigh = Content.Get().Neighborhood;
            var current = CurrentPath;
            if (!Directory.Exists(current) || !File.Exists(System.IO.Path.Combine(current, "Neighborhood.iff")))
            {
                GlobalSettings.Default.CurrentSave = "";
                GlobalSettings.Default.Save();
                current = OriginalPath;
            }
            if (neigh.UserPath != null && Normalize(neigh.UserPath) == current) return true;
            neigh.InitFolder(current);
            return true;
        }

        public const int NEIGHBOURHOODS_SHOWN = 4;

        /// <summary>TS1's neighbourhoods: "ud1" is UserData, "ud2" UserData2...</summary>
        public static string UserDataName(int n) => n <= 1 ? "UserData" : "UserData" + n;

        /// <summary>Where the installed game keeps neighbourhood n (untouched by Simitone).</summary>
        public static string InstalledNeighbourhood(int n)
        {
            var name = UserDataName(n);
            if (Content.TS1SteamInstall)
                return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games", "Electronic Arts", "The Sims 25", name);
            return System.IO.Path.Combine(Content.Get().TS1BasePath ?? "", name);
        }

        /// <summary>The installed neighbourhoods shown in the city carousel.</summary>
        public static List<int> InstalledNeighbourhoods()
        {
            var result = new List<int>();
            for (int n = 1; n <= 8 && result.Count < NEIGHBOURHOODS_SHOWN; n++)
                if (File.Exists(System.IO.Path.Combine(InstalledNeighbourhood(n), "Neighborhood.iff"))) result.Add(n);
            return result;
        }

        /// <summary>"ud2" -> 2 (old saves: "simville" is neighbourhood 1).</summary>
        public static int NeighbourhoodOf(string city)
        {
            if (city != null && city.StartsWith("ud") && int.TryParse(city.Substring(2), out var n)) return n;
            return 1;
        }

        public static string CityName(string city)
        {
            if (city == "sunrisecrater") return "Sunrise Crater";
            var n = NeighbourhoodOf(city);
            return n <= 1 ? "Simville" : "Simville " + n;
        }

        /// <summary>A new save: a fresh copy of the installed game's neighbourhood, as in the game files.</summary>
        public static SaveInfo Create(string city)
        {
            Directory.CreateDirectory(SavesRoot);
            var cityName = CityName(city);
            var existing = List().Select(x => x.Name).ToHashSet();
            int n = 1;
            string name;
            do name = cityName + " " + n++; while (existing.Contains(name));

            var folder = "save-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var info = new SaveInfo { Path = Normalize(System.IO.Path.Combine(SavesRoot, folder)), Name = name, City = city };
            //loading a missing folder copies the installed neighbourhood into it
            GlobalSettings.Default.CurrentSave = info.Path;
            GlobalSettings.Default.NeighbourhoodCity = city;
            GlobalSettings.Default.Save();
            WorldClock.Forget();
            //Sunrise Crater has no TS1 neighbourhood yet: it starts from Simville's
            Content.Get().Neighborhood.InitFolder(info.Path, UserDataName(city == "sunrisecrater" ? 1 : NeighbourhoodOf(city)));
            WriteInfo(info);
            info.LastPlayed = DateTime.Now;
            return info;
        }

        /// <summary>
        /// Deletes a save for good. The original one is reset to the installed neighbourhood the
        /// next time it is loaded. If it was the save being played, the game goes back to the
        /// original save.
        /// </summary>
        public static void Delete(SaveInfo save)
        {
            var wasCurrent = IsCurrent(save);
            try
            {
                if (Directory.Exists(save.Path)) Directory.Delete(save.Path, true);
            }
            catch (Exception e) { Console.WriteLine("Could not delete save: " + e.Message); }
            if (wasCurrent)
            {
                GlobalSettings.Default.CurrentSave = "";
                GlobalSettings.Default.Save();
                Content.Get().Neighborhood.InitFolder(OriginalPath);
            }
        }
    }
}
