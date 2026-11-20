using FSO.LotView.Model;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FSO.LotView.Components
{
    /// <summary>
    /// SimiOS: what lies around the lot in 3D, so it no longer floats in the void: a wide lawn (under the lot
    /// too) that fades out with distance.
    /// </summary>
    public class Surroundings3D : IDisposable
    {
        private VertexPositionColor[] Verts;
        private BasicEffect Effect;
        private int BuiltFor = -1;

        /// <summary>How far the surroundings reach, in lot widths, and where they start fading.</summary>
        private const float REACH = 3f, FADE_FROM = 0.45f;

        public void Draw(GraphicsDevice gd, WorldState world, Blueprint bp, Matrix worldMat, Color grass)
        {
            var key = bp.Width * 1000 + bp.Height + (int)grass.PackedValue;
            if (Verts == null || BuiltFor != key) { Build(gd, bp, grass); BuiltFor = key; }
            if (Verts == null || Verts.Length == 0) return;
            if (Effect == null) Effect = new BasicEffect(gd) { VertexColorEnabled = true, LightingEnabled = false, TextureEnabled = false };
            Effect.World = worldMat * Matrix.CreateTranslation(0, -0.01f, 0); //just under the lot's own ground (no flicker)
            Effect.View = world.View;
            Effect.Projection = world.Projection;
            Effect.DiffuseColor = world.OutsideColor.ToVector3(); //the time of day's light
            var blend = gd.BlendState;
            gd.BlendState = BlendState.NonPremultiplied;
            foreach (var pass in Effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                gd.DrawUserPrimitives(PrimitiveType.TriangleList, Verts, 0, Verts.Length / 3);
            }
            gd.BlendState = blend;
        }

        private void Build(GraphicsDevice gd, Blueprint bp, Color grass)
        {
            int w = bp.Width, h = bp.Height;
            float reach = Math.Max(w, h) * REACH;
            var verts = new List<VertexPositionColor>();
            Func<float, float, float> alphaAt = (x, y) =>
            {
                //distance outside the lot, in tiles
                var dx = Math.Max(0, Math.Max(-x, x - w));
                var dy = Math.Max(0, Math.Max(-y, y - h));
                var d = (float)Math.Sqrt(dx * dx + dy * dy) / reach;
                return MathHelper.Clamp(1 - (d - FADE_FROM) / (1 - FADE_FROM), 0, 1);
            };
            Action<float, float, float, float, Color> quad = (x0, y0, x1, y1, col) =>
            {
                var c = new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) }
                    .Select(p => new VertexPositionColor(new Vector3(WorldSpace.GetWorldFromTile(p.X), 0, WorldSpace.GetWorldFromTile(p.Y)),
                        new Color(col.R, col.G, col.B, (byte)(255 * alphaAt(p.X, p.Y))))).ToArray();
                verts.Add(c[0]); verts.Add(c[1]); verts.Add(c[2]);
                verts.Add(c[0]); verts.Add(c[2]); verts.Add(c[3]);
            };

            //the lawn, in cells, around the lot and under it too: the lot's ground fades out near its edges, and
            //the void used to show through there (a blue band). The street is not carried on past the lot any more
            //(its strips looked broken from afar).
            float step = 8;
            for (float y = -reach; y < h + reach; y += step)
                for (float x = -reach; x < w + reach; x += step)
                    quad(x, y, x + step, y + step, grass);
            Verts = verts.ToArray();
        }

        private static void Strip(Action<float, float, float, float, Color> quad, bool alongX, int line, float a, float b, Color col)
        {
            if (alongX) quad(a, line, b, line + 1, col);
            else quad(line, a, line + 1, b, col);
        }

        /// <summary>The floor most of this row (or column) has, if nearly all of it does; 0 otherwise.</summary>
        private static ushort CommonFloor(Blueprint bp, bool alongX, int line)
        {
            int len = alongX ? bp.Width : bp.Height;
            var counts = new Dictionary<ushort, int>();
            int total = 0;
            for (int i = 1; i < len - 1; i++)
            {
                var f = alongX ? bp.GetFloor((short)i, (short)line, 1) : bp.GetFloor((short)line, (short)i, 1);
                total++;
                if (f.Pattern == 0 || f.Pattern >= 65520) continue; //grass, pools
                counts.TryGetValue(f.Pattern, out var n);
                counts[f.Pattern] = n + 1;
            }
            if (counts.Count == 0) return 0;
            var best = counts.OrderByDescending(x => x.Value).First();
            return (best.Value >= total * 0.9f) ? best.Key : (ushort)0;
        }

        private static Dictionary<ushort, Color?> Colors = new Dictionary<ushort, Color?>();
        private static Color? FloorColor(GraphicsDevice gd, ushort pattern)
        {
            if (Colors.TryGetValue(pattern, out var known)) return known;
            Color? result = null;
            try
            {
                var tex = Content.Content.Get().WorldFloors.GetFloorThumb(pattern, gd);
                if (tex != null)
                {
                    var data = new Color[tex.Width * tex.Height];
                    tex.GetData(data);
                    long r = 0, g = 0, b = 0, n = 0;
                    foreach (var c in data)
                    {
                        if (c.A < 128) continue;
                        r += c.R; g += c.G; b += c.B; n++;
                    }
                    if (n > 0) result = new Color((int)(r / n), (int)(g / n), (int)(b / n));
                    tex.Dispose();
                }
            }
            catch (Exception) { }
            Colors[pattern] = result;
            return result;
        }

        public void Dispose()
        {
            Effect?.Dispose();
        }
    }
}
