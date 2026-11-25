using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Rendering.Framework.IO;

namespace SimiOS.Client.UI.Controls
{
    public class UITouchScroll : UICachedContainer
    {
        public int ItemWidth;
        public Texture2D ScrollEdgeL;
        public Texture2D ScrollEdgeR;
        public bool DrawBounds = true;
        public int Margin;
        public bool VerticalMode;
        /// <summary>Optional vertical grid; one preserves the original list behaviour.</summary>
        public int GridColumns = 1;
        public int GridCellWidth;

        private UIMouseEventRef HitTest;

        private float Scroll;
        private float ScrollVelocity;
        private int GridLastWheel;
        private bool GridWheelReady;

        private Func<int> LengthProvider;
        private Func<int, UITSContainer> ElemProvider;

        public UITouchScroll(Func<int> lengthProvider, Func<int, UITSContainer> elemProvider) : base()
        {
            var ui = Content.Get().CustomUI;
            ScrollEdgeL = ui.Get("scroll_edge_l.png").Get(GameFacade.GraphicsDevice);
            ScrollEdgeR = ui.Get("scroll_edge_r.png").Get(GameFacade.GraphicsDevice);
            HitTest = ListenForMouse(new Rectangle(0, 0, (int)Size.X, (int)Size.Y), new UIMouseEvent(MouseEvents));

            LengthProvider = lengthProvider;
            ElemProvider = elemProvider;
        }

        private int MouseDownTime;
        private int MouseDownID = -1;
        private Point MouseDownAt;
        private bool InScroll;
        private UITSContainer LastSelected;
        private List<float> ScrollVelocityHistory = new List<float>();

        public void MouseEvents(UIMouseEventType type, UpdateState state)
        {
            switch (type)
            {
                case UIMouseEventType.MouseDown:
                    MouseDownID = state.CurrentMouseID;
                    MouseDownTime = 0;
                    MouseDownAt = state.MouseState.Position;
                    InScroll = false;
                    ScrollVelocity = 0;
                    break;
                case UIMouseEventType.MouseUp:
                    if (!InScroll)
                    {
                        Select(GlobalPoint(MouseDownAt.ToVector2()).ToPoint());
                    }
                    else
                    {
                        //calculate scroll velocity
                        if (ScrollVelocityHistory.Count > 1)
                        {
                            int total = 0;
                            ScrollVelocity = 0f;
                            for (int i = 1; i < ScrollVelocityHistory.Count; i++)
                            {
                                total++;
                                ScrollVelocity += ScrollVelocityHistory[i];
                            }
                            ScrollVelocity /= total;
                        }
                        ScrollVelocityHistory.Clear();
                    }

                    InScroll = false;
                    MouseDownID = -1;
                    break;
            }
        }

        private int GetPAxis(Point p)
        {
            return (VerticalMode) ? p.Y : p.X;
        }

        private float GetPAxis(Vector2 p)
        {
            return (VerticalMode) ? p.Y : p.X;
        }

        public void Select(Point at)
        {
            var item = (int)(GetPAxis(at) + Scroll) / ItemWidth;
            if (VerticalMode && GridColumns > 1)
            {
                var column = at.X / Math.Max(1, GridCellWidth);
                if (at.X < 0 || column >= GridColumns || at.Y + Scroll < 0) return;
                item = item * GridColumns + column;
            }
            if (item < 0 || item >= LengthProvider()) return;
            var rItem = GetOrPrepare(item);
            if (rItem != null)
            {
                LastSelected?.Deselected();
                rItem.Selected();
                LastSelected = rItem;
            }
        }

        public UITSContainer GetOrPrepare(int id)
        {
            var item = Children.Where(x => (x as UITSContainer)?.ItemID == id).FirstOrDefault() as UITSContainer;
            if (item == null)
            {
                item = ElemProvider(id);
                item.Visible = false;
                item.ItemID = id;
                if (id == LastSelected?.ItemID)
                {
                    item.Selected();
                    LastSelected = item;
                }
                Add(item);
            }
            return item;
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            if (GridCellWidth > 0)
            {
                var wheel = state.MouseState.ScrollWheelValue;
                if (GridWheelReady && state.WindowFocused && HitTestArea(state.MouseState, new Rectangle(0, 0, (int)Size.X, (int)Size.Y), false))
                    Scroll -= (wheel - GridLastWheel) * 0.8f;
                GridLastWheel = wheel;
                GridWheelReady = state.WindowFocused;
            }
            var sizeRect = new Rectangle(0, 0, (int)Size.X, (int)Size.Y);
            if (!sizeRect.Equals(HitTest.Region))
            {
                HitTest.Region = sizeRect;
            }

            var itemCount = LengthProvider();
            var length = VerticalMode && GridColumns > 1 ? (itemCount + GridColumns - 1) / GridColumns : itemCount;

            //perform scroll and input management.

            if (MouseDownID != -1)
            {
                var lastMouse = state.MouseStates.FirstOrDefault(x => x.ID == MouseDownID);
                if (lastMouse != null)
                {
                    var pos = lastMouse.MouseState.Position;
                    if (!InScroll)
                    {
                        if (Math.Abs(GetPAxis(pos - MouseDownAt)) > 25) InScroll = true;
                    }
                    if (InScroll)
                    {
                        ScrollVelocity = -GetPAxis(pos - MouseDownAt);
                        MouseDownAt = pos;
                    }
                }
            }

            ScrollVelocityHistory.Insert(0, ScrollVelocity);
            if (ScrollVelocityHistory.Count > 5) ScrollVelocityHistory.RemoveAt(ScrollVelocityHistory.Count - 1);

            Scroll += ScrollVelocity;
            ScrollVelocity *= 0.9f;
            var scrollEnd = Math.Max(-Margin, length * ItemWidth - GetPAxis(Size) + Margin);
            Scroll = Math.Max(-Margin, Math.Min(scrollEnd, Scroll));

            //update children positions.
            //delete ones that are not 

            var untouched = new HashSet<UIElement>(Children);

            var b = (int)(Scroll / ItemWidth);
            var e = b + (GetPAxis(Size) + (ItemWidth - 1)) / ItemWidth;
            for (int i=b; i<e; i++)
            {
                if (i < 0) continue;
                if (i >= length) break;
                var columns = VerticalMode ? Math.Max(1, GridColumns) : 1;
                for (var col = 0; col < columns; col++)
                {
                    var id = i * columns + col;
                    if (id >= itemCount) break;
                    var item = GetOrPrepare(id);
                    untouched.Remove(item);
                    if (VerticalMode) { item.Y = i * ItemWidth - Scroll; if (GridColumns > 1) item.X = col * GridCellWidth; }
                    else item.X = i * ItemWidth - Scroll;
                    item.Visible = true;
                }
            }

            foreach (var child in untouched)
            {
                if (child != DynamicOverlay) Remove(child);
            }

            Invalidate();
        }

        public void SetScroll(float value)
        {
            Scroll = value;
        }

        /// <summary>Glides by about this many pixels (the momentum adds up to ten times the starting speed).</summary>
        public void Nudge(float pixels)
        {
            ScrollVelocity = pixels / 10f;
        }

        /// <summary>More items than fit: there is something to scroll to.</summary>
        public bool Overflows => (VerticalMode && GridColumns > 1 ? (LengthProvider() + GridColumns - 1) / GridColumns : LengthProvider()) * ItemWidth > GetPAxis(Size);

        public void ScrollToItem(int itemIndex)
        {
            // Center the item in the visible area
            var targetScroll = (VerticalMode && GridColumns > 1 ? itemIndex / GridColumns : itemIndex) * ItemWidth - (GetPAxis(Size) / 2) + (ItemWidth / 2);
            // Clamp to valid scroll range
            var length = VerticalMode && GridColumns > 1 ? (LengthProvider() + GridColumns - 1) / GridColumns : LengthProvider();
            Scroll = Math.Max(-Margin, Math.Min(length * ItemWidth - GetPAxis(Size) + Margin, targetScroll));
            ScrollVelocity = 0; // Stop any ongoing momentum
        }

        /// <summary>
        /// Selects an item by its index programmatically, triggering the visual highlight.
        /// </summary>
        public void SelectItem(int itemIndex)
        {
            if (itemIndex < 0 || itemIndex >= LengthProvider()) return;
            var rItem = GetOrPrepare(itemIndex);
            if (rItem != null)
            {
                LastSelected?.Deselected();
                rItem.Selected();
                LastSelected = rItem;
            }
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            base.Draw(batch);
            if (DrawBounds)
            {
                if (VerticalMode)
                {
                    DrawLocalTexture(batch, ScrollEdgeL, null, new Vector2(Size.X / 2 - 64, 0), Vector2.One, Color.White, (float)Math.PI/2f, new Vector2(0, ScrollEdgeL.Height));
                    DrawLocalTexture(batch, ScrollEdgeR, null, new Vector2(Size.X / 2 - 64, Size.Y - 15), Vector2.One, Color.White, (float)Math.PI / 2f, new Vector2(0, ScrollEdgeL.Height));
                }
                else
                {
                    DrawLocalTexture(batch, ScrollEdgeL, new Vector2(0, Size.Y / 2 - 64));
                    DrawLocalTexture(batch, ScrollEdgeR, new Vector2(Size.X - 15, Size.Y / 2 - 64));
                }
            }
        }

        public void Reset()
        {
            var children = new List<UIElement>(Children);
            foreach (var child in children)
            {
                Remove(child);
            }
            LastSelected = null;
        }
    }

    public class UITSContainer : UIContainer
    {
        public int ItemID;
        public virtual void Selected()
        {

        }

        public virtual void Deselected()
        {

        }
    }
}
