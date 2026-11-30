using FSO.Common.Rendering.Framework.Model;
using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Model;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Utils;
using FSO.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Screens;
using SimiOS.Client.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SimiOS.Client.UI.Panels
{
    /// <summary>
    /// Start menu. Home: the logo and, centred under it, Play, Multiplayer, Settings, Quit. Play and Multiplayer open
    /// the games page (load a save, or start a new one in a chosen city) in place of the home.
    /// </summary>
    public class UIMainMenu : UIContainer
    {
        public event Action OnPlay;

        private UIContainer Home;
        /// <summary>Bottom right: SimiOS updates (UpdateService).</summary>
        private UIUpdateButton UpdateButton;
        /// <summary>Bottom left: "SimiOS is a fork of Simitone", with Simitone's icon (a link to its page).</summary>
        private UIForkCredit ForkCredit;
        private UIGamesPage Games;
        private UIMenuBubbleButton ContinueButton, PlayButton, SettingsButton, MultiButton, CreditsButton, QuitButton;
        private UILabel ContinueLabel, Greeting, CurrentName;
        private UISimiOSLogo Logo;
        private UIMenuMosaicBackground MenuBackground;
        private UIMenuCard HomeCard;
        private SaveManager.SaveInfo CurrentSave;
        private UIMenuDancers Dancers;

        private const int BUTTON_W = 380, BUTTON_STEP = 104, BUTTON_H = 76, CARD_PAD = 32;

        public static UIMainMenu Current;
        /// <summary>The start menu is on screen (the neighbourhood behind it stays silent).</summary>
        public static bool Showing;
        public void NextCity() => Games?.NextCity();
        public void Play() => OnPlay?.Invoke();

        public override void Removed()
        {
            base.Removed();
            Showing = false;
            MenuMusic.Stop(); //into the game: the neighbourhood's music
            (GameFacade.Screens.CurrentUIScreen as SimiOS.Client.UI.Screens.TS1GameScreen)?.TS1NeighPanel?.PlaySounds();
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

        private void CloseGames()
        {
            if (Games == null) return;
            Remove(Games);
            Games = null;
        }

        public UIMainMenu()
        {
            Current = this;
            Showing = true;
            //the neighbourhood behind stops its music and ambience: only the menu's plays (they overlapped)
            (GameFacade.Screens.CurrentUIScreen as SimiOS.Client.UI.Screens.TS1GameScreen)?.TS1NeighPanel?.StopSounds();
            FSO.HIT.HITVM.Get().StopMusic();
            //A randomly chosen Sims 1 expansion theme for this visit to the menu.
            MenuMusic.Play();
            //This artwork belongs to the start menu only. It is removed with this panel when a
            //neighbourhood or a lot is entered.
            MenuBackground = new UIMenuMosaicBackground();
            Add(MenuBackground);
            Dancers = new UIMenuDancers();
            Add(Dancers);
            Logo = new UISimiOSLogo() { Stacked = true };
            Add(Logo);
            Home = new UIContainer();
            UpdateButton = new UIUpdateButton();
            ForkCredit = new UIForkCredit();
            Add(Home);
            //(no box behind the main buttons any more: they stand on the wall by themselves)
            HomeCard = new UIMenuCard() { Visible = false };
            Home.Add(HomeCard);

            CurrentSave = SaveManager.List().FirstOrDefault(SaveManager.IsCurrent);
            CurrentName = Text(Home, CurrentSave == null ? "" : Short(CurrentSave.Name, 34) + " · " + SaveManager.CityName(CurrentSave.City), 18, new Color(220, 240, 235));
            CurrentName.Alignment = TextAlignment.Center | TextAlignment.Top;
            CurrentName.Visible = false; //(the games page shows which game is current)

            //Play: the games page, to load a game or start a new one (no "Continue": the player picks)
            ContinueButton = new UIMenuBubbleButton(true) { Caption = Lang.T("Jouer", "Play"), Width = BUTTON_W };
            ContinueButton.OnButtonClick += (btn) => ShowSaves(false);
            Home.Add(ContinueButton);

            PlayButton = new UIMenuBubbleButton(false) { Caption = "", Width = BUTTON_W, Visible = false }; //(merged into Play)
            Home.Add(PlayButton);

            MultiButton = new UIMenuBubbleButton(false) { Caption = Lang.T("Multijoueur", "Multiplayer"), Width = BUTTON_W };
            MultiButton.OnButtonClick += (btn) => ShowSaves(true);
            Home.Add(MultiButton);

            SettingsButton = new UIMenuBubbleButton(false) { Caption = Lang.T("Réglages", "Settings"), Width = BUTTON_W };
            SettingsButton.OnButtonClick += (btn) => UIScreen.GlobalShowDialog(new UISettingsDialog(true), true);
            Home.Add(SettingsButton);

            CreditsButton = new UIMenuBubbleButton(false) { Caption = Lang.T("Crédits", "Credits"), Width = BUTTON_W };
            CreditsButton.OnButtonClick += (btn) => ShowCredits();
            Home.Add(CreditsButton);

            QuitButton = new UIMenuBubbleButton(false) { Caption = Lang.T("Quitter", "Quit"), Width = BUTTON_W };
            QuitButton.OnButtonClick += (btn) => GameFacade.Game.Exit();
            Home.Add(QuitButton);

            foreach (var button in new[] { ContinueButton, MultiButton, SettingsButton, CreditsButton, QuitButton })
                button.CornerRadius = 24;

            //"Bonjour (name), jouons avec la vie !" under the logo
            Greeting = Text(this, "", 26, Color.White);
            Greeting.Alignment = TextAlignment.Center | TextAlignment.Top;
            Greeting.CaptionStyle.Shadow = true;
            RefreshGreeting();
            //first start: who is playing (kept for good)
            if (!PlayerProfile.HasName && (!TestMode.Enabled || Environment.GetEnvironmentVariable("SIMIOS_TEST_ASKNAME") == "1")) GameThread.NextUpdate((st) => AskName());

            Layout();
        }

        /// <summary>
        /// Everyone who worked on FreeSO and Simitone, the projects SimiOS is built on (their GitHub contributors,
        /// riperiperi/FreeSO, riperiperi/Simitone and alexjyong/Simitone, November 2026).
        /// </summary>
        private static readonly string[] FreeSOContributors =
        {
            "riperiperi", "ddfczm", "Afr0", "TheArchitectFreeSO", "tonytins", "thertzelle", "dotequals", "Cosmatevs", "andrewknoll",
            "JDrocks450", "simptomo", "francot514", "LazyDuchess", "ItsSim", "fHachenberg", "AstroPsynapse", "Bengrs",
            "Cowplant-Simmer-Collin", "Bxil", "cxong", "DarkKostas", "kaetemi", "HeyItsTigR", "SegerEnd", "inb40"
        };
        private static readonly string[] SimitoneContributors = { "riperiperi", "alexjyong", "sithtoast", "SegerEnd", "JDrocks450", "simptomo" };

        private const string RemeshGitHub = "https://github.com/riperiperi/FSO.Remeshes";
        private const string RemeshForum = "https://forum.freeso.org/threads/fso-remeshes-official-repository.6775/";

        /// <summary>
        /// The 3D remeshes' section: the creators of the FreeSO community's hand-made 3D models (FSO.Remeshes) the
        /// game uses in 3D mode, from Content/MeshReplace/remesh_credits.json (written by Tools/import-remeshes.py).
        /// </summary>
        private static string RemeshCredits()
        {
            var names = new List<string>();
            try
            {
                var path = Path.Combine(FSO.Common.FSOEnvironment.ContentDir, "MeshReplace", "remesh_credits.json");
                using (var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)))
                    foreach (var creator in doc.RootElement.GetProperty("creators").EnumerateArray())
                        names.Add(creator.GetProperty("name").GetString());
            }
            catch (Exception e) { Console.WriteLine("remesh credits: " + e.Message); }
            if (names.Count == 0) return "";
            return Lang.T("\n\nRemeshes 3D\nLes modèles 3D faits à la main par la communauté FreeSO (FSO.Remeshes), pour le mode 3D. Merci à leurs créateurs :\n",
                          "\n\n3D Remeshes\nThe FreeSO community's hand-made 3D models (FSO.Remeshes), for the 3D mode. Thank you to their creators:\n")
                + string.Join(" · ", names);
        }

        public static UIMobileAlert LastCredits; //(tests)
        public void ShowCredits()
        {
            var message = Lang.T("Merci à toutes les personnes qui ont travaillé sur FreeSO et Simitone : sans elles, ce travail n'aurait pas pu voir le jour.",
                                 "Thank you to everyone who worked on FreeSO and Simitone: without them, this work could never have been done.")
                + "\n\nFreeSO\n" + string.Join(" · ", FreeSOContributors)
                + "\n\nSimitone\n" + string.Join(" · ", SimitoneContributors)
                + "\n\n" + Lang.T("Saisons", "Seasons")
                + "\n" + Lang.T("Météo et saisons inspirées de Plumbob Engine", "Weather and seasons inspired by Plumbob Engine") + " · testinglol (GitHub)"
                + "\n" + Lang.T("Objets, calendrier, carrières et fêtes de « The Sims: Seasons », extension non officielle de SimReMods (moteur d'après SimsModLoader) · objets créés avec ts1-compiler et ts1-renderer de mixiate",
                                 "Objects, calendar, careers and holidays from \"The Sims: Seasons\", the unofficial expansion by SimReMods (engine after SimsModLoader) · objects made with mixiate's ts1-compiler and ts1-renderer")
                + RemeshCredits();
            //the list is long: the text gets smaller until the window fits on the screen
            UIMobileAlert credits = null;
            var screenH = UIScreen.Current?.ScreenHeight ?? 720;
            for (int size = 15; size >= 9; size--)
            {
                UIMobileAlert made = null;
                made = new UIMobileAlert(new UIAlertOptions
                {
                    Title = Lang.T("Crédits", "Credits"),
                    Message = message,
                    TextSize = size,
                    //the links, then the trademarks in small at the very bottom
                    GenericAddition = new UILinkRow(
                        Lang.T("Les Sims et Les Sims Online sont des marques d'Electronic Arts.", "The Sims and The Sims Online are trademarks of Electronic Arts."),
                        ("FSO.Remeshes", RemeshGitHub), (Lang.T("Forum FreeSO", "FreeSO forum"), RemeshForum),
                        ("Plumbob Engine", "https://github.com/testinglol/plumbob-engine"),
                        ("The Sims: Seasons", "https://github.com/SimReMods/Seasons")),
                    Buttons = UIAlertButton.Ok((b) => made.Close())
                }, centerMessage: true);
                credits = made;
                if (made.Height <= screenH - 30) break;
            }
            LastCredits = credits;
            UIScreen.GlobalShowDialog(credits, true);
        }

        /// <summary>The game "Continue" goes on with (it may have been deleted meanwhile).</summary>
        private void RefreshContinue()
        {
            CurrentSave = SaveManager.List().FirstOrDefault(SaveManager.IsCurrent);
            CurrentName.Caption = CurrentSave == null ? "" : Short(CurrentSave.Name, 34) + " · " + SaveManager.CityName(CurrentSave.City);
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
            if (Environment.GetEnvironmentVariable("SIMIOS_TEST_BROWSER") == "1") UIScreen.GlobalShowDialog(new UIFolderBrowser("/Applications/Jeux"), true);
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
            //the SimiOS controls are sized for phones: scale the menu to the window
            var scale = Math.Clamp(screen.ScreenHeight / 1050f, 0.45f, 1f);
            ScaleX = ScaleY = scale;
            var w = (int)(screen.ScreenWidth / scale);
            var h = (int)(screen.ScreenHeight / scale);
            MenuBackground.Position = new Vector2(w / 2, h / 2);
            MenuBackground.Size = new Vector2(w, h);
            //the update button, bottom right, on the home screen (the games page has its Back button there)
            if (UpdateButton.Parent == null) Add(UpdateButton);
            UpdateButton.Position = new Vector2(w - UIUpdateButton.SIZE - 32, h - UIUpdateButton.SIZE - 32);
            UpdateButton.Visible = Games == null;
            if (ForkCredit.Parent == null) Add(ForkCredit);
            ForkCredit.Position = new Vector2(32, h - UIUpdateButton.SIZE / 2 - UIForkCredit.ICON / 2 - 32);
            ForkCredit.Visible = Games == null;
            Greeting.Size = new Vector2(w, 34);
            Greeting.Visible = Games == null && Greeting.Caption != "";
            Logo.Visible = true;

            MenuBackground.KeepCenterClear = Games == null;
            Dancers.Visible = Games == null;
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

            // The classic launcher-inspired diagonal, keeping the full menu buttons.
            var actions = new[] { ContinueButton, MultiButton, SettingsButton, CreditsButton, QuitButton };
            var top = Math.Max(20f, (h - 780f) / 2f);
            Logo.Position = new Vector2(w / 2f, top + 130);
            Logo.LogoScale = 0.72f;
            // Leave a deliberate breathing space between the tag line and the launcher actions.
            // The first action used to begin practically on the baseline of the greeting.
            Greeting.Position = new Vector2(0, top + 258);
            MenuBackground.ShadeCenter = Logo.Position + new Vector2(0, 40) - MenuBackground.Position;
            MenuBackground.ShadeSize = new Vector2(1100, 520);

            var bx = MathHelper.Clamp(w / 2f - 280f, 20f, Math.Max(20f, w - BUTTON_W - 205f));
            var by = top + 338;
            var arc = new[] { 0f, 62f, 124f, 176f, 212f };
            for (var i = 0; i < actions.Length; i++)
                actions[i].Position = new Vector2(bx + arc[i], by + i * BUTTON_STEP);

            // dancers: centred between the screen edge and the button column, each side
            Dancers.ScreenW = w;
            Dancers.LeftX = Math.Max(100, bx * 0.45f);
            Dancers.RightX = Math.Min(w - 100, bx + 520 + (w - bx - 520) * 0.5f);
            Dancers.DancerY = top + 270;
            Dancers.DancerH = h - Dancers.DancerY - 60;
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
            TSOLook.Panel(this, batch, Vector2.Zero, Size, 1f, 28, menu: true); //blue, tinted to the menu's background
        }
    }

    /// <summary>
    /// Start-menu-only wall of cards. The coloured backs turn over in a random order and reveal
    /// crops from the expansion-pack covers supplied for the menu.
    /// </summary>
    public class UIMenuMosaicBackground : UIElement
    {
        private const int COLS = 9, ROWS = 5;
        private const float FLIP_TIME = 1.1f;
        /// <summary>The share of cards showing a picture stays in this range: the plain background always shows.</summary>
        private const float MIN_SHOWN = 0.25f, MAX_SHOWN = 0.6f;

        private class Card
        {
            public int Cover, SourceIndex;
            public bool Front;              //showing (or turning to) its picture
            public float FlipStart = -100f; //when it last started turning
        }

        private readonly Texture2D[] Covers;
        private readonly Card[] Cards = new Card[COLS * ROWS];
        /// <summary>The wall's colour: the interface theme's (chosen in the settings, or at random each launch).</summary>
        private Color BackgroundColor => UITheme.Current.Background;
        private readonly Random Random;
        private float Elapsed, NextFlip = 0.6f;
        public Vector2 Size;
        public Vector2 ShadeCenter, ShadeSize; //relative to the centre of the window
        public float Alpha { get; set; } = 1f;

        public UIMenuMosaicBackground(bool loop = false)
        {
            Random = new Random(Environment.TickCount ^ Guid.NewGuid().GetHashCode());
            var ui = Content.Get().CustomUI;
            Covers = new[]
            {
                ui.Get("menu_blocks_unleashed.png").Get(GameFacade.GraphicsDevice),
                ui.Get("menu_blocks_houseparty.png").Get(GameFacade.GraphicsDevice),
                ui.Get("menu_blocks_vacation.png").Get(GameFacade.GraphicsDevice),
                ui.Get("menu_blocks_makinmagic.png").Get(GameFacade.GraphicsDevice),
                ui.Get("menu_blocks_hotdate.png").Get(GameFacade.GraphicsDevice)
            };
            for (int i = 0; i < Cards.Length; i++) Cards[i] = new Card();
        }

        private float FrontAmount(Card c)
        {
            var t = MathHelper.Clamp((Elapsed - c.FlipStart) / FLIP_TIME, 0f, 1f);
            return c.Front ? t : 1 - t;
        }

        /// <summary>
        /// Cards come and go at random, all the time: one turns over now and then, to its picture (a new one,
        /// not already showing) or back to the plain colour, keeping the share of pictures between
        /// MIN_SHOWN and MAX_SHOWN.
        /// </summary>
        /// <summary>
        /// The middle columns (behind the logo and the buttons) stay plain on the home screen: the buttons stand on the
        /// clean wall, framed by pictures on both sides, instead of on top of a jumble of images.
        /// </summary>
        public bool KeepCenterClear;
        private bool Allowed(Card c)
        {
            if (!KeepCenterClear) return true;
            var col = Array.IndexOf(Cards, c) % COLS;
            return col < 3 || col > 5;
        }

        private void FlipOne()
        {
            var settled = Cards.Where(c => Elapsed - c.FlipStart >= FLIP_TIME).ToList();
            //a picture left in the middle turns back first
            var stray = settled.FirstOrDefault(c => c.Front && !Allowed(c));
            if (stray != null) { stray.Front = false; stray.FlipStart = Elapsed; return; }
            var eligible = Cards.Where(Allowed).ToList();
            var shown = eligible.Count(c => c.Front) / (float)Math.Max(1, eligible.Count);
            bool show;
            if (shown < MIN_SHOWN) show = true;
            else if (shown >= MAX_SHOWN) show = false;
            else show = Random.NextDouble() < 0.5;
            var candidates = settled.Where(c => c.Front != show && (!show || Allowed(c))).ToList();
            if (candidates.Count == 0) return;
            var card = candidates[Random.Next(candidates.Count)];
            if (show)
            {
                //a picture not on the wall right now (5 covers x 9 crops)
                var used = new HashSet<int>(Cards.Where(c => c.Front).Select(c => c.Cover * 9 + c.SourceIndex));
                var free = Enumerable.Range(0, Covers.Length * 9).Where(x => !used.Contains(x)).ToList();
                var pick = free[Random.Next(free.Count)];
                card.Cover = pick / 9;
                card.SourceIndex = pick % 9;
            }
            card.Front = show;
            card.FlipStart = Elapsed;
        }

        public override void Update(UpdateState state)
        {
            Elapsed += (float)Math.Min(0.1, state.Time.ElapsedGameTime.TotalSeconds);
            if (Elapsed >= NextFlip)
            {
                FlipOne();
                //quick at first (the wall fills in), then a calm coming and going
                var shown = Cards.Where(Allowed).Count(c => c.Front) / (float)Math.Max(1, Cards.Count(Allowed));
                NextFlip = Elapsed + (shown < MIN_SHOWN ? 0.22f : 0.5f + (float)Random.NextDouble() * 0.9f);
            }
            base.Update(state);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible || Size.X <= 0 || Size.Y <= 0) return;
            UIRounded.Draw(this, batch, Size / -2, Size, 0, BackgroundColor * Alpha);

            var cell = new Vector2(Size.X / COLS, Size.Y / ROWS);
            var gap = MathHelper.Clamp(Math.Min(cell.X, cell.Y) * 0.035f, 5f, 12f);
            var cardSize = cell - new Vector2(gap);
            for (int i = 0; i < Cards.Length; i++) DrawCard(batch, Cards[i], i, cell, cardSize, gap);
        }

        private void DrawCard(UISpriteBatch batch, Card card, int index, Vector2 cell, Vector2 cardSize, float gap)
        {
            var progress = FrontAmount(card);
            if (progress <= 0f) return; //a plain cell: just the background colour
            var col = index % COLS;
            var row = index / COLS;
            var pos = Size / -2 + new Vector2(col * cell.X, row * cell.Y) + new Vector2(gap / 2);

            progress = progress * progress * (3f - 2f * progress); //smoothstep
            var front = progress >= 0.5f;
            var widthFactor = Math.Abs(progress * 2f - 1f);
            var visibleW = Math.Max(4f, cardSize.X * widthFactor);
            var drawPos = pos + new Vector2((cardSize.X - visibleW) / 2, 0);
            var drawSize = new Vector2(visibleW, cardSize.Y);

            if (!front)
            {
                //the back is the background colour: the card emerges from (or sinks into) the wall
                UIRounded.Draw(this, batch, drawPos + new Vector2(0, 3), drawSize, 10, Color.Black * (0.18f * Alpha));
                UIRounded.Draw(this, batch, drawPos, drawSize, 10, BackgroundColor * Alpha);
                return;
            }

            var texture = Covers[card.Cover];
            var sourceW = texture.Width / 3;
            var sourceH = texture.Height / 3;
            var source = new Rectangle((card.SourceIndex % 3) * sourceW, (card.SourceIndex / 3) * sourceH, sourceW, sourceH);
            UIRounded.Draw(this, batch, drawPos + new Vector2(0, 3), drawSize, 10, Color.Black * (0.22f * Alpha));
            UIRounded.Draw(this, batch, drawPos - new Vector2(2), drawSize + new Vector2(4), 12, Color.White * (0.52f * Alpha));
            DrawLocalTexture(batch, texture, source, drawPos,
                new Vector2(visibleW / source.Width, cardSize.Y / source.Height), Color.White * Alpha);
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
        public bool ArcStyle;
        public Texture2D Icon;
        public int CornerRadius = 12;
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
            CaptionStyle.Color = TSOLook.Text;
            CaptionStyle.DisabledColor = TSOLook.Text * 0.45f;
            CaptionStyle.Shadow = true;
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
            if (ArcStyle)
            {
                const int circle = 72;
                var circlePos = new Vector2(_Width - circle, 2);
                TSOLook.Button(this, batch, circlePos, new Vector2(circle), Primary || Selected,
                    Hovered, Pressed, Disabled, 1f, cornerRadius: circle / 2);
                if (Icon != null)
                {
                    var s = 44f / Math.Max(Icon.Width, Icon.Height);
                    var p = circlePos + (new Vector2(circle) - new Vector2(Icon.Width, Icon.Height) * s) / 2;
                    DrawLocalTexture(batch, Icon, null, p, new Vector2(s), Color.White * (Disabled ? 0.5f : 1f));
                }
                var arcState = Disabled ? UIElementState.Disabled : UIElementState.Normal;
                DrawLocalString(batch, Caption, Vector2.Zero, CaptionStyle, new Rectangle(0, 0, _Width - circle - 14, HEIGHT), TextAlignment.Right | TextAlignment.Middle, Rectangle.Empty, arcState);
                return;
            }
            //The Sims Online's glossy blue pill, cream caption
            TSOLook.Button(this, batch, Vector2.Zero, new Vector2(_Width, HEIGHT), Primary || Selected, Hovered, Pressed, Disabled, 1f, menu: true, cornerRadius: CornerRadius);
            var state = Disabled ? UIElementState.Disabled : UIElementState.Normal;
            DrawLocalString(batch, Caption, Vector2.Zero, CaptionStyle, new Rectangle(0, 0, _Width, HEIGHT), TextAlignment.Center | TextAlignment.Middle, Rectangle.Empty, state);
        }
    }

}
