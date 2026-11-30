using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;

namespace SimiOS.Client.UI.Controls
{
    /// <summary>
    /// The season icons of the control panel ("The Sims: Seasons"): a sun, a leaf, a snowflake and a blossom, drawn in
    /// code (4x4 supersampled coverage) so no game art is needed. 0 summer, 1 autumn, 2 winter, 3 spring.
    /// </summary>
    public static class SeasonIcons
    {
        public const int Size = 32;
        private static readonly System.Collections.Generic.Dictionary<int, Texture2D> Cache = new System.Collections.Generic.Dictionary<int, Texture2D>();

        private static readonly Color[] Fill =
        {
            new Color(255, 205, 60),   //sun
            new Color(235, 120, 40),   //leaf
            new Color(190, 230, 255),  //snowflake
            new Color(255, 160, 200),  //blossom
        };

        public static Texture2D Get(GraphicsDevice gd, int season, int pixels = Size)
        {
            var Size = pixels;
            season = Math.Clamp(season, 0, 3);
            var key = season * 10000 + Size;
            if (Cache.TryGetValue(key, out var cached) && !cached.IsDisposed) return cached;
            var data = new Color[Size * Size];
            const int ss = 4;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int inside = 0, edge = 0;
                    for (int sy = 0; sy < ss; sy++)
                        for (int sx = 0; sx < ss; sx++)
                        {
                            //centred coordinates in -1..1
                            var px = ((x + (sx + 0.5f) / ss) / Size) * 2 - 1;
                            var py = ((y + (sy + 0.5f) / ss) / Size) * 2 - 1;
                            var c = Coverage(season, px, py, Math.Max(0.045f, (Size < 28 ? 0.9f : 5f) / Size) /*(a thin outline on the small icons, or it eats them)*/);
                            if (c == 2) inside++;
                            else if (c == 1) edge++;
                        }
                    float a = (inside + edge) / (float)(ss * ss);
                    float dark = edge / (float)Math.Max(1, inside + edge);
                    var col = Color.Lerp(Fill[season], new Color(60, 35, 20), dark * 0.85f);
                    data[y * Size + x] = new Color(col.R, col.G, col.B) * a; //premultiplied
                }
            }
            var tex = new Texture2D(gd, Size, Size);
            tex.SetData(data);
            Cache[key] = tex;
            return tex;
        }

        /// <summary>0 outside, 1 outline, 2 fill.</summary>
        private static int Coverage(int season, float x, float y, float line)
        {
            //line: the outline width (about 2.5 pixels whatever the size)
            float d; //signed distance (negative inside)
            switch (season)
            {
                case 0: //sun: a disc and eight rays
                    {
                        var r = MathF.Sqrt(x * x + y * y);
                        var disc = r - 0.42f;
                        var ang = MathF.Atan2(y, x);
                        var sector = MathF.Abs(MathF.IEEERemainder(ang, MathF.PI / 4)) * r; //distance to the nearest ray axis
                        var ray = Math.Max(sector - 0.07f, Math.Max(0.58f - r, r - 0.92f));
                        d = Math.Min(disc, ray);
                        break;
                    }
                case 1: //leaf: a pointed oval along the diagonal, and its stem
                    {
                        float u = (x - y) * 0.7071f, v = (x + y) * 0.7071f; //u along the leaf
                        var w = 0.42f * (1 - (u * u) / (0.8f * 0.8f));
                        var leaf = Math.Max(MathF.Abs(v) - w, MathF.Abs(u) - 0.8f);
                        var stem = Math.Max(MathF.Abs(v) - 0.05f, Math.Max(u - 0.98f, 0.7f - u));
                        d = Math.Min(leaf, stem);
                        break;
                    }
                case 2: //snowflake: six arms with small branches
                    {
                        d = 1;
                        for (int i = 0; i < 6; i++)
                        {
                            var a = i * MathF.PI / 3;
                            float ca = MathF.Cos(a), sa = MathF.Sin(a);
                            float u = x * ca + y * sa, v = -x * sa + y * ca;
                            var arm = Math.Max(MathF.Abs(v) - 0.08f, Math.Max(-u, u - 0.9f));
                            //branches at 60% of the arm
                            float bu = u - 0.55f;
                            var b1 = Math.Max(MathF.Abs((bu * 0.5f - v * 0.866f) ) - 0.07f, Math.Max(-(bu * 0.866f + v * 0.5f), (bu * 0.866f + v * 0.5f) - 0.3f));
                            var b2 = Math.Max(MathF.Abs((bu * 0.5f + v * 0.866f)) - 0.07f, Math.Max(-(bu * 0.866f - v * 0.5f), (bu * 0.866f - v * 0.5f) - 0.3f));
                            d = Math.Min(d, Math.Min(arm, Math.Min(b1, b2)));
                        }
                        d = Math.Min(d, MathF.Sqrt(x * x + y * y) - 0.16f);
                        break;
                    }
                default: //blossom: five round petals around a heart
                    {
                        d = 1;
                        for (int i = 0; i < 5; i++)
                        {
                            var a = i * MathF.PI * 2 / 5 - MathF.PI / 2;
                            float cx = MathF.Cos(a) * 0.5f, cy = MathF.Sin(a) * 0.5f;
                            d = Math.Min(d, MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - 0.36f);
                        }
                        var heart = MathF.Sqrt(x * x + y * y) - 0.2f;
                        if (heart < 0) return heart > -line ? 1 : 2; //the heart drawn as its own ring
                        break;
                    }
            }
            if (d > 0) return 0;
            return d > -line ? 1 : 2;
        }
    }
}
