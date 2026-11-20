using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using FSO.Content;
using FSO.Files.Formats.IFF.Chunks;
using FSO.LotView.Model;
using FSO.SimAntics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SimiOS.Client.UI.Panels.CAS
{
    public class UIFamilyCASItem : UITSContainer
    {
        public Texture2D PxWhite;
        public Texture2D Grad;
        public UIImage Background;
        public UIImage SelectedGrad;
        public UILabel FamilyTitle;
        public UIFamiliesCASPanel FParent;
        public List<UIAvatarSelectButton> Btns = new List<UIAvatarSelectButton>();

        public int MaxWidth = 810;
        public int Width;
        public int TitleWidth;
        public float SelectPct { get; set; }

        public UIFamilyCASItem(UIFamiliesCASPanel parent, FAMI family, VM vm)
        {
            FParent = parent;
            var ui = Content.Get().CustomUI;
            var gd = GameFacade.GraphicsDevice;

            PxWhite = TextureGenerator.GetPxWhite(gd);
            Grad = ui.Get("dialog_title_grad.png").Get(gd);
            Background = new UIImage(ui.Get("circle10px.png").Get(gd)).With9Slice(19, 19, 19, 19);
            //set the width based on number of family members
            //30 margin on family thumbs
            Width = 100 * family.FamilyGUIDs.Length + 10;
            Background.SetSize(Width, 120);
            Background.Position = new Vector2((MaxWidth - Width) / 2, 40);
            Add(Background);

            //max width is 100*8+10, 810

            var fams = family.ChunkParent.Get<FAMs>(family.ChunkID);

            FamilyTitle = new UILabel();
            FamilyTitle.CaptionStyle = FamilyTitle.CaptionStyle.Clone();
            FamilyTitle.CaptionStyle.Color = SimiOS.Client.UI.Controls.TSOLook.Title;
            FamilyTitle.CaptionStyle.Size = 21;
            FamilyTitle.CaptionStyle.Shadow = true;
            FamilyTitle.Size = new Vector2(MaxWidth, 40);
            FamilyTitle.Alignment = TextAlignment.Center | TextAlignment.Middle;
            FamilyTitle.Caption = fams?.GetString(0) ?? "";
            Add(FamilyTitle);

            TitleWidth = (int)FamilyTitle.CaptionStyle.MeasureString(FamilyTitle.Caption).X + 30;

            //display heads of all family members
            InitAvatarList(family.FamilyGUIDs, vm);
            SelectPct = SelectPct;
        }

        public override void Draw(UISpriteBatch batch)
        {
            //one card per family, in the interface's style: its name on top, its Sims below; the chosen one
            //takes the bright (primary) shade
            var cardW = Math.Max(Width, TitleWidth + 20) + 20;
            var pos = new Vector2((MaxWidth - cardW) / 2, 0);
            var size = new Vector2(cardW, 168);
            SimiOS.Client.UI.Controls.TSOLook.Panel(this, batch, pos, size, Opacity, 16);
            if (SelectPct > 0.01f)
                SimiOS.Client.UI.Controls.TSOLook.Button(this, batch, pos, size, true, false, false, false, SelectPct * Opacity);
            Background.Visible = false;
            base.Draw(batch);
        }

        public void InitAvatarList(uint[] guids, VM vm)
        {
            int i = 0;
            foreach (var btn in Btns)
            {
                Remove(btn);
            }
            Btns.Clear();

            i = 0;
            var baseX = MaxWidth / 2 - (guids.Length-1) * 50;
            foreach (var sim in guids)
            {
                var fam = vm.Context.CreateObjectInstance(sim, LotTilePos.OUT_OF_WORLD, Direction.NORTH).BaseObject;
                fam.Tick();
                var btn = new UIAvatarSelectButton(UIIconCache.GetObject(fam));
                btn.Opacity = 1f;
                var id = i;
                btn.Name = fam.Name;
                btn.X = baseX + (i++) * 100;
                btn.Y = 88;
                btn.DeregisterHandler();
                Btns.Add(btn);
                Add(btn);
                fam.Delete(true, vm.Context);
            }
        }

        public override void Selected()
        {
            base.Selected();
            FamilyTitle.CaptionStyle.Color = Color.White;
            GameFacade.Screens.Tween.To(this, 0.33f, new Dictionary<string, float>() { { "SelectPct", 1f } }, TweenQuad.EaseOut);
            FParent.SetSelection(ItemID);
        }

        public override void Deselected()
        {
            base.Deselected();
            FamilyTitle.CaptionStyle.Color = SimiOS.Client.UI.Controls.TSOLook.Title;
            GameFacade.Screens.Tween.To(this, 0.33f, new Dictionary<string, float>() { { "SelectPct", 0f } }, TweenQuad.EaseOut);
        }
    }
}
