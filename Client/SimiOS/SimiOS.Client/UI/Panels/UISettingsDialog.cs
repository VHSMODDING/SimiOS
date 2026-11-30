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
    /// SimiOS settings: ages, traffic, weather, and changing the installation or language.
    /// Saved to config.ini when closed and applied to the game in progress.
    /// </summary>
    public class UISettingsDialog : UIMobileDialog
    {
        private int COL_W = 520;
        private GlobalSettings Settings = GlobalSettings.Default;
        private UILabel restartNote;

        private UIContainer Body;

        //everything below the title goes in the scaled body
        public new void Add(UIElement child) { if (Body == null) base.Add(child); else Body.Add(child); }

        /// <summary>Opened from the start menu (not during a game): the settings kept in each lot can change.</summary>
        private readonly bool FromMenu;

        public UISettingsDialog(bool fromMenu = false) : base(true) //a window in The Sims Online's style, not the full-width band
        {
            FromMenu = fromMenu;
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

            //old age
            Title(col1, 88, Lang.T("Vieillissement", "Aging"));
            Toggle(col1, 150, () => Settings.AgingEnabled, (v) => Settings.AgingEnabled = v);
            Text(col1, 255, Lang.T("Enfance", "Childhood"), 20);
            Stepper(col1, 290, () => Settings.ChildhoodDays, (v) => Settings.ChildhoodDays = v, 5, 5, 365, (v) => v + Lang.T(" jours", " days"));
            Text(col1, 400, Lang.T("Âge adulte", "Adulthood"), 20);
            Stepper(col1, 435, () => Settings.AdultLifespanDays, (v) => Settings.AdultLifespanDays = v, 5, 5, 365, (v) => v + Lang.T(" jours", " days"));
            Text(col1, 545, Lang.T("Vieillesse", "Old age"), 20);
            Stepper(col1, 580, () => Settings.ElderDays, (v) => Settings.ElderDays = v, 5, 5, 365, (v) => v + Lang.T(" jours", " days"));

            //traffic
            Title(col2, 88, Lang.T("Trafic", "Traffic"));
            Toggle(col2, 150, () => Settings.TrafficEnabled, (v) => Settings.TrafficEnabled = v);

            //needs: TS1's speed, or slow (2/3 of it, as in the later games). Kept in each lot's state for multiplayer,
            //so it only changes from the start menu, between games.
            Title(col2, 245, Lang.T("Besoins", "Needs"));
            var needs = new UIBigButton(false) { Width = COL_W };
            needs.Position = new Vector2(col2, 305);
            Action refreshNeeds = () => needs.Caption = Settings.TS1SlowNeeds ? Lang.T("Lents", "Slow") : Lang.T("Par défaut", "Default");
            needs.OnButtonClick += (b) => { Settings.TS1SlowNeeds = !Settings.TS1SlowNeeds; refreshNeeds(); };
            refreshNeeds();
            MenuOnly(needs);
            Add(needs);

            //graphics: FreeSO's experimental 3D (objects rebuilt in 3D from their sprites), from the next launch
            Title(col2, 400, Lang.T("Graphismes", "Graphics"));
            var mode3d = new UIBigButton(false) { Width = COL_W };
            mode3d.Position = new Vector2(col2, 462);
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
            screenMode.Position = new Vector2(col2, 552);
            Action refreshScreen = () => screenMode.Caption = Settings.Windowed ? Lang.T("Fenêtre", "Window") : Lang.T("Plein écran", "Full screen");
            screenMode.OnButtonClick += (b) =>
            {
                Settings.Windowed = !Settings.Windowed;
                SimiOS.Client.SimiOSGame.ApplyFullScreen(!Settings.Windowed);
                refreshScreen();
            };
            refreshScreen();
            if (!OperatingSystem.IsMacOS()) Add(screenMode); //(not on the Mac: its full screen doesn't work with the game)
            //the interface's colour: random each launch (with the menu's wall), or one colour
            Title(col3, 400, Lang.T("Couleur de l'interface", "Interface colour"));
            var theme = new UIBigButton(false) { Width = COL_W };
            theme.Position = new Vector2(col3, 462);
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
            Text(col3, 540, Lang.T("Menu d'actions", "Action menu"), 20);
            pieColour.Position = new Vector2(col3, 575);
            Action refreshPie = () => pieColour.Caption = Settings.PieMenuThemed
                ? Lang.T("Couleur du thème", "Theme colour")
                : Lang.T("Bleu classique", "Classic blue");
            pieColour.OnButtonClick += (b) => { Settings.PieMenuThemed = !Settings.PieMenuThemed; refreshPie(); };
            refreshPie();
            Add(pieColour);

            restartNote = Text(col2, 650, Lang.T("Au prochain lancement du jeu", "From the next launch"), 18, new Color(200, 238, 245));
            restartNote.Visible = false;
            refresh3d();

            // Seasons follow the game calendar; the city's host controls this in multiplayer.
            Title(col3, 88, Lang.T("Saisons", "Seasons"));
            var weather = new UIBigButton(false) { Width = COL_W };
            weather.Position = new Vector2(col3, 150);
            var guestWeather = CityNet.Mode == CityNet.NetMode.Guest && CityNet.Connected;
            Action refreshWeather = () =>
            {
                var mode = guestWeather && CityNet.HostWeatherMode != null ? CityNet.HostWeatherMode : Settings.WeatherMode;
                weather.Caption = mode == "off" ? Lang.T("Désactivées", "Off") : Lang.T("Activées", "On");
            };
            weather.Disabled = guestWeather;
            if (guestWeather) weather.Tooltip = Lang.T("Les saisons sont réglées par l'hôte", "The host controls the seasons");
            weather.OnButtonClick += (b) =>
            {
                Settings.WeatherMode = Settings.WeatherMode == "off" ? "auto" : "off";
                refreshWeather();
                (GameFacade.Screens.CurrentUIScreen as TS1GameScreen)?.ApplySettings();
                SimiOS.Client.Utils.FreeWill.Apply(GameFacade.Screens.CurrentUIScreen as TS1GameScreen); //(the lot's objects follow it too)
            };
            refreshWeather();
            Add(weather);

            //the Sims' free will: they eat, sleep, wash, play and talk on their own when they feel like it
            Title(col3, 245, Lang.T("Autonomie des Sims", "Sims' free will"));
            Toggle(col3, 305, () => FSO.SimAntics.VM.FreeWillEnabled, (v) => SimiOS.Client.Utils.FreeWill.Set(v));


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
                Close();
            };
            Add(close);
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

        private void Toggle(int x, int y, Func<bool> get, Action<bool> set)
        {
            var btn = new UIBigButton(false) { Width = COL_W };
            btn.Position = new Vector2(x, y);
            Action refresh = () => btn.Caption = get() ? Lang.T("Activé", "On") : Lang.T("Désactivé", "Off");
            btn.OnButtonClick += (b) => { set(!get()); refresh(); };
            refresh();
            Add(btn);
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
