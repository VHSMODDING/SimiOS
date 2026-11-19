using FSO.Common;
using System;
using System.IO;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// The player's name, asked once on the first start and kept for good (SimiOSPlayer.txt in
    /// the user folder): the menu greets them with it, other players see it, and the households
    /// they play show it on the map ("Foyer de ...").
    /// </summary>
    public static class PlayerProfile
    {
        public const int MAX_LENGTH = 16;
        private static string _name;
        private static string FilePath => Path.Combine(FSOEnvironment.UserDir, "SimiOSPlayer.txt");

        public static string Name
        {
            get
            {
                if (_name != null) return _name;
                try { if (File.Exists(FilePath)) _name = Clean(File.ReadAllText(FilePath)); } catch (Exception) { }
                if (string.IsNullOrEmpty(_name)) _name = null;
                return _name;
            }
        }

        public static bool HasName => Name != null;

        public static string Clean(string name)
        {
            name = (name ?? "").Replace("\r", "").Replace("\n", "").Replace("|", "").Replace("=", "").Trim();
            return name.Length > MAX_LENGTH ? name.Substring(0, MAX_LENGTH) : name;
        }

        /// <summary>Sets the name, once: false if already set or empty.</summary>
        public static bool SetOnce(string name)
        {
            if (HasName) return false;
            name = Clean(name);
            if (name == "") return false;
            try { File.WriteAllText(FilePath, name); } catch (Exception) { return false; }
            _name = name;
            return true;
        }
    }
}
