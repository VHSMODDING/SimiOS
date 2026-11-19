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
using System.IO;
using System.Linq;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// Start menu. Home: the logo, the game being played (its neighbourhood as last seen) and a
    /// column of buttons: Continue, Solo, Multiplayer, Settings, Quit. Solo and Multiplayer open
    /// the games page (load a save, or start a new one in a chosen city) in place of the home.
    /// </summary>
    public class UIMainMenu : UIContainer
    {
        public event Action OnPlay;

        private UIContainer Home;
        private UIGamesPage Games;
        private UIBigButton ContinueButton, PlayButton, SettingsButton, MultiButton, QuitButton;
        private UILabel ContinueLabel, Footer, CurrentName;
        private UISimitoneLogo Logo;
        private UIMenuCard Card;
        private UIImage CurrentPicture;
        private Texture2D CurrentTexture;
        private SaveManager.SaveInfo CurrentSave;

        private const int BUTTON_W = 380, BUTTON_STEP = 118, CARD_W = 760, CARD_H = 470, GAP = 70;

        public static UIMainMenu Current;
        public void NextCity() => Games?.NextCity();
        public void Play() => OnPlay?.Invoke();
        public string SelectedCity => Games?.SelectedCity ?? GlobalSettings.Default.NeighbourhoodCity;

        /// <summary>Opens the games page (solo or multiplayer); loading or creating a game goes on to the neighbourhood.</summary>
        public void ShowSaves(bool multiplayer = false)
        {
            CloseGames();
            Games = new UIGamesPage(multiplayer, GlobalSettings.Default.NeighbourhoodCity);
            Games.OnPlay += () => OnPlay?.Invoke();
            Games.OnBack += () => { CloseGames(); Home.Visible = true; };
            Add(Games);
            Home.Visible = false;
            Layout();
        }

        private void CloseGames()
        {
            if (Games == null) return;
            Remove(Games);
            Games = null;
        }

        public UIMainMenu()
        {
            Current = this;
            Logo = new UISimitoneLogo();
            Add(Logo);
            Home = new UIContainer();
            Add(Home);

            //the game being played, as its neighbourhood was last seen
            CurrentSave = SaveManager.List().FirstOrDefault(SaveManager.IsCurrent);
            Card = new UIMenuCard();
            Home.Add(Card);
            CurrentPicture = new UIImage();
            Home.Add(CurrentPicture);
            CurrentName = Text(Home, "", 24, Color.White);
            CurrentName.Alignment = TextAlignment.Center | TextAlignment.Top;
            if (CurrentSave != null)
            {
                var preview = SaveManager.PreviewPath(CurrentSave);
                try
                {
                    if (File.Exists(preview))
                        using (var stream = File.OpenRead(preview)) CurrentTexture = FSO.Files.ImageLoader.FromStream(GameFacade.GraphicsDevice, stream);
                }
                catch (Exception) { CurrentTexture = null; }
                CurrentName.Caption = Short(CurrentSave.Name, 34) + " · " + SaveManager.CityName(CurrentSave.City);
            }
            if (CurrentTexture == null)
            {
                //no preview yet: the city's picture
                var cities = new UICityCarousel(CurrentSave?.City ?? "ud1");
                var city = CurrentSave?.City == "simville" ? "ud1" : CurrentSave?.City;
                CurrentPicture.Texture = cities.Cities.FirstOrDefault(x => x.ID == city)?.Picture ?? cities.Cities.FirstOrDefault()?.Picture;
            }
            else CurrentPicture.Texture = CurrentTexture;

            ContinueButton = new UIBigButton(true) { Caption = Lang.T("Continuer", "Continue"), Width = BUTTON_W };
            ContinueButton.OnButtonClick += (btn) =>
            {
                if (CurrentSave != null && CurrentSave.Multiplayer == "host") CityNet.StartHost(CurrentSave.Name);
                OnPlay?.Invoke();
            };
            Home.Add(ContinueButton);
            ContinueButton.Visible = CurrentSave != null;

            PlayButton = new UIBigButton(false) { Caption = Lang.T("Solo", "Solo"), Width = BUTTON_W };
            PlayButton.OnButtonClick += (btn) => ShowSaves(false);
            Home.Add(PlayButton);

            MultiButton = new UIBigButton(false) { Caption = Lang.T("Multijoueur", "Multiplayer"), Width = BUTTON_W };
            MultiButton.OnButtonClick += (btn) => ShowSaves(true);
            Home.Add(MultiButton);

            SettingsButton = new UIBigButton(false) { Caption = Lang.T("Réglages", "Settings"), Width = BUTTON_W };
            SettingsButton.OnButtonClick += (btn) => UIScreen.GlobalShowDialog(new UISettingsDialog(), true);
            Home.Add(SettingsButton);

            QuitButton = new UIBigButton(false) { Caption = Lang.T("Quitter", "Quit"), Width = BUTTON_W };
            QuitButton.OnButtonClick += (btn) => GameFacade.Game.Exit();
            Home.Add(QuitButton);

            Footer = Text(this, Lang.T("SimiOS · Les Sims 1 sur macOS", "SimiOS · The Sims 1 on macOS"), 16, new Color(255, 255, 255) * 0.6f);
            Footer.Alignment = TextAlignment.Center | TextAlignment.Top;

            Layout();
        }

        private static string Short(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 1) + "…";

        private UILabel Text(UIContainer into, string caption, int size, Color color)
        {
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = size;
            label.CaptionStyle.Color = color;
            label.Caption = caption;
            into.Add(label);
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
            Footer.Position = new Vector2(0, h - 40);
            Footer.Size = new Vector2(w, 24);

            if (Games != null)
            {
                //the games page: a small logo in the corner
                Logo.LogoScale = 0.4f;
                Logo.Position = new Vector2(w - 230, 60);
                Games.Layout(w, h);
                return;
            }

            const int logoH = 170;
            var contentH = logoH + 40 + CARD_H;
            var top = Math.Max(10, (h - contentH) / 2);
            Logo.Position = new Vector2(w / 2, top + logoH / 2);
            Logo.LogoScale = 0.8f;

            var rowW = CARD_W + GAP + BUTTON_W;
            var x = (w - rowW) / 2;
            var y = top + logoH + 40;

            //the game being played, on its card
            Card.Position = new Vector2(x, y);
            Card.Size = new Vector2(CARD_W, CARD_H);
            var pic = CurrentPicture.Texture;
            if (pic != null)
            {
                var s = Math.Min((CARD_W - 60f) / pic.Width, (CARD_H - 90f) / pic.Height);
                CurrentPicture.SetSize(pic.Width * s, pic.Height * s);
                CurrentPicture.Position = new Vector2(x + (CARD_W - pic.Width * s) / 2, y + 22);
            }
            CurrentName.Position = new Vector2(x, y + CARD_H - 52);
            CurrentName.Size = new Vector2(CARD_W, 30);

            //the buttons, in a column beside it
            var bx = x + CARD_W + GAP;
            var by = y + (ContinueButton.Visible ? 0 : BUTTON_STEP / 2);
            foreach (var button in new[] { ContinueButton, PlayButton, MultiButton, SettingsButton, QuitButton })
            {
                if (!button.Visible) continue;
                button.Position = new Vector2(bx, by);
                by += BUTTON_STEP;
            }
        }

        public override void Removed()
        {
            base.Removed();
            CurrentTexture?.Dispose();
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
