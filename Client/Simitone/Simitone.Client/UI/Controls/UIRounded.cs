using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;

namespace Simitone.Client.UI.Controls
{
    /// <summary>Rounded rectangles for the menus (cards, rows), drawn from a smoothed disc.</summary>
    public static class UIRounded
    {
        private static Dictionary<int, Texture2D> Discs = new Dictionary<int, Texture2D>();

        private static Texture2D Disc(int r)
        {
            if (Discs.TryGetValue(r, out var tex) && !tex.IsDisposed) return tex;
            var size = r * 2;
            var data = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var dx = x + 0.5f - r; var dy = y + 0.5f - r;
                    var a = MathHelper.Clamp(r - (float)Math.Sqrt(dx * dx + dy * dy) + 0.5f, 0, 1);
                    data[y * size + x] = Color.White * a;
                }
            tex = new Texture2D(GameFacade.GraphicsDevice, size, size);
            tex.SetData(data);
            Discs[r] = tex;
            return tex;
        }

        /// <summary>A filled rounded rectangle at "pos" (local to "el").</summary>
        public static void Draw(UIElement el, UISpriteBatch batch, Vector2 pos, Vector2 size, int radius, Color color)
        {
            var r = Math.Max(1, Math.Min(radius, (int)Math.Min(size.X, size.Y) / 2));
            var px = TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);
            var disc = Disc(r);
            //centre band, then the left and right bands between the corners
            el.DrawLocalTexture(batch, px, null, pos + new Vector2(r, 0), new Vector2(size.X - 2 * r, size.Y), color);
            //(the side bands overlap the corners by a pixel: no seam once scaled)
            el.DrawLocalTexture(batch, px, null, pos + new Vector2(0, r - 1), new Vector2(r, size.Y - 2 * r + 2), color);
            el.DrawLocalTexture(batch, px, null, pos + new Vector2(size.X - r, r - 1), new Vector2(r, size.Y - 2 * r + 2), color);
            //corners: quarters of the disc
            el.DrawLocalTexture(batch, disc, new Rectangle(0, 0, r, r), pos, Vector2.One, color);
            el.DrawLocalTexture(batch, disc, new Rectangle(r, 0, r, r), pos + new Vector2(size.X - r, 0), Vector2.One, color);
            el.DrawLocalTexture(batch, disc, new Rectangle(0, r, r, r), pos + new Vector2(0, size.Y - r), Vector2.One, color);
            el.DrawLocalTexture(batch, disc, new Rectangle(r, r, r, r), pos + new Vector2(size.X - r, size.Y - r), Vector2.One, color);
        }
    }
}
