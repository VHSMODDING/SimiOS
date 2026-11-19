using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Simitone.Client.UI.Model;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// The game's messages as notifications on the right of the screen, as in The Sims 2: they
    /// pile up (newest on top), have a small cross to close them and fade away by themselves,
    /// without stopping the game.
    /// </summary>
    public class UINotifications : UIContainer
    {
        public const int WIDTH = 380, GAP = 10, MAX = 5;
        /// <summary>Room left at the top (the multiplayer tab).</summary>
        public static int TopOffset;
        private const float LIFE = 15f, FADE = 1f;
        private List<UINotification> Items = new List<UINotification>();

        public void Add(string title, string message)
        {
            var note = new UINotification(title, message);
            note.OnClose += () => Close(note);
            Items.Insert(0, note);
            Add(note);
            while (Items.Count > MAX) Close(Items.Last());
            Layout();
        }

        private void Close(UINotification note)
        {
            if (!Items.Remove(note)) return;
            Remove(note);
            Layout();
        }

        private void Layout()
        {
            var screen = UIScreen.Current;
            float y = 70 + TopOffset;
            foreach (var note in Items.ToList())
            {
                //never over the bottom bar: the oldest ones go
                if (y + note.Height > screen.ScreenHeight - 150 && note != Items[0]) { Close(note); return; }
                note.TargetY = y;
                note.X = screen.ScreenWidth - WIDTH - 16;
                y += note.Height + GAP;
            }
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            var dt = 1f / FSO.Common.FSOEnvironment.RefreshRate;
            foreach (var note in Items.ToList())
            {
                note.Age += dt;
                if (note.Age > LIFE) note.Opacity = Math.Max(0, 1 - (note.Age - LIFE) / FADE);
                if (note.Age > LIFE + FADE) Close(note);
                note.Y += (note.TargetY - note.Y) * 0.25f; //slide into place
            }
        }

        public override void GameResized()
        {
            base.GameResized();
            Layout();
        }
    }

    public class UINotification : UIContainer
    {
        public event Action OnClose;
        public float Age;
        public float TargetY;
        public int Height;
        private Texture2D Px;

        public UINotification(string title, string message)
        {
            Px = TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);
            var w = UINotifications.WIDTH;

            var titleLabel = new UILabel();
            titleLabel.CaptionStyle = titleLabel.CaptionStyle.Clone();
            titleLabel.CaptionStyle.Size = 15;
            titleLabel.CaptionStyle.Color = Simitone.Client.UI.Model.UIStyle.Current.Accent;
            titleLabel.Caption = string.IsNullOrWhiteSpace(title) ? "SimiOS" : title;
            titleLabel.Position = new Vector2(14, 8);
            Add(titleLabel);

            var text = new UILabel();
            text.CaptionStyle = text.CaptionStyle.Clone();
            text.CaptionStyle.Size = 12;
            text.CaptionStyle.Color = Color.White;
            text.Wrapped = true;
            text.MaxLines = 8;
            text.Size = new Vector2(w - 28, 20);
            text.Caption = (message ?? "").Replace("\r", "");
            text.Position = new Vector2(14, 34);
            Add(text);
            Height = 34 + Math.Max(1, text.NumLines) * 17 + 14;

            //the small cross
            var cross = new UILabel();
            cross.CaptionStyle = cross.CaptionStyle.Clone();
            cross.CaptionStyle.Size = 16;
            cross.CaptionStyle.Color = new Color(200, 200, 200);
            cross.Caption = "x";
            cross.Alignment = TextAlignment.Center | TextAlignment.Middle;
            cross.Size = new Vector2(28, 28);
            cross.Position = new Vector2(w - 32, 4);
            Add(cross);

            //the notification takes the clicks on it (they must not reach the lot), the cross closes it
            ListenForMouse(new Rectangle(0, 0, w, Height), (type, state) =>
            {
                if (type != FSO.Common.Rendering.Framework.IO.UIMouseEventType.MouseUp) return;
                var local = GlobalPoint(state.MouseState.Position.ToVector2());
                if (local.X > w - 40 && local.Y < 36) OnClose?.Invoke();
            });
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            DrawLocalTexture(batch, Px, null, Vector2.Zero, new Vector2(UINotifications.WIDTH, Height), new Color(10, 20, 25) * (0.88f * Opacity));
            DrawLocalTexture(batch, Px, null, Vector2.Zero, new Vector2(4, Height), Simitone.Client.UI.Model.UIStyle.Current.Accent * Opacity);
            base.Draw(batch);
        }
    }
}
