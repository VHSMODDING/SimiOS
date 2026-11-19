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
    /// Start menu. Home: the logo and, centred under it, Continue (with the game it continues),
    /// Solo, Multiplayer, Settings, Quit. Solo and Multiplayer open
    /// the games page (load a save, or start a new one in a chosen city) in place of the home.
    /// </summary>
    public class UIMainMenu : UIContainer
    {
        public event Action OnPlay;

        private UIContainer Home;
        private UIGamesPage Games;
        private UIBigButton ContinueButton, PlayButton, SettingsButton, MultiButton, QuitButton;
        private UILabel ContinueLabel, Greeting, CurrentName;
        private UISimitoneLogo Logo;
        private SaveManager.SaveInfo CurrentSave;

        private const int BUTTON_W = 380, BUTTON_STEP = 118;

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

        /// <summary>
        /// The menu's music, picked at random once per launch: the base game's loading music or
        /// an expansion's theme (Hot Date, Vacation, Unleashed, Superstar, Makin' Magic).
        /// </summary>
        private static readonly string[] MUSIC = { FSO.Client.UI.Model.UIMusic.LoadLoop, FSO.Client.UI.Model.UIMusic.Downtown, FSO.Client.UI.Model.UIMusic.Vacation,
            FSO.Client.UI.Model.UIMusic.Unleashed, FSO.Client.UI.Model.UIMusic.Superstar, FSO.Client.UI.Model.UIMusic.Magictown };
        private static string LaunchMusic;

        public UIMainMenu()
        {
            Current = this;
            if (LaunchMusic == null) LaunchMusic = MUSIC[new Random().Next(MUSIC.Length)];
            try
            {
                var music = FSO.HIT.HITVM.Get().PlaySoundEvent(LaunchMusic);
                TestMode.Log("menu music " + LaunchMusic + (music == null ? " (not found)" : " playing"));
            }
            catch (Exception) { }
            Logo = new UISimitoneLogo();
            Add(Logo);
            Home = new UIContainer();
            Add(Home);

            CurrentSave = SaveManager.List().FirstOrDefault(SaveManager.IsCurrent);
            CurrentName = Text(Home, CurrentSave == null ? "" : Short(CurrentSave.Name, 34) + " · " + SaveManager.CityName(CurrentSave.City), 18, new Color(220, 240, 235));
            CurrentName.Alignment = TextAlignment.Center | TextAlignment.Top;

            ContinueButton = new UIBigButton(true) { Caption = Lang.T("Continuer", "Continue"), Width = BUTTON_W };
            ContinueButton.OnButtonClick += (btn) =>
            {
                if (CurrentSave != null && CurrentSave.Multiplayer == "host") CityNet.StartHost(CurrentSave.Name);
                else if (CityNet.Active) CityNet.Stop(); //a solo game is never hosted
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

            //"Bonjour (name), jouons avec la vie !" under the logo
            Greeting = Text(this, "", 26, Color.White);
            Greeting.Alignment = TextAlignment.Center | TextAlignment.Top;
            Greeting.CaptionStyle.Shadow = true;
            RefreshGreeting();
            //first start: who is playing (kept for good)
            if (!PlayerProfile.HasName && (!TestMode.Enabled || Environment.GetEnvironmentVariable("SIMITONE_TEST_ASKNAME") == "1")) GameThread.NextUpdate((st) => AskName());

            Layout();
        }

        private void RefreshGreeting()
        {
            var name = PlayerProfile.Name;
            Greeting.Caption = name == null ? "" : Lang.T("Bonjour " + name + ", jouons avec la vie !", "Hello " + name + ", let's play with life!");
        }

        /// <summary>The player's name, asked once (it cannot be changed afterwards).</summary>
        private void AskName()
        {
            UIMobileAlert ask = null;
            ask = new UIMobileAlert(new UIAlertOptions()
            {
                Title = Lang.T("Bienvenue dans SimiOS", "Welcome to SimiOS"),
                Message = Lang.T("Comment vous appelez-vous ? Ce nom sera affiché aux autres joueurs et ne pourra plus être changé.",
                                 "What is your name? Other players will see it, and it cannot be changed later."),
                TextEntry = true,
                MaxChars = PlayerProfile.MAX_LENGTH,
                Buttons = new UIAlertButton[]
                {
                    new UIAlertButton(UIAlertButtonType.OK, (b) =>
                    {
                        if (!PlayerProfile.SetOnce(ask.ResponseText)) return; //a name is needed
                        ask.Close();
                        RefreshGreeting();
                        Layout();
                    })
                }
            });
            UIScreen.GlobalShowDialog(ask, true);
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
            Greeting.Size = new Vector2(w, 34);
            Greeting.Visible = Games == null && Greeting.Caption != "";

            if (Games != null)
            {
                //the games page: a small logo in the corner
                Logo.LogoScale = 0.4f;
                Logo.Position = new Vector2(w - 230, 60);
                Games.Layout(w, h);
                return;
            }

            //the logo, then the buttons centred under it
            const int logoH = 170;
            var count = new[] { ContinueButton, PlayButton, MultiButton, SettingsButton, QuitButton }.Count(x => x.Visible);
            var contentH = logoH + 90 + count * BUTTON_STEP + (ContinueButton.Visible ? 30 : 0);
            var top = Math.Max(10, (h - contentH) / 2);
            Logo.Position = new Vector2(w / 2, top + logoH / 2);
            Logo.LogoScale = 0.8f;
            Greeting.Position = new Vector2(0, top + logoH - 6);

            var bx = (w - BUTTON_W) / 2;
            var by = top + logoH + 90;
            foreach (var button in new[] { ContinueButton, PlayButton, MultiButton, SettingsButton, QuitButton })
            {
                if (!button.Visible) continue;
                button.Position = new Vector2(bx, by);
                by += BUTTON_STEP;
                if (button == ContinueButton)
                {
                    //the game it continues
                    CurrentName.Position = new Vector2(bx - 100, by - 18);
                    CurrentName.Size = new Vector2(BUTTON_W + 200, 24);
                    by += 30;
                }
            }
        }


    }

    /// <summary>A dark card with rounded corners (menus).</summary>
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
            UIRounded.Draw(this, batch, Vector2.Zero, Size, 26, new Color(0, 20, 30) * 0.45f);
        }
    }
}
