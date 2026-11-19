using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Screens;
using Simitone.Client.Utils;
using System;
using System.Linq;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// Start menu: the Simitone logo, the city carousel on a card, and a column of buttons:
    /// Continue (the save being played), Solo (saves), Multiplayer, Settings, Quit.
    /// </summary>
    public class UIMainMenu : UIContainer
    {
        public event Action OnPlay;

        private UICityCarousel Carousel;
        private UIBigButton ContinueButton, PlayButton, SettingsButton, MultiButton, QuitButton;
        private UILabel ContinueLabel, Footer;
        private UISimitoneLogo Logo;
        private UIMenuCard Card;

        private const int BUTTON_W = 380, BUTTON_STEP = 118, CARD_W = 760, CARD_H = 470, GAP = 70;

        public static UIMainMenu Current;
        public void NextCity() => Carousel.Move(1);
        public void Play() => OnPlay?.Invoke();
        public string SelectedCity => Carousel.Selected.ID;

        /// <summary>Opens the saves (solo or multiplayer tab); loading or creating one goes on to the neighbourhood.</summary>
        public void ShowSaves(bool multiplayer = false)
        {
            var saves = new UISavesDialog(SelectedCity, multiplayer);
            saves.OnLoaded += () => OnPlay?.Invoke();
            UIScreen.GlobalShowDialog(saves, true);
        }

        public UIMainMenu()
        {
            Current = this;
            var settings = GlobalSettings.Default;

            Card = new UIMenuCard();
            Add(Card);
            Logo = new UISimitoneLogo();
            Add(Logo);

            Carousel = new UICityCarousel(settings.NeighbourhoodCity);
            Carousel.OnChange += (city) =>
            {
                settings.NeighbourhoodCity = city.ID;
                settings.Save();
            };
            Add(Carousel);

            //continue the save being played
            var current = SaveManager.List().FirstOrDefault(SaveManager.IsCurrent);
            ContinueButton = new UIBigButton(true) { Caption = Lang.T("Continuer", "Continue"), Width = BUTTON_W };
            ContinueButton.OnButtonClick += (btn) =>
            {
                if (current != null && current.Multiplayer == "host") CityNet.StartHost(current.Name);
                OnPlay?.Invoke();
            };
            Add(ContinueButton);
            ContinueLabel = Text(current == null ? "" : Short(current.Name, 30) + " · " + SaveManager.CityName(current.City), 18, new Color(220, 240, 235));
            ContinueLabel.Alignment = TextAlignment.Center | TextAlignment.Top;
            ContinueLabel.Size = new Vector2(BUTTON_W, 24);
            ContinueButton.Visible = ContinueLabel.Visible = current != null;

            PlayButton = new UIBigButton(false) { Caption = Lang.T("Solo", "Solo"), Width = BUTTON_W };
            PlayButton.OnButtonClick += (btn) => ShowSaves(false);
            Add(PlayButton);

            MultiButton = new UIBigButton(false) { Caption = Lang.T("Multijoueur", "Multiplayer"), Width = BUTTON_W };
            MultiButton.OnButtonClick += (btn) => ShowSaves(true);
            Add(MultiButton);

            SettingsButton = new UIBigButton(false) { Caption = Lang.T("Réglages", "Settings"), Width = BUTTON_W };
            SettingsButton.OnButtonClick += (btn) => UIScreen.GlobalShowDialog(new UISettingsDialog(), true);
            Add(SettingsButton);

            QuitButton = new UIBigButton(false) { Caption = Lang.T("Quitter", "Quit"), Width = BUTTON_W };
            QuitButton.OnButtonClick += (btn) => GameFacade.Game.Exit();
            Add(QuitButton);

            Footer = Text(Lang.T("Simitone pour macOS · Les Sims 1", "Simitone for macOS · The Sims 1"), 16, new Color(255, 255, 255) * 0.6f);
            Footer.Alignment = TextAlignment.Center | TextAlignment.Top;

            Layout();
        }

        private static string Short(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 1) + "…";

        private UILabel Text(string caption, int size, Color color)
        {
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = size;
            label.CaptionStyle.Color = color;
            label.Caption = caption;
            Add(label);
            return label;
        }

        public override void GameResized()
        {
            base.GameResized();
            Layout();
        }

        private void Layout()
        {
            var screen = UIScreen.Current;
            //the Simitone controls are sized for phones: scale the menu to the window
            var scale = Math.Clamp(screen.ScreenHeight / 1050f, 0.45f, 1f);
            ScaleX = ScaleY = scale;
            var w = (int)(screen.ScreenWidth / scale);
            var h = (int)(screen.ScreenHeight / scale);

            const int logoH = 170;
            var contentH = logoH + 40 + CARD_H;
            var top = Math.Max(10, (h - contentH) / 2);
            Logo.Position = new Vector2(w / 2, top + logoH / 2);
            Logo.LogoScale = 0.8f;

            var rowW = CARD_W + GAP + BUTTON_W;
            var x = (w - rowW) / 2;
            var y = top + logoH + 40;

            //the city, on its card
            Card.Position = new Vector2(x, y);
            Card.Size = new Vector2(CARD_W, CARD_H);
            Carousel.Position = new Vector2(x + (CARD_W - UICityCarousel.PICTURE_W) / 2, y + 40);

            //the buttons, in a column beside it
            var bx = x + CARD_W + GAP;
            var by = y + (ContinueButton.Visible ? 0 : BUTTON_STEP / 2);
            if (ContinueButton.Visible)
            {
                ContinueButton.Position = new Vector2(bx, by);
                ContinueLabel.Position = new Vector2(bx, by + 98);
                by += BUTTON_STEP + 14;
            }
            foreach (var button in new[] { PlayButton, MultiButton, SettingsButton, QuitButton })
            {
                button.Position = new Vector2(bx, by);
                by += BUTTON_STEP;
            }

            Footer.Position = new Vector2(0, h - 40);
            Footer.Size = new Vector2(w, 24);
        }
    }

    /// <summary>A dark rounded-looking card behind the city carousel.</summary>
    public class UIMenuCard : UIElement
    {
        public Vector2 Size;
        private Texture2D Px;

        public UIMenuCard()
        {
            Px = TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            DrawLocalTexture(batch, Px, null, Vector2.Zero, Size, new Color(0, 20, 30) * 0.45f);
            DrawLocalTexture(batch, Px, null, Vector2.Zero, new Vector2(Size.X, 4), new Color(120, 235, 170) * 0.9f);
        }
    }
}
