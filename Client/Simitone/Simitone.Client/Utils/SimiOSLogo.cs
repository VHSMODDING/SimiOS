using FSO.Client;
using FSO.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// "The SimiOS" logos (stacked for the menu, wide for loading). The pictures come on black:
    /// a picture over black is its premultiplied colour, so the alpha is derived from the
    /// brightness and the black falls away cleanly, edges included.
    /// </summary>
    public static class SimiOSLogo
    {
        private static Texture2D Stacked, Wide;

        public static Texture2D Get(bool stacked)
        {
            var tex = stacked ? Stacked : Wide;
            if (tex != null && !tex.IsDisposed) return tex;
            tex = Content.Get().CustomUI.Get(stacked ? "logo_stacked.png" : "logo_wide.png").Get(GameFacade.GraphicsDevice);
            if (tex == null) return null;
            var px = new Color[tex.Width * tex.Height];
            tex.GetData(px);
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                int m = Math.Max(c.R, Math.Max(c.G, c.B));
                if (m < 14) { px[i] = Color.Transparent; continue; }
                var a = Math.Min(255, (m - 14) * 255 / 170);
                px[i] = new Color(Math.Min(c.R, a), Math.Min(c.G, a), Math.Min(c.B, a), a);
            }
            tex.SetData(px);
            if (stacked) Stacked = tex; else Wide = tex;
            return tex;
        }
    }
}
