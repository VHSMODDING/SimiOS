using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.Model;
using FSO.Content;
using FSO.Files.Formats.IFF.Chunks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using SimiOS.Client.Utils;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SimiOS.Client.UI.Panels
{
    /// <summary>
    /// On the neighbourhood map, over a house: the heads of the household living there and,
    /// under them, "Famille X" or, for a household a player plays, "Foyer de (player)" in green.
    /// Follows the mouse; empty lots show nothing.
    /// </summary>
    public class UIHouseHover : UIContainer
    {
        private static UIHouseHover Instance;
        private static readonly Dictionary<uint, Texture2D> Heads = new Dictionary<uint, Texture2D>();
        private const int HEAD = 64, PAD = 12;

        private int House;
        /// <summary>The house whose card is shown, 0 if none (tests).</summary>
        public static int ShownHouse => (Instance?.Parent != null) ? Instance.House : 0;
        private Vector2 Size;
        private bool Player;
        private Texture2D Px;

        public static void Show(int house)
        {
            var family = Content.Get().Neighborhood.GetFamilyForHouse((short)house);
            if (family == null || family.FamilyGUIDs.Length == 0) { Hide(); return; }
            var screen = UIScreen.Current;
            if (screen == null) return;
            if (Instance == null) Instance = new UIHouseHover();
            if (Instance.Parent != null) Instance.Parent.Remove(Instance);
            screen.Add(Instance); //on top of everything
            Instance.Build(house, family);
        }

        public static void Hide(int house = -1)
        {
            if (Instance == null || (house >= 0 && Instance.House != house)) return;
            Instance.Parent?.Remove(Instance);
            Instance.House = 0;
        }

        private UIHouseHover()
        {
            Px = FSO.Common.Utils.TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);
        }

        private static Texture2D Head(uint guid)
        {
            if (!Heads.TryGetValue(guid, out var tex))
            {
                try { tex = UIIconCache.GetNeighbor(guid); } catch (Exception) { tex = null; }
                Heads[guid] = tex;
            }
            return tex;
        }

        private void Build(int house, FAMI family)
        {
            House = house;
            foreach (var child in GetChildren().ToList()) Remove(child);
            var owner = SaveManager.GetOwner((int)family.ChunkID);
            Player = owner != null;
            var familyName = Content.Get().Neighborhood.MainResource.Get<FAMs>(family.ChunkID)?.GetString(0) ?? "";
            var caption = Player ? Lang.T("Foyer de " + owner, owner + "'s household") : Lang.T("Famille " + familyName, "The " + familyName + " family");

            var guids = family.FamilyGUIDs.Take(8).ToArray();
            var rowW = guids.Length * HEAD + (guids.Length - 1) * 6;
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = 16;
            label.CaptionStyle.Color = Color.White;
            label.Caption = caption;
            var textW = (int)label.CaptionStyle.MeasureString(caption).X;
            var w = Math.Max(rowW, textW) + PAD * 2;
            Size = new Vector2(w, PAD + HEAD + 8 + 24 + PAD - 4);

            var x = (w - rowW) / 2f;
            foreach (var guid in guids)
            {
                var tex = Head(guid);
                if (tex != null)
                {
                    var img = new UIImage(tex);
                    var s = HEAD / (float)Math.Max(tex.Width, tex.Height);
                    img.SetSize(tex.Width * s, tex.Height * s);
                    img.Position = new Vector2(x + (HEAD - tex.Width * s) / 2, PAD + (HEAD - tex.Height * s) / 2);
                    Add(img);
                }
                x += HEAD + 6;
            }
            label.Alignment = TextAlignment.Center | TextAlignment.Top;
            label.Size = new Vector2(w, 24);
            label.Position = new Vector2(0, PAD + HEAD + 6);
            Add(label);
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            //next to the mouse, kept on the screen
            var screen = UIScreen.Current;
            var mouse = Parent?.GlobalPoint(state.MouseState.Position.ToVector2()) ?? state.MouseState.Position.ToVector2(); //(screen pixels to the screen's UI units)
            var pos = mouse + new Vector2(22, -Size.Y - 12);
            pos.X = Math.Clamp(pos.X, 8, Math.Max(8, screen.ScreenWidth - Size.X - 8));
            if (pos.Y < 8) pos.Y = mouse.Y + 28;
            Position = pos;
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible || House == 0) return;
            var color = Player ? new Color(40, 150, 90) * 0.95f : SimiOS.Client.UI.Model.UIStyle.Current.Bg;
            UIRounded.Draw(this, batch, Vector2.Zero, Size, 14, color);
            base.Draw(batch);
        }
    }
}
