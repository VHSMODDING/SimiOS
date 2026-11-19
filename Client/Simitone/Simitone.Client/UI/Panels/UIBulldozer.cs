using FSO.Client.UI.Panels.LotControls;
using FSO.Common.Rendering.Framework.Model;
using FSO.HIT;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using FSO.SimAntics.NetPlay.Model.Commands;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// SimiOS's bulldozer, as in the later Sims games: a click sells the object under the cursor,
    /// removes the wall nearest to the cursor, or else clears the floor tile.
    /// </summary>
    public class UIBulldozer : UICustomLotControl
    {
        private VM vm;
        private UILotControl Lot;

        public UIBulldozer(VM vm, UILotControl lot)
        {
            this.vm = vm;
            Lot = lot;
        }

        public override void MouseDown(UpdateState state) { }

        public override void MouseUp(UpdateState state)
        {
            //an object under the cursor: sell it
            var at = Lot.ToWorldPixels(state.MouseState.Position);
            var hovered = vm.GetObjectById(Lot.World.GetObjectIDAtScreenPos(at.X, at.Y, FSO.Client.GameFacade.GraphicsDevice));
            if (hovered != null && !(hovered is VMAvatar) && hovered.MultitileGroup != null)
            {
                var target = hovered.MultitileGroup.BaseObject ?? hovered;
                vm.SendCommand(new VMNetDeleteObjectCmd { ObjectID = target.ObjectID, CleanupAll = true });
                HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.MoneyBack);
                return;
            }
            //otherwise the wall nearest to the cursor, or the floor tile
            var world = Lot.World;
            var tile = world.EstTileAtPosWithScroll(Lot.ToWorldPixels(state.MouseState.Position).ToVector2());
            var level = world.State.Level;
            int tx = (int)Math.Floor(tile.X), ty = (int)Math.Floor(tile.Y);
            float fx = tile.X - tx, fy = tile.Y - ty;
            var toEdgeX = Math.Min(fx, 1 - fx); //distance to the tile's west/east edges
            var toEdgeY = Math.Min(fy, 1 - fy); //and to its north/south edges
            VMArchitectureCommand cmd;
            if (Math.Min(toEdgeX, toEdgeY) < 0.25f)
            {
                cmd = toEdgeY < toEdgeX
                    ? new VMArchitectureCommand { Type = VMArchitectureCommandType.WALL_DELETE, level = level, x = tx, y = (int)Math.Round(tile.Y), x2 = 1, y2 = 0 } //along x
                    : new VMArchitectureCommand { Type = VMArchitectureCommandType.WALL_DELETE, level = level, x = (int)Math.Round(tile.X), y = ty, x2 = 1, y2 = 2 }; //along y
            }
            else
            {
                cmd = new VMArchitectureCommand { Type = VMArchitectureCommandType.FLOOR_RECT, level = level, pattern = 0, style = 0, x = tx, y = ty, x2 = 0, y2 = 0 };
            }
            vm.SendCommand(new VMNetArchitectureCmd { Commands = new List<VMArchitectureCommand> { cmd } });
            HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.BuildDragToolPlace);
        }

        public override void Update(UpdateState state, bool scrolled) { }

        public override void Release() { }
    }
}

namespace Simitone.Client.UI.Panels
{
    /// <summary>The bulldozer's round button (between build mode and options), with its glyph.</summary>
    public class UIBulldozerButton : FSO.Client.UI.Framework.UIElement
    {
        public const int SIZE = 36;
        private Simitone.Client.UI.Screens.TS1GameScreen Game;
        private bool Hover;

        public bool Active => Game.LotControl?.CustomControl is UIBulldozer;

        public UIBulldozerButton(Simitone.Client.UI.Screens.TS1GameScreen game)
        {
            Game = game;
            Tooltip = Simitone.Client.Utils.Lang.T("Bulldozer : vendre les objets, abattre les murs, enlever les sols", "Bulldozer: sell objects, knock down walls, remove floors");
            ListenForMouse(new Rectangle(-SIZE / 2, -SIZE / 2, SIZE, SIZE), (type, state) =>
            {
                if (type == FSO.Common.Rendering.Framework.IO.UIMouseEventType.MouseOver) Hover = true;
                if (type == FSO.Common.Rendering.Framework.IO.UIMouseEventType.MouseOut) Hover = false;
                if (type == FSO.Common.Rendering.Framework.IO.UIMouseEventType.MouseUp) Toggle();
            });
        }

        private void Toggle()
        {
            var lot = Game.LotControl;
            if (lot == null || Game.vm == null) return;
            if (Active)
            {
                lot.CustomControl.Release();
                lot.CustomControl = null;
                return;
            }
            //buy mode (selling is done there), then the bulldozer
            Game.Frontend?.SwitchMode(UIMainPanelMode.BUY);
            FSO.Common.Utils.GameThread.NextUpdate((s) =>
            {
                lot.CustomControl?.Release();
                lot.CustomControl = new UIBulldozer(Game.vm, lot);
            });
        }

        public override void Draw(FSO.Client.UI.Framework.UISpriteBatch batch)
        {
            if (!Visible) return;
            var style = Simitone.Client.UI.Model.UIStyle.Current;
            var r = SIZE / 2;
            //the disc: white (accent while in use)
            Simitone.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(-r - 2), new Vector2(SIZE + 4), r + 2, new Color(10, 28, 60));
            var face = Active ? style.Accent : (Hover ? new Color(255, 255, 255) : new Color(225, 230, 240));
            Simitone.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(-r), new Vector2(SIZE), r, face);
            //the glyph: a small bulldozer (tracks, body, cab, blade)
            var ink = new Color(12, 34, 70);
            Simitone.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(-10, 3), new Vector2(17, 6), 3, ink);     //tracks
            Simitone.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(-9, -3), new Vector2(13, 7), 2, ink);    //body
            Simitone.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(-6, -9), new Vector2(7, 7), 2, ink);     //cab
            Simitone.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(8, -6), new Vector2(3, 14), 1, ink);     //blade
            Simitone.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(4, 0), new Vector2(5, 2), 1, ink);        //arm
        }
    }
}
