using FSO.Client.UI.Controls;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using SimiOS.Client.UI.Model;

namespace SimiOS.Client.UI.Controls
{
    public class UIStencilButton : UIButton
    {
        public Color Color = UIStyle.Current.BtnNormal;
        public Color ActiveColor = UIStyle.Current.BtnActive;
        public Color HoverColor = Color.Lerp(UIStyle.Current.BtnNormal, UIStyle.Current.BtnActive, 0.5f);
        public Color DisabledColor = new Color(128, 128, 128, 255);
        public bool Shadow;
        /// <summary>For desktop controls: selected and pressed icons darken while
        /// keeping their theme colour and full opacity.</summary>
        public bool DarkenOnActive;
        public Vector3 ShadowParam = new Vector3(3, 3, 0.25f);
        public float Alpha { get; set; }

        public UIStencilButton(Texture2D tex) : base(tex)
        {
            Alpha = 1f;
            ImageStates = 1;
        }

        public override void Draw(UISpriteBatch SBatch)
        {
            if (!Visible) return;
            var frame = CurrentFrame;
            if (Disabled)
            {
                frame = 3;
            }
            if (Selected)
            {
                frame = 1;
            }
            if (ForceState > -1) frame = ForceState;
            frame = Math.Min(3, frame);

            Color color;
            switch (frame)
            {
                case 1:
                    color = ActiveColor; break;
                case 2:
                    color = HoverColor; break;
                case 3:
                    color = DisabledColor; break;
                default:
                    color = Color; break;
            }
            if (DarkenOnActive && !Disabled && (Selected || IsDown))
                color = Microsoft.Xna.Framework.Color.Lerp(Microsoft.Xna.Framework.Color.White, Microsoft.Xna.Framework.Color.Black, 0.42f);
            if (Shadow)
                DrawLocalTexture(SBatch, Texture, null, new Vector2(ShadowParam.X, ShadowParam.Y), Vector2.One, Color.Black * ShadowParam.Z * Alpha);
            DrawLocalTexture(SBatch, Texture, null, Vector2.Zero, Vector2.One, color * Alpha);
        }
    }
}
