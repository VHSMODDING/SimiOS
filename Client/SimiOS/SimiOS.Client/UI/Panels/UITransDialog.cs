using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using Microsoft.Xna.Framework;
using SimiOS.Client.UI.Screens;
using System;
using System.Collections.Generic;

namespace SimiOS.Client.UI.Panels
{
    public class UITransDialog : UIContainer
    {
        private float _TransPct;
        public float TransPct {
            get
            {
                return _TransPct;
            }
            set
            {
                if (value == 1 && !FiredTransition)
                {
                    FiredTransition = true;
                    GameThread.NextUpdate((u) =>
                    {
                        UIScreen.RemoveDialog(this);
                        TransAction();
                        UIScreen.GlobalShowDialog(this, true);
                        GameThread.NextUpdate((u2) =>
                        {
                            if (!UIScreen.Current.GetChildren().Contains(this))
                            {
                                DrawsSince = 0;
                                Parent = null;
                                UIScreen.GlobalShowDialog(this, true);
                            }
                        });
                    });
                }
                if (value == 2 && FiredTransition)
                {
                    UIScreen.RemoveDialog(this);
                }
                _TransPct = value;
            }
        }
        public bool FiredTransition = false;

        private UIMenuMosaicBackground Mosaic;
        private UISimiOSLogo Logo;
        private Action TransAction;

        public UITransDialog(string transType, Action transAction)
        {
            TransAction = transAction;

            //Full-screen card animation only: no diagonal sweep or legacy loading artwork.
            Mosaic = new UIMenuMosaicBackground(true);
            Add(Mosaic);
            Logo = new UISimiOSLogo() { LogoScale = 0.82f, Stacked = true };
            Add(Logo);
            UIScreen.GlobalShowDialog(this, true);
            GameFacade.Screens.Tween.To(this, 0.2f, new Dictionary<string, float>() { { "TransPct", 1f } });

            TransPct = TransPct;
        }

        public override void Removed()
        {
            base.Removed();
        }

        public int DrawsSince = 0;
        public override void Draw(UISpriteBatch batch)
        {
            var screen = UIScreen.Current;
            var fade = MathHelper.Clamp(1 - Math.Abs(1 - TransPct), 0, 1);
            Mosaic.Size = new Vector2(screen.ScreenWidth, screen.ScreenHeight);
            Mosaic.Position = Mosaic.Size / 2;
            Mosaic.Alpha = fade;
            Logo.Position = Mosaic.Size / 2;
            Logo.LogoScale = Math.Min(0.82f, screen.ScreenHeight / 900f * 0.82f);
            Logo.Alpha = fade;
            base.Draw(batch);

            if (FiredTransition && TransPct == 1)
            {
                if (DrawsSince++ == 2)
                {
                    GameFacade.Screens.Tween.To(this, 0.2f, new Dictionary<string, float>() { { "TransPct", 2f } });
                }
            }
            if (TransPct > 1) { }
        }
    }
}
