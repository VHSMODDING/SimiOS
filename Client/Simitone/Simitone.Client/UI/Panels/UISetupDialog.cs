using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.Model;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using Simitone.Client.Utils;
using System;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// The game's setup, in the game (no launcher): the player's name on the first start, the
    /// game language and The Sims installation folder. Changing the language or the folder
    /// restarts the game.
    /// </summary>
    public class UISetupDialog : UIMobileDialog
    {
        public event Action OnDone;
        private readonly bool AskName;
        private UITextBox NameBox;
        private UILabel LanguageLabel, FolderLabel, ErrorLabel;
        private int LanguageIndex;
        private string Folder;
        private bool Focused;

        public UISetupDialog(bool askName) : base(true)
        {
            AskName = askName;
            Caption = askName ? Lang.T("Bienvenue dans SimiOS", "Welcome to SimiOS") : Lang.T("Installation et langue", "Installation and language");
            Folder = GameSetup.CurrentPath;
            LanguageIndex = Math.Max(0, GameSetup.Languages.FindIndex(x => x.Item2 == GameSetup.CurrentLanguage));

            var y = 110;
            if (askName)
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

            //the game language
            Text(Lang.T("Langue du jeu", "Game language"), 19, UIStyle.Current.Accent, 60, y + 32, 300);
            Button("<", false, 90, Width - 470, y, () => { LanguageIndex = (LanguageIndex + GameSetup.Languages.Count - 1) % GameSetup.Languages.Count; Refresh(); });
            LanguageLabel = Text("", 22, Color.White, Width - 370, y + 30, 220);
            LanguageLabel.Alignment = TextAlignment.Center | TextAlignment.Top;
            Button(">", false, 90, Width - 150, y, () => { LanguageIndex = (LanguageIndex + 1) % GameSetup.Languages.Count; Refresh(); });
            y += 110;

            //the installation folder
            Text(Lang.T("Dossier des Sims 1", "The Sims 1 folder"), 19, UIStyle.Current.Accent, 60, y, 400);
            FolderLabel = Text("", 16, new Color(200, 200, 200), 60, y + 32, Width - 400);
            Button(Lang.T("Changer…", "Change…"), false, 260, Width - 320, y - 10, ChangeFolder);
            y += 90;

            ErrorLabel = Text("", 17, new Color(255, 170, 90), 60, y, Width - 120);
            y += 40;
            var ok = Button(askName ? Lang.T("Jouer", "Play") : Lang.T("Valider", "Done"), true, 280, Width - 340, y, Confirm);
            if (!askName) Button(Lang.T("Annuler", "Cancel"), false, 260, 60, y, Close);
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
            LanguageLabel.Caption = GameSetup.Languages[LanguageIndex].Item1;
            var folder = Folder ?? "";
            FolderLabel.Caption = folder.Length > 60 ? "…" + folder.Substring(folder.Length - 59) : folder;
        }

        private void ChangeFolder()
        {
            var chosen = GameSetup.ChooseFolder(Lang.T("Choisissez le dossier principal des Sims 1", "Choose the main The Sims 1 folder"));
            if (chosen == null) return;
            if (!GameSetup.IsGameFolder(chosen))
            {
                ErrorLabel.Caption = Lang.T("Ce dossier n'est pas celui des Sims 1 (GameData/Behavior.iff introuvable).", "This is not The Sims 1 folder (no GameData/Behavior.iff).");
                return;
            }
            ErrorLabel.Caption = "";
            Folder = chosen;
            Refresh();
        }

        private void Confirm()
        {
            if (AskName)
            {
                if (!PlayerProfile.SetOnce(NameBox.CurrentText))
                {
                    ErrorLabel.Caption = Lang.T("Entrez un nom pour jouer.", "Enter a name to play.");
                    return;
                }
            }
            var language = GameSetup.Languages[LanguageIndex].Item2;
            var changed = language != GameSetup.CurrentLanguage || GameSetup.Normalize(Folder) != GameSetup.Normalize(GameSetup.CurrentPath);
            if (!changed)
            {
                Close();
                OnDone?.Invoke();
                return;
            }
            //the game data is read again: restart
            UIMobileAlert confirm = null;
            confirm = new UIMobileAlert(new UIAlertOptions()
            {
                Title = Lang.T("Redémarrage", "Restart"),
                Message = Lang.T("SimiOS va redémarrer pour charger la nouvelle langue ou installation. Pensez à sauvegarder votre partie.",
                                 "SimiOS will restart to load the new language or installation. Remember to save your game."),
                Buttons = UIAlertButton.OkCancel((b) =>
                {
                    confirm.Close();
                    GameSetup.ApplyAndRestart(Folder, language);
                },
                (b) => confirm.Close())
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
