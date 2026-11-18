using FSO.Client;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Controls;
using System;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// Start menu: choose the city in a carousel, then Play (saves), Multiplayer, Settings or Quit.
    /// </summary>
    public class UIMainMenu : UIContainer
    {
        public event Action OnPlay;

        private UICityCarousel Carousel;
        private UIBigButton PlayButton, SettingsButton, MultiButton, QuitButton;

        private const int BUTTON_W = 280, GAP = 26;

        public static UIMainMenu Current;
        public void NextCity() => Carousel.Move(1);
        public void Play() => OnPlay?.Invoke();
        public string SelectedCity => Carousel.Selected.ID;

        /// <summary>Opens the saves; loading or creating one goes on to the neighbourhood.</summary>
        public void ShowSaves()
        {
            var saves = new UISavesDialog(SelectedCity);
            saves.OnLoaded += () => OnPlay?.Invoke();
            UIScreen.GlobalShowDialog(saves, true);
        }

        public UIMainMenu()
        {
            Current = this;
            var settings = GlobalSettings.Default;
            Carousel = new UICityCarousel(settings.NeighbourhoodCity);
            Carousel.OnChange += (city) =>
            {
                settings.NeighbourhoodCity = city.ID;
                settings.Save();
            };
            Add(Carousel);

            PlayButton = new UIBigButton(true) { Caption = "Jouer", Width = BUTTON_W };
            PlayButton.OnButtonClick += (btn) => ShowSaves();
            Add(PlayButton);

            SettingsButton = new UIBigButton(false) { Caption = "Réglages", Width = BUTTON_W };
            SettingsButton.OnButtonClick += (btn) => UIScreen.GlobalShowDialog(new UISettingsDialog(), true);
            Add(SettingsButton);

            MultiButton = new UIBigButton(false) { Caption = "Multijoueur", Width = BUTTON_W };
            MultiButton.CaptionStyle.Size = 32;
            MultiButton.OnButtonClick += (btn) => UIScreen.GlobalShowDialog(new UIMultiplayerDialog(SelectedCity, () => OnPlay?.Invoke()), true);
            Add(MultiButton);

            QuitButton = new UIBigButton(false) { Caption = "Quitter", Width = BUTTON_W };
            QuitButton.OnButtonClick += (btn) => GameFacade.Game.Exit();
            Add(QuitButton);

            Layout();
        }

        public override void GameResized()
        {
            base.GameResized();
            Layout();
        }

        private void Layout()
        {
            var screen = UIScreen.Current;
            //the Simitone controls are sized for phones: scale the menu to the window
            var scale = Math.Clamp(screen.ScreenHeight / 1000f, 0.45f, 1f);
            ScaleX = ScaleY = scale;
            var w = (int)(screen.ScreenWidth / scale);
            var h = (int)(screen.ScreenHeight / scale);
            const int carouselH = UICityCarousel.PICTURE_H + 100;
            var top = Math.Max(20, (h - (carouselH + 40 + 100)) / 2);

            Carousel.Position = new Vector2((w - UICityCarousel.PICTURE_W) / 2, top);

            var rowW = BUTTON_W * 4 + GAP * 3;
            var x = (w - rowW) / 2;
            var y = top + carouselH + 40;
            SettingsButton.Position = new Vector2(x, y);
            PlayButton.Position = new Vector2(x + BUTTON_W + GAP, y);
            MultiButton.Position = new Vector2(x + (BUTTON_W + GAP) * 2, y);
            QuitButton.Position = new Vector2(x + (BUTTON_W + GAP) * 3, y);
        }
    }
}
