using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using Simitone.Client.Utils;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// "Create a World", from the start menu: a new land from a random seed (as many times as
    /// wanted), roads drawn with the mouse, lots placed on the land, a 3D preview, then the world
    /// becomes a new game.
    /// </summary>
    public class UIWorldEditor : UIContainer
    {
        public enum Tool { Road, Lot, Erase }

        public event Action OnBack;
        public event Action<WorldMap> OnCreate;
        public WorldMap World;
        public Tool Current = Tool.Road;
        public static UIWorldEditor Instance;

        private UIWorldCanvas Canvas;
        private UIMenuCard Card;
        private UILabel Title, CountLabel, HintLabel, NameLabel;
        private UITextBox NameBox;
        private UIMenuBubbleButton NewMap, WaterDown, WaterUp, RoadBtn, LotBtn, EraseBtn, PreviewBtn, CreateBtn, BackBtn;
        private readonly Random Rand = new Random();

        public UIWorldEditor()
        {
            Instance = this;
            World = WorldMap.New(Rand.Next(1, 999999));
            Canvas = new UIWorldCanvas(this);
            Add(Canvas);
            Card = new UIMenuCard();
            Add(Card);
            Title = Label(34, Color.White);
            Title.Caption = Lang.T("Créer un monde", "Create a World");
            NameLabel = Label(17, UIStyle.Current.Accent);
            NameLabel.Caption = Lang.T("Nom du monde", "World name");
            NameBox = new UITextBox();
            var bg = new Texture2D(GameFacade.GraphicsDevice, 1, 1);
            bg.SetData(new[] { Color.White * 0.12f });
            NameBox.SetBackgroundTexture(bg, 0, 0, 0, 0);
            NameBox.TextMargin = new Rectangle(12, 8, 12, 8);
            NameBox.MaxChars = 28;
            NameBox.TextStyle = NameBox.TextStyle.Clone();
            NameBox.TextStyle.Size = 22;
            NameBox.TextStyle.Color = Color.White;
            NameBox.CurrentText = Lang.T("Mon monde", "My world");
            Add(NameBox);

            NewMap = Button(Lang.T("Nouvelle carte", "New map"), false, () => { var keep = World.WaterLevel; World = WorldMap.New(Rand.Next(1, 999999)); World.WaterLevel = keep; World.Classify(); Changed(); });
            WaterDown = Button(Lang.T("Eau -", "Water -"), false, () => SetWater(-0.03f));
            WaterUp = Button(Lang.T("Eau +", "Water +"), false, () => SetWater(0.03f));
            RoadBtn = Button(Lang.T("Routes", "Roads"), false, () => SetTool(Tool.Road));
            LotBtn = Button(Lang.T("Terrains", "Lots"), false, () => SetTool(Tool.Lot));
            EraseBtn = Button(Lang.T("Gomme", "Eraser"), false, () => SetTool(Tool.Erase));
            PreviewBtn = Button(Lang.T("Aperçu 3D", "3D preview"), false, () => { Canvas.Preview = !Canvas.Preview; PreviewBtn.Selected = Canvas.Preview; });
            CreateBtn = Button(Lang.T("Créer le monde", "Create the world"), true, Create);
            BackBtn = Button(Lang.T("Retour", "Back"), false, () => OnBack?.Invoke());
            CountLabel = Label(18, Color.White);
            HintLabel = Label(15, new Color(200, 225, 235));
            HintLabel.Wrapped = true;
            SetTool(Tool.Road);
            Changed();
        }

        private UILabel Label(int size, Color color)
        {
            var l = new UILabel();
            l.CaptionStyle = l.CaptionStyle.Clone();
            l.CaptionStyle.Size = size;
            l.CaptionStyle.Color = color;
            l.CaptionStyle.Shadow = true;
            l.Alignment = TextAlignment.Left | TextAlignment.Top;
            Add(l);
            return l;
        }

        private UIMenuBubbleButton Button(string caption, bool primary, Action click)
        {
            var b = new UIMenuBubbleButton(primary) { Caption = caption, Width = 200 };
            b.CaptionStyle.Size = 22;
            b.OnButtonClick += (x) => click();
            Add(b);
            return b;
        }

        private void SetWater(float delta)
        {
            World.WaterLevel = MathHelper.Clamp(World.WaterLevel + delta, 0.2f, 0.55f);
            World.Classify();
            //lots now under water go away
            World.Lots.RemoveAll(l => !World.IsLand(l.X, l.Y));
            Changed();
        }

        private void SetTool(Tool tool)
        {
            Current = tool;
            RoadBtn.Selected = tool == Tool.Road;
            LotBtn.Selected = tool == Tool.Lot;
            EraseBtn.Selected = tool == Tool.Erase;
            HintLabel.Caption = tool == Tool.Road ? Lang.T("Maintenez le clic et glissez pour tracer les routes.", "Click and drag to draw roads.")
                : tool == Tool.Lot ? Lang.T("Cliquez sur la terre pour poser un terrain (les maisons du jeu s'y installent).", "Click on land to place a lot (the game's houses go there).")
                : Lang.T("Glissez pour effacer routes et terrains.", "Drag to erase roads and lots.");
            Canvas.Preview = false;
            PreviewBtn.Selected = false;
        }

        public void Changed()
        {
            Canvas.Dirty = true;
            var max = WorldMap.AvailableHouses().Count;
            CountLabel.Caption = Lang.T("Terrains : ", "Lots: ") + World.Lots.Count + " / " + max;
            CreateBtn.Disabled = World.Lots.Count == 0;
        }

        public void Create()
        {
            if (World.Lots.Count == 0) return;
            World.Name = string.IsNullOrWhiteSpace(NameBox.CurrentText) ? Lang.T("Mon monde", "My world") : NameBox.CurrentText.Trim();
            OnCreate?.Invoke(World);
        }

        /// <summary>Test mode: a road cross through the middle and lots along it.</summary>
        public void TestFill()
        {
            var w = World; var n = WorldMap.SIZE;
            for (int i = 10; i < n - 10; i++)
                for (int t = 0; t < 2; t++)
                {
                    if (w.IsLand(i, n / 2 + t)) w.Road[(n / 2 + t) * n + i] = true;
                    if (w.IsLand(n / 2 + t, i)) w.Road[i * n + n / 2 + t] = true;
                }
            for (int y = 8; y < n - 8; y += 2)
                for (int x = 8; x < n - 8; x += 2)
                {
                    var nearRoad = y == n / 2 - 6 || y == n / 2 + 8 || x == n / 2 - 6 || x == n / 2 + 8;
                    if (!nearRoad || !w.CanPlaceLot(x, y)) continue;
                    var house = w.NextHouse();
                    if (house <= 0) break;
                    w.Lots.Add(new WorldMap.Lot { House = house, X = x, Y = y });
                }
            Changed();
        }

        public void TogglePreview() { Canvas.Preview = !Canvas.Preview; PreviewBtn.Selected = Canvas.Preview; }

        public void Layout(int w, int h)
        {
            const int CARD_W = 470;
            var side = Math.Min(h - 80, w - CARD_W - 120);
            Canvas.Position = new Vector2(40, (h - side) / 2);
            Canvas.SetSize(side);
            var cx = 40 + side + 40;
            Card.Position = new Vector2(cx, (h - side) / 2);
            Card.Size = new Vector2(CARD_W, side);
            var x = cx + 30; var y = Card.Position.Y + 26;
            Title.Position = new Vector2(x, y); y += 70;
            NameLabel.Position = new Vector2(x, y); y += 26;
            NameBox.Position = new Vector2(x, y); NameBox.SetSize(CARD_W - 60, 44); y += 62;
            Row(new[] { NewMap }, x, y, CARD_W - 60); y += 88;
            Row(new[] { WaterDown, WaterUp }, x, y, CARD_W - 60); y += 88;
            Row(new[] { RoadBtn, LotBtn, EraseBtn }, x, y, CARD_W - 60); y += 88;
            HintLabel.Position = new Vector2(x, y); HintLabel.Size = new Vector2(CARD_W - 60, 50); y += 56;
            CountLabel.Position = new Vector2(x, y); y += 40;
            var bottom = Card.Position.Y + side - 26 - 76;
            Row(new[] { PreviewBtn }, x, Math.Max(y, bottom - 176), CARD_W - 60);
            Row(new[] { CreateBtn }, x, Math.Max(y + 88, bottom - 88), CARD_W - 60);
            Row(new[] { BackBtn }, x, Math.Max(y + 176, bottom), CARD_W - 60);
        }

        private void Row(UIMenuBubbleButton[] buttons, float x, float y, float width)
        {
            var gap = 12f;
            var bw = (width - gap * (buttons.Length - 1)) / buttons.Length;
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i].Width = (int)bw;
                buttons[i].Position = new Vector2(x + i * (bw + gap), y);
            }
        }
    }

    /// <summary>The map being made: seen from above (to draw on) or as the neighbourhood will look.</summary>
    public class UIWorldCanvas : UIElement
    {
        private UIWorldEditor Editor;
        private Texture2D Top;
        private Texture2D Preview3D;
        public bool Dirty = true;
        private bool _Preview;
        public bool Preview { get => _Preview; set { _Preview = value; Dirty = true; } }
        private float Side = 600;
        private bool Painting;
        private Point? Last;
        private UIMouseEventRef Mouse;

        public UIWorldCanvas(UIWorldEditor editor)
        {
            Editor = editor;
            Mouse = ListenForMouse(new Rectangle(0, 0, 600, 600), (type, state) =>
            {
                if (Preview) return;
                if (type == UIMouseEventType.MouseDown) { Painting = true; Last = null; Paint(state); }
            });
        }

        public void SetSize(float side)
        {
            Side = side;
            Mouse.Region = new Rectangle(0, 0, (int)side, (int)side);
        }

        private Point? Cell(UpdateState state)
        {
            var p = GlobalPoint(state.MouseState.Position.ToVector2());
            var x = (int)(p.X / Side * WorldMap.SIZE); var y = (int)(p.Y / Side * WorldMap.SIZE);
            if (x < 0 || y < 0 || x >= WorldMap.SIZE || y >= WorldMap.SIZE) return null;
            return new Point(x, y);
        }

        private void Paint(UpdateState state)
        {
            var cell = Cell(state);
            if (cell == null) return;
            var w = Editor.World;
            switch (Editor.Current)
            {
                case UIWorldEditor.Tool.Lot:
                    if (Last != null) return; //one lot per click
                    Last = cell;
                    if (w.CanPlaceLot(cell.Value.X, cell.Value.Y))
                    {
                        var house = w.NextHouse();
                        if (house > 0)
                        {
                            w.Lots.Add(new WorldMap.Lot { House = house, X = cell.Value.X, Y = cell.Value.Y });
                            FSO.HIT.HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.Click);
                        }
                    }
                    Editor.Changed();
                    return;
                default:
                    var from = Last ?? cell.Value;
                    Line(from, cell.Value, (x, y) =>
                    {
                        var radius = Editor.Current == UIWorldEditor.Tool.Erase ? 2 : 1;
                        for (int dy = -radius + 1; dy < radius + (Editor.Current == UIWorldEditor.Tool.Erase ? 1 : 0); dy++)
                            for (int dx = -radius + 1; dx < radius + (Editor.Current == UIWorldEditor.Tool.Erase ? 1 : 0); dx++)
                            {
                                int xx = x + dx, yy = y + dy;
                                if (xx < 0 || yy < 0 || xx >= WorldMap.SIZE || yy >= WorldMap.SIZE) continue;
                                if (Editor.Current == UIWorldEditor.Tool.Erase) w.Road[yy * WorldMap.SIZE + xx] = false;
                                else if (w.IsLand(xx, yy) && !w.InLot(xx, yy)) w.Road[yy * WorldMap.SIZE + xx] = true;
                            }
                        if (Editor.Current == UIWorldEditor.Tool.Erase)
                            w.Lots.RemoveAll(l => Math.Abs(l.X - x) <= WorldMap.LOT_HALF && Math.Abs(l.Y - y) <= WorldMap.LOT_HALF);
                    });
                    Last = cell;
                    Editor.Changed();
                    return;
            }
        }

        private static void Line(Point a, Point b, Action<int, int> plot)
        {
            int x0 = a.X, y0 = a.Y, x1 = b.X, y1 = b.Y;
            int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1, dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1, err = dx + dy;
            while (true)
            {
                plot(x0, y0);
                if (x0 == x1 && y0 == y1) break;
                var e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            if (Painting)
            {
                if (state.MouseState.LeftButton != Microsoft.Xna.Framework.Input.ButtonState.Pressed) { Painting = false; Last = null; }
                else if (Editor.Current != UIWorldEditor.Tool.Lot) Paint(state);
            }
        }

        public override void PreDraw(UISpriteBatch batch)
        {
            base.PreDraw(batch);
            if (!Dirty) return;
            Dirty = false;
            var gd = GameFacade.GraphicsDevice;
            if (Preview)
            {
                batch.Pause();
                Preview3D = Editor.World.Render(gd, out var _);
                batch.Resume();
            }
            else
            {
                if (Top == null) Top = new Texture2D(gd, WorldMap.SIZE, WorldMap.SIZE);
                Top.SetData(Editor.World.TopDown());
            }
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            UIRounded.DrawPanel(this, batch, new Vector2(-10), new Vector2(Side + 20), 24,
                new Color(16, 38, 76) * 0.85f, new Color(8, 22, 48) * 0.9f, Color.White * 0.12f, 0.04f, 0.4f);
            if (Preview && Preview3D != null)
            {
                //the neighbourhood picture is 4:3: fitted in the square
                var k = Side / Preview3D.Width;
                DrawLocalTexture(batch, Preview3D, null, new Vector2(0, (Side - Preview3D.Height * k) / 2), new Vector2(k));
            }
            else if (Top != null)
            {
                DrawLocalTexture(batch, Top, null, Vector2.Zero, new Vector2(Side / WorldMap.SIZE));
            }
        }
    }
}
