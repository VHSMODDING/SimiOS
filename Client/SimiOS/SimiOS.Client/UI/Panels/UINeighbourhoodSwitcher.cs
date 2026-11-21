using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Content;
using SimiOS.Client.UI.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SimiOS.Client.UI.Panels
{
    public class UINeighbourhoodSwitcher : UIContainer
    {
        public List<UIElasticButton> LeftBtns = new List<UIElasticButton>();
        public List<UIElasticButton> RightBtns = new List<UIElasticButton>();
        private UINeighborhoodSelectionPanel Panel;
        private ushort Mode;
        public bool MoveInMode;

        public UINeighbourhoodSwitcher(UINeighborhoodSelectionPanel panel, ushort mode, bool moveIn)
        {
            Panel = panel;
            SetMode(mode, moveIn);
        }

        public void SetMode(ushort mode, bool moveIn)
        {
            MoveInMode = moveIn;
            foreach (var btn in LeftBtns) Remove(btn);
            foreach (var btn in RightBtns) Remove(btn);
            LeftBtns.Clear(); RightBtns.Clear();

            AddBtn(LeftBtns, "ngbh_cas.png", (btn) =>
            {
                var transition = new UITransDialog("cas", () =>
                {
                    GameController.EnterCAS();
                });
            });
            AddBtn(LeftBtns, "ngbh_opt.png", (btn) => UIScreen.GlobalShowDialog(new UISettingsDialog(), true));
            if (mode != 4) AddBtn(LeftBtns, "ngbh_home.png", (btn) => PopMode(4)); //(back to the home neighbourhood: the game's neighbourhood icon)

            if (mode != 2 && !moveIn) AddBtn(RightBtns, "ngbh_downt.png", (btn) => PopMode(2));
            if (mode != 3 && !moveIn) AddBtn(RightBtns, "ngbh_vacat.png", (btn) => PopMode(3));
            if (mode != 5 && !moveIn) AddBtn(RightBtns, "ngbh_studio.png", (btn) => PopMode(5));
            if (mode != 7) AddBtn(RightBtns, "ngbh_magic.png", (btn) => PopMode(7));
            Mode = mode;

            LayBtns();
        }

        public void PopMode(ushort mode)
        {
            Panel.PopulateScreen(mode);
            SetMode(mode, MoveInMode);
        }

        //SimiOS: every button in a dock hanging from the top of the screen
        private const float BTN_SCALE = 0.6f, STEP = 72, GROUP_GAP = 26, PAD = 22, BTN_Y = 50;
        private Microsoft.Xna.Framework.Vector2 DockPos, DockSize;
        private float SeparatorX;

        private void LayBtns()
        {
            var all = LeftBtns.Concat(RightBtns).ToList();
            var gap = (LeftBtns.Count > 0 && RightBtns.Count > 0) ? GROUP_GAP : 0;
            var width = all.Count * STEP + gap + PAD * 2 - (STEP - 96 * BTN_SCALE);
            var x = (UIScreen.Current.ScreenWidth - width) / 2 + PAD + 48 * BTN_SCALE;
            DockPos = new Microsoft.Xna.Framework.Vector2((UIScreen.Current.ScreenWidth - width) / 2, -40);
            DockSize = new Microsoft.Xna.Framework.Vector2(width, 40 + BTN_Y + 48 * BTN_SCALE + 16);
            foreach (var btn in all)
            {
                btn.BaseScale = btn.ScaleX = btn.ScaleY = BTN_SCALE;
                btn.Position = new Microsoft.Xna.Framework.Vector2(x, BTN_Y);
                x += STEP;
                if (btn == LeftBtns.LastOrDefault() && gap > 0)
                {
                    SeparatorX = x - STEP / 2 + gap / 2 - 1;
                    x += gap;
                }
            }
            if (gap == 0) SeparatorX = -1;
        }

        public override void GameResized()
        {
            base.GameResized();
            LayBtns();
        }

        public override void Draw(FSO.Client.UI.Framework.UISpriteBatch batch)
        {
            if (!Visible) return;
            UIRounded.DrawPanel(this, batch, DockPos, DockSize, 34,
                SimiOS.Client.UI.Controls.UITheme.Current.PanelTop * 0.94f, SimiOS.Client.UI.Controls.UITheme.Current.PanelBottom * 0.96f, //the interface theme
                Microsoft.Xna.Framework.Color.White * 0.14f, 0.05f, 0.40f);
            if (SeparatorX > 0)
                UIRounded.Draw(this, batch, new Microsoft.Xna.Framework.Vector2(SeparatorX, BTN_Y - 26), new Microsoft.Xna.Framework.Vector2(2, 52), 1, Microsoft.Xna.Framework.Color.White * 0.22f);
            base.Draw(batch);
        }

        private UIElasticButton AddBtn(List<UIElasticButton> targ, string imgname, ButtonClickDelegate onClick)
        {
            var ui = Content.Get().CustomUI;
            var tex = ui.Get(imgname)?.Get(GameFacade.GraphicsDevice);
            if (tex == null) { System.Console.WriteLine("neighbourhood dock: no " + imgname); return null; } //(a missing icon: no button, no crash)
            var btn = new UIElasticButton(SimiOS.Client.UI.Controls.UITheme.Tint(tex, imgname)); //(in the theme colour)
            btn.OnButtonClick += onClick;
            targ.Add(btn);
            Add(btn);
            return btn;
        }
    }
}
