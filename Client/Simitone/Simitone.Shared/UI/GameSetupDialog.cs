using Eto.Drawing;
using Eto.Forms;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Simitone.Windows.UI
{
    /// <summary>
    /// First start (macOS and Windows): where The Sims 1 is installed (Complete Collection or
    /// Legacy Collection) and the game language. Shown again when that folder disappears.
    /// </summary>
    public sealed class GameSetupDialog : Dialog<GameSetupSelection>
    {
        private readonly TextBox gamePath;
        private readonly DropDown language;
        private readonly List<LanguageChoice> languages;

        public GameSetupDialog(string configuredPath, byte configuredLanguage)
        {
            Title = "SimiOS";
            ClientSize = new Size(640, 380);
            Resizable = false;
            Padding = new Padding(28);

            languages = new List<LanguageChoice>
            {
                new("English (US)", 1), new("English (UK)", 2), new("Français", 3),
                new("Deutsch", 4), new("Italiano", 5), new("Español", 6),
                new("Nederlands", 7), new("Dansk", 8), new("Svenska", 9),
                new("Norsk", 10), new("Suomi", 11), new("Русский", 13),
                new("Português", 14), new("日本語", 15), new("Polski", 16)
            };

            gamePath = new TextBox { Text = configuredPath ?? string.Empty, ReadOnly = true };
            edition = new Label { Text = Describe(configuredPath) };
            language = new DropDown { DataStore = languages };
            language.SelectedIndex = Math.Max(0, languages.FindIndex(x => x.Code == configuredLanguage));

            var choose = new Button { Text = L("Choisir le dossier…", "Choose folder…") };
            choose.Click += (_, _) => ChooseGameFolder();
            var play = new Button { Text = L("Jouer", "Play") };
            play.Click += (_, _) => Play();
            var quit = new Button { Text = L("Quitter", "Quit") };
            quit.Click += (_, _) => Close(null);
            var settings = new GroupBox
            {
                Text = L("Paramètres", "Settings"),
                Content = new TableLayout
                {
                    Padding = new Padding(10),
                    Spacing = new Size(8, 6),
                    Rows = { new TableRow(new Label { Text = L("Langue du jeu", "Game language") }, language) }
                }
            };

            Content = new TableLayout
            {
                Spacing = new Size(10, 12),
                Rows =
                {
                    new TableRow(new Label { Text = "SimiOS", Font = new Font(SystemFont.Bold, 24) }),
                    new TableRow(new Label { Text = L("Choisissez le dossier des Sims 1 : Complete Collection ou Legacy Collection.", "Choose your The Sims 1 folder: Complete Collection or Legacy Collection.") }),
                    new TableRow(new Label { Text = L("Dossier du jeu", "Game folder"), Font = SystemFonts.Bold() }),
                    new TableRow(gamePath, choose),
                    new TableRow(edition),
                    new TableRow(settings),
                    new TableRow { ScaleHeight = true },
                    new TableRow(null, quit, play)
                }
            };
            DefaultButton = play;
            AbortButton = quit;
        }

        private void ChooseGameFolder()
        {
            using var picker = new SelectFolderDialog { Title = L("Choisissez le dossier principal de The Sims 1", "Choose the main The Sims 1 folder") };
            if (picker.ShowDialog(this) != DialogResult.Ok || string.IsNullOrWhiteSpace(picker.Directory)) return;
            var candidate = Normalize(picker.Directory);
            if (!IsGameFolder(candidate))
            {
                MessageBox.Show(this, L("Ce dossier ne contient pas GameData/Behavior.iff.\nChoisissez le dossier principal de The Sims 1.", "This folder has no GameData/Behavior.iff.\nChoose the main The Sims 1 folder."), L("Installation introuvable", "Installation not found"), MessageBoxType.Error);
                return;
            }
            gamePath.Text = candidate;
            edition.Text = Describe(candidate);
        }

        private void Play()
        {
            var path = Normalize(gamePath.Text);
            if (!IsGameFolder(path))
            {
                MessageBox.Show(this, L("Sélectionnez d’abord le dossier principal de The Sims 1.", "First select the main The Sims 1 folder."), L("Installation requise", "Installation required"), MessageBoxType.Warning);
                return;
            }
            var missing = MissingPacks(path);
            if (missing.Count > 0 && MessageBox.Show(this,
                L("Il manque des extensions dans ce dossier (" + string.Join(", ", missing) + ").\n" +
                "SimiOS est prévu pour la Complete Collection ou la Legacy Collection. Continuer quand même ?",
                "Some expansion packs are missing from this folder (" + string.Join(", ", missing) + ").\n" +
                "SimiOS is made for the Complete Collection or the Legacy Collection. Continue anyway?"),
                L("Installation incomplète", "Incomplete installation"), MessageBoxButtons.YesNo, MessageBoxType.Warning) != DialogResult.Yes)
                return;
            var selected = language.SelectedValue as LanguageChoice ?? languages.First();
            Close(new GameSetupSelection(path, selected.Code));
        }

        private readonly Label edition;

        //Livin' Large to Makin' Magic
        private static readonly string[] PACKS = { "ExpansionPack", "ExpansionPack2", "ExpansionPack3", "ExpansionPack4", "ExpansionPack5", "ExpansionPack6", "ExpansionPack7" };

        public static List<string> MissingPacks(string path) =>
            PACKS.Where(x => !Directory.Exists(Path.Combine(path, x))).ToList();

        private static string Describe(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !IsGameFolder(path)) return L("Aucun dossier choisi.", "No folder chosen.");
            var missing = MissingPacks(path);
            var legacy = Directory.Exists(Path.Combine(path, "Core")) || Directory.Exists(Path.Combine(path, "Deluxe"));
            var name = legacy ? "Legacy Collection" : "Complete Collection";
            return missing.Count == 0 ? name + L(" détectée, toutes les extensions sont là.", " found, with every expansion pack.")
                : L("Installation incomplète : " + missing.Count + " extension(s) manquante(s).", "Incomplete installation: " + missing.Count + " expansion pack(s) missing.");
        }

        /// <summary>The launcher speaks the computer's language (French or English).</summary>
        private static string L(string fr, string en) => Simitone.Client.Utils.SystemLanguage.T(fr, en);

        public static bool IsGameFolder(string path) => File.Exists(Path.Combine(path, "GameData", "Behavior.iff"));
        private static string Normalize(string path) => (path ?? string.Empty).Replace('\\', '/').TrimEnd('/') + "/";
    }

    public sealed record GameSetupSelection(string Path, byte LanguageCode);
    public sealed record LanguageChoice(string Name, byte Code)
    {
        public override string ToString() => Name;
    }
}
