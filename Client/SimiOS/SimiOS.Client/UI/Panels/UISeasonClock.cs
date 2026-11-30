using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.SimAntics;
using FSO.SimAntics.Utils;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.Utils;
using System;

namespace SimiOS.Client.UI.Panels
{
    /// <summary>
    /// The calendar of "The Sims: Seasons", drawn as a 70s flip clock: an orange case with a chrome frame and a black
    /// face, the season on the left flap (its icon, its name in small like the clock's "pm"), the day of the season on the
    /// right one (big digits) and a little drum next to it with yesterday, today and tomorrow. The holidays and the next
    /// season are written under the clock. A click (or Escape) closes it.
    /// </summary>
    public class UISeasonClock : UIContainer
    {
        private const int W = 660, H = 300;
        private static readonly Color Orange = new Color(232, 108, 26), OrangeLight = new Color(250, 140, 52), OrangeDark = new Color(176, 72, 12);
        private static readonly Color Chrome = new Color(222, 226, 232), ChromeDark = new Color(140, 146, 156);
        private static readonly Color Face = new Color(30, 30, 32), Flap = new Color(42, 42, 45), FlapTop = new Color(52, 52, 56);

        private readonly VMSeasons.Calendar Cal;
        private readonly Texture2D Px, Icon;
        private readonly UILabel Day, SeasonName, DrumPrev, DrumNow, DrumNext, Line1, Line2, Title;
        private bool Closing;

        private static UISeasonClock Open;
        public static void Show(VM vm)
        {
            if (Open != null) return; //one at a time
            Open = new UISeasonClock(vm);
            UIScreen.GlobalShowDialog(Open, true);
        }

        private static string[] SeasonNames => new[] { Lang.T("Été", "Summer"), Lang.T("Automne", "Autumn"), Lang.T("Hiver", "Winter"), Lang.T("Printemps", "Spring") };

        public UISeasonClock(VM vm)
        {
            Cal = VMSeasons.GetCalendar(vm);
            var gd = GameFacade.GraphicsDevice;
            Px = TextureGenerator.GetPxWhite(gd);
            Icon = SeasonIcons.Get(gd, Cal.Season, 112);

            Title = MakeLabel(22, Color.White, TextAlignment.Center | TextAlignment.Middle, new Vector2(0, -52), new Vector2(W, 30));
            Title.Caption = Lang.T("Calendrier", "Calendar");

            //left flap: the season's name in small, under the icon (drawn in Draw)
            SeasonName = MakeLabel(20, Color.White, TextAlignment.Center | TextAlignment.Middle, new Vector2(70, 196), new Vector2(210, 26));
            SeasonName.Caption = SeasonNames[Cal.Season].ToUpperInvariant();

            //right flap: the day of the season
            Day = MakeLabel(120, Color.White, TextAlignment.Center | TextAlignment.Middle, new Vector2(318, 66), new Vector2(210, 160));
            Day.Caption = Cal.DayInSeason.ToString("00");

            //the drum: yesterday, today, tomorrow (day numbers of this season)
            Func<int, string> drumDay = (d) => (((d - 1) % Cal.Length + Cal.Length) % Cal.Length + 1).ToString("00");
            DrumNext = MakeLabel(15, new Color(170, 170, 170), TextAlignment.Center | TextAlignment.Middle, new Vector2(548, 92), new Vector2(44, 22));
            DrumNow = MakeLabel(17, Color.Black, TextAlignment.Center | TextAlignment.Middle, new Vector2(548, 136), new Vector2(44, 24));
            DrumPrev = MakeLabel(15, new Color(170, 170, 170), TextAlignment.Center | TextAlignment.Middle, new Vector2(548, 182), new Vector2(44, 22));
            DrumNext.Caption = drumDay(Cal.DayInSeason + 1);
            DrumNow.Caption = drumDay(Cal.DayInSeason);
            DrumPrev.Caption = drumDay(Cal.DayInSeason - 1);

            //under the clock: the holidays and the next season
            var holidays = new[] { Lang.T("vacances d'été", "summer holidays"), Lang.T("vacances d'automne", "autumn holidays"),
                Lang.T("vacances d'hiver", "winter holidays"), Lang.T("vacances de printemps", "spring holidays") };
            var h = holidays[Cal.Season];
            string first;
            if (!Cal.Controller) first = Lang.T("Pas de vacances sans le contrôleur des saisons.", "No holidays without the Seasons Controller.");
            else if (Cal.Holiday) first = Lang.T("Aujourd'hui : " + h + ", ni école ni travail.", "It's the " + h + " today: no school or work.");
            else if (Cal.DaysToHoliday == 1) first = Lang.T("Demain : " + h + ", ni école ni travail.", "The " + h + " start tomorrow: no school or work.");
            else if (Cal.DaysToHoliday > 1) first = Lang.T("Les " + h + " commencent dans " + Cal.DaysToHoliday + " jours.", "The " + h + " start in " + Cal.DaysToHoliday + " days.");
            else first = Lang.T("Plus de vacances cette saison.", "No more holidays this season.");
            var next = SeasonNames[(Cal.Season + 1) % 4];
            string second = Cal.Forced ? Lang.T("Saison réglée sur le thermostat.", "Season set on the thermostat.")
                : Cal.DaysToNextSeason == 1 ? Lang.T(next + " commence demain.", next + " begins tomorrow.")
                : Lang.T(next + " commence dans " + Cal.DaysToNextSeason + " jours.", next + " begins in " + Cal.DaysToNextSeason + " days.");
            Line1 = MakeLabel(20, Color.White, TextAlignment.Center | TextAlignment.Middle, new Vector2(0, H + 26), new Vector2(W, 28));
            Line2 = MakeLabel(20, new Color(255, 214, 170), TextAlignment.Center | TextAlignment.Middle, new Vector2(0, H + 56), new Vector2(W, 28));
            Line1.Caption = first;
            Line2.Caption = second;
        }

        private UILabel MakeLabel(int size, Color color, TextAlignment align, Vector2 pos, Vector2 boxSize)
        {
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = size;
            label.CaptionStyle.Color = color;
            label.Alignment = align;
            label.Position = pos;
            label.Size = boxSize;
            Add(label);
            return label;
        }

        private void Close()
        {
            if (Closing) return;
            Closing = true;
            if (Open == this) Open = null;
            UIScreen.RemoveDialog(this);
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            var screen = UIScreen.Current;
            if (screen != null) Position = new Vector2((screen.ScreenWidth - W) / 2, (screen.ScreenHeight - H) / 2 - 20);
            var mouse = state.MouseState;
            if (state.NewKeys.Contains(Microsoft.Xna.Framework.Input.Keys.Escape)) Close();
            if (mouse.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Released && WasDown) Close();
            WasDown = mouse.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed;
        }
        private bool WasDown;

        private void Box(UISpriteBatch batch, float x, float y, float w, float h, Color c)
        {
            DrawLocalTexture(batch, Px, null, new Vector2(x, y), new Vector2(w, h), c);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            //the game dims behind the clock
            var screen = UIScreen.Current;
            if (screen != null) Box(batch, -Position.X, -Position.Y, screen.ScreenWidth, screen.ScreenHeight, Color.Black * 0.55f);

            //the case: plinth, body with a light top and a dark underside, the knob on the right
            Box(batch, 70, H - 6, W - 140, 22, OrangeDark);
            Box(batch, 0, 0, W - 40, H, Orange);
            Box(batch, 0, 0, W - 40, 14, OrangeLight);
            Box(batch, 0, H - 18, W - 40, 18, OrangeDark);
            Box(batch, W - 40, 60, 34, H - 120, new Color(24, 24, 24)); //knob
            Box(batch, W - 40, 60, 6, H - 120, new Color(60, 60, 60));
            Box(batch, W - 10, 120, 6, 60, new Color(90, 90, 90));

            //chrome frame and the black face
            Box(batch, 22, 26, W - 84, H - 52, Chrome);
            Box(batch, 22, H - 34, W - 84, 8, ChromeDark);
            Box(batch, 30, 34, W - 100, H - 68, Face);

            //the two flaps: a split across the middle, the top half a little lighter
            foreach (var x in new[] { 70, 318 })
            {
                Box(batch, x - 4, 62, 218, 176, new Color(14, 14, 15));
                Box(batch, x, 66, 210, 84, FlapTop);
                Box(batch, x, 150, 210, 84, Flap);
                Box(batch, x, 148, 210, 3, new Color(12, 12, 12)); //the split
                Box(batch, x + 100, 60, 10, 6, new Color(80, 80, 84)); //the hinge on top
            }

            //the drum, with today on a white tab
            Box(batch, 546, 78, 48, 144, new Color(18, 18, 20));
            Box(batch, 548, 134, 44, 28, new Color(236, 236, 236));

            //the season's icon on the left flap
            if (Icon != null) DrawLocalTexture(batch, Icon, null, new Vector2(70 + 105 - 56, 72), new Vector2(112f / Icon.Width, 112f / Icon.Height), Color.White);

            //the glass: a soft reflection across the top of the face
            Box(batch, 30, 34, W - 100, 22, Color.White * 0.06f);

            base.Draw(batch);
        }
    }
}
