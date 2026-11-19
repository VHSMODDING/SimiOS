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
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Simitone.Client.UI.Panels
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

            //old setting "simville" is neighbourhood 1; default: Simville, right of Sunrise Crater
            if (selectedID == "simville" || string.IsNullOrEmpty(selectedID)) selectedID = "ud1";
            Index = Cities.FindIndex(x => x.ID == selectedID);
            if (Index < 0) Index = Math.Min(1, Cities.Count - 1);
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
            //Sunrise Crater, FreeSO's city, on the left
            Texture2D crater = null;
            try
            {
                var path = Path.Combine(FSOEnvironment.ContentDir, "Cities/city_0100/thumbnail.png");
                using (var stream = File.OpenRead(path)) crater = ImageLoader.FromStream(gd, stream);
            }
            catch (Exception) { }
            Cities.Add(new City { ID = "sunrisecrater", Name = "Sunrise Crater", Description = Simitone.Client.Utils.Lang.T("Une ville à part, aux maisons vides à construire", "A town of its own, with empty houses to build"), Picture = crater });

            //then TS1's own neighbourhoods, as they are in the game files (UserData, UserData2...)
            var hoods = Simitone.Client.Utils.SaveManager.InstalledNeighbourhoods();
            if (hoods.Count == 0) hoods.Add(1);
            foreach (var n in hoods)
                Cities.Add(new City { ID = "ud" + n, Name = Simitone.Client.Utils.SaveManager.CityName("ud" + n), Description = n == 1 ? Simitone.Client.Utils.Lang.T("Le quartier des Sims, avec ses familles", "The Sims neighbourhood, with its families") : Simitone.Client.Utils.Lang.T("Quartier " + n + " des Sims (fichiers du jeu)", "Sims neighbourhood " + n + " (game files)"), Picture = simville });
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
            DescLabel.Caption = city.Description;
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
            GameFacade.Screens.Tween.To(Picture, 0.25f, new Dictionary<string, float>() { { "Opacity", 1f } });
        }
    }
}
