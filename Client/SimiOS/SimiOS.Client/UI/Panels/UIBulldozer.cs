using FSO.Client.UI.Panels.LotControls;
using FSO.Common.Rendering.Framework.Model;
using FSO.HIT;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using FSO.SimAntics.NetPlay.Model.Commands;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace SimiOS.Client.UI.Panels
{
    /// <summary>
    /// SimiOS's bulldozer, as in the later Sims games: a click sells the object under the cursor,
    /// removes the wall nearest to the cursor, or else clears the floor tile. Click and drag clears a whole
    /// area: every object in it is sold, its walls knocked down and its floors removed.
    /// </summary>
    public class UIBulldozer : UICustomLotControl
    {
        private VM vm;
        private UILotControl Lot;

        /// <summary>What a click would remove now (shown next to the cursor).</summary>
        public static string Preview;
        private VMEntity TargetObject;
        private VMArchitectureCommand? TargetCommand;

        public UIBulldozer(VM vm, UILotControl lot)
        {
            this.vm = vm;
            Lot = lot;
        }

        /// <summary>
        /// What is under the cursor: an object, else the frontmost wall drawn there (walls stand up
        /// from their base, so the point is slid down by up to a wall's height until it reaches the
        /// base of an existing wall), else the floor tile.
        /// </summary>
        private void Find(Point mouse)
        {
            TargetObject = null;
            TargetCommand = null;
            Preview = null;
            var world = Lot.World;
            var at = Lot.ToWorldPixels(mouse);
            var hovered = vm.GetObjectById(world.GetObjectIDAtScreenPos(at.X, at.Y, FSO.Client.GameFacade.GraphicsDevice));
            if (hovered != null && !(hovered is VMAvatar) && hovered.MultitileGroup != null)
            {
                TargetObject = hovered.MultitileGroup.BaseObject ?? hovered;
                var price = TargetObject.MultitileGroup.Price;
                Preview = SimiOS.Client.Utils.Lang.T("Vendre : ", "Sell: ") + TargetObject.ToString() + (price > 0 ? " (§" + price + ")" : "");
                return;
            }
            var level = world.State.Level;
            var arch = vm.Context.Architecture;
            var tileH = world.State.WorldSpace.TilePxHeight;
            var maxDrop = (int)(tileH * 3.2f);
            for (int drop = maxDrop; drop >= 0; drop -= 2)
            {
                var tile = world.EstTileAtPosWithScroll(new Vector2(at.X, at.Y + drop));
                int tx = (int)Math.Floor(tile.X), ty = (int)Math.Floor(tile.Y);
                if (tx < 0 || ty < 0 || tx >= arch.Width || ty >= arch.Height) continue;
                int rx = (int)Math.Round(tile.X), ry = (int)Math.Round(tile.Y);
                //the north edge of a row (along x), or the west edge of a column (along y)
                if (Math.Abs(tile.Y - ry) < 0.18f && ry < arch.Height && (arch.GetWall((short)tx, (short)ry, level).Segments & FSO.LotView.Model.WallSegments.TopRight) > 0)
                {
                    TargetCommand = new VMArchitectureCommand { Type = VMArchitectureCommandType.WALL_DELETE, level = level, x = tx, y = ry, x2 = 1, y2 = 0 };
                    break;
                }
                if (Math.Abs(tile.X - rx) < 0.18f && rx < arch.Width && (arch.GetWall((short)rx, (short)ty, level).Segments & FSO.LotView.Model.WallSegments.TopLeft) > 0)
                {
                    TargetCommand = new VMArchitectureCommand { Type = VMArchitectureCommandType.WALL_DELETE, level = level, x = rx, y = ty, x2 = 1, y2 = 2 };
                    break;
                }
            }
            if (TargetCommand != null) { Preview = SimiOS.Client.Utils.Lang.T("Abattre ce mur", "Knock down this wall"); return; }
            var floorTile = world.EstTileAtPosWithScroll(new Vector2(at.X, at.Y));
            int fx = (int)Math.Floor(floorTile.X), fy = (int)Math.Floor(floorTile.Y);
            if (fx < 0 || fy < 0 || fx >= arch.Width || fy >= arch.Height) return;
            if (arch.GetFloor((short)fx, (short)fy, level).Pattern == 0) return; //nothing there
            TargetCommand = new VMArchitectureCommand { Type = VMArchitectureCommandType.FLOOR_RECT, level = level, pattern = 0, style = 0, x = fx, y = fy, x2 = 0, y2 = 0 };
            Preview = SimiOS.Client.Utils.Lang.T("Enlever ce sol", "Remove this floor");
        }

        /// <summary>Test mode: finds a wall on screen and knocks it down; returns what happened.</summary>
        public string TestKnockDownWall()
        {
            var size = FSO.Common.Utils.PPXDepthEngine.GetWidthHeight();
            for (int y = size.Y / 4; y < size.Y * 3 / 4; y += 12)
                for (int x = size.X / 4; x < size.X * 3 / 4; x += 12)
                {
                    Find(new Point(x, y));
                    if (TargetCommand?.Type != VMArchitectureCommandType.WALL_DELETE) continue;
                    var c = TargetCommand.Value;
                    var arch = vm.Context.Architecture;
                    var flag = c.y2 == 0 ? FSO.LotView.Model.WallSegments.TopRight : FSO.LotView.Model.WallSegments.TopLeft;
                    var before = (arch.GetWall((short)c.x, (short)c.y, c.level).Segments & flag) > 0;
                    vm.SendCommand(new VMNetArchitectureCmd { Commands = new List<VMArchitectureCommand> { c } });
                    return "wall at (" + c.x + "," + c.y + ") dir " + c.y2 + " from screen (" + x + "," + y + "), there before=" + before;
                }
            return "no wall found on screen";
        }

        //dragging out an area
        private Point? DragFrom;
        private Point DragFromTile;
        private bool Dragging;
        private Rectangle Area; //tiles, both ends included: X..X+Width, Y..Y+Height

        private Point TileAt(Point mouse)
        {
            var at = Lot.ToWorldPixels(mouse);
            var tile = Lot.World.EstTileAtPosWithScroll(new Vector2(at.X, at.Y));
            var arch = vm.Context.Architecture;
            return new Point(Math.Clamp((int)Math.Floor(tile.X), 0, arch.Width - 1), Math.Clamp((int)Math.Floor(tile.Y), 0, arch.Height - 1));
        }

        /// <summary>The area between the press and the cursor, in tiles: X..X+Width and Y..Y+Height, both included.</summary>
        private void UpdateArea(Point mouse)
        {
            var b = TileAt(mouse);
            Area = new Rectangle(Math.Min(DragFromTile.X, b.X), Math.Min(DragFromTile.Y, b.Y), Math.Abs(b.X - DragFromTile.X), Math.Abs(b.Y - DragFromTile.Y));
        }

        private List<VMEntity> ObjectsIn(Rectangle area)
        {
            var level = Lot.World.State.Level;
            var found = new List<VMEntity>();
            foreach (var e in vm.Entities)
            {
                if (e is VMAvatar || e.MultitileGroup == null || e.Position.Level != level) continue;
                if (e.Position == FSO.LotView.Model.LotTilePos.OUT_OF_WORLD) continue;
                int tx = e.Position.TileX, ty = e.Position.TileY;
                if (tx < area.X || ty < area.Y || tx > area.X + area.Width || ty > area.Y + area.Height) continue;
                var baseObj = e.MultitileGroup.BaseObject ?? e;
                if (!found.Contains(baseObj) && !(baseObj.Container != null)) found.Add(baseObj);
            }
            return found;
        }

        /// <summary>The walls along the area's rows and columns, its edges included (as wall-erasing lines).</summary>
        private List<VMArchitectureCommand> WallsIn(Rectangle area, out int count)
        {
            var level = Lot.World.State.Level;
            var arch = vm.Context.Architecture;
            var cmds = new List<VMArchitectureCommand>();
            count = 0;
            for (int y = area.Y; y <= Math.Min(arch.Height - 1, area.Y + area.Height + 1); y++)
            {
                int n = 0;
                for (int x = area.X; x <= area.X + area.Width; x++)
                    if ((arch.GetWall((short)x, (short)y, level).Segments & FSO.LotView.Model.WallSegments.TopRight) > 0) n++;
                if (n == 0) continue;
                count += n;
                cmds.Add(new VMArchitectureCommand { Type = VMArchitectureCommandType.WALL_DELETE, level = level, x = area.X, y = y, x2 = area.Width + 1, y2 = 0 });
            }
            for (int x = area.X; x <= Math.Min(arch.Width - 1, area.X + area.Width + 1); x++)
            {
                int n = 0;
                for (int y = area.Y; y <= area.Y + area.Height; y++)
                    if ((arch.GetWall((short)x, (short)y, level).Segments & FSO.LotView.Model.WallSegments.TopLeft) > 0) n++;
                if (n == 0) continue;
                count += n;
                cmds.Add(new VMArchitectureCommand { Type = VMArchitectureCommandType.WALL_DELETE, level = level, x = x, y = area.Y, x2 = area.Height + 1, y2 = 2 });
            }
            return cmds;
        }

        private int FloorsIn(Rectangle area)
        {
            var level = Lot.World.State.Level;
            var arch = vm.Context.Architecture;
            int n = 0;
            for (int y = area.Y; y <= area.Y + area.Height; y++)
                for (int x = area.X; x <= area.X + area.Width; x++)
                    if (arch.GetFloor((short)x, (short)y, level).Pattern != 0) n++;
            return n;
        }

        /// <summary>The area kept inside the lot (the edge row and column stay out: walls are read one tile beyond).</summary>
        private Rectangle Clamp(Rectangle area)
        {
            var arch = vm.Context.Architecture;
            int x0 = Math.Clamp(area.X, 0, arch.Width - 2), y0 = Math.Clamp(area.Y, 0, arch.Height - 2);
            int x1 = Math.Clamp(area.X + area.Width, x0, arch.Width - 2), y1 = Math.Clamp(area.Y + area.Height, y0, arch.Height - 2);
            return new Rectangle(x0, y0, x1 - x0, y1 - y0);
        }

        /// <summary>Clears an area (tiles, both ends included): its objects sold, then its walls and floors removed.</summary>
        public string ClearArea(Rectangle area)
        {
            area = Clamp(area);
            var objects = ObjectsIn(area);
            foreach (var obj in objects)
                vm.SendCommand(new VMNetDeleteObjectCmd { ObjectID = obj.ObjectID, CleanupAll = true });
            var level = Lot.World.State.Level;
            var arch = WallsIn(area, out var walls);
            var floors = FloorsIn(area);
            if (floors > 0)
                arch.Add(new VMArchitectureCommand { Type = VMArchitectureCommandType.FLOOR_RECT, level = level, pattern = 0, style = 0, x = area.X, y = area.Y, x2 = area.Width, y2 = area.Height });
            if (arch.Count > 0) vm.SendCommand(new VMNetArchitectureCmd { Commands = arch });
            if (objects.Count > 0) HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.MoneyBack);
            if (arch.Count > 0) HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.BuildDragToolPlace);
            return objects.Count + " objects, " + walls + " walls, " + floors + " floors";
        }

        /// <summary>Test mode: what an area holds now.</summary>
        public string TestCount(Rectangle area)
        {
            area = Clamp(area);
            WallsIn(area, out var walls);
            return ObjectsIn(area).Count + " objects, " + walls + " walls, " + FloorsIn(area) + " floors";
        }

        public override void MouseDown(UpdateState state)
        {
            DragFrom = state.MouseState.Position;
            DragFromTile = TileAt(state.MouseState.Position);
            Dragging = false;
        }

        public override void MouseUp(UpdateState state)
        {
            var wasDragging = Dragging;
            DragFrom = null;
            Dragging = false;
            if (wasDragging)
            {
                UpdateArea(state.MouseState.Position);
                ClearArea(Area);
                return;
            }
            Find(state.MouseState.Position);
            if (TargetObject != null)
            {
                vm.SendCommand(new VMNetDeleteObjectCmd { ObjectID = TargetObject.ObjectID, CleanupAll = true });
                HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.MoneyBack);
            }
            else if (TargetCommand != null)
            {
                vm.SendCommand(new VMNetArchitectureCmd { Commands = new List<VMArchitectureCommand> { TargetCommand.Value } });
                HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.BuildDragToolPlace);
            }
        }

        public override void Update(UpdateState state, bool scrolled)
        {
            //a press that moves becomes an area
            if (DragFrom != null && state.MouseState.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed)
            {
                var d = state.MouseState.Position - DragFrom.Value;
                if (!Dragging && d.X * d.X + d.Y * d.Y > 100) Dragging = true;
                if (Dragging)
                {
                    UpdateArea(state.MouseState.Position);
                    Area = Clamp(Area);
                    var objects = ObjectsIn(Area).Count;
                    WallsIn(Area, out var walls);
                    var floors = FloorsIn(Area);
                    Preview = SimiOS.Client.Utils.Lang.T("Zone " + (Area.Width + 1) + "×" + (Area.Height + 1) + " : ", "Area " + (Area.Width + 1) + "×" + (Area.Height + 1) + ": ")
                        + Lang(objects, "objet", "object") + ", " + Lang(walls, "mur", "wall") + ", " + Lang(floors, "sol", "floor")
                        + SimiOS.Client.Utils.Lang.T(" (relâcher pour supprimer)", " (release to remove)");
                    SimiOS.Client.Utils.SimiOSCursors.SetBulldozerCursor();
                    return;
                }
            }
            Find(state.MouseState.Position);
            SimiOS.Client.Utils.SimiOSCursors.SetBulldozerCursor();
        }

        private static string Lang(int n, string fr, string en) =>
            SimiOS.Client.Utils.Lang.T(n + " " + fr + (n > 1 ? "s" : ""), n + " " + en + (n == 1 ? "" : "s"));

        public override void Release()
        {
            Preview = null;
            Microsoft.Xna.Framework.Input.Mouse.SetCursor(Microsoft.Xna.Framework.Input.MouseCursor.Arrow);
        }
    }
}

namespace SimiOS.Client.UI.Panels
{
    /// <summary>The bulldozer's round button (between build mode and options), with its glyph.</summary>
    public class UIBulldozerButton : FSO.Client.UI.Framework.UIElement
    {
        public const int SIZE = 36;
        private SimiOS.Client.UI.Screens.TS1GameScreen Game;
        private bool Hover;

        public bool Active => Game.LotControl?.CustomControl is UIBulldozer;

        public UIBulldozerButton(SimiOS.Client.UI.Screens.TS1GameScreen game)
        {
            Game = game;
            Tooltip = SimiOS.Client.Utils.Lang.T("Bulldozer : vendre les objets, abattre les murs, enlever les sols (cliquer-glisser pour toute une zone)", "Bulldozer: sell objects, knock down walls, remove floors (click and drag for a whole area)");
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

        private Vector2 Mouse;
        private FSO.Client.UI.Framework.TextStyle LabelStyle;

        public override void Update(FSO.Common.Rendering.Framework.Model.UpdateState state)
        {
            base.Update(state);
            Mouse = state.MouseState.Position.ToVector2();
        }

        public override void Draw(FSO.Client.UI.Framework.UISpriteBatch batch)
        {
            if (!Visible) return;
            //what a click would remove, next to the cursor
            if (Active && !string.IsNullOrEmpty(UIBulldozer.Preview))
            {
                if (LabelStyle == null)
                {
                    LabelStyle = FSO.Client.UI.Framework.TextStyle.DefaultLabel.Clone();
                    LabelStyle.Size = 14;
                    LabelStyle.Color = Color.White;
                }
                var local = GlobalPoint(Mouse) + new Vector2(24, 18);
                var text = UIBulldozer.Preview;
                var size = LabelStyle.MeasureString(text);
                SimiOS.Client.UI.Controls.UIRounded.Draw(this, batch, local, size + new Vector2(20, 10), 10, SimiOS.Client.UI.Model.UIStyle.Current.Bg);
                DrawLocalString(batch, text, local + new Vector2(10, 5), LabelStyle);
            }
            var style = SimiOS.Client.UI.Model.UIStyle.Current;
            var r = SIZE / 2;
            //the disc: white (accent while in use)
            SimiOS.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(-r - 2), new Vector2(SIZE + 4), r + 2, SimiOS.Client.UI.Model.UIStyle.Current.Bg);
            var face = Active ? style.Accent : (Hover ? new Color(255, 255, 255) : new Color(225, 230, 240));
            SimiOS.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(-r), new Vector2(SIZE), r, face);
            //the glyph: a small bulldozer (tracks, body, cab, blade)
            var ink = new Color(12, 34, 70);
            SimiOS.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(-10, 3), new Vector2(17, 6), 3, ink);     //tracks
            SimiOS.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(-9, -3), new Vector2(13, 7), 2, ink);    //body
            SimiOS.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(-6, -9), new Vector2(7, 7), 2, ink);     //cab
            SimiOS.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(8, -6), new Vector2(3, 14), 1, ink);     //blade
            SimiOS.Client.UI.Controls.UIRounded.Draw(this, batch, new Vector2(4, 0), new Vector2(5, 2), 1, ink);        //arm
        }
    }
}
