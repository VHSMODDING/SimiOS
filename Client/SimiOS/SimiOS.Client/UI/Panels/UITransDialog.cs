using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Screens;
using System;
using System.Collections.Generic;

namespace SimiOS.Client.UI.Panels
{
    /// <summary>Solid-colour full-screen rectangle used behind loading transitions.</summary>
    public class UISolidBg : UIElement
    {
        public Color Color = new Color(14, 27, 47); //menu-dark blue
        public float Alpha = 1f;
        private Texture2D Px;
        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            if (Px == null) Px = FSO.Common.Utils.TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);
            var screen = UIScreen.Current;
            DrawLocalTexture(batch, Px, null, new Vector2(-screen.ScreenWidth, -screen.ScreenHeight),
                new Vector2(screen.ScreenWidth * 3, screen.ScreenHeight * 3), Color * Alpha);
        }
    }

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

        private UISolidBg Bg;
        private UISimiOSLogo Logo;
        private Action TransAction;

        public UITransDialog(string transType, Action transAction)
        {
            TransAction = transAction;

            //Plain theme-dark background with the SimiOS logo in the bottom-right while the
            //terrain loads. The dancing Sims stay in the start menu only.
            Bg = new UISolidBg();
            Add(Bg);
            Logo = new UISimiOSLogo() { LogoScale = 0.18f, Stacked = false };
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
            Bg.Alpha = fade;
            var size = new Vector2(screen.ScreenWidth, screen.ScreenHeight);
            //logo tucked in the bottom-right corner
            Logo.Position = new Vector2(size.X - 120, size.Y - 40);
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
