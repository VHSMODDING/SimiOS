using FSO.Content.Codecs;
using FSO.Content.Framework;
using FSO.Content.Model;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.IO;
using System.Text.RegularExpressions;

namespace FSO.Content.TS1
{
    public class CustomUIProvider : FileProvider<ITextureRef>
    {
        /// <summary>
        /// SimiOS: the interface's greens turn blue-green. Hues between yellow-green and cyan are
        /// turned this many degrees towards blue when the pictures are loaded (0: unchanged).
        /// </summary>
        public static float HueShift = 32;

        public CustomUIProvider(Content contentManager)
            : base(contentManager, new TintedTextureCodec(), new Regex("uigraphics/.*\\.png"))
        {
            UseContent = true;
        }
    }

    public class TintedTextureCodec : TextureCodec
    {
        public override object GenDecode(Stream stream)
        {
            byte[] data = new byte[stream.Length];
            stream.Read(data, 0, data.Length);
            return new TintedTextureRef(data);
        }
    }

    public class TintedTextureRef : InMemoryTextureRef
    {
        public TintedTextureRef(byte[] data) : base(data) { }

        protected override Texture2D Process(GraphicsDevice device, Stream stream)
        {
            var texture = base.Process(device, stream);
            var shift = CustomUIProvider.HueShift;
            if (shift == 0 || texture == null || texture.Format != SurfaceFormat.Color) return texture;
            var pixels = new Color[texture.Width * texture.Height];
            texture.GetData(pixels);
            var changed = false;
            for (int i = 0; i < pixels.Length; i++)
            {
                var c = pixels[i];
                if (c.A == 0) continue;
                var shifted = Shift(c, shift);
                if (shifted != c) { pixels[i] = shifted; changed = true; }
            }
            if (changed) texture.SetData(pixels);
            return texture;
        }

        /// <summary>Greens (hue 60-175°) towards blue, fading out at the ends of that range.</summary>
        public static Color Shift(Color c, float shift)
        {
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            float delta = max - min;
            if (max <= 0 || delta / max < 0.12f) return c; //greys stay grey
            float h;
            if (max == r) h = 60 * (((g - b) / delta) % 6);
            else if (max == g) h = 60 * (((b - r) / delta) + 2);
            else h = 60 * (((r - g) / delta) + 4);
            if (h < 0) h += 360;
            if (h < 60 || h > 175) return c;
            var weight = h < 80 ? (h - 60) / 20 : (h > 160 ? (175 - h) / 15 : 1);
            h += shift * weight;
            //back to RGB, same saturation and value
            float s = delta / max, v = max;
            float cc = v * s, x = cc * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - cc;
            float nr, ng, nb;
            if (h < 60) { nr = cc; ng = x; nb = 0; }
            else if (h < 120) { nr = x; ng = cc; nb = 0; }
            else if (h < 180) { nr = 0; ng = cc; nb = x; }
            else if (h < 240) { nr = 0; ng = x; nb = cc; }
            else if (h < 300) { nr = x; ng = 0; nb = cc; }
            else { nr = cc; ng = 0; nb = x; }
            return new Color((byte)Math.Round((nr + m) * 255), (byte)Math.Round((ng + m) * 255), (byte)Math.Round((nb + m) * 255), c.A);
        }
    }
}
