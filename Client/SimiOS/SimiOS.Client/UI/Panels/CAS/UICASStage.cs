using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Common;
using FSO.Common.Rendering.Framework;
using FSO.Common.Rendering.Framework.Camera;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Rendering.Framework.IO;
using FSO.SimAntics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Controls;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SimiOS.Client.UI.Panels.CAS
{
    /// <summary>
    /// SimiOS Create-a-Sim backdrop: the interface's navy-teal instead of the house, with a soft
    /// light where the Sims stand. It covers the lot, which stays loaded only to run the Sims.
    /// </summary>
    public class UICASBackground : UIElement
    {
        private static Texture2D Gradient;
        /// <summary>Where the Sims stand (screen units): the light on the floor.</summary>
        public Vector2 StageCenter;
        public float StageWidth = 600;
        public bool ShowStage = true;

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var screen = UIScreen.Current;
            var size = new Vector2(screen.ScreenWidth, screen.ScreenHeight);
            var stage = ShowStage;
            if (Gradient == null || Gradient.IsDisposed)
            {
                //top: deep navy, bottom: blue-teal
                var data = new Color[256];
                //the interface theme's colour, dark at the top
                var th = SimiOS.Client.UI.Controls.UITheme.Current;
                Color top = Color.Lerp(th.Bar, Color.Black, 0.65f), mid = Color.Lerp(th.Bar, Color.Black, 0.25f), bottom = th.PanelTop;
                for (int i = 0; i < 256; i++)
                {
                    var t = i / 255f;
                    data[i] = t < 0.55f ? Color.Lerp(top, mid, t / 0.55f) : Color.Lerp(mid, bottom, (t - 0.55f) / 0.45f);
                }
                Gradient = new Texture2D(GameFacade.GraphicsDevice, 1, 256);
                Gradient.SetData(data);
            }
            DrawLocalTexture(batch, Gradient, null, Vector2.Zero, new Vector2(size.X, size.Y / 256f));
            if (!stage) return;
            //soft glows: a halo behind the Sims and a pool of light on the floor
            UIRounded.DrawGlow(this, batch, StageCenter - new Vector2(0, StageWidth * 0.45f), new Vector2(StageWidth * 1.6f, StageWidth * 1.5f), new Color(110, 220, 235) * 0.16f);
            UIRounded.DrawGlow(this, batch, StageCenter, new Vector2(StageWidth, StageWidth * 0.22f), new Color(150, 235, 245) * 0.30f);
            UIRounded.DrawGlow(this, batch, StageCenter, new Vector2(StageWidth * 0.55f, StageWidth * 0.1f), Color.Black * 0.35f);
        }
    }

    /// <summary>
    /// Renders some of the lot's Sims on their own, big, on a transparent background: the Sim
    /// being created (dragging turns them), or the family in a row.
    /// </summary>
    public class UICASPreview : UIElement
    {
        private _3DTargetScene Scene;
        private BasicCamera Camera;
        private List<VMAvatar> Avatars = new List<VMAvatar>();
        public Vector2 Size { get; private set; }
        public float Rotation;
        private float Sway;
        private float? DragX;
        public bool Single = true;
        public bool HasSims => Avatars.Count > 0;
        public bool Interactive = true;
        public float Fade { get; set; } = 1f;

        public UICASPreview(Vector2 size)
        {
            Camera = new BasicCamera(GameFacade.GraphicsDevice, new Vector3(10, 1, 0), new Vector3(0, 0, 0), new Vector3(0, 1, 0));
            Camera.NearPlane = 0.01f;
            Scene = new _3DTargetScene(GameFacade.GraphicsDevice, Camera, new Point(16, 16), (GlobalSettings.Default.AntiAlias > 0) ? 8 : 0);
            Scene.Initialize(GameFacade.Scenes);
            Listener = ListenForMouse(new Rectangle(0, 0, 1, 1), (type, state) =>
            {
                if (Interactive && type == UIMouseEventType.MouseDown) DragX = state.MouseState.X;
            });
            SetSize(size);
        }
        private FSO.Common.Rendering.Framework.IO.UIMouseEventRef Listener;

        public void SetSize(Vector2 size)
        {
            Size = size;
            var dpi = FSOEnvironment.DPIScaleFactor;
            Scene.SetSize(new Point(Math.Max(16, (int)(size.X * dpi)), Math.Max(16, (int)(size.Y * dpi))));
            Camera.AspectRatioMultiplier = 1;
            Camera.ProjectionDirty();
            //the whole area turns the Sim
            if (Listener != null) Listener.Region = Interactive ? new Rectangle(0, 0, (int)size.X, (int)size.Y) : Rectangle.Empty;
        }

        public void SetAvatars(IEnumerable<VMAvatar> avatars)
        {
            foreach (var a in Avatars) Scene.Remove(a.Avatar);
            Avatars = avatars.Where(x => x != null).ToList();
            foreach (var a in Avatars) Scene.Add(a.Avatar);
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            if (DragX != null)
            {
                if (state.MouseState.LeftButton != Microsoft.Xna.Framework.Input.ButtonState.Pressed) DragX = null;
                else
                {
                    var dx = state.MouseState.X - DragX.Value;
                    Rotation += dx / 160f;
                    DragX = state.MouseState.X;
                }
            }
            //facing us, swaying a little
            Sway += 0.012f * (60f / FSOEnvironment.RefreshRate);
        }

        public override void PreDraw(UISpriteBatch batch)
        {
            base.PreDraw(batch);
            if (!Visible || Avatars.Count == 0 || Fade <= 0) return;
            var count = Avatars.Count;
            if (Single)
            {
                //one Sim, full height
                Camera.Position = new Vector3(8.45f, 1.45f, 0);
                Camera.Target = new Vector3(4f, 1.39f, 0);
            }
            else
            {
                //the family in a row, further away the more they are; feet at the same place as one Sim
                var dist = 5.2f + Math.Max(0, count - 2) * 1.0f;
                var view = 0.828f * dist;
                Camera.Position = new Vector3(4f + dist, view * 0.38f + 0.06f, 0);
                Camera.Target = new Vector3(4f, view * 0.38f, 0);
            }
            for (int i = 0; i < count; i++)
            {
                var ava = Avatars[i].Avatar;
                var z = Single ? 0 : ((count - 1) / 2f - i) * 1.15f; //first on the left
                ava.Position = new Vector3(4f, 0, z);
                ava.RotationY = (float)Math.PI / 2 + Rotation + (float)Math.Sin(Sway + i * 1.3f) * (Single ? 0.22f : 0.3f);
                ava.Scale = Vector3.One * 0.5f;
                ava.AmbientLight = Vector4.One * 1.05f;
            }
            GameFacade.GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
            Scene.Draw(GameFacade.GraphicsDevice);
            GameFacade.GraphicsDevice.RasterizerState = RasterizerState.CullNone;
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible || Avatars.Count == 0 || Fade <= 0) return;
            var dpi = FSOEnvironment.DPIScaleFactor;
            DrawLocalTexture(batch, Scene.Target, null, Vector2.Zero, new Vector2(1 / dpi), Color.White * Fade);
        }

        public override void Removed()
        {
            base.Removed();
            SetAvatars(new VMAvatar[0]);
            Scene.Dispose();
        }
    }
}

namespace SimiOS.Client.UI.Panels.CAS
{
    /// <summary>"‹ Head ›": glass arrows on each side of the Sim, the part's name under them.</summary>
    public class UICASArrows : UIContainer
    {
        private UIMenuBubbleButton Prev, Next;
        private FSO.Client.UI.Controls.UILabel PrevLabel, NextLabel;
        private const int SIZE = 76;

        public UICASArrows(string caption, Action<int> onStep)
        {
            Prev = new UIMenuBubbleButton(false) { Caption = "‹", Width = SIZE };
            Prev.CaptionStyle.Size = 40;
            Prev.OnButtonClick += (b) => onStep(-1);
            Add(Prev);
            Next = new UIMenuBubbleButton(false) { Caption = "›", Width = SIZE };
            Next.CaptionStyle.Size = 40;
            Next.OnButtonClick += (b) => onStep(1);
            Add(Next);
            PrevLabel = Label(caption);
            NextLabel = Label(caption);
        }

        private FSO.Client.UI.Controls.UILabel Label(string caption)
        {
            var l = new FSO.Client.UI.Controls.UILabel();
            l.CaptionStyle = l.CaptionStyle.Clone();
            l.CaptionStyle.Size = 17;
            l.CaptionStyle.Color = new Color(200, 238, 245);
            l.CaptionStyle.Shadow = true;
            l.Caption = caption;
            l.Alignment = FSO.Client.UI.Framework.TextAlignment.Center | FSO.Client.UI.Framework.TextAlignment.Top;
            l.Size = new Vector2(SIZE + 60, 24);
            Add(l);
            return l;
        }

        public void Layout(float x, float width, float y)
        {
            var center = x + width / 2;
            Prev.Position = new Vector2(center - 200 - SIZE, y);
            Next.Position = new Vector2(center + 200, y);
            PrevLabel.Position = Prev.Position + new Vector2(-30, SIZE + 6);
            NextLabel.Position = Next.Position + new Vector2(-30, SIZE + 6);
        }
    }
}
