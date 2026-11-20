using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Model;

namespace SimiOS.Client.UI.Controls
{
    /// <summary>
    /// The interface's large button, drawn as a glossy blue pill in The Sims Online's style (TSOLook).
    /// It used to be a 100 px tall phone texture with 37 px text, far too big in popups ("Oui"/"Non").
    /// The texture is now an empty one that only gives the button its size; the pill is drawn under the caption.
    /// </summary>
    public class UIBigButton : UIButton
    {
        public const int HEIGHT = 64, DEFAULT_WIDTH = 260;
        private static Texture2D Blank;
        private bool Primary;

        public UIBigButton(bool green) : base()
        {
            CaptionStyle = CaptionStyle.Clone();
            CaptionStyle.Size = 26;
            CaptionStyle.Shadow = true;
            if (Blank == null || Blank.IsDisposed)
            {
                //4 states side by side, as UIButton expects; fully transparent
                Blank = new Texture2D(GameFacade.GraphicsDevice, DEFAULT_WIDTH * 4, HEIGHT);
                Blank.SetData(new Color[DEFAULT_WIDTH * 4 * HEIGHT]);
            }
            Texture = Blank;
            SetGreen(green);
        }

        /// <summary>Primary (the expected action, lighter blue) or normal.</summary>
        public void SetGreen(bool green)
        {
            Primary = green;
            CaptionStyle.Color = TSOLook.Text;
            CaptionStyle.HighlightedColor = CaptionStyle.SelectedColor = TSOLook.Text;
            CaptionStyle.DisabledColor = TSOLook.Text * 0.55f;
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var w = Width == 0 ? DEFAULT_WIDTH : Width;
            var frame = CurrentFrameIndex;
            TSOLook.Button(this, batch, Vector2.Zero, new Vector2(w, HEIGHT), Primary || Selected, frame == 2, frame == 1, Disabled, Opacity);
            base.Draw(batch); //(the empty texture, then the caption)
        }
    }
}
