using FSO.Client;
using FSO.Common;
using FSO.Content;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Save slots. A save is a whole neighbourhood folder (what TS1 calls UserData: families,
    /// houses, characters, plus SimiOS's neighbourhood clock), so a save can be copied,
    /// deleted or, later, shared by a multiplayer host as a unit.
    ///
    /// The original "UserData" folder is the first save; new ones go to "Saves/name/". Each
    /// save folder has a "SimiOSSave.txt" with its name and city.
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
            /// <summary>"" solo, "host" a city this player hosts, "guest" a copy of another player's city.</summary>
            public string Multiplayer = "";
            public bool IsMultiplayer => Multiplayer != "";
            /// <summary>The player has named it (asked at its first save, see AskNameIfNeeded); until then it has an automatic name.</summary>
            public bool Named;
        }

        private const string INFO_FILE = "SimiOSSave.txt";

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
                if (string.IsNullOrEmpty(current)) return OriginalPath;
                //the data folder moved (into the app, another install folder): the same save under this one's Saves
                if (!Directory.Exists(current))
                {
                    var moved = System.IO.Path.Combine(SavesRoot, System.IO.Path.GetFileName(current.TrimEnd('/', '\\')));
                    if (Directory.Exists(moved)) return Normalize(moved);
                }
                return Normalize(current);
            }
        }

        public static bool IsCurrent(SaveInfo save) => Normalize(save.Path) == CurrentPath;

        /// <summary>
        /// Who plays each household of the save being played (SimiOSPlayers.txt, "family=name"):
        /// the map shows "Foyer de name" over their house.
        /// </summary>
        private static string OwnersFile => System.IO.Path.Combine(CurrentPath, "SimiOSPlayers.txt");
        private static Dictionary<int, string> Owners;
        private static string OwnersFor;

        private static Dictionary<int, string> LoadOwners()
        {
            if (Owners != null && OwnersFor == CurrentPath) return Owners;
            Owners = new Dictionary<int, string>();
            OwnersFor = CurrentPath;
            try
            {
                if (File.Exists(OwnersFile))
                    foreach (var line in File.ReadAllLines(OwnersFile))
                    {
                        var split = line.IndexOf('=');
                        if (split > 0 && int.TryParse(line.Substring(0, split), out var family)) Owners[family] = line.Substring(split + 1).Trim();
                    }
            }
            catch (Exception) { }
            return Owners;
        }

        public static string GetOwner(int family) => LoadOwners().TryGetValue(family, out var name) ? name : null;

        public static void SetOwner(int family, string name)
        {
            if (family <= 0 || string.IsNullOrEmpty(name)) return;
            var owners = LoadOwners();
            if (owners.TryGetValue(family, out var current) && current == name) return;
            //a player has one household per save: the one they play now
            foreach (var other in owners.Where(x => x.Value == name).Select(x => x.Key).ToList()) owners.Remove(other);
            owners[family] = name;
            try { File.WriteAllLines(OwnersFile, owners.Select(x => x.Key + "=" + x.Value)); } catch (Exception) { }
        }

        /// <summary>The neighbourhood as it was last seen (saved each time its view is shown).</summary>
        public static string PreviewPath(SaveInfo save) => System.IO.Path.Combine(save.Path, "preview.png");
        public static string CurrentPreviewPath => System.IO.Path.Combine(CurrentPath, "preview.png");

        /// <summary>The city of the save being played.</summary>
        public static string CurrentCity => ReadInfo(CurrentPath, Normalize(CurrentPath) == OriginalPath).City;

        public static List<SaveInfo> List()
        {
            var result = new List<SaveInfo>();
            if (Directory.Exists(OriginalPath) && !File.Exists(MainDeletedFlag)) result.Add(ReadInfo(OriginalPath, true));
            if (Directory.Exists(SavesRoot))
            {
                foreach (var dir in Directory.GetDirectories(SavesRoot))
                {
                    //a new game is listed at once (its info file), not only after its first save
                    if (!File.Exists(System.IO.Path.Combine(dir, "Neighborhood.iff")) && !File.Exists(System.IO.Path.Combine(dir, INFO_FILE))) continue;
                    result.Add(ReadInfo(Normalize(dir), false));
                }
            }
            //Generated-world saves from older builds are left untouched on disk, but the removed
            //The removed generated-world feature no longer exposes or loads these old saves.
            return result.Where(x => x.City != "world").OrderByDescending(x => x.LastPlayed).ToList();
        }

        private static SaveInfo ReadInfo(string path, bool original)
        {
            var info = new SaveInfo { Path = path, Original = original, Name = original ? Lang.T("Partie principale", "Main game") : System.IO.Path.GetFileName(path.TrimEnd('/')) };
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
                        if (key == "multiplayer") info.Multiplayer = value;
                        if (key == "named") info.Named = value == "1";
                    }
                }
                var ngbh = System.IO.Path.Combine(path, "Neighborhood.iff");
                info.LastPlayed = File.Exists(ngbh) ? File.GetLastWriteTime(ngbh) : Directory.GetLastWriteTime(path);
            }
            catch (Exception) { }
            return info;
        }

        /// <summary>
        /// The main game was deleted: its folder is still needed (it comes back from the game's
        /// files as a fallback), but it is no longer listed.
        /// </summary>
        private static string MainDeletedFlag => System.IO.Path.Combine(FSOEnvironment.UserDir, "SimiOSMainDeleted.txt");

        private static void WriteInfo(SaveInfo info)
        {
            try
            {
                var lines = new List<string> { "name=" + info.Name, "city=" + info.City };
                if (info.IsMultiplayer) lines.Add("multiplayer=" + info.Multiplayer);
                if (info.Named) lines.Add("named=1");
                File.WriteAllLines(System.IO.Path.Combine(info.Path, INFO_FILE), lines);
            }
            catch (Exception e) { Console.WriteLine("Could not write save info: " + e.Message); }
        }

        /// <summary>
        /// The first time a game is saved, the player names it, so games aren't lost among automatic names
        /// ("SimVille (3)") in the saves page. Not for the main game, nor another player's city.
        /// </summary>
        public static void AskNameIfNeeded()
        {
            if (TestMode.Enabled) return;
            var current = List().FirstOrDefault(IsCurrent);
            if (current == null || current.Original || current.Named || current.Multiplayer == "guest") return;
            SimiOS.Client.UI.Panels.UIMobileAlert ask = null;
            ask = new SimiOS.Client.UI.Panels.UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
            {
                Title = Lang.T("Nommer la partie", "Name this game"),
                Message = Lang.T("Quel nom donner à cette partie ? Vous la retrouverez sous ce nom dans « Charger ».",
                    "What should this game be called? You will find it under this name in \"Load\"."),
                TextEntry = true,
                Buttons = FSO.Client.UI.Controls.UIAlertButton.Ok((b) =>
                {
                    var name = (ask.ResponseText ?? "").Trim();
                    ask.Close();
                    if (name.Length > 40) name = name.Substring(0, 40);
                    if (name != "") current.Name = name; //an empty answer keeps the automatic name
                    current.Named = true;
                    WriteInfo(current);
                })
            });
            FSO.Client.UI.Framework.UIScreen.GlobalShowDialog(ask, true);
        }

        /// <summary>Makes the game use this save (reloads the neighbourhood).</summary>
        public static void Load(SaveInfo save)
        {
            GlobalSettings.Default.CurrentSave = save.Original ? "" : save.Path;
            GlobalSettings.Default.NeighbourhoodCity = save.City;
            GlobalSettings.Default.Save();
            WorldClock.Forget();
            Content.Get().Neighborhood.InitFolder(save.Path);
            PrepareZarbville(save.City, save.Path);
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
            var city = CurrentCity;
            if (neigh.UserPath != null && Normalize(neigh.UserPath) == current)
            {
                PrepareZarbville(city, current);
                return true;
            }
            neigh.InitFolder(current);
            PrepareZarbville(city, current);
            return true;
        }

        private static void PrepareZarbville(string city, string path)
        {
            if (city != ZarbvilleNeighborhood.CityID) return;
            if (!ZarbvilleNeighborhood.EnsureFreshLots()) return;
            //The provider cached the stock house files before they were replaced.
            Content.Get().Neighborhood.InitFolder(path);
            ZarbvilleNeighborhood.ConfigureNewSave();
        }

        public const int NEIGHBOURHOODS_SHOWN = 8; //every neighbourhood of the installed game

        /// <summary>TS1's neighbourhoods: "ud1" is UserData, "ud2" UserData2...</summary>
        public static string UserDataName(int n) => n <= 1 ? "UserData" : "UserData" + n;

        /// <summary>Where the installed game keeps neighbourhood n (untouched by SimiOS).</summary>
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

        /// <summary>
        /// Custom neighbourhood artwork bundled with SimiOS.
        /// </summary>
        public static string NeighbourhoodMapFolder(string city) =>
            city == "steamcity" ? System.IO.Path.Combine(FSOEnvironment.ContentDir, "Neighbourhoods", "SteamCity") :
            city == ZarbvilleNeighborhood.CityID ? System.IO.Path.Combine(FSOEnvironment.ContentDir, "Neighbourhoods", "Zarbville") : null;

        /// <summary>"ud2" -> 2 (old saves: "simville" and SteamCity are neighbourhood 1).</summary>
        public static int NeighbourhoodOf(string city)
        {
            if (city != null && city.StartsWith("ud") && int.TryParse(city.Substring(2), out var n)) return n;
            return 1;
        }

        /// <summary>Marks a save as a multiplayer city (hosted by this player).</summary>
        public static void MarkMultiplayer(SaveInfo save, string kind)
        {
            if (save == null || save.Original) return;
            save.Multiplayer = kind;
            WriteInfo(save);
        }

        /// <summary>Cities not playable (no new game there): none for now.</summary>
        public static bool IsLocked(string city) => false;

        public static string CityName(string city)
        {
            if (city == "steamcity") return "SteamCity";
            if (city == ZarbvilleNeighborhood.CityID) return "Zarbville";
            var n = NeighbourhoodOf(city);
            return n <= 1 ? "Simville" : "Simville " + n;
        }

        /// <summary>A new save: a fresh copy of the installed game's neighbourhood, as in the game files.</summary>
        public static SaveInfo Create(string city, bool multiplayer = false, string chosenName = null)
        {
            Directory.CreateDirectory(SavesRoot);
            var cityName = CityName(city);
            var existing = List().Select(x => x.Name).ToHashSet();
            int n = 1;
            string name;
            do name = cityName + " (" + n++ + ")"; while (existing.Contains(name));

            var folder = "save-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            if (!string.IsNullOrWhiteSpace(chosenName)) name = chosenName.Trim().Length > 40 ? chosenName.Trim().Substring(0, 40) : chosenName.Trim();
            var info = new SaveInfo { Path = Normalize(System.IO.Path.Combine(SavesRoot, folder)), Name = name, City = city, Multiplayer = multiplayer ? "host" : "",
                Named = true }; //named when created (an empty answer keeps the automatic name, not asked again)
            //loading a missing folder copies the installed neighbourhood into it
            GlobalSettings.Default.CurrentSave = info.Path;
            GlobalSettings.Default.NeighbourhoodCity = city;
            GlobalSettings.Default.Save();
            WorldClock.Forget();
            //Custom towns start from the game's blank
            //neighbourhood (houses for sale and empty lots, no families), with the Sims' townies
            var newTown = (city == "steamcity" || city == ZarbvilleNeighborhood.CityID) && !Content.TS1SteamInstall
                && Directory.Exists(System.IO.Path.Combine(Content.Get().TS1BasePath ?? "", "TemplateUserData"));
            Content.Get().Neighborhood.InitFolder(info.Path, newTown ? "TemplateUserData" : UserDataName(NeighbourhoodOf(city)));
            PrepareZarbville(city, info.Path);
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
                if (save.Original) File.WriteAllText(MainDeletedFlag, DateTime.Now.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception e) { Console.WriteLine("Could not delete save: " + e.Message); }
            if (wasCurrent)
            {
                //the most recent game left becomes the current one (or the hidden fallback)
                var next = List().FirstOrDefault();
                if (next != null) Load(next);
                else
                {
                    GlobalSettings.Default.CurrentSave = "";
                    GlobalSettings.Default.Save();
                    Content.Get().Neighborhood.InitFolder(OriginalPath);
                }
            }
        }
    }
}
