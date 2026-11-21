using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.Utils;
using System;

namespace SimiOS.Client.UI.Controls
{
    /// <summary>
    /// Build and buy mode's undo button (in the bottom left panel): a round button with a return arrow. Greyed while
    /// there is nothing to take back; once something is built, bought, sold or bulldozed, it lights up and a click
    /// takes back the last change (up to 5, see BuildUndo).
    /// </summary>
    public class UIUndoButton : UIElement
    {
        public const int SIZE = 24;
        private static Texture2D Arrow;
        private bool Hovered, Pressed;
        public event Action OnStateChanged;

        public UIUndoButton()
        {
            ListenForMouse(new Rectangle(0, 0, SIZE, SIZE), OnMouse);
            Tooltip = Lang.T("Annuler la dernière modification", "Undo the last change");
            BuildUndo.Changed += StateChanged;
        }

        public override void Removed()
        {
            base.Removed();
            BuildUndo.Changed -= StateChanged;
        }

        private void StateChanged() => OnStateChanged?.Invoke();

        private void OnMouse(UIMouseEventType type, UpdateState state)
        {
            switch (type)
            {
                case UIMouseEventType.MouseOver: Hovered = true; OnStateChanged?.Invoke(); break;
                case UIMouseEventType.MouseOut: Hovered = false; Pressed = false; OnStateChanged?.Invoke(); break;
                case UIMouseEventType.MouseDown: Pressed = true; break;
                case UIMouseEventType.MouseUp:
                    if (Pressed && Hovered && BuildUndo.CanUndo) BuildUndo.Undo();
                    Pressed = false;
                    OnStateChanged?.Invoke();
                    break;
            }
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            //a plain white arrow, as the panel's other small icons (eyedropper, walls): dim while there is nothing to undo
            var on = BuildUndo.CanUndo;
            var arrow = ArrowTexture();
            var scale = SIZE / (float)arrow.Width * (on && Pressed ? 0.92f : 1f);
            var pos = new Vector2(SIZE / 2f) - new Vector2(arrow.Width, arrow.Height) * scale / 2;
            DrawLocalTexture(batch, arrow, null, pos + new Vector2(1.5f), new Vector2(scale), Color.Black * (on ? 0.45f : 0.2f)); //(a soft shadow)
            var col = on ? (Hovered ? Color.Lerp(Color.White, UITheme.Current.Accent, 0.35f) : Color.White) : Color.White * 0.35f;
            DrawLocalTexture(batch, arrow, null, pos, new Vector2(scale), col);
        }

        /// <summary>A white return arrow (a curve turning back, the head pointing left), drawn once.</summary>
        private static Texture2D ArrowTexture()
        {
            if (Arrow != null && !Arrow.IsDisposed) return Arrow;
            const int S = 96;
            const float R = 22, T = 6.5f, CX = S / 2f + 8, CY = S / 2f + 4;
            Func<float, float, bool> inside = (px, py) =>
            {
                float dx = px - CX, dy = py - CY;
                var r = (float)Math.Sqrt(dx * dx + dy * dy);
                var ang = MathHelper.ToDegrees((float)Math.Atan2(dy, dx));
                if (Math.Abs(r - R) <= T && ang >= -90 && ang <= 90) return true;
                if (px >= CX - 26 && px <= CX && Math.Abs(py - (CY + R)) <= T) return true;
                if (px >= CX - 20 && px <= CX && Math.Abs(py - (CY - R)) <= T) return true;
                float hx = CX - 38, hy = CY - R;
                return px >= hx && px <= hx + 20 && Math.Abs(py - hy) <= (px - hx) * 0.9f;
            };
            var data = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < 4; sy++)
                        for (int sx = 0; sx < 4; sx++)
                            if (inside(x + (sx + 0.5f) / 4, y + (sy + 0.5f) / 4)) hits++;
                    data[y * S + x] = Color.White * (hits / 16f);
                }
            Arrow = new Texture2D(GameFacade.GraphicsDevice, S, S);
            Arrow.SetData(data);
            return Arrow;
        }
    }
}
