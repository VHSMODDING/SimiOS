using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace SimiOS.Client.UI.Controls
{
    /// <summary>
    /// A row of web links (underlined text) for a dialog, as in the credits: a click opens the page in the browser.
    /// An optional small note goes under it (the credits' trademarks line). The dialog calls Layout with its width.
    /// </summary>
    public class UILinkRow : UIContainer
    {
        public const int ROW_HEIGHT = 40;
        private const int GAP = 48;
        private readonly List<(UILabel label, string url, float width)> Links = new List<(UILabel, string, float)>();
        private readonly List<Rectangle> Areas = new List<Rectangle>();
        private int HoveredLink = -1;
        private readonly UILabel Note;
        public int RowHeight => Note == null ? ROW_HEIGHT : ROW_HEIGHT + 40;

        public UILinkRow(string note, params (string caption, string url)[] links)
        {
            foreach (var (caption, url) in links)
            {
                var label = new UILabel();
                label.CaptionStyle = label.CaptionStyle.Clone();
                label.CaptionStyle.Size = 21;
                label.CaptionStyle.Color = Color.White;
                label.Caption = caption;
                label.Alignment = TextAlignment.Left | TextAlignment.Middle;
                var w = label.CaptionStyle.MeasureString(caption).X;
                label.Size = new Vector2(w, ROW_HEIGHT - 8);
                Add(label);
                Links.Add((label, url, w));
            }
            if (note != null)
            {
                Note = new UILabel();
                Note.CaptionStyle = Note.CaptionStyle.Clone();
                Note.CaptionStyle.Size = 14;
                Note.CaptionStyle.Color = new Color(170, 180, 205);
                Note.Caption = note;
                Note.Alignment = TextAlignment.Center | TextAlignment.Middle;
                Add(Note);
            }
            ListenForMouse(new Rectangle(0, 0, 4000, ROW_HEIGHT), OnMouse);
            Layout(1000);
        }

        /// <summary>Centres the links (and the note) in the given width.</summary>
        public void Layout(int width)
        {
            //too wide for the dialog: the links get a smaller font until they fit (with a margin on each side)
            for (int size = 21; size >= 12; size--)
            {
                float sum = -GAP;
                for (int i = 0; i < Links.Count; i++)
                {
                    var (label, url, _) = Links[i];
                    label.CaptionStyle.Size = size;
                    var w = label.CaptionStyle.MeasureString(label.Caption).X;
                    label.Size = new Vector2(w, ROW_HEIGHT - 8);
                    Links[i] = (label, url, w);
                    sum += w + GAP;
                }
                if (sum <= width - 80) break;
            }
            float total = -GAP;
            foreach (var l in Links) total += l.width + GAP;
            float x = (width - total) / 2;
            Areas.Clear();
            foreach (var (label, _, w) in Links)
            {
                label.Position = new Vector2(x, 0);
                Areas.Add(new Rectangle((int)x - 6, 0, (int)w + 12, ROW_HEIGHT));
                x += w + GAP;
            }
            if (Note != null)
            {
                Note.Position = new Vector2(0, ROW_HEIGHT + 8);
                Note.Size = new Vector2(width, 28);
            }
        }

        private int Over(UpdateState state)
        {
            var at = GetMousePosition(state.MouseState);
            return Areas.FindIndex(a => a.Contains((int)at.X, (int)at.Y));
        }

        private void OnMouse(UIMouseEventType type, UpdateState state)
        {
            if (type != UIMouseEventType.MouseUp) return;
            var over = Over(state);
            if (over >= 0) Open(Links[over].url);
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            HoveredLink = Over(state);
        }

        public static void Open(string url)
        {
            try
            {
                if (OperatingSystem.IsMacOS()) Process.Start("open", url);
                else if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                else Process.Start("xdg-open", url);
            }
            catch (Exception e) { Console.WriteLine("Could not open " + url + ": " + e.Message); }
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            for (int i = 0; i < Links.Count; i++)
            {
                var (label, _, width) = Links[i];
                var colour = i == HoveredLink ? Color.Lerp(Color.White, UITheme.Current.Accent, 0.6f) : new Color(200, 238, 245);
                label.CaptionStyle.Color = colour;
                //the underline
                DrawLocalTexture(batch, FSO.Common.Utils.TextureGenerator.GetPxWhite(batch.GraphicsDevice), null,
                    label.Position + new Vector2(0, ROW_HEIGHT - 10), new Vector2(width, 2), colour);
            }
            base.Draw(batch);
        }
    }
}
