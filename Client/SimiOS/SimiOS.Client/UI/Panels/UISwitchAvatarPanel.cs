using FSO.Client.UI.Framework;
using FSO.SimAntics;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Xna.Framework.Graphics;
using FSO.Content;
using SimiOS.Client.UI.Model;
using FSO.Client;
using Microsoft.Xna.Framework;
using FSO.SimAntics.NetPlay.Model.Commands;
using FSO.Common.Utils;

namespace SimiOS.Client.UI.Panels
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
                //(at work, at school: nothing of them on the lot to control)
                if (fam.Position == FSO.LotView.Model.LotTilePos.OUT_OF_WORLD
                    || ((fam as VMAvatar)?.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.TS1AtWorkSchool) ?? 0) != 0) continue;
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
            var avatar = Game.vm.GetObjectById(selected);
            if (avatar == null || (avatar.PersistID >= 65537 && avatar.PersistID != Game.vm.MyUID)) return;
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
        /// <summary>Not on the lot (at work, at school...): drawn faded with why, and not clickable.</summary>
        public string Away;
        public VMAvatar Sim;
        /// <summary>A right click on the head (the camera follows that Sim).</summary>
        public event Action<UIAvatarSelectButton> OnRightClick;
        private bool RightWasDown;

        public override void Update(FSO.Common.Rendering.Framework.Model.UpdateState state)
        {
            base.Update(state);
            var down = state.MouseState.RightButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed;
            if (down && !RightWasDown && Visible && Texture != null)
            {
                var m = GetMousePosition(state.MouseState);
                if (Math.Abs(m.X) <= Texture.Width / 2f && Math.Abs(m.Y) <= Texture.Height / 2f) OnRightClick?.Invoke(this);
            }
            RightWasDown = down;
        }

        public UIAvatarSelectButton(Texture2D icon) : base(Content.Get().CustomUI.Get("pswitch_icon_bg.png").Get(GameFacade.GraphicsDevice))
        {
            Icon = icon;
            Outline = Content.Get().CustomUI.Get("pswitch_icon_sel.png").Get(GameFacade.GraphicsDevice);
            Style = TextStyle.DefaultLabel.Clone();
            Style.Color = Color.White;
        }

        public override void Draw(UISpriteBatch SBatch)
        {
            var fade = (Away != null ? 0.4f : 1f) * Opacity;
            DrawLocalTexture(SBatch, Texture, null, new Vector2(Texture.Width, Texture.Height) / -2, Vector2.One, new Color(104, 164, 184, 255) * fade);
            if (Icon != null) DrawLocalTexture(SBatch, Icon, null, new Vector2(Icon.Width, Icon.Height) / -2, Vector2.One, Color.White * fade);
            if (Away != null)
            {
                Style.Size = 9;
                DrawLocalString(SBatch, Away, new Vector2(0, Texture.Height / 2 + 32), Style, new Rectangle(0, 0, 1, 1), TextAlignment.Center | TextAlignment.Middle);
            }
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
        /// <summary>
        /// Desktop: the selected Sim's head lives in the panel's bubble (UISelectedHead), not in the column. On a new
        /// selection, it flies from the column into the bubble, and the one it replaces flies back to the column.
        /// </summary>
        public UISelectedHead Bubble;
        private VMAvatar LastSelected;

        public UIFamilyHeads(TS1GameScreen screen)
        {
            Game = screen;
        }

        /// <summary>The heads seen so far, by Sim (an absent Sim's head stays in the column).</summary>
        private static readonly Dictionary<uint, Texture2D> Heads = new Dictionary<uint, Texture2D>();
        private static readonly Dictionary<uint, string> Names = new Dictionary<uint, string>();

        private class Member { public uint GUID; public VMAvatar Sim; public string Away; }

        /// <summary>
        /// Every Sim of the household, here or not: a Sim at work, at school or elsewhere keeps their head in the
        /// column, faded, with where they are, and can't be selected (there is nothing of them on the lot).
        /// </summary>
        private List<Member> Members()
        {
            var vm = Game.vm;
            var result = new List<Member>();
            if (vm == null || !vm.Ready) return result;
            var family = Game.RemoteVisit ? Game.ActiveFamily : (vm.TS1State?.CurrentFamily ?? Game.ActiveFamily);
            if (family == null) return result;
            foreach (var guid in family.FamilyGUIDs)
            {
                var sim = vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>().FirstOrDefault(x => x.Object.OBJ.GUID == guid);
                string away = null;
                if (sim == null) away = Utils.Lang.T("Absent", "Away");
                else if (sim.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.TS1AtWorkSchool) != 0 || sim.Position == FSO.LotView.Model.LotTilePos.OUT_OF_WORLD)
                    away = sim.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.TS1AtWorkSchool) != 0
                        ? (sim.IsChild ? Utils.Lang.T("À l'école", "At school") : Utils.Lang.T("Au travail", "At work"))
                        : Utils.Lang.T("Absent", "Away");
                else if (sim.PersistID >= 65537 && sim.PersistID != vm.MyUID)
                    away = Utils.Lang.T("Déjà joué", "Already controlled");
                if (sim != null && sim.Position != FSO.LotView.Model.LotTilePos.OUT_OF_WORLD)
                {
                    Heads[guid] = UIIconCache.GetObject(sim);
                    Names[guid] = sim.Name;
                }
                if (sim == null && !Heads.ContainsKey(guid)) continue; //(never seen yet: no head to show)
                result.Add(new Member { GUID = guid, Sim = sim, Away = away });
            }
            return result;
        }

        public override void Update(FSO.Common.Rendering.Framework.Model.UpdateState state)
        {
            base.Update(state);
            var selected = Game.SelectedAvatar;
            var changed = selected != LastSelected;
            if (Frame++ % 15 != 0 && !changed) return;
            var members = Members();
            var key = string.Join(",", members.Select(x => x.GUID + (x.Sim != null && x.Sim == selected ? "*" : "") + (x.Away ?? "")));
            if (key == LastList) return;
            LastList = key;

            //where the newly selected Sim's head was in the column (it flies from there into the bubble)
            Vector2? flyFrom = null; Texture2D flyHead = null;
            var previous = LastSelected;
            if (changed && Bubble != null && previous != null && selected != null)
            {
                foreach (var child in GetChildren().OfType<UIAvatarSelectButton>())
                    if (child.Sim == selected) { flyFrom = child.LocalPoint(Vector2.Zero); flyHead = child.Icon; }
            }
            LastSelected = selected;

            foreach (var child in GetChildren().ToList()) Remove(child);
            //the selected Sim is in the bubble
            if (Bubble != null) members = members.Where(x => x.Sim == null || x.Sim != selected).ToList();
            if (members.Count == 0) { Fly(flyHead, flyFrom, previous, null); return; }
            //bottom to top, closer together when the household is big
            var step = Math.Min(92f, MaxHeight / members.Count);
            //(the top head stays whole on screen, even in a small window)
            if (members.Count > 1) step = Math.Min(step, Math.Max(40f, (Y - 52) / (members.Count - 1)));
            var scale = Math.Min(0.8f, 0.8f * step / 92f); //a little smaller than the switch menu's
            for (int i = 0; i < members.Count; i++)
            {
                var member = members[i];
                Heads.TryGetValue(member.GUID, out var head);
                var btn = new UIAvatarSelectButton(head);
                btn.Name = member.Sim?.Name ?? (Names.TryGetValue(member.GUID, out var n) ? n : "");
                btn.Outlined = member.Sim != null && member.Sim == selected;
                btn.Away = member.Away;
                btn.ScaleX = btn.ScaleY = scale;
                btn.Position = new Vector2(0, -i * step);
                btn.Sim = member.Sim;
                if (member.Away == null)
                {
                    var id = member.Sim.ObjectID;
                    btn.OnButtonClick += (b) =>
                    {
                        if (member.Sim.PersistID >= 65537 && member.Sim.PersistID != Game.vm.MyUID) return;
                        FSO.HIT.HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.QueueAdd);
                        Game.vm.SendCommand(new VMNetChangeControlCmd() { TargetID = id });
                    };
                    btn.OnRightClick += (b) => Game.FollowSim(member.Sim);
                }
                Add(btn);
            }
            Fly(flyHead, flyFrom, previous, GetChildren().OfType<UIAvatarSelectButton>().FirstOrDefault(x => x.Sim == previous && previous != null));
        }

        /// <summary>The two heads trading places: the new one into the bubble, the old one back to its slot.</summary>
        private void Fly(Texture2D newHead, Vector2? from, VMAvatar previous, UIAvatarSelectButton backSlot)
        {
            var parent = Parent;
            if (parent == null || Bubble == null) return;
            var bubble = Bubble.LocalPoint(Vector2.Zero);
            const float BUBBLE = 70f / 80f, TIME = 0.42f;
            if (newHead != null && from != null)
            {
                Bubble.HideFor(TIME);
                UIFlyingHead.Launch(parent, newHead, parent.GlobalPoint(from.Value), parent.GlobalPoint(bubble), 0.8f, BUBBLE, TIME);
            }
            if (backSlot != null && previous != null && backSlot.Icon != null)
            {
                var slot = backSlot.LocalPoint(Vector2.Zero);
                backSlot.Opacity = 0;
                UIFlyingHead.Launch(parent, backSlot.Icon, parent.GlobalPoint(bubble), parent.GlobalPoint(slot), BUBBLE, backSlot.ScaleX, TIME,
                    () => backSlot.Opacity = 1);
            }
        }
    }

    /// <summary>A head flying between the column and the panel's bubble (drawn as the column's heads are).</summary>
    public class UIFlyingHead : UIElement
    {
        private Texture2D Icon, Bg;

        public static void Launch(UIContainer parent, Texture2D icon, Vector2 from, Vector2 to, float fromScale, float toScale, float time, Action done = null)
        {
            var head = new UIFlyingHead { Icon = icon, Position = from };
            head.Bg = Content.Get().CustomUI.Get("pswitch_icon_bg.png").Get(GameFacade.GraphicsDevice);
            head.ScaleX = head.ScaleY = fromScale;
            parent.Add(head);
            GameFacade.Screens.Tween.To(head, time, new Dictionary<string, float>() { { "X", to.X }, { "Y", to.Y }, { "ScaleX", toScale }, { "ScaleY", toScale } }, TweenQuad.EaseInOut);
            GameThread.SetTimeout(() => { parent.Remove(head); done?.Invoke(); }, (int)(time * 1000) + 30);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible || Icon == null || Bg == null) return;
            DrawLocalTexture(batch, Bg, null, new Vector2(Bg.Width, Bg.Height) / -2, Vector2.One, new Color(104, 164, 184, 255));
            DrawLocalTexture(batch, Icon, null, new Vector2(Icon.Width, Icon.Height) / -2, Vector2.One);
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

        private DateTime HiddenUntil;
        /// <summary>Not drawn for a moment (while the new head flies in).</summary>
        public void HideFor(float seconds) => HiddenUntil = DateTime.Now.AddSeconds(seconds);

        private bool RightWasDown;
        public override void Update(FSO.Common.Rendering.Framework.Model.UpdateState state)
        {
            base.Update(state);
            //a right click on the bubble: the camera follows the controlled Sim
            var down = state.MouseState.RightButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed;
            if (down && !RightWasDown && Visible)
            {
                var m = GetMousePosition(state.MouseState);
                if (m.Length() <= 35f && Game.vm != null && Game.vm.Ready && Game.SelectedAvatar != null) Game.FollowSim(Game.SelectedAvatar);
            }
            RightWasDown = down;
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            const float size = 70f;
            //the bubble's disc is always drawn: the live mode button under it never shows (while a head flies in, too)
            DrawLocalTexture(batch, Bg, null, new Vector2(-size / 2), new Vector2(size / Bg.Width), new Color(104, 164, 184, 255));
            if (DateTime.Now < HiddenUntil) return;
            var sim = Game.vm != null && Game.vm.Ready ? Game.SelectedAvatar : null;
            if (sim != Last) { Last = sim; Icon = sim == null ? null : UIIconCache.GetObject(sim); }
            if (Icon == null) return;
            var s = (size - 6) / Math.Max(Icon.Width, Icon.Height);
            DrawLocalTexture(batch, Icon, null, new Vector2(Icon.Width, Icon.Height) * (s / -2), new Vector2(s));
        }
    }
}
