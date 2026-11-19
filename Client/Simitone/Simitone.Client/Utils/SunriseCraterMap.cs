using FSO.Common;
using FSO.Common.Utils;
using FSO.Files;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// Sunrise Crater, The Sims Online's city, as a TS1 neighbourhood view.
    ///
    /// The city's maps (Content/Cities/city_0100: relief, colours, terrain types, roads) become a
    /// lit 3D terrain, drawn from above at an angle like the TS1 neighbourhoods (which are 3D
    /// renders too). The render is the neighbourhood's 800x600 background, so zooming on a house
    /// and the house panel work as on Simville. Houses go on flat land beside the roads, always
    /// at the same places.
    /// </summary>
    public static class SunriseCraterMap
    {
        public const int VIEW_W = 800, VIEW_H = 600, RENDER_SCALE = 3;
        private const int SIZE = 512;
        private const float HEIGHT_SCALE = 0.045f; //cells of height per elevation step

        private static Texture2D Cached;
        private static Dictionary<int, Vector2> CachedPositions;
        private static string CachedFor;

        private enum TerrainKind : byte { Outside, Grass, Sand, Rock, Snow, Water }

        /// <summary>The background (800x600 at twice the resolution) and where each house goes on it.</summary>
        public static Texture2D Get(GraphicsDevice gd, IList<int> houses, out Dictionary<int, Vector2> positions)
        {
            var key = string.Join(",", houses);
            if (Cached != null && !Cached.IsDisposed && CachedFor == key)
            {
                positions = CachedPositions;
                return Cached;
            }
            positions = new Dictionary<int, Vector2>();
            try
            {
                Cached?.Dispose();
                Cached = Render(gd, houses, positions);
                CachedPositions = positions;
                CachedFor = key;
                return Cached;
            }
            catch (Exception e)
            {
                Console.WriteLine("Sunrise Crater map: " + e);
                return null;
            }
        }

        private static Color[] Load(GraphicsDevice gd, string dir, string name)
        {
            using (var stream = File.OpenRead(Path.Combine(dir, name)))
            using (var tex = ImageLoader.FromStream(gd, stream))
            {
                var data = new Color[tex.Width * tex.Height];
                tex.GetData(data);
                if (tex.Width != SIZE || tex.Height != SIZE) throw new Exception(name + " is not " + SIZE + "x" + SIZE);
                return data;
            }
        }

        private static TerrainKind Kind(Color c)
        {
            if (c.R < 40 && c.G < 40 && c.B < 40) return TerrainKind.Outside;
            if (c.B > 200 && c.R < 80 && c.G < 80) return TerrainKind.Water;
            if (c.R > 200 && c.G > 200 && c.B > 200) return TerrainKind.Snow;
            if (c.R > 200 && c.G > 200) return TerrainKind.Sand;
            if (c.R > 200) return TerrainKind.Rock;
            return TerrainKind.Grass;
        }

        private static Texture2D Render(GraphicsDevice gd, IList<int> houses, Dictionary<int, Vector2> positions)
        {
            var dir = Path.Combine(FSOEnvironment.ContentDir, "Cities/city_0100");
            var elevation = Load(gd, dir, "elevation.png");
            var colours = Load(gd, dir, "vertexcolor.png");
            var types = Load(gd, dir, "terraintype.png");
            var roads = Load(gd, dir, "roadmap.png");

            var kind = new TerrainKind[SIZE * SIZE];
            var height = new float[SIZE * SIZE];
            var road = new bool[SIZE * SIZE];
            for (int i = 0; i < kind.Length; i++)
            {
                kind[i] = Kind(types[i]);
                height[i] = elevation[i].R * HEIGHT_SCALE;
                road[i] = (roads[i].R & 15) != 0; //bits 0-3: the road's connections
            }
            //the relief map is coarse: smooth it, so hills are not spikes
            for (int pass = 0; pass < 3; pass++)
            {
                var smooth = new float[height.Length];
                for (int y = 0; y < SIZE; y++)
                    for (int x = 0; x < SIZE; x++)
                    {
                        float sum = 0; int n = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int xx = x + dx, yy = y + dy;
                                if (xx < 0 || yy < 0 || xx >= SIZE || yy >= SIZE) continue;
                                sum += height[yy * SIZE + xx]; n++;
                            }
                        smooth[y * SIZE + x] = sum / n;
                    }
                height = smooth;
            }
            //water lies flat, a little under the shore
            for (int i = 0; i < kind.Length; i++)
                if (kind[i] == TerrainKind.Water || kind[i] == TerrainKind.Outside) height[i] = Math.Min(height[i], 0.3f);

            var lots = PlaceLots(kind, height, road, houses.Count);

            //vertex colours: the city's colour map, water and roads, lit by a low sun
            var light = Vector3.Normalize(new Vector3(-0.6f, 1.1f, -0.4f));
            var verts = new VertexPositionColor[SIZE * SIZE];
            for (int y = 0; y < SIZE; y++)
            {
                for (int x = 0; x < SIZE; x++)
                {
                    var i = y * SIZE + x;
                    var h = height[i];
                    var hx = height[y * SIZE + Math.Min(SIZE - 1, x + 1)] - height[y * SIZE + Math.Max(0, x - 1)];
                    var hy = height[Math.Min(SIZE - 1, y + 1) * SIZE + x] - height[Math.Max(0, y - 1) * SIZE + x];
                    var normal = Vector3.Normalize(new Vector3(-hx, 2f, -hy));
                    var shade = 0.55f + 0.45f * Math.Max(0, Vector3.Dot(normal, light));

                    var c = colours[i].ToVector3();
                    switch (kind[i])
                    {
                        case TerrainKind.Water:
                            c = Vector3.Lerp(c, new Vector3(0.12f, 0.42f, 0.72f), 0.55f);
                            shade = 1f;
                            break;
                        case TerrainKind.Outside:
                            c = new Vector3(0.05f, 0.22f, 0.38f); //open sea around the city
                            h = 0.3f;
                            shade = 1f;
                            break;
                    }
                    if (road[i] && kind[i] != TerrainKind.Water) c = Vector3.Lerp(c, new Vector3(0.42f, 0.42f, 0.44f), 0.6f); //(blended: a road is thinner than a map cell)
                    verts[i] = new VertexPositionColor(new Vector3(x, h, y), new Color(c * shade));
                }
            }
            //the lots: a lighter, flat lawn
            foreach (var lot in lots)
            {
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        var i = (lot.Y + dy) * SIZE + (lot.X + dx);
                        if (road[i]) continue;
                        verts[i].Color = new Color(new Vector3(0.45f, 0.68f, 0.30f));
                    }
            }

            var indices = new List<int>(SIZE * SIZE * 6);
            for (int y = 0; y < SIZE - 1; y++)
                for (int x = 0; x < SIZE - 1; x++)
                {
                    var i = y * SIZE + x;
                    indices.Add(i); indices.Add(i + 1); indices.Add(i + SIZE);
                    indices.Add(i + 1); indices.Add(i + SIZE + 1); indices.Add(i + SIZE);
                }

            //camera: looking down at 35°, turned so the city fills the picture best
            var land = new List<Vector3>();
            for (int y = 0; y < SIZE; y += 4)
                for (int x = 0; x < SIZE; x += 4)
                    if (kind[y * SIZE + x] != TerrainKind.Outside) land.Add(new Vector3(x, height[y * SIZE + x], y));
            Matrix best = Matrix.Identity;
            float bestFill = 0;
            foreach (var yaw in Enumerable.Range(0, 72).Select(a => a * 5f))
            {
                var view = View(yaw);
                float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
                foreach (var p in land)
                {
                    var v = Vector3.Transform(p, view);
                    minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X);
                    minY = Math.Min(minY, v.Y); maxY = Math.Max(maxY, v.Y);
                }
                var w = maxX - minX; var hgt = maxY - minY;
                var fill = Math.Min(VIEW_W / w, VIEW_H / hgt);
                if (fill > bestFill)
                {
                    bestFill = fill;
                    //a little margin: the picture must cover the screen when zoomed out
                    var cx = (minX + maxX) / 2; var cy = (minY + maxY) / 2;
                    var halfW = VIEW_W / fill / 2 * 0.92f; var halfH = VIEW_H / fill / 2 * 0.92f;
                    best = view * Matrix.CreateOrthographicOffCenter(cx - halfW, cx + halfW, cy - halfH, cy + halfH, -2000, 2000);
                }
            }

            var rt = new RenderTarget2D(gd, VIEW_W * RENDER_SCALE, VIEW_H * RENDER_SCALE, false, SurfaceFormat.Color, DepthFormat.Depth24, 4, RenderTargetUsage.PreserveContents);
            var oldTargets = gd.GetRenderTargets();
            var oldViewport = gd.Viewport;
            gd.SetRenderTarget(rt);
            gd.Clear(new Color(13, 56, 97));
            gd.DepthStencilState = DepthStencilState.Default;
            gd.RasterizerState = RasterizerState.CullNone;
            gd.BlendState = BlendState.Opaque;
            var effect = new BasicEffect(gd) { VertexColorEnabled = true, World = Matrix.Identity, View = Matrix.Identity, Projection = best };
            var idx = indices.ToArray();
            using (var vb = new VertexBuffer(gd, typeof(VertexPositionColor), verts.Length, BufferUsage.WriteOnly))
            using (var ib = new IndexBuffer(gd, IndexElementSize.ThirtyTwoBits, idx.Length, BufferUsage.WriteOnly))
            {
                vb.SetData(verts);
                ib.SetData(idx);
                gd.SetVertexBuffer(vb);
                gd.Indices = ib;
                foreach (var pass in effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    gd.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, idx.Length / 3);
                }
            }
            effect.Dispose();
            gd.SetRenderTargets(oldTargets);
            gd.Viewport = oldViewport;
            gd.DepthStencilState = DepthStencilState.None;
            gd.RasterizerState = RasterizerState.CullNone;
            gd.BlendState = BlendState.AlphaBlend;

            //where the houses stand, in the 800x600 picture
            for (int n = 0; n < houses.Count && n < lots.Count; n++)
            {
                var lot = lots[n];
                var p = Vector3.Transform(new Vector3(lot.X, height[lot.Y * SIZE + lot.X], lot.Y), best);
                positions[houses[n]] = new Vector2((p.X + 1) / 2 * VIEW_W, (1 - p.Y) / 2 * VIEW_H);
            }
            return rt;
        }

        private static Matrix View(float yawDegrees)
        {
            var target = new Vector3(SIZE / 2f, 0, SIZE / 2f);
            var yaw = MathHelper.ToRadians(yawDegrees);
            var pitch = MathHelper.ToRadians(35);
            var dir = new Vector3((float)(Math.Cos(pitch) * Math.Sin(yaw)), (float)Math.Sin(pitch), (float)(Math.Cos(pitch) * Math.Cos(yaw)));
            return Matrix.CreateLookAt(target + dir * 1000, target, Vector3.Up);
        }

        /// <summary>
        /// Flat land (grass or sand) next to a road, away from water, spread over the city: the
        /// same places every time (no randomness).
        /// </summary>
        private static List<Point> PlaceLots(TerrainKind[] kind, float[] height, bool[] road, int count)
        {
            var candidates = new List<Point>();
            for (int y = 6; y < SIZE - 6; y += 2)
            {
                for (int x = 6; x < SIZE - 6; x += 2)
                {
                    var i = y * SIZE + x;
                    if (road[i] || (kind[i] != TerrainKind.Grass && kind[i] != TerrainKind.Sand)) continue;
                    bool ok = true, nearRoad = false;
                    float min = float.MaxValue, max = float.MinValue;
                    for (int dy = -3; dy <= 3 && ok; dy++)
                        for (int dx = -3; dx <= 3; dx++)
                        {
                            var j = (y + dy) * SIZE + (x + dx);
                            var k = kind[j];
                            if (k == TerrainKind.Water || k == TerrainKind.Outside) { ok = false; break; }
                            if (Math.Abs(dx) <= 2 && Math.Abs(dy) <= 2)
                            {
                                if (road[j]) { ok = false; break; }
                                min = Math.Min(min, height[j]); max = Math.Max(max, height[j]);
                            }
                            else if (road[j]) nearRoad = true;
                        }
                    if (ok && nearRoad && max - min < 1.2f) candidates.Add(new Point(x, y));
                }
            }
            //spread them out: each new lot is the candidate farthest from the lots already placed
            var result = new List<Point>();
            if (candidates.Count == 0) return result;
            var centre = new Vector2(SIZE / 2f);
            result.Add(candidates.OrderBy(p => Vector2.DistanceSquared(new Vector2(p.X, p.Y), centre)).First());
            var nearest = candidates.Select(p => Dist2(p, result[0])).ToArray();
            while (result.Count < count)
            {
                var bestIndex = -1;
                var bestDist = 0;
                for (int c = 0; c < candidates.Count; c++)
                    if (nearest[c] > bestDist) { bestDist = nearest[c]; bestIndex = c; }
                if (bestIndex < 0 || bestDist < 36) break; //no room left
                var lot = candidates[bestIndex];
                result.Add(lot);
                for (int c = 0; c < candidates.Count; c++) nearest[c] = Math.Min(nearest[c], Dist2(candidates[c], lot));
            }
            return result;
        }

        private static int Dist2(Point a, Point b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
    }
}
