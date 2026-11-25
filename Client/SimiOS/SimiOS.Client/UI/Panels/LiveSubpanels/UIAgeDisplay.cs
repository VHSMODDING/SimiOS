using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Client.Utils;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.Content;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using SimiOS.Client.UI.Screens;
using SimiOS.Client.Utils;
using System;

namespace SimiOS.Client.UI.Panels.LiveSubpanels
{
    /// <summary>
    /// The selected Sim's age, at the right of the needs, without text: the icon of their age, a bar for the
    /// days lived at that age, and the icon of the next one (child -> adult, adult -> elder; an elder has no
    /// next icon: the bar runs to the end of their life).
    /// </summary>
    public class UIAgeDisplay : UIContainer
    {
        public const int WIDTH = 220, PILLS = 10;
        private static readonly string[] STAGES_EN = { "Child", "Adult", "Elder" };
        private static readonly string[] STAGES = { "Enfant", "Adulte", "Âgé" };
        private TS1GameScreen Game;
        private Texture2D Child, Adult, Elder, Px;
        private UILabel Title, Days;
        private int Stage = -1;
        private float Progress;
        private int LastDay = int.MinValue;
        private VMAvatar LastSim;

        public UIAgeDisplay(TS1GameScreen game)
        {
            Game = game;
            var ui = Content.Get().CustomUI;
            var gd = GameFacade.GraphicsDevice;
            // These dedicated, smoothly upsampled copies retain the original CAS
            // pictograms and the elder's cane without changing the CAS controls.
            Child = ui.Get("age_child_hd.png").Get(gd);
            Adult = ui.Get("age_adult_hd.png").Get(gd);
            Elder = ui.Get("age_elder_hd.png").Get(gd);
            Px = TextureGenerator.GetPxWhite(gd);

            Title = new UILabel();
            Title.CaptionStyle = Title.CaptionStyle.Clone();
            Title.CaptionStyle.Size = 21;
            Title.CaptionStyle.Color = UIStyle.Current.Text;
            Title.Alignment = TextAlignment.Center | TextAlignment.Top;
            Title.Size = new Vector2(WIDTH, 28);
            Title.Position = new Vector2(0, 14);
            Add(Title);

            Days = new UILabel();
            Days.CaptionStyle = Days.CaptionStyle.Clone();
            Days.CaptionStyle.Size = 12;
            Days.CaptionStyle.Color = UIStyle.Current.SecondaryText;
            Days.Alignment = TextAlignment.Center | TextAlignment.Top;
            Days.Size = new Vector2(WIDTH, 14);
            Days.Position = new Vector2(0, 82);
            Add(Days);
            //hovering the age shows how old the Sim is, in days
            ListenForMouse(new Rectangle(0, 30, WIDTH, 46), (type, state) => { });
            UIUtils.GiveTooltip(this);
        }

        //(the tooltip shows while the mouse is over the icons and the bar)
        public override Rectangle GetBounds() => new Rectangle(0, 30, WIDTH, 46);

        public override void Update(UpdateState state)
        {
            base.Update(state);
            var vm = Game.vm;
            var sim = Game.SelectedAvatar;
            if (vm == null || sim == null || sim.IsPet) { Stage = -1; Title.Caption = Days.Caption = ""; Tooltip = null; return; }
            var today = AgingController.Today(vm.Context.Clock);
            if (today == LastDay && sim == LastSim) return; //changes once a day, or with the Sim
            LastDay = today;
            LastSim = sim;

            var settings = GlobalSettings.Default;
            var store = AgingStore.Get();
            var id = sim.GetPersonData(VMPersonDataVariable.NeighborId);
            int length;
            string age;
            if (sim.IsChild) { Stage = 0; age = "child"; length = Math.Max(1, settings.ChildhoodDays); }
            else if (store.Has(id, "elder") || AgeChange.HasElderHead(sim)) { Stage = 2; age = "elder"; length = Math.Max(1, settings.ElderDays); }
            else { Stage = 1; age = ""; length = Math.Max(1, settings.AdultLifespanDays); }
            var lived = Math.Max(0, today - (store.Peek(id, age) ?? today));
            Progress = Math.Min(1f, lived / (float)length);
            //their whole life so far, every age together: from the first day this game saw them
            var born = today;
            foreach (var stage in new[] { "child", "", "elder" }) { var d = store.Peek(id, stage); if (d != null && d.Value < born) born = d.Value; }
            var days = Math.Max(0, today - born);
            Tooltip = Lang.T(sim.Name + " : " + days + " jour" + (days > 1 ? "s" : ""), sim.Name + ": " + days + " day" + (days == 1 ? "" : "s"))
                + " · " + Lang.T(STAGES[Stage], STAGES_EN[Stage]);
            //icons and a bar only, no text
            Title.Caption = "";
            Days.Caption = "";
        }

        public override void Draw(UISpriteBatch batch)
        {
            base.Draw(batch);
            if (Stage < 0 || !GlobalSettings.Default.AgingEnabled) return;
            const float icon = 46, top = 30;
            var now = Stage == 0 ? Child : Stage == 1 ? Adult : Elder;
            var next = Stage == 0 ? Adult : Stage == 1 ? Elder : null;
            DrawIcon(batch, now, new Vector2(0, top), icon, 1f);
            if (next != null) DrawIcon(batch, next, new Vector2(WIDTH - icon, top), icon, 0.78f);

            //the days lived at this age: a progress bar between the icons, filling day after day
            var left = icon + 8;
            var right = next != null ? WIDTH - icon - 8 : WIDTH;
            const float barH = 14;
            var y = top + icon / 2 - barH / 2;
            var width = right - left;
            UIRounded.Draw(this, batch, new Vector2(left, y), new Vector2(width, barH), (int)(barH / 2), Color.Black * (0.35f * Opacity));
            if (Progress > 0)
            {
                var fill = Math.Max(barH, width * Progress); //(at least a round dot once a day has passed)
                var color = Progress > 0.85f ? UIStyle.Current.SkillNeeded : UIStyle.Current.SkillActive;
                UIRounded.Draw(this, batch, new Vector2(left, y), new Vector2(fill, barH), (int)(barH / 2), color * Opacity);
            }
        }

        private void DrawIcon(UISpriteBatch batch, Texture2D tex, Vector2 pos, float size, float alpha)
        {
            if (tex == null) return;
            var scale = size / Math.Max(tex.Width, tex.Height);
            var offset = new Vector2(size - tex.Width * scale, size - tex.Height * scale) / 2;
            var tint = Color.Lerp(Color.White, UITheme.Current.ButtonRim, 0.18f);
            DrawLocalTexture(batch, tex, null, pos + offset, new Vector2(scale), tint * (alpha * Opacity));
        }
    }
}
