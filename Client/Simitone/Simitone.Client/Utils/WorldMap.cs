using FSO.Content;
using FSO.Files.Formats.IFF.Chunks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// SimiOS "Create a World": a neighbourhood of the player's own. The land is generated from a
    /// seed (procedural generation: relief, sea, lakes, beaches, rocks, forests), the roads are
    /// drawn by hand and the lots placed anywhere on the land. The world is rendered in 3D from
    /// above at an angle, like the game's neighbourhoods, into the 800x600 neighbourhood picture.
    /// Kept as SimiOSWorld.json in the save's folder.
    /// </summary>
    public class WorldMap
    {
        public const int SIZE = 160;
        public const int VIEW_W = 800, VIEW_H = 600, RENDER_SCALE = 3;
        public const int LOT_HALF = 5; //lots are 11x11 cells
        public const int LOT_SPACING = 16;
        public const string FILE = "SimiOSWorld.json";

        public enum Kind : byte { Sea, Water, Sand, Grass, Rock }

        public class Lot { public int House { get; set; } public int X { get; set; } public int Y { get; set; } }

        public string Name { get; set; } = "";
        public int Seed { get; set; }
        public float WaterLevel { get; set; } = 0.36f;
        public string Roads { get; set; } = ""; //SIZE*SIZE bits, base64
        public List<Lot> Lots { get; set; } = new List<Lot>();

        //generated from the seed (not saved)
        [System.Text.Json.Serialization.JsonIgnore] public float[] Height;
        [System.Text.Json.Serialization.JsonIgnore] public Kind[] Kinds;
        [System.Text.Json.Serialization.JsonIgnore] public Vector3[] Colours;
        [System.Text.Json.Serialization.JsonIgnore] public bool[] Trees;
        [System.Text.Json.Serialization.JsonIgnore] public bool[] Road = new bool[SIZE * SIZE];

        /// <summary>The houses' pictures on a world map are drawn smaller than on the game's maps (the lots are closer).</summary>
        public const float HOUSE_SCALE = 3.4f;

        public static WorldMap New(int seed)
        {
            var w = new WorldMap { Seed = seed };
            w.Generate();
            return w;
        }

        #region generation
        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        private static float Noise(float x, float y, int seed)
        {
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            var a = Hash(x0, y0, seed); var b = Hash(x0 + 1, y0, seed);
            var c = Hash(x0, y0 + 1, seed); var d = Hash(x0 + 1, y0 + 1, seed);
            return MathHelper.Lerp(MathHelper.Lerp(a, b, fx), MathHelper.Lerp(c, d, fx), fy);
        }

        private static float Fbm(float x, float y, int seed, int octaves)
        {
            float sum = 0, amp = 0.5f, total = 0;
            for (int o = 0; o < octaves; o++)
            {
                sum += Noise(x, y, seed + o * 101) * amp;
                total += amp;
                x *= 2.03f; y *= 2.03f; amp *= 0.5f;
            }
            return sum / total;
        }

        /// <summary>The land from the seed: an island with hills, lakes, beaches and woods.</summary>
        public void Generate()
        {
            Height = new float[SIZE * SIZE];
            Kinds = new Kind[SIZE * SIZE];
            Colours = new Vector3[SIZE * SIZE];
            Trees = new bool[SIZE * SIZE];
            var rand = new Random(Seed);
            var offX = rand.Next(1000); var offY = rand.Next(1000);
            for (int y = 0; y < SIZE; y++)
                for (int x = 0; x < SIZE; x++)
                {
                    float nx = x / (float)SIZE, ny = y / (float)SIZE;
                    var h = Fbm(nx * 4 + offX, ny * 4 + offY, Seed, 5);
                    //an island: lower towards the edges
                    var dx = nx * 2 - 1; var dy = ny * 2 - 1;
                    var d = (float)Math.Sqrt(dx * dx + dy * dy) / 1.25f;
                    h = h * 0.9f + 0.32f - d * d * 0.75f;
                    Height[y * SIZE + x] = MathHelper.Clamp(h, 0, 1);
                }
            Classify();
        }

        /// <summary>Kinds, colours and trees from the heights and the water level.</summary>
        public void Classify()
        {
            for (int y = 0; y < SIZE; y++)
                for (int x = 0; x < SIZE; x++)
                {
                    var i = y * SIZE + x;
                    var h = Height[i];
                    var edge = x == 0 || y == 0 || x == SIZE - 1 || y == SIZE - 1;
                    var slope = Math.Abs(H(x + 1, y) - H(x - 1, y)) + Math.Abs(H(x, y + 1) - H(x, y - 1));
                    Kind k;
                    if (h < WaterLevel) k = (h < WaterLevel - 0.12f || edge) ? Kind.Sea : Kind.Water;
                    else if (h < WaterLevel + 0.025f) k = Kind.Sand;
                    else if (h > 0.8f || slope > 0.09f) k = Kind.Rock;
                    else k = Kind.Grass;
                    Kinds[i] = k;
                    var v = Noise(x * 0.18f, y * 0.18f, Seed + 7);
                    switch (k)
                    {
                        case Kind.Grass: Colours[i] = Vector3.Lerp(new Vector3(0.24f, 0.42f, 0.13f), new Vector3(0.34f, 0.52f, 0.18f), v); break;
                        case Kind.Sand: Colours[i] = new Vector3(0.86f, 0.79f, 0.56f); break;
                        case Kind.Rock: Colours[i] = Vector3.Lerp(new Vector3(0.45f, 0.43f, 0.39f), new Vector3(0.58f, 0.55f, 0.50f), v); break;
                        case Kind.Water: Colours[i] = new Vector3(0.16f, 0.45f, 0.72f); break;
                        default: Colours[i] = new Vector3(0.09f, 0.30f, 0.55f); break;
                    }
                    //woods on the grass, in patches
                    var forest = Fbm(x * 0.06f + 50, y * 0.06f + 50, Seed + 13, 3);
                    Trees[i] = k == Kind.Grass && forest > 0.56f && Hash(x, y, Seed + 3) > 0.55f && (x + y) % 2 == 0;
                }
        }

        private float H(int x, int y) => Height[Math.Clamp(y, 0, SIZE - 1) * SIZE + Math.Clamp(x, 0, SIZE - 1)];

        public bool IsLand(int x, int y)
        {
            if (x < 0 || y < 0 || x >= SIZE || y >= SIZE) return false;
            var k = Kinds[y * SIZE + x];
            return k == Kind.Grass || k == Kind.Sand || k == Kind.Rock;
        }

        /// <summary>A lot fits here: on land (no water in its square), away from the other lots.</summary>
        public bool CanPlaceLot(int x, int y)
        {
            for (int dy = -LOT_HALF; dy <= LOT_HALF; dy++)
                for (int dx = -LOT_HALF; dx <= LOT_HALF; dx++)
                    if (!IsLand(x + dx, y + dy)) return false;
            return Lots.All(l => Math.Max(Math.Abs(l.X - x), Math.Abs(l.Y - y)) >= LOT_SPACING);
        }

        public bool InLot(int x, int y) => Lots.Any(l => Math.Abs(l.X - x) <= LOT_HALF && Math.Abs(l.Y - y) <= LOT_HALF);
        #endregion

        #region houses
        /// <summary>The main neighbourhood's lot numbers, in the game's order: the lots a world can have.</summary>
        public static List<int> AvailableHouses()
        {
            var result = new List<int>();
            var str = Content.Get().Neighborhood.LotLocations?.Get<STR>(4);
            for (int i = 0; str != null && i < str.Length; i++)
            {
                var t = str.GetString(i, STRLangCode.EnglishUS);
                if (string.IsNullOrWhiteSpace(t)) t = str.GetString(i);
                var parts = t.Split(',');
                if (parts.Length >= 3 && int.TryParse(parts[0].Trim(), out var h) && h != 99 && !result.Contains(h)) result.Add(h);
            }
            return result;
        }

        public int NextHouse()
        {
            var used = Lots.Select(l => l.House).ToHashSet();
            return AvailableHouses().FirstOrDefault(h => !used.Contains(h));
        }
        #endregion

        #region saving
        public void Save(string path)
        {
            var bits = new byte[(SIZE * SIZE + 7) / 8];
            for (int i = 0; i < Road.Length; i++) if (Road[i]) bits[i >> 3] |= (byte)(1 << (i & 7));
            Roads = Convert.ToBase64String(bits);
            File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }

        public static WorldMap Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var w = JsonSerializer.Deserialize<WorldMap>(File.ReadAllText(path));
                if (w == null) return null;
                w.Road = new bool[SIZE * SIZE];
                if (!string.IsNullOrEmpty(w.Roads))
                {
                    var bits = Convert.FromBase64String(w.Roads);
                    for (int i = 0; i < w.Road.Length && (i >> 3) < bits.Length; i++) w.Road[i] = (bits[i >> 3] & (1 << (i & 7))) != 0;
                }
                w.Generate();
                return w;
            }
            catch (Exception e) { Console.WriteLine("world map: " + e.Message); return null; }
        }

        /// <summary>The world of the save being played, if it is a created world.</summary>
        public static WorldMap Current()
        {
            var path = Path.Combine(SaveManager.CurrentPath, FILE);
            if (CurrentCache != null && CurrentCachePath == path && File.GetLastWriteTimeUtc(path) == CurrentCacheTime) return CurrentCache;
            CurrentCache = Load(path);
            CurrentCachePath = path;
            CurrentCacheTime = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            return CurrentCache;
        }
        private static WorldMap CurrentCache;
        private static string CurrentCachePath;
        private static DateTime CurrentCacheTime;
        #endregion

        #region pictures
        /// <summary>The map seen from straight above, one pixel per cell (the editor).</summary>
        public Color[] TopDown()
        {
            var data = new Color[SIZE * SIZE];
            var light = Vector3.Normalize(new Vector3(-0.6f, 1.1f, -0.4f));
            for (int y = 0; y < SIZE; y++)
                for (int x = 0; x < SIZE; x++)
                {
                    var i = y * SIZE + x;
                    var c = Colours[i];
                    if (Kinds[i] != Kind.Sea && Kinds[i] != Kind.Water)
                    {
                        var n = Vector3.Normalize(new Vector3(-(H(x + 1, y) - H(x - 1, y)) * 30, 2f, -(H(x, y + 1) - H(x, y - 1)) * 30));
                        c *= 0.6f + 0.45f * Math.Max(0, Vector3.Dot(n, light));
                        if (Trees[i]) c = new Vector3(0.12f, 0.30f, 0.12f);
                    }
                    if (Road[i]) c = new Vector3(0.40f, 0.40f, 0.42f);
                    data[i] = new Color(c);
                }
            foreach (var lot in Lots)
                for (int dy = -LOT_HALF; dy <= LOT_HALF; dy++)
                    for (int dx = -LOT_HALF; dx <= LOT_HALF; dx++)
                    {
                        int x = lot.X + dx, y = lot.Y + dy;
                        if (x < 0 || y < 0 || x >= SIZE || y >= SIZE) continue;
                        var border = Math.Abs(dx) == LOT_HALF || Math.Abs(dy) == LOT_HALF;
                        data[y * SIZE + x] = border ? new Color(240, 240, 230) : new Color(120, 190, 90);
                    }
            return data;
        }

        private static Texture2D Cached;
        private static Dictionary<int, Vector2> CachedPositions;
        private static string CachedKey;

        /// <summary>The neighbourhood picture (800x600, rendered larger) and where each lot's house stands on it.</summary>
        public Texture2D Render(GraphicsDevice gd, out Dictionary<int, Vector2> positions)
        {
            var bits = new byte[(SIZE * SIZE + 7) / 8];
            for (int i = 0; i < Road.Length; i++) if (Road[i]) bits[i >> 3] |= (byte)(1 << (i & 7));
            var key = Seed + "/" + WaterLevel + "/" + Convert.ToBase64String(bits) + "/" + string.Join(";", Lots.Select(l => l.House + "," + l.X + "," + l.Y));
            if (Cached != null && !Cached.IsDisposed && CachedKey == key) { positions = CachedPositions; return Cached; }
            positions = new Dictionary<int, Vector2>();
            try
            {
                Cached?.Dispose();
                Cached = DoRender(gd, positions);
                CachedPositions = positions;
                CachedKey = key;
                return Cached;
            }
            catch (Exception e) { Console.WriteLine("world render: " + e); positions = new Dictionary<int, Vector2>(); return null; }
        }

        private Texture2D DoRender(GraphicsDevice gd, Dictionary<int, Vector2> positions)
        {
            const float RELIEF = 22f;
            var height = new float[SIZE * SIZE];
            for (int i = 0; i < height.Length; i++) height[i] = Math.Max(Height[i], WaterLevel - 0.004f) * RELIEF;
            //roads and lots lie flat: their ground is smoothed out
            for (int pass = 0; pass < 2; pass++)
            {
                var copy = (float[])height.Clone();
                for (int y = 1; y < SIZE - 1; y++)
                    for (int x = 1; x < SIZE - 1; x++)
                    {
                        var i = y * SIZE + x;
                        if (!Road[i]) continue;
                        float s = 0; for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) s += copy[i + dy * SIZE + dx];
                        height[i] = s / 9;
                    }
            }
            foreach (var lot in Lots)
            {
                var h = height[lot.Y * SIZE + lot.X];
                for (int dy = -LOT_HALF - 1; dy <= LOT_HALF + 1; dy++)
                    for (int dx = -LOT_HALF - 1; dx <= LOT_HALF + 1; dx++)
                    {
                        int x = lot.X + dx, y = lot.Y + dy;
                        if (x >= 0 && y >= 0 && x < SIZE && y < SIZE) height[y * SIZE + x] = h;
                    }
            }

            var light = Vector3.Normalize(new Vector3(-0.6f, 1.1f, -0.4f));
            const float CELL = 4f; //world units per cell
            var verts = new List<VertexPositionColor>(SIZE * SIZE + 20000);
            for (int y = 0; y < SIZE; y++)
                for (int x = 0; x < SIZE; x++)
                {
                    var i = y * SIZE + x;
                    var hx = height[y * SIZE + Math.Min(SIZE - 1, x + 1)] - height[y * SIZE + Math.Max(0, x - 1)];
                    var hy = height[Math.Min(SIZE - 1, y + 1) * SIZE + x] - height[Math.Max(0, y - 1) * SIZE + x];
                    var normal = Vector3.Normalize(new Vector3(-hx, 2f * CELL, -hy));
                    var shade = 0.55f + 0.5f * Math.Max(0, Vector3.Dot(normal, light));
                    var c = Colours[i];
                    if (Kinds[i] == Kind.Sea || Kinds[i] == Kind.Water) shade = 1;
                    if (Road[i]) c = new Vector3(0.38f, 0.38f, 0.40f);
                    verts.Add(new VertexPositionColor(new Vector3(x * CELL, height[i], y * CELL), new Color(c * shade)));
                }
            foreach (var lot in Lots)
                for (int dy = -LOT_HALF; dy <= LOT_HALF; dy++)
                    for (int dx = -LOT_HALF; dx <= LOT_HALF; dx++)
                    {
                        int x = lot.X + dx, y = lot.Y + dy;
                        if (x < 0 || y < 0 || x >= SIZE || y >= SIZE) continue;
                        var v = verts[y * SIZE + x];
                        var border = Math.Abs(dx) == LOT_HALF || Math.Abs(dy) == LOT_HALF;
                        v.Color = border ? new Color(0.50f, 0.50f, 0.46f) : new Color(0.30f, 0.50f, 0.18f);
                        verts[y * SIZE + x] = v;
                    }
            var indices = new List<int>(SIZE * SIZE * 6 + 40000);
            for (int y = 0; y < SIZE - 1; y++)
                for (int x = 0; x < SIZE - 1; x++)
                {
                    var i = y * SIZE + x;
                    indices.Add(i); indices.Add(i + 1); indices.Add(i + SIZE);
                    indices.Add(i + 1); indices.Add(i + SIZE + 1); indices.Add(i + SIZE);
                }
            //trees: little cones, a bit jittered, kept off roads and lots
            var rand = new Random(Seed + 99);
            for (int y = 1; y < SIZE - 1; y++)
                for (int x = 1; x < SIZE - 1; x++)
                {
                    var i = y * SIZE + x;
                    if (!Trees[i] || Road[i] || InLot(x, y)) continue;
                    var basePos = new Vector3((x + (float)rand.NextDouble() - 0.5f) * CELL, height[i], (y + (float)rand.NextDouble() - 0.5f) * CELL);
                    var tall = 6f + (float)rand.NextDouble() * 4f; var r = 2.2f + (float)rand.NextDouble();
                    var tip = verts.Count;
                    var green = new Vector3(0.10f, 0.30f + (float)rand.NextDouble() * 0.08f, 0.11f);
                    verts.Add(new VertexPositionColor(basePos + new Vector3(0, tall + 2, 0), new Color(green * 1.25f)));
                    for (int s = 0; s < 6; s++)
                    {
                        var a = s * MathHelper.TwoPi / 6;
                        var p = basePos + new Vector3((float)Math.Cos(a) * r, 2, (float)Math.Sin(a) * r);
                        var lit = 0.55f + 0.45f * Math.Max(0, Vector3.Dot(Vector3.Normalize(new Vector3((float)Math.Cos(a), 0.6f, (float)Math.Sin(a))), light));
                        verts.Add(new VertexPositionColor(p, new Color(green * lit)));
                    }
                    for (int s = 0; s < 6; s++) { indices.Add(tip); indices.Add(tip + 1 + s); indices.Add(tip + 1 + (s + 1) % 6); }
                }

            //camera: 45° round, 35° down, the whole island in the picture
            var target = new Vector3(SIZE * CELL / 2f, 0, SIZE * CELL / 2f);
            var yaw = MathHelper.ToRadians(45); var pitch = MathHelper.ToRadians(35);
            var dir = new Vector3((float)(Math.Cos(pitch) * Math.Sin(yaw)), (float)Math.Sin(pitch), (float)(Math.Cos(pitch) * Math.Cos(yaw)));
            var view = Matrix.CreateLookAt(target + dir * 2000, target, Vector3.Up);
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int y = 0; y < SIZE; y += 4)
                for (int x = 0; x < SIZE; x += 4)
                {
                    var i = y * SIZE + x;
                    if (Kinds[i] == Kind.Sea) continue;
                    var v = Vector3.Transform(new Vector3(x * CELL, height[i], y * CELL), view);
                    minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X); minY = Math.Min(minY, v.Y); maxY = Math.Max(maxY, v.Y);
                }
            if (minX > maxX) { minX = -400; maxX = 400; minY = -300; maxY = 300; }
            var fill = Math.Min(VIEW_W / (maxX - minX), VIEW_H / (maxY - minY)) * 0.9f;
            var cx = (minX + maxX) / 2; var cy = (minY + maxY) / 2;
            var halfW = VIEW_W / fill / 2; var halfH = VIEW_H / fill / 2;
            var proj = view * Matrix.CreateOrthographicOffCenter(cx - halfW, cx + halfW, cy - halfH, cy + halfH, -4000, 4000);

            var rt = new RenderTarget2D(gd, VIEW_W * RENDER_SCALE, VIEW_H * RENDER_SCALE, false, SurfaceFormat.Color, DepthFormat.Depth24, 4, RenderTargetUsage.PreserveContents);
            var oldTargets = gd.GetRenderTargets();
            var oldViewport = gd.Viewport;
            gd.SetRenderTarget(rt);
            gd.Clear(new Color(23, 77, 140));
            gd.DepthStencilState = DepthStencilState.Default;
            gd.RasterizerState = RasterizerState.CullNone;
            gd.BlendState = BlendState.Opaque;
            var effect = new BasicEffect(gd) { VertexColorEnabled = true, World = Matrix.Identity, View = Matrix.Identity, Projection = proj };
            var va = verts.ToArray(); var ia = indices.ToArray();
            using (var vb = new VertexBuffer(gd, typeof(VertexPositionColor), va.Length, BufferUsage.WriteOnly))
            using (var ib = new IndexBuffer(gd, IndexElementSize.ThirtyTwoBits, ia.Length, BufferUsage.WriteOnly))
            {
                vb.SetData(va); ib.SetData(ia);
                gd.SetVertexBuffer(vb); gd.Indices = ib;
                foreach (var pass in effect.CurrentTechnique.Passes) { pass.Apply(); gd.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, ia.Length / 3); }
            }
            effect.Dispose();
            gd.SetRenderTargets(oldTargets);
            gd.Viewport = oldViewport;
            gd.DepthStencilState = DepthStencilState.None;
            gd.BlendState = BlendState.AlphaBlend;

            foreach (var lot in Lots)
            {
                var p = Vector3.Transform(new Vector3(lot.X * CELL, height[lot.Y * SIZE + lot.X], lot.Y * CELL), proj);
                positions[lot.House] = new Vector2((p.X + 1) / 2 * VIEW_W, (1 - p.Y) / 2 * VIEW_H);
            }
            return rt;
        }
        #endregion
    }
}
