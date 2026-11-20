using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using SimiOS.Client.Utils;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SimiOS.Client.UI.Panels
{
    /// <summary>
    /// Multiplayer, in a small tab on the right edge of the screen: hosting or a guest, which
    /// city, waiting for a player or who is there and where, a join request.
    /// </summary>
    public class UINetNotch : UIContainer
    {
        private UILabel Title;
        private List<UILabel> Lines = new List<UILabel>();
        public Vector2 Size;
        private string Last = "";

        public UINetNotch()
        {
            Title = Label(15, UIStyle.Current.Accent);
            for (int i = 0; i < 3; i++) Lines.Add(Label(14, Color.White));
        }

        private UILabel Label(int size, Color color)
        {
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = size;
            label.CaptionStyle.Color = color;
            Add(label);
            return label;
        }

        /// <summary>Shows these lines (title first), at the right edge, "top" from the top.</summary>
        public void Set(string title, IEnumerable<string> lines, int screenWidth, int top)
        {
            var list = lines.Where(x => !string.IsNullOrEmpty(x)).Take(Lines.Count).ToList();
            var key = title + "|" + string.Join("|", list) + "|" + screenWidth;
            if (key != Last)
            {
                Last = key;
                Title.Caption = title;
                var width = Title.CaptionStyle.MeasureString(title).X;
                for (int i = 0; i < Lines.Count; i++)
                {
                    Lines[i].Caption = i < list.Count ? list[i] : "";
                    if (i < list.Count) width = Math.Max(width, Lines[i].CaptionStyle.MeasureString(list[i]).X);
                }
                Size = new Vector2(width + 40, 16 + 24 + list.Count * 22 + 10);
                Title.Position = new Vector2(20, 12);
                for (int i = 0; i < Lines.Count; i++) Lines[i].Position = new Vector2(20, 38 + i * 22);
            }
            Position = new Vector2(screenWidth - Size.X, top);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            //rounded on the left; its right side runs off the screen edge
            UIRounded.Draw(this, batch, Vector2.Zero, Size + new Vector2(30, 0), 16, SimiOS.Client.UI.Model.UIStyle.Current.Bg);
            UIRounded.Draw(this, batch, new Vector2(0, 12), new Vector2(5, Size.Y - 24), 2, UIStyle.Current.Accent);
            base.Draw(batch);
        }
    }
}
