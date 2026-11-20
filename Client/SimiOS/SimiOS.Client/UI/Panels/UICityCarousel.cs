using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common;
using FSO.Common.Utils;
using FSO.Content;
using FSO.Files;
using FSO.Content.Model;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SimiOS.Client.UI.Panels
{
    /// <summary>
    /// Picks the city (neighbourhood map) with its picture, previous/next arrows and name.
    /// </summary>
    public class UICityCarousel : UIContainer
    {
        public class City
        {
            public string ID;
            public string Name;
            public string Description;
            public Texture2D Picture;
            /// <summary>Not playable yet: shown with a padlock, no new game there.</summary>
            public bool Locked;
        }

        public const int PICTURE_W = 480, PICTURE_H = 300;

        public List<City> Cities = new List<City>();
        public int Index;
        public event Action<City> OnChange;

        private UIImage Frame;
        private UIImage Picture;
        private UILabel NameLabel;
        private UILabel DescLabel;
        private UIBigButton Prev, Next;
        private UIPadlock Lock;

        public City Selected => Cities[Index];

        public UICityCarousel(string selectedID)
        {
            LoadCities();

            //picture, with a thin frame around it
            Frame = new UIImage(TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice));
            Frame.SetSize(PICTURE_W + 8, PICTURE_H + 8);
            Frame.Position = new Vector2(-4, -4);
            Frame.Opacity = 0.5f;
            Add(Frame);
            Picture = new UIImage();
            Add(Picture);
            Lock = new UIPadlock();
            Lock.Position = new Vector2(PICTURE_W / 2, PICTURE_H / 2);
            Add(Lock);

            Prev = new UIBigButton(false) { Caption = "<", Width = 100 };
            Prev.Position = new Vector2(-130, PICTURE_H / 2 - 50);
            Prev.OnButtonClick += (btn) => Move(-1);
            Add(Prev);
            Next = new UIBigButton(false) { Caption = ">", Width = 100 };
            Next.Position = new Vector2(PICTURE_W + 30, PICTURE_H / 2 - 50);
            Next.OnButtonClick += (btn) => Move(1);
            Add(Next);

            NameLabel = Label(34, Color.White);
            NameLabel.Position = new Vector2(0, PICTURE_H + 14);
            DescLabel = Label(20, Color.White);
            DescLabel.Position = new Vector2(0, PICTURE_H + 60);

            //old setting "simville" is neighbourhood 1; default: Simville, the first one (the
            //carousel goes round: left of Simville is the last city)
            if (selectedID == "simville" || string.IsNullOrEmpty(selectedID)) selectedID = "ud1";
            Index = Cities.FindIndex(x => x.ID == selectedID);
            if (Index < 0 || Cities[Index].Locked) Index = 0;
            Show();
        }

        private UILabel Label(int size, Color color)
        {
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = size;
            label.CaptionStyle.Color = color;
            label.Alignment = TextAlignment.Center | TextAlignment.Top;
            label.Size = new Vector2(PICTURE_W, 40);
            Add(label);
            return label;
        }

        private void LoadCities()
        {
            var gd = GameFacade.GraphicsDevice;
            //Simville: the TS1 neighbourhood picture
            Texture2D simville = null;
            try
            {
                var graphic = UINeighborhoodSelectionPanel.Neighborhoods[3].Graphic;
                simville = ((ITextureRef)Content.Get().TS1Global.Get(graphic))?.Get(gd)
                    ?? ((ITextureRef)Content.Get().TS1Global.Get("Nbhd\\NScreen.BMP"))?.Get(gd);
            }
            catch (Exception) { }
            //TS1's own neighbourhoods first, as they are in the game files (UserData, UserData2...)
            var hoods = SimiOS.Client.Utils.SaveManager.InstalledNeighbourhoods();
            if (hoods.Count == 0) hoods.Add(1);
            foreach (var n in hoods)
                Cities.Add(new City { ID = "ud" + n, Name = SimiOS.Client.Utils.SaveManager.CityName("ud" + n), Description = n == 1 ? SimiOS.Client.Utils.Lang.T("Le quartier des Sims, avec ses familles", "The Sims neighbourhood, with its families") : SimiOS.Client.Utils.Lang.T("Quartier " + n + " des Sims (fichiers du jeu)", "Sims neighbourhood " + n + " (game files)"), Picture = simville });

            //Zarbville: a standalone desert neighbourhood with its own generated lots.
            Texture2D zarbville = null;
            try
            {
                var folder = SimiOS.Client.Utils.SaveManager.NeighbourhoodMapFolder(SimiOS.Client.Utils.ZarbvilleNeighborhood.CityID);
                zarbville = new FSO.Content.Model.FileTextureRef(Path.Combine(folder, "NScreen_unleashed.bmp")).Get(gd);
            }
            catch (Exception) { }
            //Keep it directly beside Simville, even when the installation contains UserData2..8.
            Cities.Insert(Math.Min(1, Cities.Count), new City
            {
                ID = SimiOS.Client.Utils.ZarbvilleNeighborhood.CityID,
                Name = "Zarbville (TESTING)",
                Description = SimiOS.Client.Utils.Lang.T("Quartier désertique · 14 terrains résidentiels et 6 communautaires", "Desert neighbourhood · 14 residential and 6 community lots"),
                Picture = zarbville ?? simville
            });

            //SteamCity: the Sims' neighbourhood on a steampunk map
            Texture2D steam = null;
            try
            {
                var folder = SimiOS.Client.Utils.SaveManager.NeighbourhoodMapFolder("steamcity");
                steam = new FSO.Content.Model.FileTextureRef(Path.Combine(folder, "NScreen_unleashed.bmp")).Get(gd);
            }
            catch (Exception) { }
            if (steam != null)
                Cities.Add(new City { ID = "steamcity", Name = "SteamCity", Description = SimiOS.Client.Utils.Lang.T("Une nouvelle ville steampunk, sans familles", "A new steampunk town, with no families"), Picture = steam });

        }

        public void Move(int dir)
        {
            Index = (Index + dir + Cities.Count) % Cities.Count;
            Show();
            OnChange?.Invoke(Selected);
        }

        private void Show()
        {
            var city = Selected;
            NameLabel.Caption = city.Name;
            DescLabel.Caption = ""; //(just the name: Simville, Zarbville, Simville 2...)
            Picture.Texture = city.Picture;
            if (city.Picture != null)
            {
                //fit the picture in the box, keeping its proportions
                var scale = Math.Min(PICTURE_W / (float)city.Picture.Width, PICTURE_H / (float)city.Picture.Height);
                var w = city.Picture.Width * scale;
                var h = city.Picture.Height * scale;
                Picture.SetSize(w, h);
                Picture.Position = new Vector2((PICTURE_W - w) / 2, (PICTURE_H - h) / 2);
            }
            Picture.Visible = city.Picture != null;
            //slide-in
            Picture.Opacity = 0;
            GameFacade.Screens.Tween.To(Picture, 0.25f, new Dictionary<string, float>() { { "Opacity", city.Locked ? 0.3f : 1f } });
            Lock.Visible = city.Locked;
        }
    }

    /// <summary>A padlock, drawn with plain shapes (body and shackle), centred on its position.</summary>
    public class UIPadlock : UIElement
    {
        private Texture2D Px;

        public UIPadlock()
        {
            Px = TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var gold = new Color(255, 214, 90);
            var dark = new Color(40, 30, 10);
            //shackle: two posts and a top bar
            DrawLocalTexture(batch, Px, null, new Vector2(-34, -78), new Vector2(14, 58), gold);
            DrawLocalTexture(batch, Px, null, new Vector2(20, -78), new Vector2(14, 58), gold);
            DrawLocalTexture(batch, Px, null, new Vector2(-34, -78), new Vector2(68, 14), gold);
            //body and keyhole
            DrawLocalTexture(batch, Px, null, new Vector2(-55, -25), new Vector2(110, 85), gold);
            DrawLocalTexture(batch, Px, null, new Vector2(-9, 0), new Vector2(18, 18), dark);
            DrawLocalTexture(batch, Px, null, new Vector2(-4, 14), new Vector2(8, 24), dark);
        }
    }
}
