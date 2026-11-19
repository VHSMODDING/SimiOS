using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using Simitone.Client.UI.Screens;
using Simitone.Client.Utils;
using System;
using System.Diagnostics;
using System.IO;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// Simitone settings: ages, traffic, weather, and changing the installation or language.
    /// Saved to config.ini when closed and applied to the game in progress.
    /// </summary>
    public class UISettingsDialog : UIMobileDialog
    {
        private int COL_W = 520;
        private GlobalSettings Settings = GlobalSettings.Default;

        private UIContainer Body;

        //everything below the title goes in the scaled body
        public new void Add(UIElement child) { if (Body == null) base.Add(child); else Body.Add(child); }

        public UISettingsDialog()
        {
            Caption = Lang.T("Réglages", "Settings");
            //the Simitone controls are sized for phones: scale the content to the window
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
            Text(col2, 255, Lang.T("Une voiture toutes les", "One car every"), 20);
            Stepper(col2, 290, () => Settings.TrafficIntervalSeconds, (v) => Settings.TrafficIntervalSeconds = v, 2, 2, 120, (v) => v + " s");

            //weather
            Title(col3, 88, Lang.T("Météo", "Weather"));
            var weather = new UIBigButton(false) { Width = COL_W };
            weather.Position = new Vector2(col3, 150);
            Action refreshWeather = () => weather.Caption = WeatherSettings.Label(Settings.WeatherMode);
            weather.OnButtonClick += (b) =>
            {
                var i = Array.IndexOf(WeatherSettings.Modes, Settings.WeatherMode);
                Settings.WeatherMode = WeatherSettings.Modes[(i + 1) % WeatherSettings.Modes.Length];
                refreshWeather();
            };
            refreshWeather();
            Add(weather);
            Text(col3, 255, Lang.T("Intensité", "Intensity"), 20);
            Stepper(col3, 290, () => Settings.WeatherIntensity, (v) => Settings.WeatherIntensity = v, 10, 0, 100, (v) => v + " %");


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
            Text(x, y, text, 26, Simitone.Client.UI.Model.UIStyle.Current.Accent);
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
            value.Size = new Vector2(COL_W - 200, 100);
            Add(value);

            Action refresh = () => value.Caption = format(get());
            minus.OnButtonClick += (b) => { set(Math.Max(min, get() - step)); refresh(); };
            plus.OnButtonClick += (b) => { set(Math.Min(max, get() + step)); refresh(); };
            set(Math.Min(max, Math.Max(min, get())));
            refresh();
        }

        private void ConfirmRelaunch()
        {
            UIMobileAlert confirm = null;
            confirm = new UIMobileAlert(new UIAlertOptions()
            {
                Title = Lang.T("Installation et langue", "Installation and language"),
                Message = Lang.T("SimiOS va redémarrer pour vous laisser choisir l'installation des Sims et la langue. Pensez à sauvegarder votre partie.", "SimiOS will restart to let you choose the Sims installation and the language. Remember to save your game."),
                Buttons = UIAlertButton.YesNo((b) =>
                {
                    confirm.Close();
                    Settings.ShowLauncher = true;
                    Settings.Save();
                    Relaunch();
                },
                (b) => confirm.Close())
            });
            UIScreen.GlobalShowDialog(confirm, true);
        }

        /// <summary>
        /// Starts a new copy of the game (the app bundle on macOS) and quits this one.
        /// </summary>
        private static void Relaunch()
        {
            try
            {
                //.../Simitone.Desktop.app/Contents/MacOS/ -> .../Simitone.Desktop.app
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
