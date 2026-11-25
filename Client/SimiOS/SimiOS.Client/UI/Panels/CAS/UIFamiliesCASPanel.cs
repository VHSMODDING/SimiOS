using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using FSO.Client.UI.Model;
using FSO.Content;
using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using SimiOS.Client.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SimiOS.Client.UI.Panels.CAS
{
    /// <summary>
    /// Lists all of the families that can be moved in or deleted.
    /// </summary>
    public class UIFamiliesCASPanel : UIContainer
    {
        public UITouchScroll FamilyList;
        public UILabel Title;
        public UICASActionBubble DeleteButton;
        public UICASActionBubble NewButton;
        public UICASActionBubble ExtractButton;
        public UICASActionBubble EditButton;
        public UICASActionBubble ImportButton;

        public event Action OnNewFamily;
        public event Action OnDeleteFamily;
        public event Action OnExtractFamily;
        public event Action OnEditFamily;
        public event Action OnImportFamily;

        public List<FAMI> Families = new List<FAMI>();
        private VM vm;
        private Texture2D WhitePx;

        public int Selection;
        public float TitleI { get; set; }
        
        public UIFamiliesCASPanel()
        {
            var gd = GameFacade.GraphicsDevice;
            var ui = Content.Get().CustomUI;
            var sh = UIScreen.Current.ScreenHeight;
            var sw = UIScreen.Current.ScreenWidth;
            FamilyList = new UITouchScroll(FamilyLength, FamilyProvider);
            FamilyList.VerticalMode = true;
            FamilyList.Size = new Vector2(900, Math.Max(240, sh - 230));
            FamilyList.Position = new Vector2((sw - 900) / 2, 76);
            FamilyList.GridColumns = 3;
            FamilyList.GridCellWidth = 300;
            FamilyList.ItemWidth = 240;
            FamilyList.Margin = 0;
            FamilyList.DrawBounds = false;
            Add(FamilyList);
            WhitePx = TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);

            Title = new UILabel();
            Title.NewStyle(SimiOS.Client.UI.Controls.TSOLook.Title, 37);
            Title.CaptionStyle.Shadow = true;
            Title.Caption = SimiOS.Client.Utils.Lang.T("Choisissez une famille", "Select a Family");
            Title.Size = new Vector2(sw, 60);
            Title.Alignment = TextAlignment.Middle | TextAlignment.Center;
            Title.Y = -85;
            Add(Title);

            DeleteButton = MakeAction(Lang.T("Supprimer", "Delete"), ui.Get("btn_deletefam.png").Get(gd));
            Add(DeleteButton);
            DeleteButton.OnButtonClick += (btn) => OnDeleteFamily?.Invoke();

            NewButton = MakeAction(Lang.T("Créer", "Create"), ui.Get("btn_createfam.png").Get(gd), true);
            Add(NewButton);
            NewButton.OnButtonClick += (btn) => OnNewFamily?.Invoke();

            ExtractButton = MakeAction(Lang.T("Extraire", "Extract"), ExtractIcon(gd, 100));
            ExtractButton.Tooltip = Lang.T("Extraire la famille", "Extract family");
            ExtractButton.OnButtonClick += (btn) => OnExtractFamily?.Invoke();
            Add(ExtractButton);

            EditButton = MakeAction(Lang.T("Modifier", "Edit"), ExtractIcon(gd, 100, true));
            EditButton.Tooltip = Lang.T("Modifier la famille", "Edit family");
            EditButton.OnButtonClick += (btn) => OnEditFamily?.Invoke();
            Add(EditButton);

            ImportButton = MakeAction(Lang.T("Importer", "Import"), ExtractIcon(gd, 100, import: true));
            ImportButton.OnButtonClick += (btn) => OnImportFamily?.Invoke();
            Add(ImportButton);

            LayoutActions(sw, sh);
            GameResized();

            TitleI = TitleI;
            SetSelection(-1);
        }

        public void SetSelection(int i)
        {
            Selection = i;
            DeleteButton.Disabled = Selection == -1;
            ExtractButton.Disabled = Selection == -1;
            EditButton.Disabled = Selection == -1;
            NewButton.Disabled = false;
        }

        public override void GameResized()
        {
            var sh = UIScreen.Current.ScreenHeight;
            var sw = UIScreen.Current.ScreenWidth;
            var columns = Math.Max(1, Math.Min(4, (int)((sw - 40) / 300)));
            FamilyList.GridColumns = columns;
            FamilyList.Size = new Vector2(columns * 300, Math.Max(240, sh - 230));
            FamilyList.Position = new Vector2((sw - FamilyList.Size.X) / 2, 76);
            FamilyList.Reset();
            Title.Size = new Vector2(sw, 60);
            LayoutActions(sw, sh);
            base.GameResized();
        }

        public int FamilyLength()
        {
            return Families.Count;
        }

        public UITSContainer FamilyProvider(int id)
        {
            var item = new UIFamilyCASItem(this, Families[id], vm);
            return item;
        }

        public void UpdateFamilies(List<FAMI> families, VM vm)
        {
            this.vm = vm;
            Families = families;
            FamilyList.Reset();
        }

        public override void Draw(UISpriteBatch batch)
        {
            var y = TitleI * 100 - 85;
            Title.Y = y;
            NewButton.Visible = DeleteButton.Visible = TitleI > 0;
            ExtractButton.Visible = TitleI > 0;
            EditButton.Visible = TitleI > 0;
            ImportButton.Visible = TitleI > 0;

            FamilyList.Opacity = TitleI;
            FamilyList.Visible = FamilyList.Opacity > 0;
            Title.Visible = false;
            base.Draw(batch);
            //(no flat bar behind the title any more: the title alone, in the theme's colour)
            Title.Visible = true;
            Title.Draw(batch);
        }

        private static UICASActionBubble MakeAction(string caption, Texture2D icon, bool primary = false)
        {
            return new UICASActionBubble(caption, icon, primary);
        }

        private void LayoutActions(float screenWidth, float screenHeight)
        {
            var x = screenWidth / 2 - 256;
            var y = screenHeight - 112;
            NewButton.Position = new Vector2(x, y);
            EditButton.Position = new Vector2(x + 106, y);
            ImportButton.Position = new Vector2(x + 212, y);
            ExtractButton.Position = new Vector2(x + 318, y);
            DeleteButton.Position = new Vector2(x + 424, y);
        }

        private static Texture2D ExtractIcon(GraphicsDevice gd, int height, bool edit = false, bool import = false)
        {
            // Two-frame source, matching the other CAS buttons; the theme draws its shape.
            var size = height;
            var pixels = new Color[size * 2 * size];
            void Rect(float x, float y, float w, float h)
            {
                for (int py = (int)(y * size); py < (int)((y + h) * size); py++)
                    for (int px = (int)(x * size); px < (int)((x + w) * size); px++)
                        pixels[py * size * 2 + px] = Color.Black;
            }
            if (edit)
            {
                for (int y = (int)(size * .25f); y < (int)(size * .70f); y++)
                {
                    int center = (int)(size * .9f) - y;
                    for (int x = center - size / 18; x <= center + size / 18; x++)
                        pixels[y * size * 2 + x] = Color.Black;
                }
                Rect(.24f, .70f, .20f, .05f);
            }
            else
            {
            Rect(.25f, .61f, .50f, .06f);
            Rect(.25f, .48f, .06f, .19f);
            Rect(.69f, .48f, .06f, .19f);
            Rect(.47f, .27f, .06f, .31f);
            for (int row = 0; row < (int)(size * .14f); row++)
            {
                int y = import ? (int)(size * .54f) - row : (int)(size * .40f) + row;
                int half = row;
                for (int x = size / 2 - half; x <= size / 2 + half; x++) pixels[y * size * 2 + x] = Color.Black;
            }
            }
            var texture = new Texture2D(gd, size * 2, size);
            texture.SetData(pixels);
            return texture;
        }
    }

    /// <summary>A compact glass action with its label below the round hit target.</summary>
    public class UICASActionBubble : UIButton
    {
        private static Texture2D Blank;
        private readonly bool Primary;
        private readonly TextStyle LabelStyle;
        private readonly string Label;
        private readonly Texture2D Glyph;

        public UICASActionBubble(string label, Texture2D icon, bool primary) : base()
        {
            if (Blank == null || Blank.IsDisposed)
            {
                Blank = new Texture2D(GameFacade.GraphicsDevice, 88 * 4, 90);
                Blank.SetData(new Color[88 * 4 * 90]);
            }
            Texture = Blank;
            Label = label;
            Tooltip = label;
            Glyph = UIThemedIconButton.GlyphOf(icon);
            Primary = primary;
            LabelStyle = TextStyle.DefaultLabel.Clone();
            LabelStyle.Size = 13;
            LabelStyle.Color = Color.White;
            LabelStyle.Shadow = true;
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var dim = Disabled ? 0.65f : 1f;
            TSOLook.Button(this, batch, new Vector2(4, 0), new Vector2(80), Primary, Hovered,
                IsDown && Hovered, Disabled, Opacity, cornerRadius: 40);
            var glyphScale = Math.Min(50f / Glyph.Width, 50f / Glyph.Height);
            DrawLocalTexture(batch, Glyph, null, new Vector2(44 - Glyph.Width * glyphScale / 2, 40 - Glyph.Height * glyphScale / 2), new Vector2(glyphScale), Color.White * dim);
        }
    }
}
