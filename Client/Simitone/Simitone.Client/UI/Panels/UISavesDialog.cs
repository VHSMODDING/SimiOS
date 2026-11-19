using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using Simitone.Client.Utils;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// Saves, in two tabs that never mix:
    /// - Solo: load, delete, or start a new game in the city chosen on the start menu;
    /// - Multiplayer: the cities this player hosts (host one, or a new one) and the copies of
    ///   other players' cities; join a game on the local network.
    /// "OnLoaded" is called once a save is loaded (and hosted, if so), to go on to the neighbourhood.
    /// </summary>
    public class UISavesDialog : UIMobileDialog
    {
        public event Action OnLoaded;

        private const int PER_PAGE = 4, ROW_H = 112, CONTENT_W = 1100, LIST_TOP = 215, TABS_Y = 95;
        private UIContainer Body;
        private UIContainer Rows, Footer;
        private List<SaveManager.SaveInfo> Saves;
        private int Page;
        private string NewCity;
        private bool MultiTab;
        private UIBigButton SoloTab, MultiTabButton;
        private int Left;

        public static UISavesDialog Current;

        public UISavesDialog(string newCity, bool multiplayer = false)
        {
            Current = this;
            NewCity = newCity;
            MultiTab = multiplayer;
            Caption = Lang.T("Parties", "Games");
            var scale = Math.Clamp(ScrHeight / 1000f, 0.45f, 1f);
            Body = new UIContainer();
            Body.ScaleX = Body.ScaleY = scale;
            Body.Position = new Vector2(0, 80 - 80 * scale);
            Add(Body);
            SetHeight((int)((LIST_TOP + PER_PAGE * ROW_H + 170) * scale) + 20);
            var width = (int)(Width / scale);
            Left = (width - CONTENT_W) / 2;

            //the two tabs
            SoloTab = new UIBigButton(false) { Caption = Lang.T("Solo", "Solo"), Width = 260 };
            SoloTab.Position = new Vector2(Left, TABS_Y);
            SoloTab.OnButtonClick += (b) => { MultiTab = false; Page = 0; Refresh(); };
            Body.Add(SoloTab);
            MultiTabButton = new UIBigButton(false) { Caption = Lang.T("Multijoueur", "Multiplayer"), Width = 320 };
            MultiTabButton.Position = new Vector2(Left + 280, TABS_Y);
            MultiTabButton.OnButtonClick += (b) => { MultiTab = true; Page = 0; Refresh(); };
            Body.Add(MultiTabButton);
            var where = Label(Lang.T("Nouvelle partie dans : ", "New games in: ") + SaveManager.CityName(NewCity) + (SaveManager.IsLocked(NewCity) ? Lang.T(" (verrouillée)", " (locked)") : ""), 20, new Color(200, 200, 200));
            where.Alignment = TextAlignment.Right | TextAlignment.Middle;
            where.Size = new Vector2(480, 100);
            where.Position = new Vector2(Left + CONTENT_W - 480, TABS_Y);
            Body.Add(where);

            Rows = new UIContainer();
            Body.Add(Rows);
            Footer = new UIContainer();
            Body.Add(Footer);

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

        private static string Short(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 1) + "…";

        private UIBigButton Button(UIContainer into, string caption, bool green, int width, int x, int y, Action click)
        {
            var button = new UIBigButton(green) { Caption = caption, Width = width };
            button.CaptionStyle.Size = 28;
            button.Position = new Vector2(x, y);
            button.OnButtonClick += (b) => click();
            into.Add(button);
            return button;
        }

        private void Refresh()
        {
            SoloTab.SetGreen(!MultiTab);
            MultiTabButton.SetGreen(MultiTab);
            foreach (var child in new List<UIElement>(Rows.GetChildren())) Rows.Remove(child);
            foreach (var child in new List<UIElement>(Footer.GetChildren())) Footer.Remove(child);

            var shown = Saves.Where(x => x.IsMultiplayer == MultiTab).ToList();
            var pages = Math.Max(1, (shown.Count + PER_PAGE - 1) / PER_PAGE);
            Page = Math.Clamp(Page, 0, pages - 1);

            if (shown.Count == 0)
            {
                var empty = Label(MultiTab
                    ? Lang.T("Aucune ville multijoueur. Créez-en une pour l'héberger, ou rejoignez un ami.", "No multiplayer city. Create one to host it, or join a friend.")
                    : Lang.T("Aucune partie. Commencez-en une nouvelle.", "No game. Start a new one."), 24, Color.White);
                empty.Position = new Vector2(Left, LIST_TOP + 20);
                Rows.Add(empty);
            }

            for (int i = 0; i < PER_PAGE; i++)
            {
                var index = Page * PER_PAGE + i;
                if (index >= shown.Count) break;
                var save = shown[index];
                var y = LIST_TOP + i * ROW_H;
                var current = SaveManager.IsCurrent(save);

                var name = Label(Short(save.Name, 26) + (current ? Lang.T("  (en cours)", "  (current)") : ""), 30, current ? new Color(120, 235, 170) : Color.White);
                name.Position = new Vector2(Left, y + 10);
                Rows.Add(name);
                var kind = save.Multiplayer == "guest" ? Lang.T("ville d'un ami", "a friend's city") + " · " : save.Multiplayer == "host" ? Lang.T("vous hébergez", "you host") + " · " : "";
                var detail = Label(kind + SaveManager.CityName(save.City) + " · " + save.LastPlayed.ToString(Lang.French ? "dd/MM/yyyy HH:mm" : "MM/dd/yyyy HH:mm"), 20, new Color(200, 200, 200));
                detail.Position = new Vector2(Left, y + 55);
                Rows.Add(detail);

                if (save.Multiplayer == "host")
                    Button(Rows, Lang.T("Héberger", "Host"), true, 230, Left + CONTENT_W - 500, y, () => Host(save));
                else
                    Button(Rows, Lang.T("Charger", "Load"), true, 230, Left + CONTENT_W - 500, y, () => LoadSave(save));
                Button(Rows, Lang.T("Supprimer", "Delete"), false, 250, Left + CONTENT_W - 250, y, () => ConfirmDelete(save));
            }

            //footer: new game (and join, in multiplayer), pages, close
            var fy = LIST_TOP + PER_PAGE * ROW_H + 20;
            var x = Left;
            if (MultiTab)
            {
                Button(Footer, Lang.T("Nouvelle ville", "New city"), true, 300, x, fy, () => CreateNew(true)).Disabled = SaveManager.IsLocked(NewCity);
                Button(Footer, Lang.T("Rejoindre…", "Join…"), false, 260, x + 320, fy, Join);
                x += 600;
            }
            else
            {
                Button(Footer, Lang.T("Nouvelle partie", "New game"), true, 340, x, fy, () => CreateNew(false)).Disabled = SaveManager.IsLocked(NewCity);
                x += 360;
            }
            if (pages > 1)
            {
                Button(Footer, "<", false, 90, x, fy, () => { Page--; Refresh(); });
                var pageLabel = Label((Page + 1) + "/" + pages, 24, Color.White);
                pageLabel.Alignment = TextAlignment.Center | TextAlignment.Middle;
                pageLabel.Position = new Vector2(x + 90, fy);
                pageLabel.Size = new Vector2(80, 100);
                Footer.Add(pageLabel);
                Button(Footer, ">", false, 90, x + 170, fy, () => { Page++; Refresh(); });
            }
            Button(Footer, Lang.T("Fermer", "Close"), false, 240, Left + CONTENT_W - 240, fy, Close);
        }

        public void LoadSave(SaveManager.SaveInfo save)
        {
            SaveManager.Load(save);
            Close();
            OnLoaded?.Invoke();
        }

        /// <summary>Multiplayer: plays this city and lets another player join it.</summary>
        public void Host(SaveManager.SaveInfo save)
        {
            SaveManager.Load(save);
            CityNet.StartHost(save.Name);
            Close();
            OnLoaded?.Invoke();
        }

        public void CreateNew(bool multiplayer)
        {
            if (SaveManager.IsLocked(NewCity)) return;
            var save = SaveManager.Create(NewCity, multiplayer);
            if (multiplayer) CityNet.StartHost(save.Name);
            Close();
            OnLoaded?.Invoke();
        }

        private void Join()
        {
            var play = OnLoaded;
            Close();
            UIScreen.GlobalShowDialog(new UIJoinDialog(() => play?.Invoke()), true);
        }

        private void ConfirmDelete(SaveManager.SaveInfo save)
        {
            UIMobileAlert confirm = null;
            confirm = new UIMobileAlert(new UIAlertOptions()
            {
                Title = Lang.T("Supprimer la partie", "Delete game"),
                Message = save.Original
                    ? Lang.T("« " + save.Name + " » sera remise à zéro : le quartier repartira de celui de votre installation des Sims. Continuer ?",
                             "“" + save.Name + "” will be reset: the neighbourhood will start again from your Sims installation. Continue?")
                    : Lang.T("« " + save.Name + " » sera supprimée définitivement. Continuer ?",
                             "“" + save.Name + "” will be deleted for good. Continue?"),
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
