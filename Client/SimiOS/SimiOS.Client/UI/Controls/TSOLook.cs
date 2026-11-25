using FSO.Client;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using SimiOS.Client.UI.Model;
using System;
using System.Linq;

namespace SimiOS.Client.UI.Controls
{
    /// <summary>
    /// SimiOS interface themes: one colour per launch (or the one chosen in the settings), followed by the whole
    /// interface. The start menu's background, its panels and buttons, the settings, popups, notifications and
    /// the in-game bars and panels (UIStyle) all take the theme's own shades, each hand-tuned.
    /// </summary>
    public class UITheme
    {
        public string Id, NameFR, NameEN;
        public Color Background;                 //the start menu's wall
        public Color PanelTop, PanelBottom, PanelRim;
        public Color ButtonTop, ButtonBottom, ButtonRim;
        public Color PrimaryTop, PrimaryBottom;
        public Color Title, Accent;
        public Color Bar;                        //in-game bars and panels

        public static readonly UITheme[] All =
        {
            new UITheme { Id = "blue", NameFR = "Base", NameEN = "Base",
                Background = new Color(38, 87, 132),
                PanelTop = new Color(62, 104, 170), PanelBottom = new Color(36, 70, 132), PanelRim = new Color(150, 190, 240),
                ButtonTop = new Color(66, 128, 226), ButtonBottom = new Color(32, 80, 176), ButtonRim = new Color(170, 208, 252),
                PrimaryTop = new Color(84, 176, 246), PrimaryBottom = new Color(36, 116, 206),
                Title = new Color(255, 236, 170), Accent = new Color(120, 214, 250), Bar = new Color(40, 74, 140) },
            new UITheme { Id = "purple", NameFR = "House Party", NameEN = "House Party",
                Background = new Color(112, 72, 164),
                PanelTop = new Color(132, 92, 186), PanelBottom = new Color(88, 54, 140), PanelRim = new Color(214, 186, 250),
                ButtonTop = new Color(154, 104, 226), ButtonBottom = new Color(104, 60, 176), ButtonRim = new Color(222, 198, 255),
                PrimaryTop = new Color(204, 150, 255), PrimaryBottom = new Color(142, 86, 220),
                Title = new Color(255, 228, 150), Accent = new Color(226, 190, 255), Bar = new Color(92, 58, 146) },
            new UITheme { Id = "red", NameFR = "Hot Date", NameEN = "Hot Date",
                Background = new Color(177, 65, 61),
                PanelTop = new Color(190, 82, 72), PanelBottom = new Color(140, 46, 44), PanelRim = new Color(255, 196, 176),
                ButtonTop = new Color(226, 98, 80), ButtonBottom = new Color(168, 50, 44), ButtonRim = new Color(255, 206, 190),
                PrimaryTop = new Color(255, 146, 106), PrimaryBottom = new Color(214, 84, 56),
                Title = new Color(255, 230, 160), Accent = new Color(255, 190, 160), Bar = new Color(146, 50, 48) },
            new UITheme { Id = "yellow", NameFR = "Vacation", NameEN = "Vacation",
                Background = new Color(211, 169, 30),
                PanelTop = new Color(214, 160, 40), PanelBottom = new Color(170, 116, 18), PanelRim = new Color(255, 232, 160),
                ButtonTop = new Color(236, 178, 40), ButtonBottom = new Color(190, 128, 16), ButtonRim = new Color(255, 236, 170),
                PrimaryTop = new Color(255, 206, 70), PrimaryBottom = new Color(224, 150, 20),
                Title = new Color(255, 252, 226), Accent = new Color(255, 238, 150), Bar = new Color(168, 116, 20) },
            new UITheme { Id = "green", NameFR = "Deluxe", NameEN = "Deluxe",
                Background = new Color(67, 132, 82),
                PanelTop = new Color(72, 146, 90), PanelBottom = new Color(42, 104, 60), PanelRim = new Color(186, 240, 196),
                ButtonTop = new Color(80, 176, 100), ButtonBottom = new Color(42, 126, 64), ButtonRim = new Color(196, 246, 206),
                PrimaryTop = new Color(124, 214, 132), PrimaryBottom = new Color(64, 164, 86),
                Title = new Color(255, 240, 170), Accent = new Color(176, 244, 186), Bar = new Color(44, 106, 62) },
            //Superstar: a stage orange, warm and bright, with cream lettering
            new UITheme { Id = "orange", NameFR = "Superstar", NameEN = "Superstar",
                Background = new Color(214, 108, 34),
                PanelTop = new Color(222, 122, 46), PanelBottom = new Color(172, 78, 20), PanelRim = new Color(255, 214, 168),
                ButtonTop = new Color(244, 136, 48), ButtonBottom = new Color(196, 88, 18), ButtonRim = new Color(255, 222, 180),
                PrimaryTop = new Color(255, 170, 78), PrimaryBottom = new Color(228, 112, 30),
                Title = new Color(255, 246, 214), Accent = new Color(255, 212, 150), Bar = new Color(170, 80, 22) },
            //Unleashed: a clear sky blue, paler than Base, with white lettering
            new UITheme { Id = "skyblue", NameFR = "Unleashed", NameEN = "Unleashed",
                Background = new Color(86, 164, 212),
                PanelTop = new Color(104, 178, 224), PanelBottom = new Color(62, 136, 188), PanelRim = new Color(214, 240, 255),
                ButtonTop = new Color(110, 190, 240), ButtonBottom = new Color(60, 142, 204), ButtonRim = new Color(220, 244, 255),
                PrimaryTop = new Color(140, 214, 252), PrimaryBottom = new Color(76, 164, 226),
                Title = new Color(255, 250, 220), Accent = new Color(200, 238, 255), Bar = new Color(60, 132, 182) },
            //Makin' Magic: a night-sky navy, deep indigo buttons, gold lettering and a starlight accent
            new UITheme { Id = "magic", NameFR = "Makin' Magic", NameEN = "Makin' Magic",
                Background = new Color(22, 30, 64),
                PanelTop = new Color(36, 46, 92), PanelBottom = new Color(18, 24, 56), PanelRim = new Color(212, 182, 108),
                ButtonTop = new Color(64, 62, 150), ButtonBottom = new Color(34, 32, 98), ButtonRim = new Color(224, 196, 120),
                PrimaryTop = new Color(110, 92, 196), PrimaryBottom = new Color(62, 46, 140),
                Title = new Color(250, 214, 120), Accent = new Color(176, 196, 255), Bar = new Color(20, 28, 62) },
        };

        private static UITheme _Current;
        /// <summary>This launch's theme: the setting's colour, or one at random ("random").</summary>
        public static UITheme Current
        {
            get
            {
                if (_Current == null) Apply(GlobalSettings.Default.UITheme);
                return _Current;
            }
        }

        /// <summary>Picks the theme for this setting ("random" draws one) and recolours the interface's styles.</summary>
        public static void Apply(string setting)
        {
            var theme = All.FirstOrDefault(x => x.Id == setting);
            if (theme == null) theme = All[new Random(Environment.TickCount ^ Guid.NewGuid().GetHashCode()).Next(All.Length)];
            _Current = theme;
            //the in-game interface (bars, panels, dialogs, highlights) follows
            var style = UIStyle.Current;
            if (style != null)
            {
                style.Bg = theme.Bar * 0.94f;
                style.TitleBg = theme.PanelBottom * 0.96f;
                style.DialogBg = theme.PanelBottom * 0.95f;
                style.Accent = theme.Accent;
                style.SecondaryText = theme.Accent;
                style.BtnActive = theme.Accent;
            }
        }

        /// <summary>The theme's hue (degrees), and how far its colours lean darker (the navy one).</summary>
        public float Hue => HueOf(PrimaryBottom);
        private static float HueOf(Color c)
        {
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            if (d <= 0) return 0;
            float h = max == r ? ((g - b) / d) % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
            h *= 60;
            return h < 0 ? h + 360 : h;
        }

        private static readonly System.Collections.Generic.Dictionary<string, Microsoft.Xna.Framework.Graphics.Texture2D> TintCache =
            new System.Collections.Generic.Dictionary<string, Microsoft.Xna.Framework.Graphics.Texture2D>();

        /// <summary>
        /// A copy of an interface picture drawn in the theme's colours: its teal/green/blue parts take the theme's
        /// hue (keeping their light and shade, and a little of their gradient); white, grey and dark parts stay.
        /// Made once per picture and theme.
        /// </summary>
        public static Microsoft.Xna.Framework.Graphics.Texture2D Tint(Microsoft.Xna.Framework.Graphics.Texture2D src, string key)
        {
            if (src == null) return null;
            var theme = Current;
            var cacheKey = theme.Id + "/" + key;
            if (TintCache.TryGetValue(cacheKey, out var done) && !done.IsDisposed) return done;
            var data = new Color[src.Width * src.Height];
            src.GetData(data);
            var target = theme.Hue;
            var darker = theme.Id == "magic" ? 0.72f : 1f;
            // Small glyphs need more contrast against the themed panels; keep their dark outlines.
            var smallIcon = key.StartsWith("ngbh_") || key.StartsWith("d_live_speed") ||
                key.StartsWith("d_live_w") || key.StartsWith("d_live_floor") ||
                key.StartsWith("d_live_zoom") || key.StartsWith("d_live_rot") || key == "d_live_friend.png";
            for (int i = 0; i < data.Length; i++)
            {
                var c = data[i];
                if (c.A == 0) continue;
                float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
                float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
                if (max <= 0 || d / max < 0.12f) continue; //greys, whites, blacks
                var h = HueOf(c);
                if (h < 120 || h > 250) continue; //only the original teal/green/blue
                var s = d / max;
                var v = max;
                if (h > 120) v *= darker;
                if (smallIcon) v = Math.Min(c.A / 255f, max * 1.18f + 0.04f * c.A / 255f);
                var nh = (target + (h - 180) * 0.35f + 360) % 360;
                data[i] = FromHsv(nh, s, v, c.A);
            }
            var tex = new Microsoft.Xna.Framework.Graphics.Texture2D(src.GraphicsDevice, src.Width, src.Height);
            tex.SetData(data);
            TintCache[cacheKey] = tex;
            return tex;
        }

        /// <summary>Recolour the saturated artwork of the neighbourhood icons while
        /// retaining their dark outlines and light highlights on every theme.</summary>
        public static Microsoft.Xna.Framework.Graphics.Texture2D TintNeighbourhoodIcon(Microsoft.Xna.Framework.Graphics.Texture2D src, string key)
        {
            var cacheKey = Current.Id + "/neighbourhood-menu-tinted/" + key;
            if (TintCache.TryGetValue(cacheKey, out var cached) && !cached.IsDisposed) return cached;
            var data = new Color[src.Width * src.Height];
            src.GetData(data);
            for (int i = 0; i < data.Length; i++)
            {
                var c = data[i];
                if (c.A == 0) continue;
                float alpha = c.A / 255f;
                float r = Math.Min(1f, c.R / 255f / alpha), g = Math.Min(1f, c.G / 255f / alpha), b = Math.Min(1f, c.B / 255f / alpha);
                float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                // Keep the dark contours and restore the theme colour to the
                // artwork, retaining a little white in the brightest highlights.
                if (max < 0.26f) continue;
                float highlight = MathHelper.Clamp((max - 0.40f) * 0.48f, 0.10f, 0.30f);
                var ink = Color.Lerp(Current.PrimaryTop, Color.White, highlight);
                data[i] = new Color(ink.R, ink.G, ink.B, (byte)255) * alpha;
            }
            var result = new Microsoft.Xna.Framework.Graphics.Texture2D(src.GraphicsDevice, src.Width, src.Height);
            result.SetData(data);
            TintCache[cacheKey] = result;
            return result;
        }

        private static Color FromHsv(float h, float s, float v, byte a)
        {
            float c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c;
            float r, g, b;
            if (h < 60) { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            //(premultiplied alpha, as the game's textures are)
            var col = new Color(r + m, g + m, b + m);
            return new Color(col.R, col.G, col.B, a);
        }

        /// <summary>The choices of the settings: random, then each colour.</summary>
        public static string[] Settings => new[] { "random" }.Concat(All.Select(x => x.Id)).ToArray();
        public static string Label(string setting)
        {
            var t = All.FirstOrDefault(x => x.Id == setting);
            return t == null ? SimiOS.Client.Utils.Lang.T("Aléatoire", "Random") : SimiOS.Client.Utils.Lang.T(t.NameFR, t.NameEN);
        }
    }

    /// <summary>The theme's panels and pill buttons (UITheme.Current).</summary>
    public static class TSOLook
    {
        public static readonly Color Text = Color.White;
        public static Color Title => UITheme.Current.Title;
        public static Color PanelRim => UITheme.Current.PanelRim;

        /// <summary>
        /// A panel: a deep, almost flat fill in the theme's colour, a hairline outline, a one-pixel light edge along
        /// the top, and a soft shadow. Moderate corners. No gloss, no glow (the glassy look read as cheap).
        /// </summary>
        public static void Panel(UIElement el, UISpriteBatch batch, Vector2 pos, Vector2 size, float alpha = 1f, int radius = 18, bool menu = false)
        {
            var t = UITheme.Current;
            var r = Math.Min(radius, 18);
            var top = Color.Lerp(t.PanelBottom, t.PanelTop, 0.30f);
            var bottom = Color.Lerp(t.PanelBottom, Color.Black, 0.10f);
            UIRounded.DrawPanel(el, batch, pos, size, r, top * (0.97f * alpha), bottom * (0.97f * alpha),
                Color.White * (0.10f * alpha), 0f, 0.45f * alpha);
            TopEdge(el, batch, pos, size, r, 0.09f * alpha);
        }

        /// <summary>
        /// A button: a rounded rectangle (not a pill), nearly flat, with a hairline outline and a light top edge.
        /// Primary (the action expected) is the theme's bright shade. Hover lifts it a little, pressing sinks it.
        /// </summary>
        public static void Button(UIElement el, UISpriteBatch batch, Vector2 pos, Vector2 size, bool primary, bool hovered, bool pressed, bool disabled, float alpha = 1f, bool menu = false, int cornerRadius = 12, bool lightSurface = false)
        {
            var t = UITheme.Current;
            var baseCol = primary ? t.PrimaryBottom : t.ButtonBottom;
            var lightCol = primary ? t.PrimaryTop : t.ButtonTop;
            var top = Color.Lerp(baseCol, lightCol, 0.35f);
            var bottom = Color.Lerp(baseCol, Color.Black, 0.06f);
            var outline = 0.13f;
            if (lightSurface)
            {
                // A pale themed surface keeps the dark, detailed map glyphs legible
                // across every theme, including the darkest blue and purple ones.
                top = Color.Lerp(Color.White, t.ButtonRim, 0.16f);
                bottom = Color.Lerp(Color.White, t.ButtonTop, 0.25f);
                outline = 0.42f;
            }
            if (hovered && !disabled) { top = Color.Lerp(top, Color.White, 0.08f); bottom = Color.Lerp(bottom, Color.White, 0.06f); outline = 0.28f; }
            if (pressed && !disabled) { top = Color.Lerp(top, Color.Black, 0.14f); bottom = Color.Lerp(bottom, Color.Black, 0.10f); pos.Y += 1; }
            if (disabled) { top = Color.Lerp(top, Color.Gray, 0.6f); bottom = Color.Lerp(bottom, Color.Gray, 0.6f); alpha *= 0.6f; }
            var r = (int)Math.Min(cornerRadius, Math.Min(size.X, size.Y) / 2);
            UIRounded.DrawPanel(el, batch, pos, size, r, top * alpha, bottom * alpha, Color.White * (outline * alpha), 0f, (pressed ? 0.10f : 0.22f) * alpha);
            if (!pressed) TopEdge(el, batch, pos, size, r, (hovered ? 0.16f : 0.10f) * alpha);
        }

        /// <summary>A one-pixel light line just inside the top edge, between the corners.</summary>
        private static void TopEdge(UIElement el, UISpriteBatch batch, Vector2 pos, Vector2 size, int radius, float strength)
        {
            if (size.X <= radius * 2 + 2) return;
            UIRounded.Draw(el, batch, pos + new Vector2(radius, 1), new Vector2(size.X - radius * 2, 1), 0, Color.White * strength);
        }
    }
}
