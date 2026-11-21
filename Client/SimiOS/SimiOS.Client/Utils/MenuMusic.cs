using FSO.Client;
using FSO.Common.Audio;
using FSO.Content;
using System;
using System.IO;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// The start menu's music: one of the loading/menu themes from the installed TS1 expansions,
    /// picked at random each time the menu opens.
    /// </summary>
    public static class MenuMusic
    {
        private static readonly string[] Tracks =
        {
            Path.Combine("Music", "Modes", "Superstar", "sep6_bb1.mp3"),
            Path.Combine("Music", "Modes", "Vacation", "SimsVac1.mp3"),
            Path.Combine("Music", "Modes", "MakinMagic", "sep7_bb1.mp3")
        };

        private static readonly Random Random = new Random(Environment.TickCount ^ Guid.NewGuid().GetHashCode());
        private static MP3Player Playing;

        public static void Play()
        {
            if (Playing != null) return;
            try
            {
                var root = Content.Get().TS1BasePath ?? "";
                var choices = Tracks.Select(track => Path.Combine(root, track)).Where(File.Exists).ToArray();
                if (choices.Length == 0) { TestMode.Log("menu music: no expansion themes installed"); return; }

                var path = choices[Random.Next(choices.Length)];
                Playing = new MP3Player(path);
                Playing.Volume = Math.Clamp(GlobalSettings.Default.MusicVolume / 10f, 0f, 1f);
                Playing.Play();
                TestMode.Log("menu music: " + Path.GetFileName(path) + " playing");
            }
            catch (Exception e) { TestMode.Log("menu music: " + e.Message); }
        }

        /// <summary>Restarts the selected menu theme when its MP3 stream reaches the end.</summary>
        public static void Update()
        {
            if (Playing == null || !Playing.IsEnded()) return;
            Stop();
            Play();
        }

        public static void Stop()
        {
            try { Playing?.Stop(); Playing?.Dispose(); } catch (Exception) { }
            Playing = null;
        }
    }
}
