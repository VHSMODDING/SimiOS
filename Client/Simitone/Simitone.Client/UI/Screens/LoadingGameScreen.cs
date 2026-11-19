using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Controls;
using System.Threading;
using FSO.Client;
using FSO.Common.Rendering.Framework.Model;
using FSO.Content;
using Simitone.Client.UI.Panels;
using Simitone.Client.UI.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using FSO.Common.Utils;
using FSO.SimAntics;

namespace Simitone.Client.UI.Screens
{
    public class LoadingScreen : FSO.Client.UI.Framework.GameScreen
    {
        public string[] LoadText = new string[] {
            "", //Started = 0,
            Simitone.Client.Utils.Lang.T("Identification des oeuvres...", "Identifying Works..."), //ScanningFiles = 1,
            Simitone.Client.Utils.Lang.T("Classement des oeuvres...", "Categorising Works..."), //InitGlobal = 2,
            Simitone.Client.Utils.Lang.T("Rangement des garde-robes...", "Arranging Wardrobes..."), //InitBCF = 3,
            Simitone.Client.Utils.Lang.T("Réticulation des splines...", "Reticulating Splines..."), //InitAvatars = 4,
            Simitone.Client.Utils.Lang.T("Vérification du son...", "Performing Sound Check..."), //InitAudio = 5,
            Simitone.Client.Utils.Lang.T("Installation des meubles...", "Arranging Furniture..."), //InitObjects = 6,
            Simitone.Client.Utils.Lang.T("Construction de la salle de concert...", "Building Concert Hall..."), //InitArch = 7,
            " " //Done = 8,
        };

        public UIMenuMosaicBackground Bg;
        public UIDiagonalStripe ProgressDiag;
        public UIDiagonalStripe TextDiag;
        public UILoadProgress LoadProgress;
        public UISimitoneLogo Logo;
        public UISimitoneLoadLabel LastLabel;
        public bool LoadingComplete;
        public UITweenInstance LogoTween;

        private bool Closing = false;
        private float _i;
        public float InterpolatedAnimation
        {
            set
            {
                TextDiag.X = (Closing) ? 0 : (ScreenWidth * (1 - value));
                TextDiag.BodySize = new Point((int)(value * ScreenWidth), 75);
                TextDiag.Y = ScreenHeight*0.75f - 37;

                ProgressDiag.X = (Closing) ? (ScreenWidth * (1 - value)) : 0;
                ProgressDiag.BodySize = new Point((int)(value * ScreenWidth), 150);

                LoadProgress.Opacity = value;

                _i = value;
            }

            get
            {
                return _i;
            }
        }

        public LoadingScreen()
        {
            Content.InitBasic(GlobalSettings.Default.StartupPath, GameFacade.GraphicsDevice);

            //the start menu's mosaic (SimiOS)
            Bg = new UIMenuMosaicBackground();
            Bg.Position = (new Vector2(ScreenWidth, ScreenHeight)) / 2;
            Bg.Size = new Vector2(ScreenWidth, ScreenHeight);
            Add(Bg);

            ProgressDiag = new UIDiagonalStripe(new Point(0, 150), UIDiagonalStripeSide.RIGHT, Color.Black * 0.75f);
            ProgressDiag.Position = new Vector2(0, ScreenHeight / 2 - 75);
            Add(ProgressDiag);

            TextDiag = new UIDiagonalStripe(new Point(0, 150), UIDiagonalStripeSide.LEFT, Color.Black * 0.5f);
            TextDiag.Position = new Vector2(0, ScreenHeight * 0.75f - 37);
            Add(TextDiag);

            GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "InterpolatedAnimation", 1f } }, TweenQuad.EaseOut);

            LoadProgress = new UILoadProgress();
            LoadProgress.Position = (new Vector2(ScreenWidth, ScreenHeight) - new Vector2(1012, 128))/2;
            Add(LoadProgress);

            Logo = new UISimitoneLogo();
            Logo.Position = new Vector2(ScreenWidth, ScreenHeight) / 2;
            Logo.Visible = false; //(the falling letters are the logo while loading)
            Add(Logo);
            LogoTween = GameFacade.Screens.Tween.To(Logo, 1f, new Dictionary<string, float>() { { "Y", ScreenHeight/4 }, { "ScaleX", 0.5f }, { "ScaleY", 0.5f } }, TweenQuad.EaseOut);

            InterpolatedAnimation = InterpolatedAnimation;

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
            Closing = true;
            GameThread.SetTimeout(() =>
            {
                ProgressDiag.DiagSide = UIDiagonalStripeSide.LEFT;
                TextDiag.DiagSide = UIDiagonalStripeSide.RIGHT;
                GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "InterpolatedAnimation", 0f } }, TweenQuad.EaseOut);
                GameFacade.Screens.Tween.To(Logo, 0.5f, new Dictionary<string, float>() { { "Y", -200f } }, TweenQuad.EaseIn);
                GameFacade.Screens.Tween.To(Bg, 0.5f, new Dictionary<string, float>() { { "Alpha", 0f } }, TweenQuad.EaseOut);

                GameThread.SetTimeout(() =>
                {
                    ProgressDiag.Parent.Remove(ProgressDiag);
                    TextDiag.Parent.Remove(TextDiag);
                    Logo.Parent.Remove(Logo);
                    LoadProgress.Parent.Remove(LoadProgress);
                    Bg.Parent.Remove(Bg);
                }, 500);
            }, 750);
        }

        public override void GameResized()
        {
            base.GameResized();
            GameFacade.Screens.Tween.Stop(LogoTween, true);
            Bg.Position = (new Vector2(ScreenWidth, ScreenHeight)) / 2;
            Bg.Size = new Vector2(ScreenWidth, ScreenHeight);
            ProgressDiag.Position = new Vector2(0, ScreenHeight / 2 - 75);
            TextDiag.Position = new Vector2(0, ScreenHeight * 0.75f - 37);
            LoadProgress.Position = (new Vector2(ScreenWidth, ScreenHeight) - new Vector2(1012, 128)) / 2;
            Logo.Position = new Vector2(ScreenWidth, ScreenHeight/2) / 2;
            if (LastLabel != null) LastLabel.Position = new Vector2(ScreenWidth / 2, ScreenHeight * 0.75f);

            InterpolatedAnimation = InterpolatedAnimation;
        }

        public ContentLoadingProgress LastProgress = ContentLoadingProgress.Invalid;

        private int TestFrames;
        public override void Update(UpdateState state)
        {
            if (Environment.GetEnvironmentVariable("SIMITONE_TEST_LOADSHOT") == "1" && (++TestFrames == 40 || TestFrames == 75)) Simitone.Client.Utils.TestMode.Shot("loading" + TestFrames);
            if (LastProgress != Content.LoadProgress)
            {
                LastProgress = Content.LoadProgress;

                if (LastLabel != null)
                {
                    LastLabel.Kill();
                }
                LastLabel = new UISimitoneLoadLabel(LoadText[(int)LastProgress]);
                LastLabel.Position = new Vector2(ScreenWidth/2, ScreenHeight * 0.75f);
                Add(LastLabel);

                LoadProgress.OverallPercent = (float)LastProgress / (float)ContentLoadingProgress.Done;
            }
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

    public class UISimitoneLogo : UIElement
    {
        public Texture2D Logo;

        public UISimitoneLogo() : base()
        {
            var ui = Content.Get().CustomUI;
            Logo = ui.Get("load_logo.png").Get(GameFacade.GraphicsDevice);
        }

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
            var image = Simitone.Client.Utils.SimiOSLogo.Get(Stacked);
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

    public class UISimitoneBg : UIElement
    {
        public Texture2D Bg;

        public UISimitoneBg() : base()
        {
            var ui = Content.Get().CustomUI;
            Bg = ui.Get("load_static_bg.png").Get(GameFacade.GraphicsDevice);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var scale = Math.Max(GameFacade.Screens.CurrentUIScreen.ScreenWidth / 1136f, GameFacade.Screens.CurrentUIScreen.ScreenHeight / 640f);
            DrawLocalTexture(batch, Bg, null, new Vector2(Bg.Width, Bg.Height) / -2 * scale, new Vector2(scale));
        }
    }

    public class UISimitoneLoadLabel : UIContainer
    {
        public UILabel Label;

        private float _Alpha;
        public float Alpha
        {
            get
            {
                return _Alpha;
            }
            set
            {
                Label.CaptionStyle.Color = Color.White * value;
                _Alpha = value;
            }
        }

        public UISimitoneLoadLabel(string text)
        {
            Label = new UILabel();
            Label.CaptionStyle = Label.CaptionStyle.Clone();
            Label.CaptionStyle.Size = 37;
            Label.CaptionStyle.Color = Color.White;
            Label.Caption = text;
            Label.Alignment = TextAlignment.Center | TextAlignment.Middle;
            Label.Size = new Vector2(1, 1);
            Label.Y = 100f;
            Add(Label);
            Alpha = Alpha;
            GameFacade.Screens.Tween.To(Label, 0.4f, new Dictionary<string, float>() { { "Y", 0f } }, TweenQuad.EaseOut);
            GameFacade.Screens.Tween.To(this, 0.4f, new Dictionary<string, float>() { { "Alpha", 1f } }, TweenQuad.EaseOut);
        }

        public void Kill()
        {
            GameFacade.Screens.Tween.To(Label, 0.4f, new Dictionary<string, float>() { { "Y", -100f } }, TweenQuad.EaseIn);
            GameFacade.Screens.Tween.To(this, 0.4f, new Dictionary<string, float>() { { "Alpha", 0f } }, TweenQuad.EaseIn);
            GameThread.SetTimeout(() => { Parent.Remove(this); }, 400);
        }
    }
}
