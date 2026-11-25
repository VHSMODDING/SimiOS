using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.Model;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using SimiOS.Client.Utils;
using System;

namespace SimiOS.Client.UI.Panels
{
    /// <summary>
    /// The game's setup, in the game (no launcher, no system window).
    /// First start, in two steps: where The Sims 1 is (a new folder restarts the game), then the
    /// player's name (kept for good) and the language. From the settings: language and folder.
    /// Changing the language or the folder restarts the game.
    /// </summary>
    public class UISetupDialog : UIMobileDialog
    {
        public enum SetupStep { Folder, Name, Settings }

        public event Action OnDone;
        private readonly SetupStep Step;
        private UITextBox NameBox;
        private UILabel LanguageLabel, FolderLabel, ErrorLabel;
        private int LanguageIndex;
        private string Folder;
        private bool Focused;

        public UISetupDialog(SetupStep step) : base(true)
        {
            Step = step;
            Caption = step == SetupStep.Settings ? Lang.T("Installation et langue", "Installation and language") : Lang.T("Bienvenue dans SimiOS", "Welcome to SimiOS");
            Folder = GameSetup.CurrentPath;
            LanguageIndex = Math.Max(0, GameSetup.Languages.FindIndex(x => x.Item2 == GameSetup.CurrentLanguage));
            var y = 110;

            if (step != SetupStep.Name)
            {
                if (step == SetupStep.Folder)
                {
                    Text(Lang.T("Où sont installés Les Sims 1 ? Vérifiez le dossier trouvé, ou choisissez-en un autre.",
                                "Where is The Sims 1 installed? Check the folder found, or choose another one."), 19, Color.White, 60, y, Width - 120);
                    y += 70;
                }
                Text(Lang.T("Dossier des Sims 1", "The Sims 1 folder"), 19, UIStyle.Current.Accent, 60, y, 400);
                FolderLabel = Text("", 16, new Color(200, 200, 200), 60, y + 32, Width - 400);
                Button(Lang.T("Changer…", "Change…"), false, 260, Width - 320, y - 10, ChangeFolder);
                y += 100;
            }
            if (step == SetupStep.Name)
            {
                Text(Lang.T("Comment vous appelez-vous ? Ce nom sera affiché aux autres joueurs et ne pourra plus être changé.",
                            "What is your name? Other players will see it, and it cannot be changed later."), 19, Color.White, 60, y, Width - 120);
                y += 70;
                NameBox = new UITextBox();
                NameBox.MaxChars = PlayerProfile.MAX_LENGTH;
                var bg = new Texture2D(GameFacade.GraphicsDevice, 1, 1);
                bg.SetData(new Color[] { Color.White * 0.15f });
                NameBox.SetBackgroundTexture(bg, 0, 0, 0, 0);
                NameBox.TextMargin = new Rectangle(12, 10, 12, 10);
                NameBox.Alignment = TextAlignment.Center;
                NameBox.TextStyle = NameBox.TextStyle.Clone();
                NameBox.TextStyle.Size = 25;
                NameBox.TextStyle.Color = UIStyle.Current.Accent;
                NameBox.Position = new Vector2(80, y);
                NameBox.SetSize(Width - 160, 50);
                NameBox.OnEnterPress += (e) => Confirm();
                Add(NameBox);
                y += 80;
            }
            if (step != SetupStep.Folder)
            {
                Text(Lang.T("Langue du jeu", "Game language"), 19, UIStyle.Current.Accent, 60, y + 32, 300);
                Button("<", false, 90, Width - 470, y, () => { LanguageIndex = (LanguageIndex + GameSetup.Languages.Count - 1) % GameSetup.Languages.Count; Refresh(); });
                LanguageLabel = Text("", 22, Color.White, Width - 370, y + 30, 220);
                LanguageLabel.Alignment = TextAlignment.Center | TextAlignment.Top;
                Button(">", false, 90, Width - 150, y, () => { LanguageIndex = (LanguageIndex + 1) % GameSetup.Languages.Count; Refresh(); });
                y += 110;
            }

            ErrorLabel = Text("", 17, new Color(255, 170, 90), 60, y, Width - 120);
            y += 40;
            var caption = step == SetupStep.Folder ? Lang.T("Suivant", "Next") : step == SetupStep.Name ? Lang.T("Jouer", "Play") : Lang.T("Valider", "Done");
            Button(caption, true, 280, Width - 340, y, Confirm);
            if (step == SetupStep.Settings) Button(Lang.T("Annuler", "Cancel"), false, 260, 60, y, Close);
            SetHeight(y + 130);
            Refresh();
        }

        private UILabel Text(string text, int size, Color color, float x, float y, float w)
        {
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = size;
            label.CaptionStyle.Color = color;
            label.Caption = text;
            label.Position = new Vector2(x, y);
            label.Wrapped = true;
            label.Alignment = TextAlignment.Left | TextAlignment.Top;
            label.Size = new Vector2(w, 30);
            Add(label);
            return label;
        }

        private UIBigButton Button(string caption, bool green, int width, float x, float y, Action click)
        {
            var button = new UIBigButton(green) { Caption = caption, Width = width };
            button.CaptionStyle.Size = 26;
            button.Position = new Vector2(x, y);
            button.OnButtonClick += (b) => click();
            Add(button);
            return button;
        }

        private void Refresh()
        {
            if (LanguageLabel != null) LanguageLabel.Caption = GameSetup.Languages[LanguageIndex].Item1;
            if (FolderLabel != null)
            {
                var folder = Folder ?? "";
                FolderLabel.Caption = folder.Length > 60 ? "…" + folder.Substring(folder.Length - 59) : folder;
            }
        }

        /// <summary>The game's own folder browser (no system window).</summary>
        private void ChangeFolder()
        {
            var browser = new UIFolderBrowser(Folder);
            browser.OnChosen += (path) => { Folder = path; ErrorLabel.Caption = ""; Refresh(); };
            UIScreen.GlobalShowDialog(browser, true);
        }

        private void Confirm()
        {
            if (Step == SetupStep.Name && !PlayerProfile.SetOnce(NameBox.CurrentText))
            {
                ErrorLabel.Caption = Lang.T("Entrez un nom pour jouer.", "Enter a name to play.");
                return;
            }
            var language = GameSetup.Languages[LanguageIndex].Item2;
            var folderChanged = Step != SetupStep.Name && GameSetup.Normalize(Folder) != GameSetup.Normalize(GameSetup.CurrentPath);
            var languageChanged = Step != SetupStep.Folder && language != GameSetup.CurrentLanguage;
            // The very first setup has no running game data to compare with yet. Still
            // relaunch after choosing the language, so the content loaders start with
            // that language from process creation rather than retaining their default.
            var firstLanguageSetup = Step == SetupStep.Name && !GameSetup.FolderConfirmed;
            if (!folderChanged && !languageChanged && !firstLanguageSetup)
            {
                Close();
                if (Step == SetupStep.Folder)
                {
                    GameSetup.FolderConfirmed = true;
                    //next: the name and the language
                    var next = new UISetupDialog(SetupStep.Name);
                    next.OnDone += () => OnDone?.Invoke();
                    UIScreen.GlobalShowDialog(next, true);
                }
                else OnDone?.Invoke();
                return;
            }
            //the game data is read again: restart (after a new folder, the name is asked then)
            UIMobileAlert confirm = null;
            confirm = new UIMobileAlert(new UIAlertOptions()
            {
                Title = Lang.T("Redémarrage", "Restart"),
                Message = Lang.T("SimiOS va redémarrer pour charger la nouvelle langue ou installation. Pensez à sauvegarder votre partie.",
                                 "SimiOS will restart to load the new language or installation. Remember to save your game."),
                Buttons = UIAlertButton.Ok((b) =>
                {
                    confirm.Close();
                    GameSetup.ApplyAndRestart(Folder, language);
                })
            });
            UIScreen.GlobalShowDialog(confirm, true);
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            if (NameBox != null && !Focused)
            {
                //type straight away
                state.InputManager.SetFocus(NameBox);
                Focused = true;
            }
        }
    }
}
