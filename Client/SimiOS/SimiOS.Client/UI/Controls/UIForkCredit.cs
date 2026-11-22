using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using FSO.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.Utils;
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace SimiOS.Client.UI.Controls
{
    /// <summary>
    /// The start menu's bottom left corner (the update button is in the other one): Simitone's icon and "SimiOS is a
    /// fork of Simitone"; a click opens Simitone's page on GitHub.
    /// </summary>
    public class UIForkCredit : UIContainer
    {
        public const string URL = "https://github.com/riperiperi/Simitone";
        public const int ICON = 56;
        private Texture2D Icon;
        private UILabel Label;
        private bool Hovered;

        public UIForkCredit()
        {
            try { Icon = Glyph(Content.Get().CustomUI.Get("simitone_icon.png").Get(GameFacade.GraphicsDevice)); } catch { }
            Label = new UILabel();
            Label.CaptionStyle = Label.CaptionStyle.Clone();
            Label.CaptionStyle.Size = 17;
            Label.CaptionStyle.Color = Color.White;
            Label.CaptionStyle.Shadow = true;
            Label.Caption = Lang.Pick("SimiOS is a fork of Simitone", "SimiOS est un fork de Simitone", "SimiOS ist ein Fork von Simitone",
                "SimiOS es un fork de Simitone", "SimiOS è un fork di Simitone", "SimiOS is een fork van Simitone", "SimiOS é um fork do Simitone",
                "SimiOS är en fork av Simitone");
            Label.Alignment = TextAlignment.Left | TextAlignment.Middle;
            Label.Position = new Vector2(ICON + 12, 0);
            Label.Size = new Vector2(380, ICON);
            Add(Label);
            Tooltip = URL;
            ListenForMouse(new Rectangle(0, 0, ICON + 12 + 330, ICON), OnMouse);
        }

        private static Texture2D GlyphCache;
        /// <summary>
        /// Simitone's sign alone (its note and sharp), in white: the icon's coloured strokes, without its white tile and
        /// pale blue rim, so it sits on a button in the theme's colours like the update button.
        /// </summary>
        private static Texture2D Glyph(Texture2D icon)
        {
            if (GlyphCache != null && !GlyphCache.IsDisposed) return GlyphCache;
            var w = icon.Width; var h = icon.Height;
            var px = new Color[w * h];
            icon.GetData(px);
            var outPx = new Color[w * h];
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
                //strokes: strongly coloured (the tile is white, its rim pale blue)
                float a = MathHelper.Clamp((max - min - 70) / 50f, 0, 1) * (c.A / 255f)
                    * MathHelper.Clamp((140 - min) / 40f, 0, 1); //(the rim's blue is light: none of its channels is dark)
                //(the tile's four rounded corners, where its rim is darkest: never part of the sign)
                float fx = (i % w) / (float)w, fy = (i / w) / (float)h;
                if ((fx < 0.14f || fx > 0.86f) && (fy < 0.14f || fy > 0.86f)) a = 0;
                outPx[i] = Color.White * a;
            }
            //only the sign's big pieces: small separate bits (what is left of the rim's corners) go
            var seen = new bool[w * h];
            var queue = new Queue<int>();
            for (int start = 0; start < outPx.Length; start++)
            {
                if (seen[start] || outPx[start].A < 40) continue;
                var piece = new List<int>();
                seen[start] = true; queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    var i = queue.Dequeue(); piece.Add(i);
                    int x = i % w, y = i / w;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        var n = ny * w + nx;
                        if (seen[n] || outPx[n].A < 40) continue;
                        seen[n] = true; queue.Enqueue(n);
                    }
                }
                if (piece.Count < w * h / 200) foreach (var i in piece) outPx[i] = Color.Transparent;
            }
            //(the faint edges around removed bits)
            for (int i = 0; i < outPx.Length; i++) if (!seen[i] && outPx[i].A > 0)
            {
                int x = i % w, y = i / w; bool near = false;
                for (int dy = -2; dy <= 2 && !near; dy++) for (int dx = -2; dx <= 2 && !near; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < w && ny < h && outPx[ny * w + nx].A >= 40) near = true;
                }
                if (!near) outPx[i] = Color.Transparent;
            }
            //small holes inside the strokes (the note's pale diamond pattern) filled: the sharp's middle and the star
            //cut out of the flag are bigger and stay
            var hole = new bool[w * h];
            for (int start = 0; start < outPx.Length; start++)
            {
                if (hole[start] || outPx[start].A >= 128) continue;
                var piece = new List<int>(); bool border = false;
                hole[start] = true; queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    var i = queue.Dequeue(); piece.Add(i);
                    int x = i % w, y = i / w;
                    if (x == 0 || y == 0 || x == w - 1 || y == h - 1) border = true;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        var n = ny * w + nx;
                        if (hole[n] || outPx[n].A >= 128) continue;
                        hole[n] = true; queue.Enqueue(n);
                    }
                }
                if (!border && piece.Count < w * h / 400) foreach (var i in piece) outPx[i] = Color.White;
            }
            GlyphCache = new Texture2D(GameFacade.GraphicsDevice, w, h);
            GlyphCache.SetData(outPx);
            return GlyphCache;
        }

        private void OnMouse(UIMouseEventType type, UpdateState state)
        {
            switch (type)
            {
                case UIMouseEventType.MouseOver: Hovered = true; Invalidate(); break;
                case UIMouseEventType.MouseOut: Hovered = false; Invalidate(); break;
                case UIMouseEventType.MouseUp: if (Hovered) Open(); break;
            }
        }

        private static void Open()
        {
            try
            {
                if (OperatingSystem.IsMacOS()) Process.Start("open", URL);
                else if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo(URL) { UseShellExecute = true });
                else Process.Start("xdg-open", URL);
            }
            catch (Exception e) { Console.WriteLine("Could not open " + URL + ": " + e.Message); }
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            //a round button in the theme's colours (as the update button, in the other corner), Simitone's sign on it
            var t = UITheme.Current;
            var top = t.ButtonTop; var bottom = t.ButtonBottom;
            if (Hovered) { top = Color.Lerp(top, Color.White, 0.1f); bottom = Color.Lerp(bottom, Color.White, 0.06f); }
            UIRounded.DrawPanel(this, batch, Vector2.Zero, new Vector2(ICON), ICON / 2, Color.Lerp(bottom, top, 0.5f), bottom,
                Color.White * (Hovered ? 0.3f : 0.15f), 0f, 0.3f);
            if (Icon != null)
            {
                var k = ICON * 0.78f / Icon.Width;
                var off = (ICON - Icon.Width * k) / 2;
                DrawLocalTexture(batch, Icon, null, new Vector2(off, off + 1), new Vector2(k), Color.White);
            }
            Label.CaptionStyle.Color = Hovered ? Color.Lerp(Color.White, UITheme.Current.Accent, 0.6f) : Color.White;
            base.Draw(batch);
        }
    }
}
