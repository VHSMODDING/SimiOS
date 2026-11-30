using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using SimiOS.Client.UI.Screens;
using SimiOS.Client.Utils;
using System;
using System.Diagnostics;
using System.IO;

namespace SimiOS.Client.UI.Panels
{
    /// <summary>
    /// SimiOS settings, in tabs: the game (aging, free will, needs, traffic), the seasons and environment (as in The
    /// Sims 3: Seasons: each season 3 to 28 days or off, the weathers, the temperature unit) and the display.
    /// Saved to config.ini when closed and applied to the game in progress.
    /// </summary>
    public class UISettingsDialog : UIMobileDialog
    {
        private int COL_W = 520;
        private GlobalSettings Settings = GlobalSettings.Default;
        private UILabel restartNote;

        private UIContainer Body;
        /// <summary>The tab being filled (its controls go in it), null for the controls under every tab.</summary>
        private UIContainer Page;
        private readonly System.Collections.Generic.List<UIContainer> Pages = new System.Collections.Generic.List<UIContainer>();
        private readonly System.Collections.Generic.List<UIBigButton> Tabs = new System.Collections.Generic.List<UIBigButton>();
        /// <summary>The last tab shown, opened again next time.</summary>
        private static int LastTab;
        public static UISettingsDialog Current; //(tests)

        //everything below the title goes in the scaled body, in the tab being filled
        public new void Add(UIElement child)
        {
            if (Body == null) base.Add(child);
            else if (Page != null) Page.Add(child);
            else Body.Add(child);
        }

        /// <summary>Opened from the start menu (not during a game): the settings kept in each lot can change.</summary>
        private readonly bool FromMenu;

        //the content of a tab starts under the tab row
        private const int TOP = 196;

        public UISettingsDialog(bool fromMenu = false) : base(true) //a window in The Sims Online's style, not the full-width band
        {
            FromMenu = fromMenu;
            Current = this;
            this.Width = Math.Min(1500, ScrWidth - 80); //(three columns)
            Caption = Lang.T("Réglages", "Settings");
            //the SimiOS controls are sized for phones: scale the content to the window
            var scale = Math.Clamp(ScrHeight / 1000f, 0.45f, 1f);
            Body = new UIContainer();
            Body.ScaleX = Body.ScaleY = scale;
            Body.Position = new Vector2(0, 80 - 80 * scale); //keep the content under the title bar
            base.Add(Body);
            SetHeight((int)(840 * scale) + 20);
            var Width = (int)(this.Width / scale);

            //three columns, as wide as the window allows
            const int gap = 50;
            COL_W = Math.Min(480, (Width - 120 - gap * 2) / 3);
            var col1 = (Width - (COL_W * 3 + gap * 2)) / 2;
            var col2 = col1 + COL_W + gap;
            var col3 = col2 + COL_W + gap;

            //the tabs, across the three columns
            var tabNames = new[] { Lang.T("Jeu", "Game"), Lang.T("Saisons et environnement", "Seasons & environment"), Lang.T("Affichage", "Display") };
            for (int i = 0; i < tabNames.Length; i++)
            {
                var tab = new UIBigButton(false) { Caption = tabNames[i], Width = COL_W };
                tab.Position = new Vector2(col1 + i * (COL_W + gap), 98);
                var index = i;
                tab.OnButtonClick += (b) => ShowTab(index);
                Tabs.Add(tab);
                Add(tab);
                var page = new UIContainer();
                Pages.Add(page);
                Body.Add(page);
            }
            //(a line under the tabs)
            var line = new UIImage(FSO.Common.Utils.TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice));
            line.Position = new Vector2(col1, 98 + UIBigButton.HEIGHT + 12);
            line.SetSize(COL_W * 3 + gap * 2, 2);
            line.BlendColor = TSOLook.Title * 0.6f;
            Add(line);

            // ---- Game ----
            Page = Pages[0];
            //old age
            Title(col1, TOP, Lang.T("Vieillissement", "Aging"));
            Toggle(col1, TOP + 55, () => Settings.AgingEnabled, (v) => Settings.AgingEnabled = v);
            Text(col1, TOP + 140, Lang.T("Enfance", "Childhood"), 20);
            Stepper(col1, TOP + 172, () => Settings.ChildhoodDays, (v) => Settings.ChildhoodDays = v, 5, 5, 365, (v) => v + Lang.T(" jours", " days"));
            Text(col1, TOP + 255, Lang.T("Âge adulte", "Adulthood"), 20);
            Stepper(col1, TOP + 287, () => Settings.AdultLifespanDays, (v) => Settings.AdultLifespanDays = v, 5, 5, 365, (v) => v + Lang.T(" jours", " days"));
            Text(col1, TOP + 370, Lang.T("Vieillesse", "Old age"), 20);
            Stepper(col1, TOP + 402, () => Settings.ElderDays, (v) => Settings.ElderDays = v, 5, 5, 365, (v) => v + Lang.T(" jours", " days"));

            //the Sims' free will: they eat, sleep, wash, play and talk on their own when they feel like it
            Title(col2, TOP, Lang.T("Autonomie des Sims", "Sims' free will"));
            Toggle(col2, TOP + 55, () => FSO.SimAntics.VM.FreeWillEnabled, (v) => SimiOS.Client.Utils.FreeWill.Set(v));

            //needs: TS1's speed, or slow (2/3 of it, as in the later games). Kept in each lot's state for multiplayer,
            //so it only changes from the start menu, between games.
            Title(col2, TOP + 150, Lang.T("Besoins", "Needs"));
            var needs = new UIBigButton(false) { Width = COL_W };
            needs.Position = new Vector2(col2, TOP + 205);
            Action refreshNeeds = () => needs.Caption = Settings.TS1SlowNeeds ? Lang.T("Lents", "Slow") : Lang.T("Par défaut", "Default");
            needs.OnButtonClick += (b) => { Settings.TS1SlowNeeds = !Settings.TS1SlowNeeds; refreshNeeds(); };
            refreshNeeds();
            MenuOnly(needs);
            Add(needs);

            //traffic
            Title(col3, TOP, Lang.T("Trafic", "Traffic"));
            Toggle(col3, TOP + 55, () => Settings.TrafficEnabled, (v) => Settings.TrafficEnabled = v);

            // ---- Seasons and environment ----
            Page = Pages[1];
            var guestWeather = CityNet.Mode == CityNet.NetMode.Guest && CityNet.Connected;
            var hostOnly = new System.Collections.Generic.List<UIBigButton>();
            Action applySeasons = () =>
            {
                (GameFacade.Screens.CurrentUIScreen as TS1GameScreen)?.ApplySettings();
                SimiOS.Client.Utils.FreeWill.Apply(GameFacade.Screens.CurrentUIScreen as TS1GameScreen); //(the lot's calendar and objects follow)
            };

            //seasons on or off (the city's host decides in multiplayer)
            Title(col1, TOP, Lang.T("Saisons", "Seasons"));
            var weather = new UIBigButton(false) { Width = COL_W };
            weather.Position = new Vector2(col1, TOP + 55);
            Action refreshWeather = () =>
            {
                var mode = guestWeather && CityNet.HostWeatherMode != null ? CityNet.HostWeatherMode : Settings.WeatherMode;
                weather.Caption = mode == "off" ? Lang.T("Désactivées", "Off") : Lang.T("Activées", "On");
            };
            weather.OnButtonClick += (b) =>
            {
                Settings.WeatherMode = Settings.WeatherMode == "off" ? "auto" : "off";
                refreshWeather();
                applySeasons();
            };
            refreshWeather();
            hostOnly.Add(weather);
            Add(weather);

            //the year: the sum of the seasons
            var yearLabel = Text(col1, TOP + 135, "", 20, new Color(200, 238, 245));
            Action refreshYear = () =>
            {
                var days = WeatherSettings.SeasonDays(Settings);
                var year = days[0] + days[1] + days[2] + days[3];
                yearLabel.Caption = Lang.T("Une année dure " + year + " jours", "A year lasts " + year + " days");
            };
            refreshYear();

            //temperatures in °C or °F (each player's own)
            Title(col1, TOP + 215, Lang.T("Température", "Temperature"));
            var unit = new UIBigButton(false) { Width = COL_W };
            unit.Position = new Vector2(col1, TOP + 270);
            Action refreshUnit = () => unit.Caption = Settings.TemperatureFahrenheit ? Lang.T("Fahrenheit (°F)", "Fahrenheit (°F)") : Lang.T("Celsius (°C)", "Celsius (°C)");
            unit.OnButtonClick += (b) => { Settings.TemperatureFahrenheit = !Settings.TemperatureFahrenheit; refreshUnit(); };
            refreshUnit();
            Add(unit);

            //each season: 3 to 28 days, or off (one at least stays on)
            Title(col2, TOP, Lang.T("Durée des saisons", "Season length"));
            var seasons = new (string name, Func<int> get, Action<int> set)[]
            {
                (Lang.T("Printemps", "Spring"), () => Settings.SeasonSpringDays, (v) => Settings.SeasonSpringDays = v),
                (Lang.T("Été", "Summer"), () => Settings.SeasonSummerDays, (v) => Settings.SeasonSummerDays = v),
                (Lang.T("Automne", "Autumn"), () => Settings.SeasonAutumnDays, (v) => Settings.SeasonAutumnDays = v),
                (Lang.T("Hiver", "Winter"), () => Settings.SeasonWinterDays, (v) => Settings.SeasonWinterDays = v),
            };
            Func<int> seasonsOn = () =>
            {
                int on = 0;
                foreach (var se in seasons) if (se.get() > 0) on++;
                return on;
            };
            for (int i = 0; i < seasons.Length; i++)
            {
                var se = seasons[i];
                Text(col2, TOP + 48 + i * 112, se.name, 20);
                var (minus, plus) = SeasonStepper(col2, TOP + 78 + i * 112, se.get, (v) => { se.set(v); refreshYear(); applySeasons(); }, () => seasonsOn() > 1);
                hostOnly.Add(minus);
                hostOnly.Add(plus);
            }

            //the weathers
            Title(col3, TOP, Lang.T("Météo", "Weather"));
            var weathers = new (string name, bool feminine, Func<bool> get, Action<bool> set)[]
            {
                (Lang.T("Pluie", "Rain"), true, () => Settings.WeatherRain, (v) => Settings.WeatherRain = v),
                (Lang.T("Neige", "Snow"), true, () => Settings.WeatherSnow, (v) => Settings.WeatherSnow = v),
                (Lang.T("Grêle", "Hail"), true, () => Settings.WeatherHail, (v) => Settings.WeatherHail = v),
                (Lang.T("Brouillard", "Fog"), false, () => Settings.WeatherFog, (v) => Settings.WeatherFog = v),
            };
            for (int i = 0; i < weathers.Length; i++)
            {
                var w = weathers[i];
                Text(col3, TOP + 48 + i * 112, w.name, 20);
                hostOnly.Add(Toggle(col3, TOP + 78 + i * 112, w.get, (v) => { w.set(v); applySeasons(); }, w.feminine));
            }
            if (guestWeather)
                foreach (var btn in hostOnly)
                {
                    btn.Disabled = true;
                    btn.Tooltip = Lang.T("Les saisons et la météo sont réglées par l'hôte", "The host sets the seasons and the weather");
                }

            // ---- Display ----
            Page = Pages[2];
            //graphics: FreeSO's experimental 3D (objects rebuilt in 3D from their sprites), from the next launch
            Title(col1, TOP, Lang.T("Graphismes", "Graphics"));
            var mode3d = new UIBigButton(false) { Width = COL_W };
            mode3d.Position = new Vector2(col1, TOP + 55);
            var started3D = FSO.Common.FSOEnvironment.Enable3D;
            Action refresh3d = () =>
            {
                var want3D = Settings.GlobalGraphicsMode == (int)FSO.LotView.Model.GlobalGraphicsMode.Full3D;
                mode3d.Caption = want3D ? Lang.T("3D (expérimental)", "3D (experimental)") : "2D";
            };
            mode3d.OnButtonClick += (b) =>
            {
                var want3D = Settings.GlobalGraphicsMode == (int)FSO.LotView.Model.GlobalGraphicsMode.Full3D;
                Settings.GlobalGraphicsMode = (int)(want3D ? FSO.LotView.Model.GlobalGraphicsMode.Full2D : FSO.LotView.Model.GlobalGraphicsMode.Full3D);
                refresh3d();
                restartNote.Visible = (Settings.GlobalGraphicsMode == (int)FSO.LotView.Model.GlobalGraphicsMode.Full3D) != started3D;
            };
            Add(mode3d);
            //full screen or a window, at once (Windows and Mac)
            var screenMode = new UIBigButton(false) { Width = COL_W };
            screenMode.Position = new Vector2(col1, TOP + 145);
            Action refreshScreen = () => screenMode.Caption = Settings.Windowed ? Lang.T("Fenêtre", "Window") : Lang.T("Plein écran", "Full screen");
            screenMode.OnButtonClick += (b) =>
            {
                Settings.Windowed = !Settings.Windowed;
                SimiOS.Client.SimiOSGame.ApplyFullScreen(!Settings.Windowed);
                refreshScreen();
            };
            refreshScreen();
            if (!OperatingSystem.IsMacOS()) Add(screenMode); //(not on the Mac: its full screen doesn't work with the game)
            restartNote = Text(col1, OperatingSystem.IsMacOS() ? TOP + 140 : TOP + 230, Lang.T("Au prochain lancement du jeu", "From the next launch"), 18, new Color(200, 238, 245));
            restartNote.Visible = false;
            refresh3d();

            //the interface's colour: random each launch (with the menu's wall), or one colour
            Title(col2, TOP, Lang.T("Couleur de l'interface", "Interface colour"));
            var theme = new UIBigButton(false) { Width = COL_W };
            theme.Position = new Vector2(col2, TOP + 55);
            Action refreshTheme = () => theme.Caption = UITheme.Label(Settings.UITheme);
            theme.OnButtonClick += (b) =>
            {
                var options = UITheme.Settings;
                var i = Array.IndexOf(options, Settings.UITheme);
                Settings.UITheme = options[(i + 1) % options.Length];
                UITheme.Apply(Settings.UITheme); //(shown at once)
                refreshTheme();
            };
            refreshTheme();
            MenuOnly(theme);
            Add(theme);
            //the pie menu's buttons: in that colour, or the classic dark blue
            var pieColour = new UIBigButton(false) { Width = COL_W };
            Text(col2, TOP + 140, Lang.T("Menu d'actions", "Action menu"), 20);
            pieColour.Position = new Vector2(col2, TOP + 172);
            Action refreshPie = () => pieColour.Caption = Settings.PieMenuThemed
                ? Lang.T("Couleur du thème", "Theme colour")
                : Lang.T("Bleu classique", "Classic blue");
            pieColour.OnButtonClick += (b) => { Settings.PieMenuThemed = !Settings.PieMenuThemed; refreshPie(); };
            refreshPie();
            Add(pieColour);

            // ---- under every tab ----
            Page = null;
            //installation and language: needs a restart, since all game data is reloaded
            var install = new UIBigButton(false) { Caption = Lang.T("Installation / langue", "Installation / language"), Width = COL_W };
            install.CaptionStyle = install.CaptionStyle.Clone();
            install.CaptionStyle.Size = 28;
            install.Position = new Vector2(col2, 710);
            install.OnButtonClick += (btn) => ConfirmRelaunch();
            Add(install);

            //back to the start menu (saves, city, multiplayer), from the neighbourhood only
            var screen = GameFacade.Screens.CurrentUIScreen as TS1GameScreen;
            if (screen != null && screen.vm == null)
            {
                var menu = new UIBigButton(false) { Caption = Lang.T("Menu principal", "Main menu"), Width = COL_W };
                menu.Position = new Vector2(col1, 710);
                menu.OnButtonClick += (btn) =>
                {
                    Settings.Save();
                    Close();
                    GameController.ReturnToMainMenu();
                };
                Add(menu);
            }

            var close = new UIBigButton(true) { Caption = Lang.T("Fermer", "Close"), Width = COL_W };
            close.Position = new Vector2(col3, 710);
            close.OnButtonClick += (btn) =>
            {
                Settings.Save();
                (GameFacade.Screens.CurrentUIScreen as TS1GameScreen)?.ApplySettings();
                if (Current == this) Current = null;
                Close();
            };
            Add(close);

            ShowTab(Math.Clamp(LastTab, 0, Pages.Count - 1));
        }

        /// <summary>Shows one tab's page and lights its button.</summary>
        public void ShowTab(int index)
        {
            LastTab = index;
            for (int i = 0; i < Pages.Count; i++)
            {
                Pages[i].Visible = i == index;
                Tabs[i].Selected = i == index;
            }
        }

        /// <summary>
        /// A setting changed from the start menu only: greyed out during a game, its tooltip says where to change it.
        /// </summary>
        public static UIBigButton LastMenuOnly; //(tests: the mouse over it)
        private void MenuOnly(UIBigButton btn)
        {
            if (FromMenu) return;
            LastMenuOnly = btn;
            btn.Disabled = true;
            btn.Tooltip = Lang.T("Revenez au menu principal pour modifier ce réglage", "Go back to the main menu to change this setting");
        }

        private UILabel Text(int x, int y, string text, int size, Color? color = null)
        {
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = size;
            label.CaptionStyle.Color = color ?? Color.White;
            label.Caption = text;
            label.Position = new Vector2(x, y);
            Add(label);
            return label;
        }

        private void Title(int x, int y, string text)
        {
            Text(x, y, text, 26, TSOLook.Title);
        }

        private UIBigButton Toggle(int x, int y, Func<bool> get, Action<bool> set, bool feminine = false)
        {
            var btn = new UIBigButton(false) { Width = COL_W };
            btn.Position = new Vector2(x, y);
            Action refresh = () => btn.Caption = get() ? Lang.T(feminine ? "Activée" : "Activé", "On") : Lang.T(feminine ? "Désactivée" : "Désactivé", "Off");
            btn.OnButtonClick += (b) => { set(!get()); refresh(); };
            refresh();
            Add(btn);
            return btn;
        }

        /// <summary>
        /// A season's length: - and + step a day between 3 and 28; below 3 it is off (unless it is the last season on:
        /// "canTurnOff"), and + from off starts at 3.
        /// </summary>
        private (UIBigButton minus, UIBigButton plus) SeasonStepper(int x, int y, Func<int> get, Action<int> set, Func<bool> canTurnOff)
        {
            const int min = FSO.SimAntics.Utils.VMSeasons.MinDays, max = FSO.SimAntics.Utils.VMSeasons.MaxDays;
            var minus = new UIBigButton(false) { Caption = "-", Width = 100 };
            minus.Position = new Vector2(x, y);
            Add(minus);
            var plus = new UIBigButton(false) { Caption = "+", Width = 100 };
            plus.Position = new Vector2(x + COL_W - 100, y);
            Add(plus);
            var value = new UILabel();
            value.CaptionStyle = value.CaptionStyle.Clone();
            value.CaptionStyle.Size = 30;
            value.CaptionStyle.Color = Color.White;
            value.Alignment = TextAlignment.Center | TextAlignment.Middle;
            value.Position = new Vector2(x + 100, y);
            value.Size = new Vector2(COL_W - 200, UIBigButton.HEIGHT);
            Add(value);
            Func<int> norm = () => { var v = get(); return v <= 0 ? 0 : Math.Clamp(v, min, max); };
            Action refresh = () =>
            {
                var v = norm();
                value.Caption = v == 0 ? Lang.T("Désactivé", "Off") : v + Lang.T(" jours", " days");
                value.CaptionStyle.Color = v == 0 ? new Color(170, 170, 170) : Color.White;
            };
            minus.OnButtonClick += (b) =>
            {
                var v = norm();
                if (v == 0) return;
                if (v > min) set(v - 1);
                else if (canTurnOff()) set(0);
                refresh();
            };
            plus.OnButtonClick += (b) =>
            {
                var v = norm();
                set(v == 0 ? min : Math.Min(max, v + 1));
                refresh();
            };
            refresh();
            return (minus, plus);
        }

        private void Stepper(int x, int y, Func<int> get, Action<int> set, int step, int min, int max, Func<int, string> format)
        {
            var minus = new UIBigButton(false) { Caption = "-", Width = 100 };
            minus.Position = new Vector2(x, y);
            Add(minus);
            var plus = new UIBigButton(false) { Caption = "+", Width = 100 };
            plus.Position = new Vector2(x + COL_W - 100, y);
            Add(plus);

            var value = new UILabel();
            value.CaptionStyle = value.CaptionStyle.Clone();
            value.CaptionStyle.Size = 34;
            value.CaptionStyle.Color = Color.White;
            value.Alignment = TextAlignment.Center | TextAlignment.Middle;
            value.Position = new Vector2(x + 100, y);
            value.Size = new Vector2(COL_W - 200, UIBigButton.HEIGHT); //(level with the - and + buttons)
            Add(value);

            Action refresh = () => value.Caption = format(get());
            minus.OnButtonClick += (b) => { set(Math.Max(min, get() - step)); refresh(); };
            plus.OnButtonClick += (b) => { set(Math.Min(max, get() + step)); refresh(); };
            set(Math.Min(max, Math.Max(min, get())));
            refresh();
        }

        /// <summary>The language and The Sims folder, changed here (the game restarts if needed).</summary>
        private void ConfirmRelaunch()
        {
            UIScreen.GlobalShowDialog(new UISetupDialog(UISetupDialog.SetupStep.Settings), true);
        }

        /// <summary>
        /// Starts a new copy of the game (the app bundle on macOS) and quits this one.
        /// </summary>
        private static void Relaunch()
        {
            try
            {
                //.../SimiOS.Desktop.app/Contents/MacOS/ -> .../SimiOS.Desktop.app
                var bundle = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", ".."));
                if (OperatingSystem.IsMacOS() && bundle.EndsWith(".app"))
                    Process.Start("open", "-n \"" + bundle + "\"");
                else if (OperatingSystem.IsWindows() && Environment.ProcessPath != null)
                    Process.Start(Environment.ProcessPath);
            }
            catch (Exception) { }
            GameFacade.Game.Exit();
        }
    }
}
