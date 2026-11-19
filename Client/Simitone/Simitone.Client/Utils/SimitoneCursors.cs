using FSO.Common;
using FSO.Common.Rendering.Framework;
using FSO.Common.Utils;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;
using System.IO;

namespace Simitone.Client.Utils
{
    // Manages Simitone-specific custom cursors that aren't part of FreeSO.
    public static class SimitoneCursors
    {
        private static MouseCursor EyedropperCursor;
        private static bool Initialized;

        // Initialize Simitone-specific cursors.
        public static void Init(GraphicsDevice gd)
        {
            if (Initialized) return;

            var pngPath = Path.Combine(FSOEnvironment.ContentDir, "Cursors", "eyedropper.png");

            if (File.Exists(pngPath))
            {
                try
                {
                    using (var stream = File.Open(pngPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        var texture = Texture2D.FromStream(gd, stream);
                        // Hotspot at tip of eyedropper (adjust X,Y as needed)
                        EyedropperCursor = MouseCursor.FromTexture2D(texture, 1, 1);
                    }
                }
                catch (Exception)
                {
                    EyedropperCursor = null;
                }
            }

            Initialized = true;
        }

        // Sets the eyedropper cursor if available, otherwise uses a fallback.
        public static void SetEyedropperCursor()
        {
            if (EyedropperCursor != null)
            {
                Mouse.SetCursor(EyedropperCursor);
            }
            else
            {
                // Fallback to crosshair if custom cursor not available
                Mouse.SetCursor(MouseCursor.Crosshair);
            }
        }

        private static MouseCursor BulldozerCursor;

        /// <summary>SimiOS's bulldozer cursor: a small blue-green badge with a bulldozer, drawn once.</summary>
        public static void SetBulldozerCursor()
        {
            if (BulldozerCursor == null)
            {
                try
                {
                    const int S = 32;
                    var px = new Microsoft.Xna.Framework.Color[S * S];
                    var badge = new Microsoft.Xna.Framework.Color(110, 220, 235);
                    var ink = new Microsoft.Xna.Framework.Color(12, 34, 70);
                    Action<int, int, int, int, Microsoft.Xna.Framework.Color> rect = (x, y, w, h, c) =>
                    {
                        for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) if (i >= 0 && j >= 0 && i < S && j < S) px[j * S + i] = c;
                    };
                    for (int j = 0; j < S; j++)
                        for (int i = 0; i < S; i++)
                        {
                            var dx = i - 15.5f; var dy = j - 15.5f;
                            var d = (float)Math.Sqrt(dx * dx + dy * dy);
                            if (d < 15.5f) px[j * S + i] = d > 14 ? ink : badge;
                        }
                    rect(7, 18, 15, 5, ink);  //tracks
                    rect(8, 12, 11, 6, ink);  //body
                    rect(11, 7, 6, 5, ink);   //cab
                    rect(22, 10, 3, 12, ink); //blade
                    rect(19, 15, 3, 2, ink);  //arm
                    var tex = new Texture2D(FSO.Client.GameFacade.GraphicsDevice, S, S);
                    tex.SetData(px);
                    BulldozerCursor = MouseCursor.FromTexture2D(tex, 4, 4);
                }
                catch (Exception) { BulldozerCursor = MouseCursor.Crosshair; }
            }
            Mouse.SetCursor(BulldozerCursor);
        }

        // Returns true if the eyedropper cursor was loaded successfully.
        public static bool HasEyedropperCursor => EyedropperCursor != null;
    }
}
