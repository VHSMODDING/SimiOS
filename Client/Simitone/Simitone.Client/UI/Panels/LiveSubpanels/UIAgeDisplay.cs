using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.Content;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Simitone.Client.UI.Model;
using Simitone.Client.UI.Screens;
using Simitone.Client.Utils;
using System;

namespace Simitone.Client.UI.Panels.LiveSubpanels
{
    /// <summary>
    /// The selected Sim's age, at the right of the needs: child -> adult -> elder icons, the
    /// current stage highlighted, a progress bar for the days lived at that age, "jour X / Y".
    /// </summary>
    public class UIAgeDisplay : UIContainer
    {
        public const int ICON = 28, BAR_W = 80, WIDTH = ICON * 3 + BAR_W * 2;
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
            Child = ui.Get("cas_child.png").Get(gd);
            Adult = ui.Get("cas_adult.png").Get(gd);
            Elder = ui.Get("age_elder.png").Get(gd);
            Px = TextureGenerator.GetPxWhite(gd);

            Title = new UILabel();
            Title.CaptionStyle = Title.CaptionStyle.Clone();
            Title.CaptionStyle.Size = 15;
            Title.CaptionStyle.Color = UIStyle.Current.Text;
            Title.Position = new Vector2(0, 8);
            Add(Title);

            Days = new UILabel();
            Days.CaptionStyle = Days.CaptionStyle.Clone();
            Days.CaptionStyle.Size = 12;
            Days.CaptionStyle.Color = UIStyle.Current.SecondaryText;
            Days.Alignment = TextAlignment.Center | TextAlignment.Top;
            Days.Size = new Vector2(WIDTH, 14);
            Days.Position = new Vector2(0, 76);
            Add(Days);
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            var vm = Game.vm;
            var sim = Game.SelectedAvatar;
            if (vm == null || sim == null || sim.IsPet) { Stage = -1; Title.Caption = Days.Caption = ""; return; }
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
            Title.Caption = Lang.T("Âge · ", "Age · ") + (Lang.French ? STAGES : STAGES_EN)[Stage];
            //just the bar, which moves on every day (no day count)
            Days.Caption = settings.AgingEnabled ? "" : Lang.T("vieillissement désactivé", "aging off");
        }

        public override void Draw(UISpriteBatch batch)
        {
            base.Draw(batch);
            if (Stage < 0) return;
            var icons = new[] { Child, Adult, Elder };
            var pos = new Vector2(0, 38);
            for (int s = 0; s < 3; s++)
            {
                var tint = Color.White * (s == Stage ? Opacity : 0.35f * Opacity);
                DrawLocalTexture(batch, icons[s], null, pos, new Vector2(ICON / (float)icons[s].Width), tint);
                pos.X += ICON;
                if (s == 2) break;
                var barPos = pos + new Vector2(5, ICON / 2f - 4);
                var fill = s < Stage ? 1f : (s == Stage ? Progress : 0f);
                DrawLocalTexture(batch, Px, null, barPos, new Vector2(BAR_W - 10, 8), new Color(0, 0, 0) * (0.5f * Opacity));
                var color = (s == Stage && Progress > 0.85f) ? new Color(235, 180, 90) : Simitone.Client.UI.Model.UIStyle.Current.Accent;
                DrawLocalTexture(batch, Px, null, barPos, new Vector2((BAR_W - 10) * fill, 8), color * Opacity);
                pos.X += BAR_W;
            }
            if (Stage == 2)
            {
                //an elder's remaining time
                var barPos = new Vector2(0, 70);
                DrawLocalTexture(batch, Px, null, barPos, new Vector2(WIDTH, 3), new Color(0, 0, 0) * (0.5f * Opacity));
                DrawLocalTexture(batch, Px, null, barPos, new Vector2(WIDTH * Progress, 3), new Color(235, 180, 90) * Opacity);
            }
        }
    }
}
