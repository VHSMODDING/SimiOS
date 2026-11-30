using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.SimAntics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.Utils;

namespace SimiOS.Client.UI.Panels
{
    /// <summary>
    /// SimiOS's morning fog (VMSeasons.FogPercent): a pale veil over the lot, under the interface, lit like the
    /// outside (grey before dawn, white in the morning sun). It thickens and lifts slowly.
    /// </summary>
    public class UIFogOverlay : UIElement
    {
        private readonly System.Func<VM> GetVM;
        private Texture2D Px;
        private float Shown, Target;
        private int Check;

        public UIFogOverlay(System.Func<VM> vm)
        {
            GetVM = vm;
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            var vm = GetVM();
            if (vm == null || !vm.Ready) { Target = 0; }
            else if (++Check % 30 == 0) Target = WeatherSettings.Fog(GlobalSettings.Default, vm) / 100f;
            Shown += (Target - Shown) * 0.02f;
            if (System.Math.Abs(Target - Shown) < 0.002f) Shown = Target;
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible || Shown < 0.01f) return;
            var vm = GetVM();
            var screen = UIScreen.Current;
            if (vm?.Context?.Blueprint == null || screen == null) return;
            if (Px == null) Px = TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);
            var light = vm.Context.Blueprint.OutsideColor.ToVector3();
            //(only the brightness of the light: a cool grey mist, even under an orange dawn)
            var lum = System.Math.Clamp((light.X + light.Y + light.Z) / 3f * 1.25f, 0.4f, 1f);
            var colour = new Color(new Vector3(0.80f, 0.85f, 0.92f) * lum);
            DrawLocalTexture(batch, Px, null, Vector2.Zero, new Vector2(screen.ScreenWidth, screen.ScreenHeight), colour * (Shown * 0.6f));
        }
    }
}
