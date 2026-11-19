using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Model;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.Content;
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
        private UIWorldEditor WorldEditor;
        private UIWorldIconButton WorldButton;
        private UILabel WorldLabel;
        private UIMenuBubbleButton ContinueButton, PlayButton, SettingsButton, MultiButton, QuitButton;
        private UILabel ContinueLabel, Greeting, CurrentName;
        private UISimitoneLogo Logo;
        private UIMenuMosaicBackground MenuBackground;
        private UIMenuCard HomeCard;
        private SaveManager.SaveInfo CurrentSave;

        private const int BUTTON_W = 380, BUTTON_STEP = 100, BUTTON_H = 76, CARD_PAD = 32;

        public static UIMainMenu Current;
        public void NextCity() => Games?.NextCity();
        public void Play() => OnPlay?.Invoke();

        public override void Removed()
        {
            base.Removed();
            MenuMusic.Stop(); //into the game: the neighbourhood's music
        }
        public string SelectedCity => Games?.SelectedCity ?? GlobalSettings.Default.NeighbourhoodCity;

        /// <summary>Opens the games page (solo or multiplayer); loading or creating a game goes on to the neighbourhood.</summary>
        public void ShowSaves(bool multiplayer = false)
        {
            CloseGames();
            Games = new UIGamesPage(multiplayer, GlobalSettings.Default.NeighbourhoodCity);
            Games.OnPlay += () => OnPlay?.Invoke();
            Games.OnBack += () => { CloseGames(); Home.Visible = true; RefreshContinue(); Layout(); };
            Add(Games);
            Home.Visible = false;
            Layout();
        }

        /// <summary>"Create a World": the editor in place of the home.</summary>
        public void ShowWorldEditor()
        {
            CloseGames();
            WorldEditor = new UIWorldEditor();
            WorldEditor.OnBack += () => { CloseWorldEditor(); Home.Visible = true; Layout(); };
            WorldEditor.OnCreate += (world) =>
            {
                SaveManager.CreateWorld(world);
                if (CityNet.Active) CityNet.Stop();
                OnPlay?.Invoke();
            };
            Add(WorldEditor);
            Home.Visible = false;
            Layout();
        }

        private void CloseWorldEditor()
        {
            if (WorldEditor == null) return;
            Remove(WorldEditor);
            WorldEditor = null;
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
            //The Sims 1's loading music, as when the game opened
            MenuMusic.Play();
            //This artwork belongs to the start menu only. It is removed with this panel when a
            //neighbourhood or a lot is entered.
            MenuBackground = new UIMenuMosaicBackground();
            Add(MenuBackground);
            Logo = new UISimitoneLogo() { Stacked = true };
            Add(Logo);
            Home = new UIContainer();
            Add(Home);
            HomeCard = new UIMenuCard();
            Home.Add(HomeCard);

            CurrentSave = SaveManager.List().FirstOrDefault(SaveManager.IsCurrent);
            CurrentName = Text(Home, CurrentSave == null ? "" : Short(CurrentSave.Name, 34) + " · " + SaveManager.CityName(CurrentSave.City), 18, new Color(220, 240, 235));
            CurrentName.Alignment = TextAlignment.Center | TextAlignment.Top;

            ContinueButton = new UIMenuBubbleButton(true) { Caption = Lang.T("Continuer", "Continue"), Width = BUTTON_W };
            ContinueButton.OnButtonClick += (btn) =>
            {
                if (CurrentSave != null && CurrentSave.Multiplayer == "host") CityNet.StartHost(CurrentSave.Name);
                else if (CityNet.Active) CityNet.Stop(); //a solo game is never hosted
                OnPlay?.Invoke();
            };
            Home.Add(ContinueButton);
            ContinueButton.Visible = CurrentSave != null;

            PlayButton = new UIMenuBubbleButton(false) { Caption = Lang.T("Jouer", "Play"), Width = BUTTON_W };
            PlayButton.OnButtonClick += (btn) => ShowSaves(false);
            Home.Add(PlayButton);

            MultiButton = new UIMenuBubbleButton(false) { Caption = Lang.T("Multijoueur", "Multiplayer"), Width = BUTTON_W };
            MultiButton.OnButtonClick += (btn) => ShowSaves(true);
            Home.Add(MultiButton);

            SettingsButton = new UIMenuBubbleButton(false) { Caption = Lang.T("Réglages", "Settings"), Width = BUTTON_W };
            SettingsButton.OnButtonClick += (btn) => UIScreen.GlobalShowDialog(new UISettingsDialog(), true);
            Home.Add(SettingsButton);

            QuitButton = new UIMenuBubbleButton(false) { Caption = Lang.T("Quitter", "Quit"), Width = BUTTON_W };
            QuitButton.OnButtonClick += (btn) => GameFacade.Game.Exit();
            Home.Add(QuitButton);

            //bottom right: Create a World
            WorldButton = new UIWorldIconButton();
            WorldButton.OnClick += ShowWorldEditor;
            Add(WorldButton);
            WorldLabel = Text(this, Lang.T("Créer un monde", "Create a World"), 17, Color.White);
            WorldLabel.CaptionStyle.Shadow = true;
            WorldLabel.Alignment = TextAlignment.Center | TextAlignment.Top;
            WorldLabel.Size = new Vector2(200, 24);

            //"Bonjour (name), jouons avec la vie !" under the logo
            Greeting = Text(this, "", 26, Color.White);
            Greeting.Alignment = TextAlignment.Center | TextAlignment.Top;
            Greeting.CaptionStyle.Shadow = true;
            RefreshGreeting();
            //first start: who is playing (kept for good)
            if (!PlayerProfile.HasName && (!TestMode.Enabled || Environment.GetEnvironmentVariable("SIMITONE_TEST_ASKNAME") == "1")) GameThread.NextUpdate((st) => AskName());

            Layout();
        }

        /// <summary>The game "Continue" goes on with (it may have been deleted meanwhile).</summary>
        private void RefreshContinue()
        {
            CurrentSave = SaveManager.List().FirstOrDefault(SaveManager.IsCurrent);
            CurrentName.Caption = CurrentSave == null ? "" : Short(CurrentSave.Name, 34) + " · " + SaveManager.CityName(CurrentSave.City);
            ContinueButton.Visible = CurrentSave != null;
        }

        private void RefreshGreeting()
        {
            var name = PlayerProfile.Name;
            Greeting.Caption = name == null ? "" : Lang.T("Bonjour " + name + ", jouons avec la vie !", "Hello " + name + ", let's play with life!");
        }

        /// <summary>First start: the player's name (kept for good), the language and the installation.</summary>
        private void AskName()
        {
            var setup = new UISetupDialog(GameSetup.FolderConfirmed ? UISetupDialog.SetupStep.Name : UISetupDialog.SetupStep.Folder);
            setup.OnDone += () => { RefreshGreeting(); Layout(); };
            UIScreen.GlobalShowDialog(setup, true);
            if (Environment.GetEnvironmentVariable("SIMITONE_TEST_BROWSER") == "1") UIScreen.GlobalShowDialog(new UIFolderBrowser("/Applications/Jeux"), true);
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
            MenuBackground.Position = new Vector2(w / 2, h / 2);
            MenuBackground.Size = new Vector2(w, h);
            Greeting.Size = new Vector2(w, 34);
            Greeting.Visible = Games == null && WorldEditor == null && Greeting.Caption != "";
            WorldButton.Visible = WorldLabel.Visible = Games == null && WorldEditor == null;
            WorldButton.Position = new Vector2(w - 150, h - 190);
            WorldLabel.Position = new Vector2(w - 200, h - 70);
            Logo.Visible = WorldEditor == null;
            if (WorldEditor != null)
            {
                MenuBackground.ShadeSize = Vector2.Zero;
                WorldEditor.Layout(w, h);
                return;
            }

            if (Games != null)
            {
                //the games page: a small logo in the corner
                Logo.LogoScale = 0.36f;
                Logo.Position = new Vector2(w - 150, 78);
                MenuBackground.ShadeCenter = Logo.Position - MenuBackground.Position;
                MenuBackground.ShadeSize = new Vector2(620, 200);
                Games.Layout(w, h);
                return;
            }

            //the logo, then the buttons centred under it
            const int logoH = 290;
            var count = new[] { ContinueButton, PlayButton, MultiButton, SettingsButton, QuitButton }.Count(x => x.Visible);
            var contentH = logoH + 70 + count * BUTTON_STEP + (ContinueButton.Visible ? 30 : 0);
            var top = Math.Max(10, (h - contentH) / 2);
            Logo.Position = new Vector2(w / 2, top + logoH / 2 - 10);
            Logo.LogoScale = 0.82f;
            Greeting.Position = new Vector2(0, top + logoH - 12);
            MenuBackground.ShadeCenter = Logo.Position + new Vector2(0, 40) - MenuBackground.Position;
            MenuBackground.ShadeSize = new Vector2(1100, 520);

            var bx = (w - BUTTON_W) / 2;
            var by = top + logoH + 70;
            HomeCard.Position = new Vector2(bx - CARD_PAD, by - CARD_PAD);
            HomeCard.Size = new Vector2(BUTTON_W + CARD_PAD * 2, (count - 1) * BUTTON_STEP + BUTTON_H + (ContinueButton.Visible ? 30 : 0) + CARD_PAD * 2);
            foreach (var button in new[] { ContinueButton, PlayButton, MultiButton, SettingsButton, QuitButton })
            {
                if (!button.Visible) continue;
                button.Position = new Vector2(bx, by);
                by += BUTTON_STEP;
                if (button == ContinueButton)
                {
                    //the game it continues
                    CurrentName.Position = new Vector2(bx - 100, by - 14);
                    CurrentName.Size = new Vector2(BUTTON_W + 200, 24);
                    by += 30;
                }
            }
        }


    }

    /// <summary>A dark, softly outlined card used by the menu overlays.</summary>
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
            UIRounded.DrawPanel(this, batch, Vector2.Zero, Size, 28,
                new Color(16, 38, 76) * 0.80f, new Color(8, 22, 48) * 0.86f, Color.White * 0.12f, 0.05f, 0.40f);
        }
    }

    /// <summary>Start-menu-only artwork, scaled to cover the window without affecting game screens.</summary>
    public class UIMenuMosaicBackground : UIElement
    {
        private readonly Texture2D Background;
        public Vector2 Size;
        public Vector2 ShadeCenter, ShadeSize; //relative to the centre of the window
        public float Alpha { get; set; } = 1f;

        public UIMenuMosaicBackground()
        {
            Background = Content.Get().CustomUI.Get("menu_mosaic.png").Get(GameFacade.GraphicsDevice);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible || Size.X <= 0 || Size.Y <= 0) return;
            var scale = Math.Max(Size.X / Background.Width, Size.Y / Background.Height);
            var drawn = new Vector2(Background.Width, Background.Height) * scale;
            DrawLocalTexture(batch, Background, null, drawn / -2, new Vector2(scale), Color.White * Alpha);
            //A navy veil keeps the logo and the glass controls readable.
            UIRounded.Draw(this, batch, Size / -2, Size, 0, new Color(8, 20, 44) * (0.30f * Alpha));
            //a soft shade behind the logo and the greeting
            if (ShadeSize.X > 0) UIRounded.DrawGlow(this, batch, ShadeCenter, ShadeSize, Color.Black * (0.55f * Alpha));
        }
    }

    /// <summary>A translucent rounded menu control with a brighter hover state.</summary>
    public class UIMenuBubbleButton : UIElement
    {
        private const int HEIGHT = 76;
        private int _Width;
        private bool Hovered, Pressed;
        private readonly bool Primary;
        private UIMouseEventRef MouseListener;

        public string Caption;
        public bool Disabled;
        /// <summary>Shown as chosen (a tool, a toggle): the primary look.</summary>
        public bool Selected;
        public event Action<UIElement> OnButtonClick;
        public TextStyle CaptionStyle;

        public int Width
        {
            get => _Width;
            set
            {
                _Width = value;
                if (MouseListener != null)
                {
                    MouseListener.Region.Width = _Width;
                    MouseListener.Region.Height = HEIGHT;
                }
            }
        }

        public UIMenuBubbleButton(bool primary)
        {
            Primary = primary;
            CaptionStyle = TextStyle.DefaultButton.Clone();
            CaptionStyle.Size = 31;
            CaptionStyle.Color = Color.White;
            CaptionStyle.DisabledColor = Color.White * 0.38f;
            MouseListener = ListenForMouse(new Rectangle(0, 0, 1, HEIGHT), OnMouse);
        }

        private void OnMouse(UIMouseEventType type, UpdateState state)
        {
            if (Disabled) return;
            if (type == UIMouseEventType.MouseOver) Hovered = true;
            else if (type == UIMouseEventType.MouseOut) { Hovered = false; Pressed = false; }
            else if (type == UIMouseEventType.MouseDown) Pressed = true;
            else if (type == UIMouseEventType.MouseUp)
            {
                if (Pressed && Hovered) OnButtonClick?.Invoke(this);
                Pressed = false;
            }
        }

        public override Rectangle GetBounds() => new Rectangle(0, 0, _Width, HEIGHT);

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var accent = Simitone.Client.UI.Model.UIStyle.Current.Accent;
            var primary = Primary || Selected;
            var baseColor = primary ? new Color(48, 122, 106) : new Color(18, 43, 78);
            if (Disabled) baseColor *= 0.45f;
            var outer = Hovered && !Disabled ? Color.White * 0.38f : Color.White * 0.16f;
            var face = Hovered && !Disabled ? Color.Lerp(baseColor, accent, primary ? 0.32f : 0.18f) : baseColor;
            if (Pressed) face *= 0.74f;

            var top = Color.Lerp(face, Color.White, 0.10f) * 0.94f;
            var bottom = Color.Lerp(face, Color.Black, 0.18f) * 0.94f;
            var border = primary ? accent * (Hovered && !Disabled ? 0.95f : 0.60f) : outer;
            UIRounded.DrawPanel(this, batch, Vector2.Zero, new Vector2(_Width, HEIGHT), HEIGHT / 2 - 8, top, bottom, border, Hovered ? 0.14f : 0.09f, Disabled ? 0.15f : 0.35f);

            var state = Disabled ? UIElementState.Disabled : UIElementState.Normal;
            DrawLocalString(batch, Caption, Vector2.Zero, CaptionStyle, new Rectangle(0, 0, _Width, HEIGHT), TextAlignment.Center | TextAlignment.Middle, Rectangle.Empty, state);
        }
    }

    /// <summary>"Create a World" on the start menu: a little generated island in a glass button.</summary>
    public class UIWorldIconButton : UIElement
    {
        public event Action OnClick;
        private static Texture2D Island;
        private bool Hover, Down;
        public const int SIZE = 108;

        public UIWorldIconButton()
        {
            ListenForMouse(new Rectangle(0, 0, SIZE, SIZE), (type, state) =>
            {
                if (type == UIMouseEventType.MouseOver) Hover = true;
                else if (type == UIMouseEventType.MouseOut) { Hover = false; Down = false; }
                else if (type == UIMouseEventType.MouseDown) Down = true;
                else if (type == UIMouseEventType.MouseUp) { if (Down && Hover) OnClick?.Invoke(); Down = false; }
            });
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            if (Island == null || Island.IsDisposed)
            {
                var w = WorldMap.New(20261);
                Island = new Texture2D(GameFacade.GraphicsDevice, WorldMap.SIZE, WorldMap.SIZE);
                Island.SetData(w.TopDown());
            }
            var grow = Down ? -4 : (Hover ? 4 : 0);
            var pos = new Vector2(-grow / 2f);
            var size = new Vector2(SIZE + grow);
            UIRounded.DrawPanel(this, batch, pos, size, 28, new Color(22, 60, 108) * 0.95f, new Color(10, 30, 62) * 0.97f,
                Hover ? Simitone.Client.UI.Model.UIStyle.Current.Accent * 0.9f : Color.White * 0.25f, 0.06f, 0.45f);
            var inset = 12f;
            var k = (size.X - inset * 2) / WorldMap.SIZE;
            DrawLocalTexture(batch, Island, null, pos + new Vector2(inset), new Vector2(k));
        }
    }
}
