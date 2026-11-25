using FSO.Client;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;

namespace SimiOS.Client.UI.Controls
{
    /// <summary>
    /// An icon button in the interface's style: the same rounded rectangle as the menu buttons (TSOLook), with the
    /// icon in white on it. It takes the old round phone-style button pictures (a dark glyph on a white disc) and
    /// keeps only their glyph, so the screens that used them (Create-a-Sim, family select) match the rest.
    /// </summary>
    public class UIThemedIconButton : UITwoStateButton
    {
        private static readonly Dictionary<Texture2D, Texture2D> Glyphs = new Dictionary<Texture2D, Texture2D>();
        private static Texture2D Blank;
        private Texture2D Glyph;
        private int FrameW, FrameH;
        /// <summary>The primary look (the action expected: accept, move in).</summary>
        public bool Primary;
        public bool Circular;

        public UIThemedIconButton(Texture2D picture, bool primary = false) : base(picture)
        {
            Primary = primary;
            SetIcon(picture);
        }

        /// <summary>Changes the icon (from another round button picture).</summary>
        public void SetIcon(Texture2D picture)
        {
            FrameW = picture.Width / 2;
            FrameH = picture.Height;
            Glyph = GlyphOf(picture);
            if (Blank == null || Blank.IsDisposed || Blank.Width != picture.Width || Blank.Height != picture.Height)
            {
                Blank = new Texture2D(GameFacade.GraphicsDevice, picture.Width, picture.Height);
                Blank.SetData(new Color[picture.Width * picture.Height]);
            }
            Texture = Blank; //(gives the button its size and click area; the look is drawn below)
        }

        /// <summary>The first frame's dark glyph as a white, anti-aliased shape; the light disc around it goes.</summary>
        public static Texture2D GlyphOf(Texture2D picture)
        {
            if (Glyphs.TryGetValue(picture, out var done) && !done.IsDisposed) return done;
            int fw = picture.Width / 2, h = picture.Height;
            var all = new Color[picture.Width * h];
            picture.GetData(all);
            var data = new Color[fw * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < fw; x++)
                {
                    var c = all[y * picture.Width + x];
                    if (c.A == 0) continue;
                    //premultiplied: the colour over its own alpha
                    float a = c.A / 255f;
                    float lum = (0.3f * c.R + 0.59f * c.G + 0.11f * c.B) / 255f / Math.Max(a, 0.01f);
                    float g = MathHelper.Clamp((0.62f - lum) / 0.3f, 0, 1) * a;
                    data[y * fw + x] = Color.White * g;
                }
            var tex = new Texture2D(GameFacade.GraphicsDevice, fw, h);
            tex.SetData(data);
            Glyphs[picture] = tex;
            return tex;
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            //a rounded square a little inside the old disc, so the layout around it stays the same
            var inset = FrameW * 0.08f;
            var size = new Vector2(FrameW - inset * 2, FrameH - inset * 2);
            var pressed = IsDown && Hovered;
            TSOLook.Button(this, batch, new Vector2(inset), size, Primary || Selected, Hovered, pressed, Disabled, Opacity,
                cornerRadius: Circular ? (int)(Math.Min(size.X, size.Y) / 2) : 12);
            var glyphScale = 0.62f;
            var gs = new Vector2(FrameW, FrameH) * glyphScale;
            DrawLocalTexture(batch, Glyph, null, (new Vector2(FrameW, FrameH) - gs) / 2 + new Vector2(0, pressed ? 1 : 0),
                new Vector2(glyphScale), Color.White * (Disabled ? 0.45f : 1f) * Opacity);
        }
    }
}
