using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using Simitone.Client.Utils;
using System;
using System.Collections.Generic;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// Saves: load one, delete one, or start a new game in the city chosen on the start menu.
    /// "OnLoaded" is called once a save is loaded, to go on to the neighbourhood.
    /// </summary>
    public class UISavesDialog : UIMobileDialog
    {
        public event Action OnLoaded;

        private const int PER_PAGE = 4, ROW_H = 125, CONTENT_W = 1100;
        private UIContainer Body;
        private UIContainer Rows;
        private List<SaveManager.SaveInfo> Saves;
        private int Page;
        private string NewCity;
        private UIBigButton PrevPage, NextPage;
        private UILabel PageLabel;
        private int Left;

        public static UISavesDialog Current;

        public UISavesDialog(string newCity)
        {
            Current = this;
            NewCity = newCity;
            Caption = "Parties";
            var scale = Math.Clamp(ScrHeight / 1000f, 0.45f, 1f);
            Body = new UIContainer();
            Body.ScaleX = Body.ScaleY = scale;
            Body.Position = new Vector2(0, 80 - 80 * scale);
            Add(Body);
            SetHeight((int)((100 + PER_PAGE * ROW_H + 150) * scale) + 20);
            var width = (int)(Width / scale);
            Left = (width - CONTENT_W) / 2;

            Rows = new UIContainer();
            Body.Add(Rows);

            var y = 100 + PER_PAGE * ROW_H + 20;
            var create = new UIBigButton(true) { Caption = "Nouvelle partie", Width = 360 };
            create.CaptionStyle.Size = 30;
            create.Position = new Vector2(Left, y);
            create.OnButtonClick += (b) => CreateNew();
            Body.Add(create);

            PrevPage = new UIBigButton(false) { Caption = "<", Width = 100 };
            PrevPage.Position = new Vector2(Left + 420, y);
            PrevPage.OnButtonClick += (b) => { Page--; Refresh(); };
            Body.Add(PrevPage);
            PageLabel = Label("", 26, Color.White);
            PageLabel.Alignment = TextAlignment.Center | TextAlignment.Middle;
            PageLabel.Position = new Vector2(Left + 520, y);
            PageLabel.Size = new Vector2(120, 100);
            Body.Add(PageLabel);
            NextPage = new UIBigButton(false) { Caption = ">", Width = 100 };
            NextPage.Position = new Vector2(Left + 640, y);
            NextPage.OnButtonClick += (b) => { Page++; Refresh(); };
            Body.Add(NextPage);

            var close = new UIBigButton(false) { Caption = "Fermer", Width = 300 };
            close.Position = new Vector2(Left + CONTENT_W - 300, y);
            close.OnButtonClick += (b) => Close();
            Body.Add(close);

            Saves = SaveManager.List();
            Refresh();
        }

        private UILabel Label(string text, int size, Color color)
        {
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = size;
            label.CaptionStyle.Color = color;
            label.Caption = text;
            return label;
        }

        private void Refresh()
        {
            foreach (var child in new List<UIElement>(Rows.GetChildren())) Rows.Remove(child);
            var pages = Math.Max(1, (Saves.Count + PER_PAGE - 1) / PER_PAGE);
            Page = Math.Clamp(Page, 0, pages - 1);
            PageLabel.Caption = (Page + 1) + " / " + pages;
            PrevPage.Visible = NextPage.Visible = PageLabel.Visible = pages > 1;

            if (Saves.Count == 0)
            {
                var empty = Label("Aucune partie. Commencez-en une nouvelle.", 26, Color.White);
                empty.Position = new Vector2(Left, 120);
                Rows.Add(empty);
            }

            for (int i = 0; i < PER_PAGE; i++)
            {
                var index = Page * PER_PAGE + i;
                if (index >= Saves.Count) break;
                var save = Saves[index];
                var y = 100 + i * ROW_H;
                var current = SaveManager.IsCurrent(save);

                var name = Label(save.Name + (current ? "  (en cours)" : ""), 30, current ? new Color(120, 235, 170) : Color.White);
                name.Position = new Vector2(Left, y + 10);
                Rows.Add(name);
                var city = save.City == "sunrisecrater" ? "Sunrise Crater" : "Simville";
                var detail = Label(city + " · dernière partie le " + save.LastPlayed.ToString("dd/MM/yyyy HH:mm"), 20, new Color(200, 200, 200));
                detail.Position = new Vector2(Left, y + 55);
                Rows.Add(detail);

                var load = new UIBigButton(true) { Caption = "Charger", Width = 230 };
                load.CaptionStyle.Size = 30;
                load.Position = new Vector2(Left + CONTENT_W - 500, y);
                load.OnButtonClick += (b) => LoadSave(save);
                Rows.Add(load);

                var delete = new UIBigButton(false) { Caption = "Supprimer", Width = 250 };
                delete.CaptionStyle.Size = 30;
                delete.Position = new Vector2(Left + CONTENT_W - 250, y);
                delete.OnButtonClick += (b) => ConfirmDelete(save);
                Rows.Add(delete);
            }
        }

        public void LoadSave(SaveManager.SaveInfo save)
        {
            SaveManager.Load(save);
            Close();
            OnLoaded?.Invoke();
        }

        public void CreateNew()
        {
            SaveManager.Create(NewCity);
            Close();
            OnLoaded?.Invoke();
        }

        private void ConfirmDelete(SaveManager.SaveInfo save)
        {
            UIMobileAlert confirm = null;
            confirm = new UIMobileAlert(new UIAlertOptions()
            {
                Title = "Supprimer la partie",
                Message = save.Original
                    ? "« " + save.Name + " » sera remise à zéro : le quartier repartira de celui de votre installation des Sims. Continuer ?"
                    : "« " + save.Name + " » sera supprimée définitivement. Continuer ?",
                Buttons = UIAlertButton.YesNo((b) =>
                {
                    confirm.Close();
                    SaveManager.Delete(save);
                    Saves = SaveManager.List();
                    Refresh();
                },
                (b) => confirm.Close())
            });
            UIScreen.GlobalShowDialog(confirm, true);
        }

        public override void Removed()
        {
            base.Removed();
            if (Current == this) Current = null;
        }
    }
}
