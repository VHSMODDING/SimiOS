using FSO.Client.UI.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FSO.Common.Rendering.Framework.Model;
using FSO.Client;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SimiOS.Client.UI.Controls
{
    public class UIElasticButton : UIButton
    {
        public UIElasticButton(Texture2D tex) : base (tex)
        {
            ImageStates = 1;

            if (ClickHandler != null)
            {
                ClickHandler.Region.Width = Texture.Width;
                ClickHandler.Region.Height = Texture.Height;
                ClickHandler.Region.X = Texture.Width / -2;
                ClickHandler.Region.Y = Texture.Height / -2;
            }
        }

        /// <summary>Resting size (the hover and press animations scale from it).</summary>
        public float BaseScale = 1f;
        /// <summary>How much this button grows on hover; dock buttons opt into a larger value.</summary>
        public float HoverMultiplier = 1.1f;
        public float PressMultiplier = 0.8f;
        /// <summary>Give neighbourhood buttons a circular, themed glass backing.</summary>
        public bool GlassBubble;
        private static Texture2D BubbleBack, BubbleShine;
        private static string BubbleTheme;

        private static float Soft(float edge0, float edge1, float value)
        {
            var t = MathHelper.Clamp((value - edge0) / (edge1 - edge0), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        // Render a glass sphere at Retina resolution. The broad curved reflection,
        // inner rim and lower caustic are separate from the foreground shine so that
        // they retain their shape even when an icon is drawn in the middle.
        private static void EnsureBubble(GraphicsDevice device)
        {
            var theme = UITheme.Current;
            if (BubbleBack != null && !BubbleBack.IsDisposed && BubbleTheme == theme.Id) return;
            BubbleBack?.Dispose();
            BubbleShine?.Dispose();
            const int S = 256;
            var back = new Color[S * S];
            var shine = new Color[S * S];
            var tint = Color.Lerp(new Color(221, 246, 255), theme.ButtonRim, 0.26f).ToVector3();
            var deep = Color.Lerp(new Color(83, 155, 189), theme.ButtonBottom, 0.36f).ToVector3();
            for (var y = 0; y < S; y++) for (var x = 0; x < S; x++)
            {
                float nx = (x + 0.5f - S / 2f) / 112f, ny = (y + 0.5f - S / 2f) / 112f;
                float r = (float)Math.Sqrt(nx * nx + ny * ny);
                float coverage = 1f - Soft(0.985f, 1.005f, r);
                float shadowR = (float)Math.Sqrt(nx * nx + (ny - 0.09f) * (ny - 0.09f));
                float shadow = (1f - Soft(0.92f, 1.14f, shadowR)) * (1f - coverage) * 0.30f;
                float rim = Soft(0.88f, 0.97f, r) * coverage;
                float inner = (1f - Soft(0.04f, 0.085f, Math.Abs(r - 0.84f))) * coverage;
                float lower = (float)Math.Exp(-((nx * nx) / 0.46f + ((ny - 0.75f) * (ny - 0.75f)) / 0.035f));
                float depth = Soft(-0.55f, 0.95f, ny) * 0.35f + rim * 0.30f;
                var rgb = Vector3.Lerp(tint, deep, MathHelper.Clamp(depth, 0f, 0.65f));
                rgb = Vector3.Lerp(rgb, Vector3.One, MathHelper.Clamp(inner * 0.28f + lower * 0.42f + rim * 0.28f, 0f, 0.8f));
                float alpha = coverage * 0.91f;
                var c = new Vector4(rgb * alpha, alpha);
                if (shadow > 0) c += new Vector4(0, 0, 0, shadow * (1f - alpha));
                back[y * S + x] = new Color(c);
                // Soft, curved upper reflection and a concentrated glint at the rim.
                float ellipse = (nx * nx) / 0.49f + ((ny + 0.48f) * (ny + 0.48f)) / 0.12f;
                float broad = (1f - Soft(0.65f, 1.1f, ellipse)) * 0.29f;
                float gx = nx + 0.48f, gy = ny + 0.68f;
                float glint = (float)Math.Exp(-(gx * gx / 0.018f + gy * gy / 0.008f)) * 0.65f;
                float a = MathHelper.Clamp((broad + glint) * coverage, 0f, 0.75f);
                shine[y * S + x] = Color.White * a;
            }
            BubbleBack = new Texture2D(device, S, S); BubbleBack.SetData(back);
            BubbleShine = new Texture2D(device, S, S); BubbleShine.SetData(shine);
            BubbleTheme = theme.Id;
        }

        /// <summary>Sets the logical scale and gives the full visual slot a generous mouse target.</summary>
        public void SetBaseScale(float scale)
        {
            BaseScale = ScaleX = ScaleY = scale;
            if (ClickHandler != null)
            {
                // Mouse coordinates are transformed back into this element's unscaled
                // texture space by UIElement. Supplying scaled dimensions here made the
                // actual hit area only 0.3 × 0.3 of the artwork on the Retina dock.
                // Expand to the complete 72px dock slot (at the 0.3 base scale).
                var width = Texture.Width + 48;
                var height = Texture.Height + 48;
                ClickHandler.Region.Width = width;
                ClickHandler.Region.Height = height;
                ClickHandler.Region.X = -width / 2;
                ClickHandler.Region.Y = -height / 2;
            }
        }

        private int LastState;
        private int DownTime = 5;
        public override void Update(UpdateState state)
        {
            base.Update(state);
            if (CurrentFrame != LastState)
            {
                if (CurrentFrame == 2)
                {
                    if (LastState == 1)
                    {
                        //elsatically snap back to normal scale (pressed)
                        ScaleX = ScaleY = PressMultiplier * BaseScale;
                        GameFacade.Screens.Tween.To(this, 0.75f, new Dictionary<string, float>() { { "ScaleX", 1.0f * BaseScale }, { "ScaleY", 1.0f * BaseScale } }, TweenElastic.EaseOut);
                    }
                    else
                    {
                        //hover (get slightly bigger)
                        GameFacade.Screens.Tween.To(this, 0.22f, new Dictionary<string, float>() { { "ScaleX", HoverMultiplier * BaseScale }, { "ScaleY", HoverMultiplier * BaseScale } }, TweenQuad.EaseOut);
                    }
                }
                else if (CurrentFrame == 0)
                {
                        //return to normal size
                        GameFacade.Screens.Tween.To(this, 0.3f, new Dictionary<string, float>() { { "ScaleX", 1.0f * BaseScale }, { "ScaleY", 1.0f * BaseScale } }, TweenQuad.EaseOut);
                } else if (CurrentFrame == 1)
                {
                    //down (get smaller)
                    DownTime = 0;
                    GameFacade.Screens.Tween.To(this, 0.16f, new Dictionary<string, float>() { { "ScaleX", PressMultiplier * BaseScale }, { "ScaleY", PressMultiplier * BaseScale } }, TweenQuad.EaseOut);
                } else
                {
                    ScaleX = ScaleY = BaseScale; //disabled
                }
                LastState = CurrentFrame;
            }
            if (CurrentFrame != 1 && DownTime < 5) DownTime++;
        }

        public override void Draw(UISpriteBatch SBatch)
        {
            if (!Visible) return;
            if (GlassBubble)
            {
                // The map uses the same understated theme-coloured buttons as
                // the main menu, with the icon sized independently of the backing.
                TSOLook.Button(this, SBatch, new Vector2(-116), new Vector2(232), false,
                    Hovered, IsDown && Hovered, Disabled, Opacity, cornerRadius: 116);
                DrawLocalTexture(SBatch, Texture, null, new Vector2(-Texture.Width * 0.34f, -Texture.Height * 0.34f), new Vector2(0.68f), Color.White * (Disabled ? 0.5f : 1f));
                return;
            }
            // DrawLocalTexture already multiplies by this element's ScaleX/ScaleY.
            // Passing the scale again would apply it twice (0.3 × 0.3 for Retina art).
            DrawLocalTexture(SBatch, Texture, null, new Vector2(Texture.Width, Texture.Height) / -2, Vector2.One, Color.White * (Disabled?0.5f:1f));
        }
    }
}
