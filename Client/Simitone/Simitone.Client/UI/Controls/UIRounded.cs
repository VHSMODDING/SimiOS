using FSO.Client;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;

namespace Simitone.Client.UI.Controls
{
    /// <summary>
    /// Rounded rectangles for the menus (cards, rows, buttons, popups). Each shape is one texture
    /// of its own size with smoothed corners, drawn in a single piece: pieces meeting (or
    /// overlapping) would show seams on translucent colours once the interface is scaled.
    /// </summary>
    public static class UIRounded
    {
        private static readonly Dictionary<long, Texture2D> Shapes = new Dictionary<long, Texture2D>();

        private static Texture2D Shape(int w, int h, int r)
        {
            var key = ((long)w << 32) | ((long)h << 12) | (long)r;
            if (Shapes.TryGetValue(key, out var tex) && !tex.IsDisposed) return tex;
            if (Shapes.Count > 400)
            {
                foreach (var old in Shapes.Values) old.Dispose();
                Shapes.Clear();
            }
            var data = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    //distance outside the rounded corner (only near the corners)
                    float cx = x + 0.5f, cy = y + 0.5f;
                    float dx = cx < r ? r - cx : (cx > w - r ? cx - (w - r) : 0);
                    float dy = cy < r ? r - cy : (cy > h - r ? cy - (h - r) : 0);
                    float a = 1;
                    if (dx > 0 && dy > 0) a = MathHelper.Clamp(r - (float)Math.Sqrt(dx * dx + dy * dy) + 0.5f, 0, 1);
                    data[y * w + x] = Color.White * a;
                }
            }
            tex = new Texture2D(GameFacade.GraphicsDevice, w, h);
            tex.SetData(data);
            Shapes[key] = tex;
            return tex;
        }

        private static readonly Dictionary<string, Texture2D> Panels = new Dictionary<string, Texture2D>();
        private static Texture2D GlowTex;

        private static float RoundedDistance(float px, float py, float w, float h, float r)
        {
            float qx = Math.Abs(px - w / 2) - (w / 2 - r), qy = Math.Abs(py - h / 2) - (h / 2 - r);
            float ox = Math.Max(qx, 0), oy = Math.Max(qy, 0);
            return (float)Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0) - r;
        }

        private static Vector4 Over(Vector4 src, Vector4 dst) => src + dst * (1 - src.W);

        /// <summary>
        /// A complete glass panel in one texture: a vertical gradient fill, a soft gloss fading
        /// down from the top, a thin border and a blurred drop shadow (outside the shape only, so
        /// translucent fills stay clean). Colours are premultiplied (Color * alpha).
        /// </summary>
        public static void DrawPanel(UIElement el, UISpriteBatch batch, Vector2 pos, Vector2 size, int radius,
            Color top, Color bottom, Color border, float gloss = 0.08f, float shadow = 0.35f)
        {
            int w = Math.Max(1, (int)Math.Round(size.X)), h = Math.Max(1, (int)Math.Round(size.Y));
            var r = Math.Max(0, Math.Min(radius, Math.Min(w, h) / 2));
            const int M = 16; //room for the shadow
            const float SY = 5, BLUR = 12, BW = 1.5f;
            var key = w + "," + h + "," + r + "," + top.PackedValue + "," + bottom.PackedValue + "," + border.PackedValue + "," + gloss + "," + shadow;
            if (!Panels.TryGetValue(key, out var tex) || tex.IsDisposed)
            {
                if (Panels.Count > 300)
                {
                    foreach (var old in Panels.Values) old.Dispose();
                    Panels.Clear();
                }
                int tw = w + M * 2, th = h + M * 2;
                var data = new Color[tw * th];
                Vector4 t = top.ToVector4(), b = bottom.ToVector4(), bd = border.ToVector4();
                for (int y = 0; y < th; y++)
                {
                    for (int x = 0; x < tw; x++)
                    {
                        float px = x + 0.5f - M, py = y + 0.5f - M;
                        float d = RoundedDistance(px, py, w, h, r);
                        var col = Vector4.Zero;
                        if (shadow > 0)
                        {
                            float ds = RoundedDistance(px, py - SY, w, h, r);
                            float s = MathHelper.Clamp(1 - (ds + BLUR * 0.25f) / BLUR, 0, 1);
                            s = s * s * (3 - 2 * s) * shadow * MathHelper.Clamp(d + 0.5f, 0, 1);
                            col = new Vector4(0, 0, 0, s);
                        }
                        float cover = MathHelper.Clamp(0.5f - d, 0, 1);
                        if (cover > 0)
                        {
                            float k = MathHelper.Clamp(py / h, 0, 1);
                            var fill = Vector4.Lerp(t, b, k);
                            if (gloss > 0 && k < 0.55f)
                            {
                                float g = gloss * (1 - k / 0.55f);
                                fill = Over(new Vector4(g, g, g, g), fill);
                            }
                            col = Over(fill * cover, col);
                            float ring = cover * MathHelper.Clamp(d + BW + 0.5f, 0, 1);
                            if (ring > 0) col = Over(bd * ring, col);
                        }
                        data[y * tw + x] = new Color(col);
                    }
                }
                tex = new Texture2D(GameFacade.GraphicsDevice, tw, th);
                tex.SetData(data);
                Panels[key] = tex;
            }
            el.DrawLocalTexture(batch, tex, null, pos - new Vector2(M) * new Vector2(size.X / w, size.Y / h), new Vector2(size.X / w, size.Y / h), Color.White);
        }

        /// <summary>A soft elliptical glow (or shade) centred on "center", "size" across.</summary>
        public static void DrawGlow(UIElement el, UISpriteBatch batch, Vector2 center, Vector2 size, Color color)
        {
            if (GlowTex == null || GlowTex.IsDisposed)
            {
                const int S = 128;
                var data = new Color[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float dx = (x + 0.5f) / S * 2 - 1, dy = (y + 0.5f) / S * 2 - 1;
                        float a = MathHelper.Clamp(1 - (float)Math.Sqrt(dx * dx + dy * dy), 0, 1);
                        a = a * a * (3 - 2 * a);
                        data[y * S + x] = Color.White * a;
                    }
                GlowTex = new Texture2D(GameFacade.GraphicsDevice, S, S);
                GlowTex.SetData(data);
            }
            el.DrawLocalTexture(batch, GlowTex, null, center - size / 2, size / GlowTex.Width, color);
        }

        /// <summary>A filled rounded rectangle at "pos" (local to "el").</summary>
        public static void Draw(UIElement el, UISpriteBatch batch, Vector2 pos, Vector2 size, int radius, Color color)
        {
            int w = Math.Max(1, (int)Math.Round(size.X)), h = Math.Max(1, (int)Math.Round(size.Y));
            var r = Math.Max(0, Math.Min(radius, Math.Min(w, h) / 2));
            el.DrawLocalTexture(batch, Shape(w, h, r), null, pos, new Vector2(size.X / w, size.Y / h), color);
        }
    }
}
