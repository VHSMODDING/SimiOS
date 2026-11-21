using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.SimAntics.Model;
using Microsoft.Xna.Framework;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using SimiOS.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FSO.Common.Rendering.Framework.Model;

namespace SimiOS.Client.UI.Panels.LiveSubpanels
{
    public class UIMotiveSubpanel : UISubpanel
    {
        public UIMotiveBar[] MotiveDisplays;
        private UIAgeDisplay Age;

        public UIMotiveSubpanel(TS1GameScreen game) : base (game)
        {
            MotiveDisplays = new UIMotiveBar[8];
            for (int i=0; i<8; i++)
            {
                var d = new UIMotiveBar();
                d.Position = new Vector2(17 + (i%4)*180, 36+(i/4) * 60);
                Add(d);
                MotiveDisplays[i] = d;

                var l = new UILabel();
                l.CaptionStyle = l.CaptionStyle.Clone();
                l.CaptionStyle.Size = 15;
                l.CaptionStyle.Color = UIStyle.Current.Text;
                l.Alignment = FSO.Client.UI.Framework.TextAlignment.Bottom;
                l.Size = new Vector2(1);
                l.Position = new Vector2(17 + (i % 4) * 180, 30 + (i / 4) * 60);
                l.Caption = MotiveName(i);
                Add(l);
            }

            //the selected Sim's age, at the right end of the panel (redrawn every frame, like the bars)
            Age = new UIAgeDisplay(game);
            DynamicOverlay.Add(Age);
            PlaceAge();
            
        }

        /// <summary>
        /// A need's name in the game's language: the game's own words, from its catalog ratings ("Hunger: %d"...,
        /// in every language it was released in); Social isn't among them.
        /// </summary>
        private static FSO.Files.Formats.IFF.Chunks.STR Ratings;
        private static string MotiveName(int i)
        {
            int[] rating = { 0, 1, 2, 3, 4, 5, -1, 6 }; //(the panel's order: hunger, comfort, hygiene, bladder, energy, fun, social, room)
            if (rating[i] >= 0)
            {
                string str = null;
                try
                {
                    //(read from the game's file in the language set now: the client's string tables are read at startup)
                    if (Ratings == null)
                    {
                        var iff = new FSO.Files.Formats.IFF.IffFile(System.IO.Path.Combine(FSO.Content.Content.TS1HybridBasePath, "GameData/UIText.iff"));
                        Ratings = iff.Get<FSO.Files.Formats.IFF.Chunks.STR>(160);
                    }
                    str = Ratings?.GetString(rating[i], FSO.Files.Formats.IFF.Chunks.STRLangCode.Default); //(160 is also an animation table number: ask for the text)
                }
                catch (Exception e) { SimiOS.Client.Utils.TestMode.Log("motive names: " + e.Message); }
                if (!string.IsNullOrEmpty(str) && str != "***MISSING***")
                {
                    var name = System.Text.RegularExpressions.Regex.Replace(str, @"\s*:?\s*%d\s*$", "").Trim();
                    if (name.Length > 0) return name;
                }
            }
            else return SimiOS.Client.Utils.Lang.Pick("Social", "Social", "Sozial", "Social", "Socialità", "Sociaal", "Social", "Socialt");
            return GameFacade.Strings.GetString("f102", (i + 1).ToString());
        }

        private void PlaceAge()
        {
            Age.Position = new Vector2(Math.Max(17 + 4 * 180 + 20, Size.X - UIAgeDisplay.WIDTH - 120), 6); //(clear of the bar's close arrow)
        }

        public override void GameResized()
        {
            base.GameResized();
            PlaceAge();
        }


        public override void Update(UpdateState state)
        {
            UpdateMotives();
            base.Update(state);
            //the needs move before the player's eyes, smoothly (the bars glide, their arrows scroll): redraw at every
            //frame while shown (the panel keeps a cached picture of itself, and so may whatever holds it)
            if (Visible) Invalidate();
            if (Opacity < 1)
            {
                if (DynamicOverlay.GetChildren().Count > 0)
                {
                    foreach (var m in MotiveDisplays)
                    {
                        DynamicOverlay.Remove(m);
                        Add(m);
                    }
                }
                Invalidated = true; //(this panel's own cached picture, with the needs in it)
                Invalidate();
            } else
            {
                if (DynamicOverlay.GetChildren().Count == 0)
                {
                    foreach (var m in MotiveDisplays)
                    {
                        Remove(m);
                        DynamicOverlay.Add(m);
                        Invalidate();
                    }
                }
            }
        }

        private void UpdateMotives()
        {
            if (Game.SelectedAvatar == null) return;
            MotiveDisplays[0].MotiveValue = Game.SelectedAvatar.GetMotiveData(VMMotive.Hunger);
            MotiveDisplays[1].MotiveValue = Game.SelectedAvatar.GetMotiveData(VMMotive.Comfort);
            MotiveDisplays[2].MotiveValue = Game.SelectedAvatar.GetMotiveData(VMMotive.Hygiene);
            MotiveDisplays[3].MotiveValue = Game.SelectedAvatar.GetMotiveData(VMMotive.Bladder);
            MotiveDisplays[4].MotiveValue = Game.SelectedAvatar.GetMotiveData(VMMotive.Energy);
            MotiveDisplays[5].MotiveValue = Game.SelectedAvatar.GetMotiveData(VMMotive.Fun);
            MotiveDisplays[6].MotiveValue = Game.SelectedAvatar.GetMotiveData(VMMotive.Social);
            MotiveDisplays[7].MotiveValue = Game.SelectedAvatar.GetMotiveData(VMMotive.Room);
        }
    }
}
