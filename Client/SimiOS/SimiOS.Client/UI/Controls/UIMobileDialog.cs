using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Content;
using Microsoft.Xna.Framework;
using SimiOS.Client.UI.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SimiOS.Client.UI.Controls
{
    public class UIMobileDialog : UIContainer
    {
        public UIDiagonalStripe BackStripe;
        public UIDiagonalStripe FrontStripe;

        private UILabel TitleLabel;
        private UIImage TitleBg;

        public string Caption
        {
            set { TitleLabel.Caption = value; }
        }

        public int Width;
        public int Height;
        public int ScrHeight;

        private int BaseY
        {
            get { return (int)FrontStripe.Y; }
        }

        protected bool Closing;

        /// <summary>
        /// SimiOS: a centred window with rounded corners over a dimmed screen (questions and
        /// messages), instead of a band across the whole screen.
        /// </summary>
        public readonly bool Popup;
        public const int POPUP_WIDTH = 1000;
        protected int ScrWidth;

        private float _i;
        public float InterpolatedAnimation
        {
            set
            {
                if (Popup)
                {
                    //a quick pop: grows from 90% and fades in
                    Position = new Vector2((ScrWidth - Width) / 2, (ScrHeight - Height) / 2);
                    BackStripe.Visible = FrontStripe.Visible = TitleBg.Visible = false;
                    TitleLabel.Y = 22;
                    TitleLabel.CaptionStyle.Color = TSOLook.Title * value;
                    _i = value;
                    if (value == 0f && Closing) UIScreen.RemoveDialog(this);
                    return;
                }
                Position = new Vector2(0, (ScrHeight - Height) / 2);
                BackStripe.X = (Closing)?0:(Width * (1 - value));
                BackStripe.BodySize = new Point((int)(value * Width), ScrHeight);
                BackStripe.Y = -Position.Y;

                var t2 = Math.Max(0, value - 0.2f) / 0.8f;
                FrontStripe.X = (Closing)?(Width * (1 - t2)):0;
                FrontStripe.BodySize = new Point((int)(t2 * Width), Height);

                TitleBg.Y = 45 - 35 * t2;
                TitleLabel.Y = 15;
                TitleLabel.CaptionStyle.Color = UIStyle.Current.DialogTitle * t2;
                TitleBg.SetSize(Width, 70 * t2);
                _i = value;
                if (value == 0f && Closing) UIScreen.RemoveDialog(this);
            }

            get
            {
                return _i;
            }
        }

        public UIMobileDialog() : this(false) { }

        public UIMobileDialog(bool popup) : base()
        {
            Popup = popup;
            ScrWidth = GameFacade.Screens.CurrentUIScreen.ScreenWidth;
            Width = popup ? Math.Min(POPUP_WIDTH, ScrWidth - 40) : ScrWidth;
            ScrHeight = GameFacade.Screens.CurrentUIScreen.ScreenHeight;

            BackStripe = new UIDiagonalStripe(new Point(), UIDiagonalStripeSide.LEFT, new Color(0, 70, 140) * 0.33f);
            Add(BackStripe);
            FrontStripe = new UIDiagonalStripe(new Point(), UIDiagonalStripeSide.RIGHT, UIStyle.Current.DialogBg);
            Add(FrontStripe);

            TitleBg = new UIImage(Content.Get().CustomUI.Get("dialog_title_grad.png").Get(GameFacade.GraphicsDevice));
            TitleBg.SetSize(Width, 70);
            Add(TitleBg);

            TitleLabel = new UILabel();
            TitleLabel.X = 50;
            TitleLabel.CaptionStyle = TitleLabel.CaptionStyle.Clone();
            TitleLabel.CaptionStyle.Size = 37;
            TitleLabel.CaptionStyle.Color = UIStyle.Current.DialogTitle;
            TitleLabel.Alignment = TextAlignment.Top | TextAlignment.Left;
            Add(TitleLabel);

            if (popup) TitleLabel.X = 40;
            InterpolatedAnimation = 0f;
            GameFacade.Screens.Tween.To(this, popup ? 0.2f : 0.5f, new Dictionary<string, float>() { { "InterpolatedAnimation", 1f} }, TweenQuad.EaseOut);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (Popup && Visible)
            {
                //the screen behind dims, then the window
                var px = FSO.Common.Utils.TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);
                DrawLocalTexture(batch, px, null, -Position, new Vector2(ScrWidth, ScrHeight), Color.Black * (0.45f * _i));
                //glass window in the interface theme, a light line under the title
                TSOLook.Panel(this, batch, Vector2.Zero, new Vector2(Width, Height), _i, 18); //the theme's colours
                UIRounded.Draw(this, batch, new Vector2(28, 86), new Vector2(Width - 56, 1), 0, Color.White * (0.12f * _i)); //a hairline under the title
            }
            base.Draw(batch);
        }

        public override void GameResized()
        {
            base.GameResized();
            TitleBg.SetSize(Width, 70);
            ScrWidth = GameFacade.Screens.CurrentUIScreen.ScreenWidth;
            Width = Popup ? Math.Min(POPUP_WIDTH, ScrWidth - 40) : ScrWidth;
            ScrHeight = GameFacade.Screens.CurrentUIScreen.ScreenHeight;
            InterpolatedAnimation = InterpolatedAnimation;
        }

        public void Close()
        {
            if (!Closing)
            {
                Closing = true;
                if (Popup)
                {
                    GameFacade.Screens.Tween.To(this, 0.15f, new Dictionary<string, float>() { { "InterpolatedAnimation", 0f } }, TweenQuad.EaseIn);
                    return;
                }
                BackStripe.DiagSide = UIDiagonalStripeSide.RIGHT;
                FrontStripe.DiagSide = UIDiagonalStripeSide.LEFT;
                GameFacade.Screens.Tween.To(this, 0.3f, new Dictionary<string, float>() { { "InterpolatedAnimation", 0f } }, TweenQuad.EaseIn);
            }
        }

        public void SetHeight(int height)
        {
            Height = height;
            InterpolatedAnimation = _i;
        }
    }
}
