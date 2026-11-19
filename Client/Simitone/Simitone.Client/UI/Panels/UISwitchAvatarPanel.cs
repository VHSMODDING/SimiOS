using FSO.Client.UI.Framework;
using FSO.SimAntics;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Xna.Framework.Graphics;
using FSO.Content;
using Simitone.Client.UI.Model;
using FSO.Client;
using Microsoft.Xna.Framework;
using FSO.SimAntics.NetPlay.Model.Commands;
using FSO.Common.Utils;

namespace Simitone.Client.UI.Panels
{
    public class UISwitchAvatarPanel : UIContainer
    {
        private TS1GameScreen Game;
        private Texture2D Bg;
        public event Action OnEnd;
        public UISwitchAvatarPanel(TS1GameScreen screen)
        {
            Game = screen;
            Bg = Content.Get().CustomUI.Get("pswitch_bg.png").Get(GameFacade.GraphicsDevice);
            
            //on the other player's lot (live visit) the household there is theirs: list ours
            var familyMembers = Game.RemoteVisit && Game.ActiveFamily != null
                ? Game.vm.Context.ObjectQueries.Avatars.Where(x => Game.ActiveFamily.FamilyGUIDs.Contains(x.Object.OBJ.GUID))
                : Game.vm.Context.ObjectQueries.Avatars.Where(x => Game.vm.TS1State.CurrentFamily.RuntimeSubset.Contains(x.Object.OBJ.GUID));
            int i = 0;
            foreach (var fam in familyMembers)
            {
                var btn = new UIAvatarSelectButton(UIIconCache.GetObject(fam));
                btn.Name = fam.Name;
                if (fam.PersistID > 0) btn.Outlined = true;
                btn.Opacity = 0f;
                var id = fam.ObjectID;
                btn.OnButtonClick += (b) => { Select(id); };
                btn.Y = 54;
                GameFacade.Screens.Tween.To(btn, 0.3f, new Dictionary<string, float>() { { "X", 185 + (i++) * 100 }, { "Opacity", 1f } }, TweenQuad.EaseOut);
                Add(btn);
            }
        }

        private void Select(short selected)
        {
            Game.vm.SendCommand(new VMNetChangeControlCmd() { TargetID = selected });
            Kill();
        }

        public void Kill()
        {
            foreach (var child in Children)
            {
                GameFacade.Screens.Tween.To(child, 0.3f, new Dictionary<string, float>() { { "Opacity", 0f } }, TweenQuad.EaseOut);
            }
            GameFacade.Screens.Tween.To(this, 0.3f, new Dictionary<string, float>() { { "Opacity", 0f } }, TweenQuad.EaseOut);
            OnEnd?.Invoke();
            GameThread.SetTimeout(() => Parent.Remove(this), 300);
        }

        public override void Draw(UISpriteBatch batch)
        {
            DrawLocalTexture(batch, Bg, new Rectangle(0, 0, Bg.Width / 2, Bg.Height), new Vector2(60, 0));
            DrawLocalTexture(batch, Bg, new Rectangle(Bg.Width / 2, 0, Bg.Width / 2, Bg.Height), new Vector2(60 + Bg.Width / 2, 0), new Vector2(12, 1));
            base.Draw(batch);
        }
    }

    public class UIAvatarSelectButton : UIElasticButton
    {
        public Texture2D Icon;
        public Texture2D Outline;
        public bool Outlined;
        public string Name;
        public TextStyle Style;

        public UIAvatarSelectButton(Texture2D icon) : base(Content.Get().CustomUI.Get("pswitch_icon_bg.png").Get(GameFacade.GraphicsDevice))
        {
            Icon = icon;
            Outline = Content.Get().CustomUI.Get("pswitch_icon_sel.png").Get(GameFacade.GraphicsDevice);
            Style = TextStyle.DefaultLabel.Clone();
            Style.Color = Color.White;
        }

        public override void Draw(UISpriteBatch SBatch)
        {
            DrawLocalTexture(SBatch, Texture, null, new Vector2(Texture.Width, Texture.Height) / -2, Vector2.One, new Color(104, 164, 184, 255));
            if (Icon != null) DrawLocalTexture(SBatch, Icon, new Vector2(Icon.Width, Icon.Height) / -2);
            if (Outlined) DrawLocalTexture(SBatch, Outline, null, new Vector2(Outline.Width, Outline.Height) / -2, Vector2.One, UIStyle.Current.ActiveSelection);
            if (Name != null)
            {
                Style.Size = 10;
                var size = Style.MeasureString(Name);
                Style.Size = (int)Math.Min(15, Math.Max(8, (100 / size.X) * 10));
                var name2 = Style.TruncateToWidth(Name, 100);
                DrawLocalString(SBatch, name2, new Vector2(0, Texture.Height / 2 + 16), Style, new Rectangle(0, 0, 1, 1), TextAlignment.Center | TextAlignment.Middle);
            }
        }
    }

    /// <summary>
    /// Desktop: the household's heads, always shown in a column above the main button. A click
    /// takes control of that Sim; the one controlled is outlined.
    /// </summary>
    public class UIFamilyHeads : UIContainer
    {
        private TS1GameScreen Game;
        private string LastList = "";
        private int Frame;
        public float MaxHeight = 700;

        public UIFamilyHeads(TS1GameScreen screen)
        {
            Game = screen;
        }

        private List<VMAvatar> Members()
        {
            var vm = Game.vm;
            if (vm == null || !vm.Ready || vm.TS1State?.CurrentFamily == null && !Game.RemoteVisit) return new List<VMAvatar>();
            var list = Game.RemoteVisit && Game.ActiveFamily != null
                ? vm.Context.ObjectQueries.Avatars.Where(x => Game.ActiveFamily.FamilyGUIDs.Contains(x.Object.OBJ.GUID))
                : vm.Context.ObjectQueries.Avatars.Where(x => vm.TS1State.CurrentFamily.RuntimeSubset.Contains(x.Object.OBJ.GUID));
            return list.OfType<VMAvatar>().ToList();
        }

        public override void Update(FSO.Common.Rendering.Framework.Model.UpdateState state)
        {
            base.Update(state);
            if (Frame++ % 15 != 0) return;
            var members = Members();
            var selected = Game.SelectedAvatar;
            var key = string.Join(",", members.Select(x => x.ObjectID + (x == selected ? "*" : "")));
            if (key == LastList) return;
            LastList = key;

            foreach (var child in GetChildren().ToList()) Remove(child);
            if (members.Count == 0) return;
            //bottom to top, closer together when the household is big
            var step = Math.Min(92f, MaxHeight / members.Count);
            var scale = Math.Min(0.8f, 0.8f * step / 92f); //a little smaller than the switch menu's
            for (int i = 0; i < members.Count; i++)
            {
                var sim = members[i];
                var btn = new UIAvatarSelectButton(UIIconCache.GetObject(sim));
                btn.Name = sim.Name;
                btn.Outlined = sim == selected;
                btn.ScaleX = btn.ScaleY = scale;
                btn.Position = new Vector2(0, -i * step);
                var id = sim.ObjectID;
                btn.OnButtonClick += (b) =>
                {
                    FSO.HIT.HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.QueueAdd);
                    Game.vm.SendCommand(new VMNetChangeControlCmd() { TargetID = id });
                };
                Add(btn);
            }
        }
    }

    /// <summary>Desktop: the controlled Sim's head, drawn over the main (live mode) button.</summary>
    public class UISelectedHead : UIElement
    {
        private TS1GameScreen Game;
        private Texture2D Bg;
        private VMAvatar Last;
        private Texture2D Icon;

        public UISelectedHead(TS1GameScreen screen)
        {
            Game = screen;
            Bg = Content.Get().CustomUI.Get("pswitch_icon_bg.png").Get(GameFacade.GraphicsDevice);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var sim = Game.vm != null && Game.vm.Ready ? Game.SelectedAvatar : null;
            if (sim != Last) { Last = sim; Icon = sim == null ? null : UIIconCache.GetObject(sim); }
            if (Icon == null) return;
            const float size = 70f;
            DrawLocalTexture(batch, Bg, null, new Vector2(-size / 2), new Vector2(size / Bg.Width), new Color(104, 164, 184, 255));
            var s = (size - 6) / Math.Max(Icon.Width, Icon.Height);
            DrawLocalTexture(batch, Icon, null, new Vector2(Icon.Width, Icon.Height) * (s / -2), new Vector2(s));
        }
    }
}
