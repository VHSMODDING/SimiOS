using FSO.Client;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// The Sims installation and the game language, chosen in the game itself (first start,
    /// settings) rather than in a launcher window. Changing either restarts the game, since all
    /// of its data is read again.
    /// </summary>
    public static class GameSetup
    {
        public static readonly List<Tuple<string, byte>> Languages = new List<Tuple<string, byte>>
        {
            Tuple.Create("English (US)", (byte)1), Tuple.Create("English (UK)", (byte)2), Tuple.Create("Français", (byte)3),
            Tuple.Create("Deutsch", (byte)4), Tuple.Create("Italiano", (byte)5), Tuple.Create("Español", (byte)6),
            Tuple.Create("Nederlands", (byte)7), Tuple.Create("Dansk", (byte)8), Tuple.Create("Svenska", (byte)9),
            Tuple.Create("Norsk", (byte)10), Tuple.Create("Suomi", (byte)11), Tuple.Create("Русский", (byte)13),
            Tuple.Create("Português", (byte)14), Tuple.Create("日本語", (byte)15), Tuple.Create("Polski", (byte)16)
        };

        /// <summary>The Sims installations found on this computer at startup (shortcuts in the folder browser).</summary>
        public static List<string> Detected = new List<string>();

        /// <summary>First start: the player checked The Sims folder (the next step is their name).</summary>
        public static bool FolderConfirmed
        {
            get { try { return File.Exists(Path.Combine(FSO.Common.FSOEnvironment.UserDir, "SimiOSFolder.txt")); } catch (Exception) { return false; } }
            set { try { if (value) File.WriteAllText(Path.Combine(FSO.Common.FSOEnvironment.UserDir, "SimiOSFolder.txt"), CurrentPath ?? ""); } catch (Exception) { } }
        }

        public static string LanguageName(byte code) => Languages.FirstOrDefault(x => x.Item2 == code)?.Item1 ?? "English (US)";

        public static bool IsGameFolder(string path) =>
            !string.IsNullOrWhiteSpace(path) && File.Exists(Path.Combine(path, "GameData", "Behavior.iff"));

        public static string Normalize(string path) => (path ?? "").Replace('\\', '/').TrimEnd('/') + "/";

        public static string CurrentPath => GlobalSettings.Default.TS1HybridPath;
        public static byte CurrentLanguage => GlobalSettings.Default.LanguageCode;

        /// <summary>macOS's own folder picker (no window of ours needed). Null if cancelled.</summary>
        public static string ChooseFolder(string prompt, string startIn = null)
        {
            if (!OperatingSystem.IsMacOS()) return null;
            try
            {
                //opens on "startIn" (an installation found on this Mac), so one click confirms it
                var start = (!string.IsNullOrEmpty(startIn) && Directory.Exists(startIn))
                    ? " default location (POSIX file \"" + startIn.TrimEnd('/').Replace("\"", "") + "\")" : "";
                var script = "POSIX path of (choose folder with prompt \"" + prompt.Replace("\"", "'") + "\"" + start + ")";
                var info = new ProcessStartInfo("/usr/bin/osascript")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                info.ArgumentList.Add("-e");
                info.ArgumentList.Add(script);
                using (var process = Process.Start(info))
                {
                    var output = process.StandardOutput.ReadToEnd().Trim();
                    process.WaitForExit();
                    return process.ExitCode == 0 && output != "" ? Normalize(output) : null;
                }
            }
            catch (Exception) { return null; }
        }

        /// <summary>Keeps the new installation and/or language, then starts the game again.</summary>
        public static void ApplyAndRestart(string path, byte language)
        {
            var settings = GlobalSettings.Default;
            if (IsGameFolder(path))
            {
                settings.TS1HybridPath = Normalize(path);
                settings.TS1IsSteamInstall = false;
                settings.TS1InstallationConfigured = true;
            }
            settings.LanguageCode = language;
            settings.ShowLauncher = false;
            FolderConfirmed = true;
            settings.Save();
            Relaunch();
        }

        /// <summary>Starts a new copy of the game (the app bundle on macOS) and quits this one.</summary>
        public static void Relaunch()
        {
            try
            {
                //.../SimiOS.app/Contents/MacOS/ -> .../SimiOS.app
                var bundle = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", ".."));
                if (OperatingSystem.IsMacOS() && bundle.EndsWith(".app"))
                    Process.Start("open", "-n \"" + bundle + "\"");
                else if (OperatingSystem.IsWindows() && Environment.ProcessPath != null)
                    Process.Start(Environment.ProcessPath);
            }
            catch (Exception) { }
            GameFacade.Game.Exit();
        }
    }
}
