using FSO.Common.Rendering.Framework.Model;
using System;
using System.Collections.Generic;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Controls;
using System.Threading;
using FSO.Client;
using FSO.Content;
using SimiOS.Client.UI.Panels;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using FSO.Common.Utils;
using FSO.SimAntics;

namespace SimiOS.Client.UI.Screens
{
    public class LoadingScreen : FSO.Client.UI.Framework.GameScreen
    {
        public UISolidBg Bg;
        public UISimiOSLogo Logo;
        public bool LoadingComplete;

        public LoadingScreen()
        {
            Content.InitBasic(GlobalSettings.Default.StartupPath, GameFacade.GraphicsDevice);

            //Plain theme-dark background with the SimiOS logo in the bottom-right while
            //content loads. The dancing Sims stay in the start menu only.
            Bg = new UISolidBg();
            Add(Bg);

            Logo = new UISimiOSLogo() { Stacked = false, LogoScale = 0.18f };
            Logo.Position = new Vector2(ScreenWidth - 120, ScreenHeight - 40);
            Logo.Visible = true;
            Add(Logo);
            GameResized();
            (new Thread(() => {
                VMContext.InitVMConfig(true);
                FSO.Content.Content.Init(GlobalSettings.Default.StartupPath, GameFacade.GraphicsDevice);
                lock (this)
                {
                    LoadingComplete = true;
                }
            })).Start();
        }

        public void Close()
        {
            GameThread.SetTimeout(() =>
            {
                GameFacade.Screens.Tween.To(Logo, 0.45f, new Dictionary<string, float>() { { "Alpha", 0f } }, TweenQuad.EaseOut);
                GameFacade.Screens.Tween.To(Bg, 0.45f, new Dictionary<string, float>() { { "Alpha", 0f } }, TweenQuad.EaseOut);

                GameThread.SetTimeout(() =>
                {
                    Logo.Parent?.Remove(Logo);
                    Bg.Parent?.Remove(Bg);
                }, 450);
            }, 350);
        }

        public override void GameResized()
        {
            base.GameResized();
            Logo.Position = new Vector2(ScreenWidth - 120, ScreenHeight - 40);
        }

        private int TestFrames;
        public override void Update(UpdateState state)
        {
            if (Environment.GetEnvironmentVariable("SIMIOS_TEST_LOADSHOT") == "1" && (++TestFrames == 40 || TestFrames == 75)) SimiOS.Client.Utils.TestMode.Shot("loading" + TestFrames);
            lock (this)
            {
                if (LoadingComplete)
                {
                    GameController.EnterGameMode("", false);
                }
            }
            base.Update(state);
        }
    }

    public class UISimiOSLogo : UIElement
    {
        public UISimiOSLogo() : base() { }

        public float LogoScale = 1f;

        public const string NAME = "SimiOS";
        private TextStyle Style, ShadowStyle;
        private Texture2D Px;

        /// <summary>
        /// "SimiOS" in the game's (vector) font, white with a grey shadow and speed lines, the
        /// way the original logo image looks; the same size as that image (946x160).
        /// </summary>
        /// <summary>The stacked logo (the menu) instead of the wide one.</summary>
        public bool Stacked;
        public float Alpha = 1f;

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var image = SimiOS.Client.Utils.SimiOSLogo.Get(Stacked);
            if (image != null)
            {
                //"The SimiOS": 300 high (stacked 330) at LogoScale 1
                var height = (Stacked ? 330f : 300f) * LogoScale;
                var k = height / image.Height;
                DrawLocalTexture(batch, image, null, new Vector2(image.Width, image.Height) * k / -2, new Vector2(k), Color.White * Alpha);
                return;
            }
            if (Style == null)
            {
                Style = TextStyle.DefaultTitle.Clone();
                Style.Size = 120;
                Style.Color = Color.White;
                Style.Shadow = false;
                ShadowStyle = Style.Clone();
                ShadowStyle.Color = new Color(150, 150, 150);
                Px = FSO.Common.Utils.TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);
            }
            var w = 946 * LogoScale; var h = 160 * LogoScale;
            //speed lines behind the letters
            for (int i = 0; i < 4; i++)
            {
                var y = (-h / 2) + h * (0.38f + i * 0.13f);
                DrawLocalTexture(batch, Px, null, new Vector2(-w / 2 + (i % 2) * 30 * LogoScale, y), new Vector2(w - (i % 2) * 60 * LogoScale, 5 * LogoScale), Color.White * 0.35f);
            }
            var scale = LogoScale;
            var oldSize = Style.Size;
            Style.Size = ShadowStyle.Size = (int)Math.Max(8, 120 * scale);
            var box = new Rectangle((int)(-w / 2), (int)(-h / 2), (int)w, (int)h);
            DrawLocalString(batch, NAME, new Vector2(box.X + 7 * scale, box.Y + 7 * scale), ShadowStyle, new Rectangle(0, 0, box.Width, box.Height), TextAlignment.Center | TextAlignment.Middle);
            DrawLocalString(batch, NAME, new Vector2(box.X, box.Y), Style, new Rectangle(0, 0, box.Width, box.Height), TextAlignment.Center | TextAlignment.Middle);
            Style.Size = ShadowStyle.Size = oldSize;
        }
    }

    /// <summary>Backdrop shown behind the neighbourhood picker: plain theme-dark background with
    /// the SimiOS logo tucked in the bottom-right corner (no dancers — those live in the start menu).</summary>
    public class UISimiOSBg : UIContainer
    {
        private UISolidBg Solid;
        private UISimiOSLogo Logo;

        public UISimiOSBg() : base()
        {
            Solid = new UISolidBg();
            Add(Solid);
            Logo = new UISimiOSLogo() { Stacked = false, LogoScale = 0.18f };
            Add(Logo);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var screen = GameFacade.Screens.CurrentUIScreen;
            var w = screen.ScreenWidth; var h = screen.ScreenHeight;
            //logo sits in our local space; the owner centres us on screen, so offset to the
            //bottom-right corner with a margin
            Logo.Position = new Vector2(w / 2f - 120, h / 2f - 40);
            base.Draw(batch);
        }
    }

}
