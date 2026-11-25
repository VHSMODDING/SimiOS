using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using SimiOS.Client.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SimiOS.Client.UI.Panels
{
    /// <summary>
    /// Finding The Sims 1 folder in the game itself: shortcuts (installations found, Applications,
    /// home, disks), the folders inside the current one, and "Choose" once it is the game's folder.
    /// </summary>
    public class UIFolderBrowser : UIMobileDialog
    {
        public event Action<string> OnChosen;
        private string Current;
        private UIContainer List;
        private UILabel PathLabel, Hint;
        private UIBigButton ChooseButton;
        private int Page;
        private readonly bool AnyFolder;
        private readonly bool FamilyFile;
        private string SelectedFile;
        private const int ROWS = 7, ROW_H = 52;

        public UIFolderBrowser(string start, bool anyFolder = false, bool familyFile = false) : base(true)
        {
            AnyFolder = anyFolder;
            FamilyFile = familyFile;
            Caption = familyFile ? Lang.T("Choisissez une famille à importer", "Choose a family to import") : anyFolder ? Lang.T("Où enregistrer la famille ?", "Where should the family be saved?") : Lang.T("Où sont Les Sims 1 ?", "Where is The Sims 1?");
            var x = 50;
            //shortcuts
            var shortcuts = new List<Tuple<string, string>>();
            if (!anyFolder) foreach (var found in GameSetup.Detected) shortcuts.Add(Tuple.Create(Lang.T("Trouvé : ", "Found: ") + Path.GetFileName(found.TrimEnd('/')), found));
            if (!OperatingSystem.IsWindows()) shortcuts.Add(Tuple.Create("Applications", "/Applications"));
            shortcuts.Add(Tuple.Create(Lang.T("Départ", "Home"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
            if (OperatingSystem.IsWindows())
                foreach (var drive in Directory.GetLogicalDrives()) shortcuts.Add(Tuple.Create(drive, drive));
            else shortcuts.Add(Tuple.Create(Lang.T("Disques", "Disks"), "/Volumes"));
            var sx = x;
            foreach (var sc in shortcuts.Take(5))
            {
                var path = sc.Item2;
                var b = new UIBigButton(false) { Caption = sc.Item1, Width = 0 };
                b.CaptionStyle.Size = 18;
                b.Width = Math.Max(150, (int)b.CaptionStyle.MeasureString(sc.Item1).X + 60);
                b.Position = new Vector2(sx, 100);
                b.ScaleX = b.ScaleY = 0.7f;
                b.OnButtonClick += (bt) => Go(path);
                Add(b);
                sx += (int)(b.Width * 0.7f) + 12;
            }
            PathLabel = Label(17, UIStyle.Current.Accent, x, 180);
            var up = new UIBigButton(false) { Caption = Lang.T("< Dossier parent", "< Up"), Width = 300 };
            up.CaptionStyle.Size = 20;
            up.ScaleX = up.ScaleY = 0.7f;
            up.Position = new Vector2(Width - 50 - 300 * 0.7f, 160);
            up.OnButtonClick += (b) => { var parent = Directory.GetParent(Current); if (parent != null) Go(parent.FullName); };
            Add(up);
            List = new UIContainer();
            List.Position = new Vector2(x, 225);
            Add(List);
            var prev = new UIBigButton(false) { Caption = "<", Width = 80 };
            prev.ScaleX = prev.ScaleY = 0.6f;
            prev.Position = new Vector2(Width - 50 - 110, 225 + ROWS * ROW_H + 8);
            prev.OnButtonClick += (b) => { Page = Math.Max(0, Page - 1); Refresh(); };
            Add(prev);
            var next = new UIBigButton(false) { Caption = ">", Width = 80 };
            next.ScaleX = next.ScaleY = 0.6f;
            next.Position = new Vector2(Width - 50 - 50, 225 + ROWS * ROW_H + 8);
            next.OnButtonClick += (b) => { Page++; Refresh(); };
            Add(next);
            Hint = Label(16, new Color(200, 200, 200), x, 225 + ROWS * ROW_H + 20);
            var y = 225 + ROWS * ROW_H + 70;
            var cancel = new UIBigButton(false) { Caption = Lang.T("Annuler", "Cancel"), Width = 240 };
            cancel.Position = new Vector2(x, y);
            cancel.OnButtonClick += (b) => Close();
            Add(cancel);
            ChooseButton = new UIBigButton(true) { Caption = familyFile ? Lang.T("Importer ce fichier", "Import this file") : Lang.T("Choisir ce dossier", "Choose this folder"), Width = 420 };
            ChooseButton.CaptionStyle.Size = 24;
            ChooseButton.Position = new Vector2(Width - 50 - 420, y);
            ChooseButton.OnButtonClick += (b) => { if (FamilyFile ? File.Exists(SelectedFile) : Directory.Exists(Current) && (AnyFolder || GameSetup.IsGameFolder(Current))) { var chosen = FamilyFile ? SelectedFile : Current; Close(); OnChosen?.Invoke(chosen); } };
            Add(ChooseButton);
            SetHeight(y + 130);
            Go(Directory.Exists(start ?? "") ? start : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }

        private UILabel Label(int size, Color color, float x, float y)
        {
            var l = new UILabel();
            l.CaptionStyle = l.CaptionStyle.Clone();
            l.CaptionStyle.Size = size;
            l.CaptionStyle.Color = color;
            l.Position = new Vector2(x, y);
            Add(l);
            return l;
        }

        private void Go(string path)
        {
            if (!Directory.Exists(path)) return;
            Current = path;
            SelectedFile = null;
            Page = 0;
            Refresh();
        }

        private void Refresh()
        {
            foreach (var c in List.GetChildren().ToList()) List.Remove(c);
            var shown = Current.Length > 70 ? "…" + Current.Substring(Current.Length - 69) : Current;
            PathLabel.Caption = shown;
            List<string> dirs;
            try
            {
                dirs = Directory.GetDirectories(Current)
                    .Where(d => !Path.GetFileName(d).StartsWith("."))
                    .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch (Exception) { dirs = new List<string>(); }
            if (FamilyFile)
            {
                try { dirs.AddRange(Directory.GetFiles(Current).Where(f => string.Equals(Path.GetExtension(f), ".fam", StringComparison.OrdinalIgnoreCase)).OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)); }
                catch (Exception) { }
            }
            var pages = Math.Max(1, (dirs.Count + ROWS - 1) / ROWS);
            Page = Math.Min(Page, pages - 1);
            for (int i = 0; i < ROWS; i++)
            {
                var index = Page * ROWS + i;
                if (index >= dirs.Count) break;
                var dir = dirs[index];
                var isFile = File.Exists(dir);
                var row = new UIFolderRow(Path.GetFileName(dir), isFile ? dir == SelectedFile : GameSetup.IsGameFolder(dir), Width - 100, ROW_H - 6);
                row.Position = new Vector2(0, i * ROW_H);
                row.OnClick += () => { if (isFile) { SelectedFile = dir; Refresh(); } else Go(dir); };
                List.Add(row);
            }
            var ok = FamilyFile ? File.Exists(SelectedFile) : AnyFolder || GameSetup.IsGameFolder(Current);
            ChooseButton.Disabled = !ok;
            Hint.Caption = FamilyFile ? (SelectedFile == null ? Lang.T("Sélectionnez un fichier .FAM.", "Select a .FAM file.") : Path.GetFileName(SelectedFile)) + (pages > 1 ? "   " + (Page + 1) + "/" + pages : "") : AnyFolder ? Lang.T("Choisissez le dossier de destination.", "Choose the destination folder.") + (pages > 1 ? "   " + (Page + 1) + "/" + pages : "") : ok ? Lang.T("C'est bien le dossier des Sims 1.", "This is The Sims 1 folder.")
                : Lang.T("Ouvrez le dossier principal du jeu (celui qui contient GameData).", "Open the game's main folder (the one with GameData).") + (pages > 1 ? "   " + (Page + 1) + "/" + pages : "");
        }
    }

    public class UIFolderRow : UIContainer
    {
        public event Action OnClick;
        private Vector2 Size;
        private bool Hover, Game;

        public UIFolderRow(string name, bool game, int w, int h)
        {
            Size = new Vector2(w, h);
            Game = game;
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = 18;
            label.CaptionStyle.Color = game ? UIStyle.Current.Accent : Color.White;
            label.Caption = (game ? "* " : "> ") + name;
            label.Position = new Vector2(16, (h - 24) / 2);
            Add(label);
            ListenForMouse(new Rectangle(0, 0, w, h), (type, state) =>
            {
                if (type == UIMouseEventType.MouseOver) Hover = true;
                if (type == UIMouseEventType.MouseOut) Hover = false;
                if (type == UIMouseEventType.MouseUp) OnClick?.Invoke();
            });
        }

        public override void Draw(UISpriteBatch batch)
        {
            UIRounded.Draw(this, batch, Vector2.Zero, Size, 12, Hover ? Color.White * 0.14f : Color.White * 0.05f);
            base.Draw(batch);
        }
    }
}
