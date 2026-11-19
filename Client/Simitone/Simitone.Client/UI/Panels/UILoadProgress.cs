using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.Client;
using FSO.Content;
using FSO.Client.UI.Model;

namespace Simitone.Client.UI.Panels
{
    public class UILoadProgress : UIElement
    {
        public int[] Divisors = new int[]
        {
            237,
            328,
            398,
            456,
            507,
            556,
            609,
            680,
            731,
            781,
            832,
            920

            /*
            140,
            243,
            278,
            359,
            405,
            450,
            496,
            587,
            632,
            678,
            723,
            814,
            884
            */
        };

        public float OddTransition { get; set; }
        public float EvenTransition { get; set; }

        public float OverallPercent;

        private int ActiveElem;
        private bool CanFireNext = true;

        private Texture2D Back;
        private Texture2D Front;

        public UILoadProgress()
        {
            var ui = Content.Get().CustomUI;
            Back = ui.Get("load_bar_bg.png").Get(GameFacade.GraphicsDevice);
            Front = ui.Get("load_bar_content.png").Get(GameFacade.GraphicsDevice);
        }

        public override void Update(UpdateState state)
        {
            var targElem = (int)Math.Ceiling(OverallPercent * Divisors.Length);
            if (targElem > ActiveElem && CanFireNext)
            {
                //fire the next
                if (ActiveElem % 2 == 0)
                {
                    //firing an odd
                    OddTransition = 1f;
                    GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "OddTransition", 0f } }, TweenElastic.EaseOut);
                } else
                {
                    EvenTransition = 1f;
                    GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "EvenTransition", 0f } }, TweenElastic.EaseOut);
                }
                ActiveElem++;
                CanFireNext = false;
                GameThread.SetTimeout(() => { CanFireNext = true; }, 260);
            }
            base.Update(state);
        }

        /// <summary>
        /// SimiOS: the letters of "The SimiOS" fall one by one and bounce into place, wait, fade
        /// away and fall again, for as long as the game loads (in the 1012x128 box).
        /// </summary>
        public override void Draw(UISpriteBatch batch)
        {
            if (Style == null)
            {
                Style = TextStyle.DefaultTitle.Clone();
                Style.Size = 84;
                Style.Color = Color.White;
                Style.Shadow = false;
                Shade = Style.Clone();
                Shade.Color = new Color(30, 110, 200);
            }
            const string TEXT = "The SimiOS";
            const float STEP = 0.11f, FALL = 0.55f, HOLD = 1.1f, FADE = 0.35f;
            var cycle = STEP * TEXT.Length + FALL + HOLD + FADE;
            var t = (float)(DateTime.Now - Started).TotalSeconds % cycle;
            var fadeOut = MathHelper.Clamp((t - (cycle - FADE)) / FADE, 0, 1);
            //the letters' widths, centred in the box
            var widths = TEXT.Select(c => c == ' ' ? 30f : Style.MeasureString(c.ToString()).X + 2).ToArray();
            var x = (1012 - widths.Sum()) / 2;
            for (int i = 0; i < TEXT.Length; i++)
            {
                var c = TEXT[i];
                var local = MathHelper.Clamp((t - i * STEP) / FALL, 0, 1);
                if (c != ' ' && local > 0)
                {
                    //a fall with a bounce at the end
                    var y = -220 * (1 - Bounce(local));
                    var alpha = Math.Min(1, local * 3) * (1 - fadeOut) * Opacity;
                    var pos = new Vector2(x, 10 + y);
                    var old = Style.Color; var oldShade = Shade.Color;
                    Shade.Color = oldShade * alpha; Style.Color = old * alpha;
                    DrawLocalString(batch, c.ToString(), pos + new Vector2(5, 6), Shade);
                    DrawLocalString(batch, c.ToString(), pos, Style);
                    Style.Color = old; Shade.Color = oldShade;
                }
                x += widths[i];
            }
        }

        private static float Bounce(float t)
        {
            //ease-out bounce
            if (t < 1 / 2.75f) return 7.5625f * t * t;
            if (t < 2 / 2.75f) { t -= 1.5f / 2.75f; return 7.5625f * t * t + 0.75f; }
            if (t < 2.5f / 2.75f) { t -= 2.25f / 2.75f; return 7.5625f * t * t + 0.9375f; }
            t -= 2.625f / 2.75f; return 7.5625f * t * t + 0.984375f;
        }

        private TextStyle Style, Shade;
        private readonly DateTime Started = DateTime.Now;
    }
}
