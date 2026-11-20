using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Utils;
using FSO.Files;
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
    /// The start menu's games page, for solo or for multiplayer (never mixed): the saves on the
    /// left, the selected one on the right with a preview of its neighbourhood as it was last
    /// seen, and a new game, where the city is chosen.
    /// </summary>
    public class UIGamesPage : UIContainer
    {
        public static UIGamesPage Current;
        public event Action OnPlay;
        public event Action OnBack;

        public bool Multiplayer;
        private List<SaveManager.SaveInfo> Saves;
        private SaveManager.SaveInfo Selected;
        private int Page;
        private bool Creating;

        private UIContainer ListArea, RightArea, Footer;
        private UICityCarousel Carousel;
        private Dictionary<string, Texture2D> Pictures = new Dictionary<string, Texture2D>();
        private UIMenuCard ListCard, RightCard;
        private UIMenuBubbleButton CreateButton;

        private const int LIST_W = 620, RIGHT_W = 760, GAP = 40, ROW_H = 106, TOP = 150;
        private int X0, Rows, W, H;

        public string SelectedCity => Carousel.Selected.ID;
        public void NextCity() => Carousel.Move(1);

        public UIGamesPage(bool multiplayer, string city)
        {
            Current = this;
            Multiplayer = multiplayer;
            ListCard = new UIMenuCard();
            Add(ListCard);
            RightCard = new UIMenuCard();
            Add(RightCard);
            ListArea = new UIContainer();
            Add(ListArea);
            RightArea = new UIContainer();
            Add(RightArea);
            Footer = new UIContainer();
            Add(Footer);
            //the city picker for a new game (kept, so the city stays chosen)
            Carousel = new UICityCarousel(city);
            Carousel.OnChange += (c) => { GlobalSettings.Default.NeighbourhoodCity = c.ID; GlobalSettings.Default.Save(); if (CreateButton != null) CreateButton.Disabled = c.Locked; };
            Saves = SaveManager.List().Where(x => x.IsMultiplayer == multiplayer).ToList();
            Selected = Saves.FirstOrDefault(SaveManager.IsCurrent) ?? Saves.FirstOrDefault();
            Creating = Saves.Count == 0;
        }

        /// <summary>Lays the page out in the menu's virtual space (w x h).</summary>
        public void Layout(int w, int h)
        {
            W = w; H = h;
            X0 = Math.Max(20, (w - (LIST_W + GAP + RIGHT_W)) / 2);
            Rows = Math.Clamp((h - TOP - 190) / ROW_H, 3, 7);
            ListCard.Position = new Vector2(X0, TOP);
            ListCard.Size = new Vector2(LIST_W, Rows * ROW_H + 70);
            RightCard.Position = new Vector2(X0 + LIST_W + GAP, TOP);
            RightCard.Size = new Vector2(RIGHT_W, Rows * ROW_H + 70);
            Refresh();
        }

        private UILabel Text(UIContainer into, string text, int size, Color color, float x, float y)
        {
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = size;
            label.CaptionStyle.Color = color;
            label.Caption = text;
            label.Position = new Vector2(x, y);
            into.Add(label);
            return label;
        }

        private UIMenuBubbleButton Button(UIContainer into, string caption, bool green, int width, float x, float y, Action click)
        {
            var button = new UIMenuBubbleButton(green) { Caption = caption, Width = width };
            button.CaptionStyle.Size = 25;
            button.Position = new Vector2(x, y);
            button.OnButtonClick += (b) => click();
            into.Add(button);
            return button;
        }

        private static string Short(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 1) + "…";

        /// <summary>The save's neighbourhood as last seen, or its city's picture.</summary>
        private Texture2D Picture(SaveManager.SaveInfo save)
        {
            var path = SaveManager.PreviewPath(save);
            if (File.Exists(path))
            {
                var key = path + File.GetLastWriteTime(path).Ticks;
                if (!Pictures.TryGetValue(key, out var tex))
                {
                    try { using (var stream = File.OpenRead(path)) tex = ImageLoader.FromStream(GameFacade.GraphicsDevice, stream); }
                    catch (Exception) { tex = null; }
                    Pictures[key] = tex;
                }
                if (tex != null) return tex;
            }
            var city = save.City == "simville" ? "ud1" : save.City;
            return Carousel.Cities.FirstOrDefault(x => x.ID == city)?.Picture ?? Carousel.Cities.FirstOrDefault()?.Picture;
        }

        private void Clear(UIContainer area)
        {
            foreach (var child in area.GetChildren().ToList()) area.Remove(child);
        }

        public void Refresh()
        {
            Clear(ListArea); Clear(Footer);
            if (Carousel.Parent != null) Carousel.Parent.Remove(Carousel);

            Text(ListArea, Multiplayer ? Lang.T("Parties multijoueur", "Multiplayer games") : Lang.T("Parties solo", "Solo games"), 40, Color.White, X0, TOP - 70);

            //the saves
            var pages = Math.Max(1, (Saves.Count + Rows - 1) / Rows);
            Page = Math.Clamp(Page, 0, pages - 1);
            if (Saves.Count == 0)
            {
                var none = Text(ListArea, Multiplayer
                    ? Lang.T("Aucune ville multijoueur.\nCréez-en une, ou rejoignez un ami.", "No multiplayer city.\nCreate one, or join a friend.")
                    : Lang.T("Aucune partie.\nCommencez-en une nouvelle.", "No game yet.\nStart a new one."), 24, Color.White, X0 + 24, TOP + 24);
                none.Wrapped = true;
                none.Size = new Vector2(LIST_W - 48, 120);
            }
            for (int i = 0; i < Rows; i++)
            {
                var index = Page * Rows + i;
                if (index >= Saves.Count) break;
                var row = new UISaveRow(Saves[index], Picture(Saves[index]), Saves[index] == Selected && !Creating, LIST_W - 24, ROW_H - 8);
                row.Position = new Vector2(X0 + 12, TOP + 12 + i * ROW_H);
                var save = Saves[index];
                row.OnClick += () => { Selected = save; Creating = false; Refresh(); };
                ListArea.Add(row);
            }
            if (pages > 1)
            {
                var py = TOP + Rows * ROW_H + 14;
                Button(ListArea, "<", false, 80, X0 + LIST_W / 2 - 150, py - 30, () => { Page--; Refresh(); }).CaptionStyle.Size = 24;
                var label = Text(ListArea, (Page + 1) + " / " + pages, 22, Color.White, X0 + LIST_W / 2 - 60, py - 30);
                label.Alignment = TextAlignment.Center | TextAlignment.Middle;
                label.Size = new Vector2(120, 76); //(level with the arrow buttons)
                Button(ListArea, ">", false, 80, X0 + LIST_W / 2 + 70, py - 30, () => { Page++; Refresh(); }).CaptionStyle.Size = 24;
            }

            //footer
            var fy = TOP + Rows * ROW_H + 100;
            var fx = (float)X0;
            Button(Footer, Multiplayer ? Lang.T("Nouvelle ville", "New city") : Lang.T("Nouvelle partie", "New game"), true, 340, fx, fy, () => { Creating = true; Refresh(); });
            fx += 360;
            if (Multiplayer) Button(Footer, Lang.T("Rejoindre…", "Join…"), false, 280, fx, fy, Join);
            Button(Footer, Lang.T("Retour", "Back"), false, 240, X0 + LIST_W + GAP + RIGHT_W - 240, fy, () => OnBack?.Invoke());

            ShowRight();
        }

        /// <summary>The right side: the selected save, or the city choice for a new game.</summary>
        private void ShowRight()
        {
            Clear(RightArea);
            if (Carousel.Parent != null) Carousel.Parent.Remove(Carousel);
            var x = X0 + LIST_W + GAP;
            var areaH = Rows * ROW_H + 70;

            if (Creating || Selected == null)
            {
                Text(RightArea, Multiplayer ? Lang.T("Nouvelle ville : choisissez-la", "New city: choose it") : Lang.T("Nouvelle partie : choisissez la ville", "New game: choose the city"), 28, Color.White, x + 30, TOP + 20);
                Carousel.Position = new Vector2(x + (RIGHT_W - UICityCarousel.PICTURE_W) / 2, TOP + 90);
                RightArea.Add(Carousel);
                var locked = Carousel.Selected.Locked;
                CreateButton = Button(RightArea, Lang.T("Créer", "Create"), true, 260, x + RIGHT_W - 300, TOP + areaH - 120, Create);
                CreateButton.Disabled = locked;
                if (Saves.Count > 0) Button(RightArea, Lang.T("Annuler", "Cancel"), false, 240, x + 30, TOP + areaH - 120, () => { Creating = false; Refresh(); });
                return;
            }

            CreateButton = null;
            //the save: its neighbourhood as last seen, then what it is and what to do with it
            var save = Selected;
            var pic = Picture(save);
            var maxW = RIGHT_W - 60f; var maxH = areaH - 230f;
            if (pic != null)
            {
                var scale = Math.Min(maxW / pic.Width, maxH / pic.Height);
                var img = new UIImage(pic);
                img.SetSize(pic.Width * scale, pic.Height * scale);
                img.Position = new Vector2(x + (RIGHT_W - pic.Width * scale) / 2, TOP + 24);
                RightArea.Add(img);
            }
            var current = SaveManager.IsCurrent(save);
            Text(RightArea, Short(save.Name, 34) + (current ? Lang.T("  (en cours)", "  (current)") : ""), 30, current ? SimiOS.Client.UI.Model.UIStyle.Current.Accent : Color.White, x + 30, TOP + areaH - 200);
            var kind = save.Multiplayer == "guest" ? Lang.T("ville d'un ami", "a friend's city") + " · " : save.Multiplayer == "host" ? Lang.T("vous hébergez", "you host") + " · " : "";
            Text(RightArea, kind + SaveManager.CityName(save.City) + " · " + save.LastPlayed.ToString(Lang.French ? "dd/MM/yyyy HH:mm" : "MM/dd/yyyy HH:mm"), 20, new Color(200, 200, 200), x + 30, TOP + areaH - 155);
            var by = TOP + areaH - 115;
            if (save.Multiplayer == "host") Button(RightArea, Lang.T("Héberger", "Host"), true, 280, x + 30, by, () => Host(save));
            else Button(RightArea, Lang.T("Charger", "Load"), true, 280, x + 30, by, () => Load(save));
            Button(RightArea, Lang.T("Supprimer", "Delete"), false, 260, x + RIGHT_W - 290, by, () => ConfirmDelete(save));
        }

        private void Load(SaveManager.SaveInfo save)
        {
            //a solo game (or a friend's city played offline) is never hosted
            if (CityNet.Active) CityNet.Stop();
            SaveManager.Load(save);
            OnPlay?.Invoke();
        }

        private void Host(SaveManager.SaveInfo save)
        {
            SaveManager.Load(save);
            CityNet.StartHost(save.Name);
            OnPlay?.Invoke();
        }

        private void Create()
        {
            if (Carousel.Selected.Locked) return;
            var city = Carousel.Selected.ID;
            //the new game's name first, so it is easy to find in this list (an empty answer: an automatic name)
            UIMobileAlert ask = null;
            ask = new UIMobileAlert(new UIAlertOptions
            {
                Title = Lang.T("Nouvelle partie", "New game"),
                Message = Lang.T("Quel nom donner à cette partie ?", "What should this game be called?"),
                TextEntry = true,
                Buttons = UIAlertButton.OkCancel((b) =>
                {
                    var name = (ask.ResponseText ?? "").Trim();
                    ask.Close();
                    if (!Multiplayer && CityNet.Active) CityNet.Stop();
                    var save = SaveManager.Create(city, Multiplayer, name);
                    if (Multiplayer) CityNet.StartHost(save.Name);
                    OnPlay?.Invoke();
                }, (b) => ask.Close())
            });
            UIScreen.GlobalShowDialog(ask, true);
        }

        private void Join()
        {
            var play = OnPlay;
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
                    Saves = SaveManager.List().Where(x => x.IsMultiplayer == Multiplayer).ToList();
                    Selected = Saves.FirstOrDefault();
                    Creating = Saves.Count == 0;
                    Refresh();
                },
                (b) => confirm.Close())
            });
            UIScreen.GlobalShowDialog(confirm, true);
        }

        /// <summary>Back to the menu's home.</summary>
        public void Close() => OnBack?.Invoke();

        public override void Removed()
        {
            base.Removed();
            if (Current == this) Current = null;
            foreach (var tex in Pictures.Values) tex?.Dispose();
            Pictures.Clear();
        }
    }

    /// <summary>One save in the list: its neighbourhood picture, name and details.</summary>
    public class UISaveRow : UIContainer
    {
        public event Action OnClick;
        private bool Selected;
        private Vector2 Size;
        private Texture2D Px;
        private bool Hover;

        public UISaveRow(SaveManager.SaveInfo save, Texture2D picture, bool selected, int w, int h)
        {
            Selected = selected;
            Size = new Vector2(w, h);
            Px = TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);
            if (picture != null)
            {
                var img = new UIImage(picture);
                var scale = Math.Min(120f / picture.Width, (h - 12f) / picture.Height);
                img.SetSize(picture.Width * scale, picture.Height * scale);
                img.Position = new Vector2(8 + (120 - picture.Width * scale) / 2, (h - picture.Height * scale) / 2);
                Add(img);
            }
            var current = SaveManager.IsCurrent(save);
            var name = new UILabel();
            name.CaptionStyle = name.CaptionStyle.Clone();
            name.CaptionStyle.Size = 22;
            name.CaptionStyle.Color = current ? SimiOS.Client.UI.Model.UIStyle.Current.Accent : Color.White;
            name.Caption = save.Name.Length > 26 ? save.Name.Substring(0, 25) + "…" : save.Name;
            name.Position = new Vector2(144, 14);
            Add(name);
            var detail = new UILabel();
            detail.CaptionStyle = detail.CaptionStyle.Clone();
            detail.CaptionStyle.Size = 16;
            detail.CaptionStyle.Color = new Color(200, 200, 200);
            detail.Caption = SaveManager.CityName(save.City) + " · " + save.LastPlayed.ToString(Lang.French ? "dd/MM/yyyy" : "MM/dd/yyyy");
            detail.Position = new Vector2(144, 54);
            Add(detail);
            ListenForMouse(new Rectangle(0, 0, w, h), (type, state) =>
            {
                if (type == UIMouseEventType.MouseOver) Hover = true;
                if (type == UIMouseEventType.MouseOut) Hover = false;
                if (type == UIMouseEventType.MouseUp) OnClick?.Invoke();
            });
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var color = Selected ? SimiOS.Client.UI.Model.UIStyle.Current.Accent * 0.35f : (Hover ? Color.White * 0.12f : Color.White * 0.05f);
            UIRounded.Draw(this, batch, Vector2.Zero, Size, 16, color);
            if (Selected) UIRounded.Draw(this, batch, new Vector2(0, 10), new Vector2(6, Size.Y - 20), 3, SimiOS.Client.UI.Model.UIStyle.Current.Accent);
            base.Draw(batch);
        }
    }
}
