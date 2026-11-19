using FSO.Client;
using FSO.Content;
using Microsoft.Xna.Framework.Audio;
using System;
using System.IO;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// The start menu's music: The Sims 1's loading music (Music/Modes/Load/loadloop.wav, the one
    /// heard while the game opens), looped at the music volume, until the player goes in.
    /// </summary>
    public static class MenuMusic
    {
        private static SoundEffect Sound;
        private static SoundEffectInstance Playing;

        public static void Play()
        {
            if (Playing != null) return;
            try
            {
                var path = Path.Combine(Content.Get().TS1BasePath ?? "", "Music", "Modes", "Load", "loadloop.wav");
                if (!File.Exists(path)) { TestMode.Log("menu music: no " + path); return; }
                using (var stream = File.OpenRead(path)) Sound = SoundEffect.FromStream(stream);
                Playing = Sound.CreateInstance();
                Playing.IsLooped = true;
                Playing.Volume = Math.Clamp(GlobalSettings.Default.MusicVolume / 10f, 0f, 1f);
                Playing.Play();
                TestMode.Log("menu music: loadloop.wav playing");
            }
            catch (Exception e) { TestMode.Log("menu music: " + e.Message); }
        }

        public static void Stop()
        {
            try { Playing?.Stop(); Playing?.Dispose(); Sound?.Dispose(); } catch (Exception) { }
            Playing = null;
            Sound = null;
        }
    }
}
