using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Content;
using Simitone.Client.UI.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Simitone.Client.UI.Controls
{
    public class UIBigButton : UIButton
    {
        public UIBigButton(bool green) : base()
        {
            CaptionStyle = CaptionStyle.Clone();
            CaptionStyle.Size = 37;
            CaptionStyle.DisabledColor = UIStyle.Current.BtnDisable;
            SetGreen(green);
        }

        /// <summary>Green (selected) or white style.</summary>
        public void SetGreen(bool green)
        {
            CaptionStyle.Color = (green)?UIStyle.Current.GreenBtnTxt:UIStyle.Current.BtnTxt;
            //hovered or pressed: the same colour (the default white vanished on the white button)
            CaptionStyle.HighlightedColor = CaptionStyle.SelectedColor = CaptionStyle.Color;
            Texture = Content.Get().CustomUI.Get(green ? "greenbutton.png" : "button.png").Get(GameFacade.GraphicsDevice);
        }
    }
}
