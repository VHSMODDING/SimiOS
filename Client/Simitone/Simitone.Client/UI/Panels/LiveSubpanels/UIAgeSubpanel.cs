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
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.UI.Panels.LiveSubpanels
{
    /// <summary>
    /// Ages of the household's Sims, like the skills: child -> adult -> elder icons with a
    /// progress bar for the stage each Sim is in (days lived at that age / days it lasts).
    /// </summary>
    public class UIAgeSubpanel : UISubpanel
    {
        private const int LEFT = 330, NAME_W = 110, ICON = 28, BAR_W = 90, DAYS_W = 90, COL_W = NAME_W + ICON * 3 + BAR_W * 2 + DAYS_W + 30, ROW_H = 30, ROWS = 4;
        private Texture2D Child, Adult, Elder, Px;
        private List<UILabel> Names = new List<UILabel>();
        private List<UILabel> Days = new List<UILabel>();
        private List<Row> Rows = new List<Row>();
        private int LastDay = int.MinValue;
        private string LastSims = "";

        private class Row
        {
            public int Stage;      //0 child, 1 adult, 2 elder
            public float Progress; //of the current stage
            public bool Aging;
        }

        public UIAgeSubpanel(TS1GameScreen game) : base(game)
        {
            var ui = Content.Get().CustomUI;
            var gd = GameFacade.GraphicsDevice;
            Child = ui.Get("cas_child.png").Get(gd);
            Adult = ui.Get("cas_adult.png").Get(gd);
            Elder = ui.Get("age_elder.png").Get(gd);
            Px = TextureGenerator.GetPxWhite(gd);
            for (int i = 0; i < ROWS * 2; i++)
            {
                var name = Label(14, UIStyle.Current.Text);
                name.Position = RowPos(i) + new Vector2(0, 4);
                Names.Add(name);
                var days = Label(12, UIStyle.Current.SecondaryText);
                days.Position = RowPos(i) + new Vector2(NAME_W + ICON * 3 + BAR_W * 2 + 10, 7);
                Days.Add(days);
            }
        }

        private Vector2 RowPos(int i) => new Vector2(LEFT + (i / ROWS) * COL_W, 6 + (i % ROWS) * ROW_H);

        private UILabel Label(int size, Color color)
        {
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = size;
            label.CaptionStyle.Color = color;
            Add(label);
            return label;
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            var vm = Game.vm;
            var family = Game.ActiveFamily;
            if (vm == null || family == null) return;
            var sims = vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>()
                .Where(x => !x.IsPet && family.FamilyGUIDs.Contains(x.Object.OBJ.GUID)).Take(ROWS * 2).ToList();
            var today = AgingController.Today(vm.Context.Clock);
            var key = string.Join(",", sims.Select(x => x.ObjectID));
            if (today == LastDay && key == LastSims) return; //changes once a day
            LastDay = today;
            LastSims = key;

            var settings = GlobalSettings.Default;
            var store = AgingStore.Get();
            Rows.Clear();
            for (int i = 0; i < ROWS * 2; i++)
            {
                var sim = i < sims.Count ? sims[i] : null;
                Names[i].Caption = sim?.Name ?? "";
                Days[i].Caption = "";
                if (sim == null) continue;
                var id = sim.GetPersonData(VMPersonDataVariable.NeighborId);
                var row = new Row { Aging = settings.AgingEnabled };
                int length;
                string age;
                if (sim.IsChild) { row.Stage = 0; age = "child"; length = Math.Max(1, settings.ChildhoodDays); }
                else if (store.Has(id, "elder") || AgeChange.HasElderHead(sim)) { row.Stage = 2; age = "elder"; length = Math.Max(1, settings.ElderDays); }
                else { row.Stage = 1; age = ""; length = Math.Max(1, settings.AdultLifespanDays); }
                var since = store.Peek(id, age) ?? today;
                var lived = Math.Max(0, today - since);
                row.Progress = Math.Min(1f, lived / (float)length);
                Days[i].Caption = settings.AgingEnabled ? "jour " + (lived + 1) + " / " + length : "";
                Rows.Add(row);
            }
        }

        public override void Draw(UISpriteBatch batch)
        {
            base.Draw(batch);
            for (int i = 0; i < Rows.Count; i++)
            {
                var row = Rows[i];
                var pos = RowPos(i) + new Vector2(NAME_W, 0);
                var icons = new[] { Child, Adult, Elder };
                for (int s = 0; s < 3; s++)
                {
                    //the stage the Sim is in is bright, the others faded
                    var tint = Color.White * (s == row.Stage ? Opacity : 0.35f * Opacity);
                    DrawLocalTexture(batch, icons[s], null, pos, new Vector2(ICON / (float)icons[s].Width), tint);
                    pos.X += ICON;
                    if (s == 2) break;
                    var barPos = pos + new Vector2(5, ICON / 2f - 4);
                    var fill = s < row.Stage ? 1f : (s == row.Stage ? row.Progress : 0f);
                    if (row.Stage == 2 && s == 1) fill = 1f;
                    DrawLocalTexture(batch, Px, null, barPos, new Vector2(BAR_W - 10, 8), new Color(0, 0, 0) * (0.5f * Opacity));
                    var color = (s == row.Stage && row.Progress > 0.85f) ? new Color(235, 180, 90) : new Color(120, 235, 170);
                    DrawLocalTexture(batch, Px, null, barPos, new Vector2((BAR_W - 10) * fill, 8), color * Opacity);
                    pos.X += BAR_W;
                }
                //elders: their own bar towards the end of their life
                if (row.Stage == 2)
                {
                    //an elder's remaining time, under the day count
                    var barPos = RowPos(i) + new Vector2(NAME_W + ICON * 3 + BAR_W * 2 + 10, ROW_H - 6);
                    DrawLocalTexture(batch, Px, null, barPos, new Vector2(DAYS_W - 10, 3), new Color(0, 0, 0) * (0.5f * Opacity));
                    DrawLocalTexture(batch, Px, null, barPos, new Vector2((DAYS_W - 10) * row.Progress, 3), new Color(235, 180, 90) * Opacity);
                }
            }
        }
    }
}
