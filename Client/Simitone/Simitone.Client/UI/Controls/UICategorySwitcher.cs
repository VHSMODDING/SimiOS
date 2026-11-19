using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using FSO.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Simitone.Client.UI.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FSO.Common.Rendering.Framework.Model;

namespace Simitone.Client.UI.Controls
{
    public class UICategorySwitcher : UIContainer
    {
        public UICatButton MainButton;
        public UIDiagonalStripe Stripe;
        public UIVertGrad Grad;
        public event Action<int> OnCategorySelect;
        public event Action OnOpen;
        public int ActiveCategory;
        public List<UICategory> Categories;
        public List<UIStencilButton> CatSwitchButtons = new List<UIStencilButton>();
        /// <summary>
        /// Desktop: every category always shown in a row above the panel (the current one
        /// highlighted), instead of a column that opens from the main button.
        /// </summary>
        public bool Horizontal;
        private const int ROW_STEP = 78, ROW_Y = -130; //(above the search box)

        private float _ce;
        public float CategoryExpand
        {
            get
            {
                return _ce;
            }
            set
            {
                if (Horizontal) { _ce = 0; Stripe.Visible = Grad.Visible = false; return; }
                var scrHeight = GameFacade.Screens.CurrentUIScreen.ScreenHeight;
                var size = (scrHeight - (128 + 15));
                Stripe.Y = (-value) * size;
                Stripe.BodySize = new Point(85, (int)(value*size));

                var i = 0;
                foreach (var btn in CatSwitchButtons)
                {
                    btn.Y = i++ * -70 * value - 75;
                    btn.Opacity = value;
                    btn.Visible = value > 0;
                }

                Grad.Visible = value > 0;
                Grad.GSize = new Vector2(size, 75*value);
                Stripe.Visible = value > 0;
                _ce = value;
            }
        }

        public UICategorySwitcher()
        {
            Stripe = new UIDiagonalStripe(new Point(), UIDiagonalStripeSide.UP, UIStyle.Current.Bg);
            Add(Stripe);

            Grad = new UIVertGrad();
            Grad.Position = new Vector2(43, 0);
            Grad.Visible = false;
            Add(Grad);

            MainButton = new UICatButton(TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice));
            MainButton.Position = new Microsoft.Xna.Framework.Vector2(10, 31);
            MainButton.OnButtonClick += (b) => { if (!Horizontal) Open(); };
            MainButton.Selected = true;
            Add(MainButton);

            CategoryExpand = CategoryExpand;
        }

        public void Select(int cat)
        {
            foreach (var item in CatSwitchButtons)
            {
                Remove(item);
            }
            CatSwitchButtons.Clear();
            foreach (var catG in Categories)
            {
                var id = catG.ID;
                if (catG.ID == cat)
                {
                    MainButton.Texture = Content.Get().CustomUI.Get(catG.IconName).Get(GameFacade.GraphicsDevice);
                }
                if (Horizontal || catG.ID != cat || UIScreen.Current.ScreenHeight >= 720)
                {
                    var btn = new UIStencilButton(Content.Get().CustomUI.Get(catG.IconName).Get(GameFacade.GraphicsDevice));
                    btn.Shadow = true;
                    btn.X = 10;
                    btn.Visible = false;
                    if (Horizontal)
                    {
                        btn.X = 10 + CatSwitchButtons.Count * ROW_STEP;
                        btn.Y = ROW_Y;
                        btn.Visible = true;
                        btn.Selected = catG.ID == cat;
                    }
                    btn.OnButtonClick += (b) => { Select(id); };
                    Add(btn);
                    CatSwitchButtons.Add(btn);
                }
            }
            if (CategoryExpand > 0)
            {
                CategoryExpand = CategoryExpand;
                Close();
            }
            OnCategorySelect?.Invoke(cat);
            ActiveCategory = cat;
        }

        public void InitCategories(List<UICategory> cats)
        {
            Categories = cats;
            Select(Categories[0].ID);
        }

        public void Open()
        {
            if (CategoryExpand > 0)
            {
                Close(); return;
            }
            OnOpen?.Invoke();
            GameFacade.Screens.Tween.To(this, 0.3f, new Dictionary<string, float>() { { "CategoryExpand", 1f } }, TweenQuad.EaseOut);
        }

        public void Close()
        {
            GameFacade.Screens.Tween.To(this, 0.3f, new Dictionary<string, float>() { { "CategoryExpand", 0f } }, TweenQuad.EaseOut);
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            if (Horizontal)
            {
                //the row comes and goes with the panel (its main button fades with it)
                foreach (var btn in CatSwitchButtons)
                {
                    btn.Opacity = MainButton.Opacity;
                    btn.Visible = MainButton.Opacity > 0.05f && MainButton.Visible;
                }
            }
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (Horizontal && CatSwitchButtons.Count > 0 && MainButton.Opacity > 0.05f && MainButton.Visible)
            {
                //a dark strip behind the row
                var px = TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);
                DrawLocalTexture(batch, px, null, new Vector2(0, ROW_Y - 8), new Vector2(CatSwitchButtons.Count * ROW_STEP + 12, 82), new Color(0, 20, 30) * (0.6f * MainButton.Opacity));
            }
            base.Draw(batch);
        }
    }

    public class UICategory
    {
        public int ID;
        public string IconName;
    }

    public class UIVertGrad : UIElement
    {
        public Texture2D Grad;
        public Vector2 GSize;

        public UIVertGrad() : base()
        {
            Grad = Content.Get().CustomUI.Get("dialog_title_grad.png").Get(GameFacade.GraphicsDevice);
        }

        public override void Draw(UISpriteBatch batch)
        {
            DrawLocalTexture(batch, Grad, null, new Vector2(0, 0), new Vector2(GSize.X / Grad.Width, GSize.Y), Color.White, (float)Math.PI / -2, new Vector2(0, 0.5f));
        }
    }
}
