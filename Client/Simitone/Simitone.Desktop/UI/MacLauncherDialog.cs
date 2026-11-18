using Eto.Drawing;
using Eto.Forms;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Simitone.Windows.UI
{
    /// <summary>Native macOS start screen for the packaged game.</summary>
    public sealed class MacLauncherDialog : Dialog<MacLaunchSelection>
    {
        private readonly TextBox gamePath;
        private readonly DropDown language;
        private readonly List<LanguageChoice> languages;

        public MacLauncherDialog(string configuredPath, byte configuredLanguage)
        {
            Title = "Simitone";
            ClientSize = new Size(620, 350);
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
            language = new DropDown { DataStore = languages };
            language.SelectedIndex = Math.Max(0, languages.FindIndex(x => x.Code == configuredLanguage));

            var choose = new Button { Text = "Choisir le dossier…" };
            choose.Click += (_, _) => ChooseGameFolder();
            var play = new Button { Text = "Jouer" };
            play.Click += (_, _) => Play();
            var quit = new Button { Text = "Quitter" };
            quit.Click += (_, _) => Close(null);
            var settings = new GroupBox
            {
                Text = "Paramètres",
                Content = new TableLayout
                {
                    Padding = new Padding(10),
                    Spacing = new Size(8, 6),
                    Rows = { new TableRow(new Label { Text = "Langue du jeu" }, language) }
                }
            };

            Content = new TableLayout
            {
                Spacing = new Size(10, 12),
                Rows =
                {
                    new TableRow(new Label { Text = "Simitone", Font = new Font(SystemFont.Bold, 24) }),
                    new TableRow(new Label { Text = "Lance The Sims 1 depuis vos fichiers déjà installés." }),
                    new TableRow(new Label { Text = "Dossier du jeu", Font = SystemFonts.Bold() }),
                    new TableRow(gamePath, choose),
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
            using var picker = new SelectFolderDialog { Title = "Choisissez le dossier principal de The Sims 1" };
            if (picker.ShowDialog(this) != DialogResult.Ok || string.IsNullOrWhiteSpace(picker.Directory)) return;
            var candidate = Normalize(picker.Directory);
            if (!IsGameFolder(candidate))
            {
                MessageBox.Show(this, "Ce dossier ne contient pas GameData/Behavior.iff.\nChoisissez le dossier principal de The Sims 1.", "Installation introuvable", MessageBoxType.Error);
                return;
            }
            gamePath.Text = candidate;
        }

        private void Play()
        {
            var path = Normalize(gamePath.Text);
            if (!IsGameFolder(path))
            {
                MessageBox.Show(this, "Sélectionnez d’abord le dossier principal de The Sims 1.", "Installation requise", MessageBoxType.Warning);
                return;
            }
            var selected = language.SelectedValue as LanguageChoice ?? languages.First();
            Close(new MacLaunchSelection(path, selected.Code));
        }

        private static bool IsGameFolder(string path) => File.Exists(Path.Combine(path, "GameData", "Behavior.iff"));
        private static string Normalize(string path) => (path ?? string.Empty).Replace('\\', '/').TrimEnd('/') + "/";
    }

    public sealed record MacLaunchSelection(string Path, byte LanguageCode);
    public sealed record LanguageChoice(string Name, byte Code)
    {
        public override string ToString() => Name;
    }
}
