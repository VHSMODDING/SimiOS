/*
This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
If a copy of the MPL was not distributed with this file, You can obtain one at
http://mozilla.org/MPL/2.0/.
*/

using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Framework.Parser;
using FSO.Client.UI.Model;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Rendering.Framework.IO;
using FSO.Client.Utils;
using FSO.SimAntics;
using FSO.Common.Utils;
using FSO.Client.UI.Controls;
using SimiOS.Client.UI.Panels;
using FSO.Client;
using FSO.HIT;
using FSO.Content;

namespace SimiOS.Client.UI.Controls
{
    /// <summary>
    /// Used to display an interaction. Will eventually have all features like the timer, big huge red x support for cancel etc.
    /// </summary>
    public class UIInteraction : UIContainer
    {
        public Texture2D Icon;

        private static Dictionary<Texture2D, Texture2D> Keyed = new Dictionary<Texture2D, Texture2D>();
        /// <summary>
        /// Some objects' icons (their catalog pictures, the bus, cars...) come on a plain coloured square: the colour
        /// of its corners, reaching in from the edges, is made transparent, so every action shows on the tile's own
        /// colour, as the socials' do. Icons with no such square are left as they are.
        /// </summary>
        public static Texture2D WithoutBackground(Texture2D icon)
        {
            if (icon == null) return null;
            if (Keyed.TryGetValue(icon, out var done) && !done.IsDisposed) return done;
            int w = icon.Width, h = icon.Height;
            var data = new Color[w * h];
            icon.GetData(data);
            Texture2D result = icon;
            //the catalog pictures have a frame (a dark border, then a light background): peeled off layer by layer,
            //each one the colour met first going in from a corner, flooded in from the edges
            bool same(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 46 && b.A > 200;
            var gone = new bool[w * h];
            var changed = false;
            //a catalog picture is often two pictures side by side (normal, highlighted): each one on its own
            var frames = (w >= h * 1.8f) ? w / h : 1;
            var fw = w / frames;
            for (int f = 0; f < frames; f++)
            {
                int x0 = f * fw, x1 = x0 + fw - 1;
                bool inFrame(int px) => px >= x0 && px <= x1;
                for (int layer = 0; layer < 3; layer++)
                {
                    Color seed = Color.Transparent; int start = -1;
                    for (int d = 0; d < Math.Min(fw, h) / 3; d++)
                    {
                        var i = d * w + x0 + d;
                        if (!gone[i] && data[i].A > 200) { seed = data[i]; start = i; break; }
                    }
                    if (start < 0) break;
                    bool corner(int cx, int cy, int sx, int sy)
                    {
                        for (int d = 0; d < Math.Min(fw, h) / 3; d++)
                        {
                            var i = (cy + sy * d) * w + (cx + sx * d);
                            if (gone[i] || data[i].A <= 200) continue;
                            return same(seed, data[i]);
                        }
                        return false;
                    }
                    if (!corner(x1, 0, -1, 1) || !corner(x0, h - 1, 1, -1) || !corner(x1, h - 1, -1, -1)) break;
                    var stack = new Stack<int>();
                    for (int py = 0; py < h; py++)
                        for (int px = x0; px <= x1; px++)
                        {
                            var i = py * w + px;
                            var edge = px == x0 || py == 0 || px == x1 || py == h - 1
                                || (px > x0 && gone[i - 1]) || (px < x1 && gone[i + 1]) || (py > 0 && gone[i - w]) || (py < h - 1 && gone[i + w]);
                            if (edge && !gone[i]) stack.Push(i);
                        }
                    var count = 0;
                    while (stack.Count > 0)
                    {
                        var i = stack.Pop();
                        if (gone[i] || !same(seed, data[i])) continue;
                        gone[i] = true; count++;
                        data[i] = Color.Transparent;
                        int px = i % w, py = i / w;
                        if (px > x0) stack.Push(i - 1);
                        if (px < x1) stack.Push(i + 1);
                        if (py > 0) stack.Push(i - w);
                        if (py < h - 1) stack.Push(i + w);
                    }
                    if (count == 0) break;
                    changed = true;
                }
            }
            //(transparent pixels everywhere else kept as they were)
            for (int i = 0; i < w * h; i++) if (data[i].A <= 200 && !gone[i] && data[i].A < 40) data[i] = Color.Transparent;
            if (changed)
            {
                result = new Texture2D(icon.GraphicsDevice, w, h);
                result.SetData(data);
            }
            Keyed[icon] = result;
            return result;
        }
        private UITooltipHandler m_TooltipHandler;
        private Texture2D Background;
        private Texture2D Overlay;
        private Texture2D Rim;
        private bool Active;
        private UIMouseEventRef ClickHandler;
        public event ButtonClickDelegate OnMouseEvent;
        public delegate void InteractionResultDelegate(UIElement me, bool accepted);
        public event InteractionResultDelegate OnInteractionResult;
        public UIIQTrackEntry ParentEntry;

        public UIButton AcceptButton;
        public UIButton DeclineButton;

        public float OverlayScale;
        public float RimScale;
        public bool Dead;

        public void SetCancelled()
        {
            OverlayScale = 2f;
            Overlay = Content.Get().CustomUI.Get("int_cancel.png").Get(GameFacade.GraphicsDevice);
            GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "OverlayScale", 1f }}, TweenQuad.EaseOut);
        }

        public void SetActive(bool active)
        {
            if (active)
            {
                Rim = Content.Get().CustomUI.Get("int_big_sel.png").Get(GameFacade.GraphicsDevice);
                Background = Content.Get().CustomUI.Get("int_big_bg.png").Get(GameFacade.GraphicsDevice);
                if (!Active)
                {
                    //(the actions waiting are the same size: only the halo marks the one being done)
                    RimScale = 2f;
                    GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "RimScale", 1f } }, TweenQuad.EaseOut);
                }
            }
            else
            {
                Rim = null;
                Background = Content.Get().CustomUI.Get("int_small_bg.png").Get(GameFacade.GraphicsDevice);

            }
            this.Active = active;
        }

        public UIInteraction(bool Active)
        {
            ClickHandler = ListenForMouse(new Rectangle(-45, -45, 90, 90), new UIMouseEvent(MouseEvt));
            SetActive(Active);
            m_TooltipHandler = UIUtils.GiveTooltip(this);
        }


        public void Kill()
        {
            GameFacade.Screens.Tween.To(this, 0.3f, new Dictionary<string, float>() { { "Y", -60f } }, TweenQuad.EaseIn);
            GameThread.SetTimeout(() => Parent.Remove(this), 300);
            Dead = true;
        }

        /*
          actionfaceselection = 0x1B200000001,
          actionhappy = 0x1B300000001,
          actionmad = 0x1B400000001,
          actionneutral = 0x1B500000001,
          actionsad = 0x1B600000001,
          */

        public void UpdateInteractionResult(sbyte result)
        {
            return;
        }

        private void MouseEvt(UIMouseEventType type, UpdateState state)
        {
            if (Dead) return;
            if (type == UIMouseEventType.MouseDown) OnMouseEvent(this); //pass to parents to handle
        }

        public override void Draw(UISpriteBatch batch)
        {
            base.Draw(batch);
            //a square tile with soft corners, in the interface's glass style (the theme's colours), the icon on it
            const float iconSize = 74f; //(every action the same size, waiting or being done)
            var tile = iconSize + 16f;
            var th = UITheme.Current;
            if (Rim != null)
            {
                //the action being done: a yellow halo behind the tile (shrinking onto it when it starts)
                var side = (tile + 10) * RimScale;
                UIRounded.Draw(this, batch, new Vector2(-side / 2), new Vector2(side), (int)(side * 0.26f), Color.Yellow * (0.9f * (2 - RimScale)));
            }
            UIRounded.DrawPanel(this, batch, new Vector2(-tile / 2), new Vector2(tile), (int)(tile * 0.24f), th.ButtonTop, th.ButtonBottom,
                Color.White * 0.35f, 0.12f, 0.3f);
            if (Icon != null)
            {
                if (Icon.Width/(float)Icon.Height < 1.1f)
                {
                    DrawLocalTexture(batch, Icon, new Rectangle(0, 0, Icon.Width, Icon.Height), new Vector2(iconSize/-2, iconSize / -2), new Vector2(iconSize / Icon.Width, iconSize / Icon.Height));
                }
                else DrawLocalTexture(batch, Icon, new Rectangle(0, 0, Icon.Width / 2, Icon.Height), new Vector2(iconSize / -2, iconSize / -2), new Vector2(iconSize / Icon.Height, iconSize / Icon.Height));
            }
            if (Overlay != null) DrawLocalTexture(batch, Overlay, null, new Vector2(Overlay.Width, Overlay.Height) * (OverlayScale/-2), new Vector2(OverlayScale), Color.White * (2 - OverlayScale));
        }

        public override Rectangle GetBounds()
        {
            return new Rectangle(0, 0, ClickHandler.Region.Width, ClickHandler.Region.Height);
        }
    }
}
