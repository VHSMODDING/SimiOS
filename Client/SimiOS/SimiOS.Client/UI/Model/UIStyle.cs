using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SimiOS.Client.UI.Model
{
    public class UIStyle
    {
        public static UIStyle DARK = new UIStyle();
        
        public static UIStyle Current = DARK;


        //class definition

        public Color Bg = new Color(46, 84, 152) * 0.94f; //SimiOS: a Sims Online blue (bars, panels), barely see-through
        public Color TitleBg = new Color(36, 68, 128) * 0.96f;

        public Color BtnNormal = Color.White;
        public Color BtnActive = new Color(0, 225, 235, 255); //SimiOS: blue-green rather than green
        public Color BtnDisable = new Color(128, 128, 128, 255);

        public Color ActiveSelection = Color.Yellow;

        public Color Text = Color.White;
        public Color SecondaryText = new Color(0, 225, 235, 255);

        public Color DialogBg = new Color(40, 74, 140) * 0.95f;
        public Color DialogText = Color.White;
        public Color DialogTitle = Color.Black;

        public Color BtnTxt = new Color(0, 31, 63);
        public Color GreenBtnTxt = new Color(0, 48, 64);
        public Color BtnTxtShadow = Color.White * 0.5f;

        public Color PosMoney = new Color(0, 255, 128, 255);
        public Color NegMoney = new Color(255, 128, 0, 255);

        public Color SkillInactive = new Color(99, 109, 242, 255);
        public Color SkillActive = new Color(0, 255, 255, 255);
        public Color SkillNeeded = new Color(255, 191, 0, 255);

        public Color TransColor = new Color(0, 41, 69, 255);

        /// <summary>SimiOS's accent (titles, current game, notifications): blue-green.</summary>
        public Color Accent = new Color(110, 220, 235);
    }
}
