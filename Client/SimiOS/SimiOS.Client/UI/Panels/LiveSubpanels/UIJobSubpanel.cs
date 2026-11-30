using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SimiOS.Client.UI.Screens;
using SimiOS.Client.UI.Model;
using SimiOS.Client.UI.Controls;
using FSO.Client.UI.Controls;
using Microsoft.Xna.Framework;
using FSO.Content;
using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics.Model;
using FSO.Common.Rendering.Framework.Model;
using FSO.Client;

namespace SimiOS.Client.UI.Panels.LiveSubpanels
{
    public class UIJobSubpanel : UISubpanel
    {
        public UILabel PerformanceTitle;
        public UIMotiveBar PerformanceBar;
        public UILabel JobTitle;
        public UILabel SalaryTitle;
        public UITwoStateButton CareerButton;

        /// <summary>
        /// The job title in the game's language: work.iff's career strings hold it per level (from 0, the first job:
        /// 2 * level + 3), and the women's titles from 23 when the track has them; the CARR chunk only has the English name.
        /// </summary>
        private static string JobTitleText(FSO.SimAntics.VMAvatar sel, short type, int level, string fallback)
        {
            var strs = Content.Get().Jobs.JobStrings(type);
            if (strs == null || level < 0) return fallback;
            var female = sel.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.Gender) != 0;
            var title = female && strs.Length > 23 + level ? strs.GetString(23 + level) : null;
            if (string.IsNullOrWhiteSpace(title)) title = strs.GetString(level * 2 + 3);
            return string.IsNullOrWhiteSpace(title) ? fallback : title;
        }

        private JobLevel LastJobLevel;

        private UISkillDisplay[] Skills;
        private string[] SkillNames = new string[]
        {
            SimiOS.Client.Utils.Lang.T("Cuisine", "Cooking"),
            SimiOS.Client.Utils.Lang.T("Mécanique", "Mechanical"),
            SimiOS.Client.Utils.Lang.T("Charisme", "Charisma"),
            SimiOS.Client.Utils.Lang.T("Forme", "Body"),
            SimiOS.Client.Utils.Lang.T("Logique", "Logic"),
            SimiOS.Client.Utils.Lang.T("Créativité", "Creativity")
        };

        private VMPersonDataVariable[] SkillInd = new VMPersonDataVariable[]
        {
            VMPersonDataVariable.CookingSkill,
            VMPersonDataVariable.MechanicalSkill,
            VMPersonDataVariable.CharismaSkill,
            VMPersonDataVariable.BodySkill,
            VMPersonDataVariable.LogicSkill,
            VMPersonDataVariable.CreativitySkill
        };

        public UIJobSubpanel(TS1GameScreen game) : base(game)
        {
            PerformanceTitle = new UILabel();
            PerformanceTitle.Caption = SimiOS.Client.Utils.Lang.T("Performance", "Performance");
            PerformanceTitle.Position = new Vector2(79, 16);
            InitLabel(PerformanceTitle);

            PerformanceBar = new UIMotiveBar();
            PerformanceBar.Position = new Vector2(79, 41);
            DynamicOverlay.Add(PerformanceBar);

            JobTitle = new UILabel();
            JobTitle.Caption = "Subway Musician";
            JobTitle.Position = new Vector2(18, 71);
            InitLabel(JobTitle);

            SalaryTitle = new UILabel();
            SalaryTitle.Caption = "Salary: §90";
            SalaryTitle.Position = new Vector2(18, 94);
            InitLabel(SalaryTitle);
            SalaryTitle.CaptionStyle.Color = UIStyle.Current.BtnActive;

            CareerButton = new UITwoStateButton(Content.Get().CustomUI.Get("blank_blue.png").Get(GameFacade.GraphicsDevice));
            CareerButton.Position = new Vector2(20, 15);
            Add(CareerButton);
            //the career's icon on the button (TS1's job icons; "The Sims: Seasons" careers from its own strip)
            CareerIcon = new UIImage() { Position = CareerButton.Position + new Vector2(4, 8), ScaleX = 1.5f, ScaleY = 1.5f, Visible = false };
            Add(CareerIcon);

            Skills = new UISkillDisplay[6];
            for (int i=0; i<6; i++)
            {
                Skills[i] = new UISkillDisplay();
                Skills[i].Position = new Vector2(334 + (i%3)*140, 35 + 60*(i/3));
                Add(Skills[i]);

                var name = new UILabel();
                name.Caption = SkillNames[i];
                name.Position = new Vector2(332 + (i % 3) * 140, 11 + 60 * (i / 3));
                InitLabel(name);
            }
        }

        public int LastPerformance;
        private UIImage CareerIcon;
        private int LastIconJob = -1;

        public override void Update(UpdateState state)
        {
            base.Update(state);

            if (Opacity < 1)
            {
                if (DynamicOverlay.GetChildren().Count > 0)
                {
                    DynamicOverlay.Remove(PerformanceBar);
                    Add(PerformanceBar);
                }
            } else
            {
                if (DynamicOverlay.GetChildren().Count == 0)
                {
                    Remove(PerformanceBar);
                    DynamicOverlay.Add(PerformanceBar);
                }
            }
            var sel = Game.SelectedAvatar;
            if (sel == null) return;
            var type = sel.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.JobType);
            var level = sel.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.JobPromotionLevel);
            var performance = sel.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.JobPerformance);

            if (type != LastIconJob)
            {
                LastIconJob = type;
                var icon = CareerIcons.Get(type);
                CareerIcon.Texture = icon;
                CareerIcon.Visible = icon != null;
            }
            var job = Content.Get().Jobs.GetJob((ushort)type);
            if (job == null)
            {
                if (LastPerformance != -200)
                {
                    JobTitle.Caption = SimiOS.Client.Utils.Lang.T("Sans emploi", "Unemployed");
                    SalaryTitle.Caption = "";
                    PerformanceBar.Visible = false;
                    PerformanceTitle.Visible = false;

                    LastJobLevel = null;
                    LastPerformance = -200;
                }
            }
            else
            {
                var myLevel = job.JobLevels[level];

                if (myLevel != LastJobLevel)
                {
                    JobTitle.Caption = JobTitleText(sel, (short)type, level, myLevel.JobName);
                    SalaryTitle.Caption = SimiOS.Client.Utils.Lang.T("Salaire : §", "Salary: §") + myLevel.Salary + " (" + ToTime(myLevel.StartTime) + "-" + ToTime(myLevel.EndTime) + ")";

                    LastJobLevel = myLevel;
                }

                if (LastPerformance != performance)
                {
                    PerformanceBar.Visible = true;
                    PerformanceTitle.Visible = true;
                    PerformanceBar.MotiveValue = performance;
                    LastPerformance = performance;
                }
                for (int i = 0; i < 6; i++)
                    Skills[i].Needed = myLevel.MinRequired[i + 1] / 100;
            }

            for (int i = 0; i < 6; i++)
            {
                Skills[i].Value = sel.GetPersonData(SkillInd[i]) / 100;
            }
        }

        private string ToTime(int time)
        {
            return ((time > 12) ? (time - 12) : time) + ((time >= 12) ? "pm" : "am");
        }

        private void InitLabel(UILabel label)
        {
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Color = UIStyle.Current.Text;
            label.CaptionStyle.Size = 15;
            Add(label);
        }
    }

    /// <summary>
    /// The job panel's career icons: TS1's strip (UIGraphics cpanel\Buttons\JobIconMultiButton.BMP: a row per career from
    /// 0 = no job, four state columns of 28 x 22, magenta is see-through) and "The Sims: Seasons"'s
    /// seasons-career-icons.bmp in the same cells for careers 22 and up. The white state column is used.
    /// </summary>
    public static class CareerIcons
    {
        private const int CellW = 28, CellH = 22, Column = 2;
        private static Microsoft.Xna.Framework.Graphics.Texture2D Maxis, Seasons;
        private static bool Loaded;
        private static readonly Dictionary<int, Microsoft.Xna.Framework.Graphics.Texture2D> Cache = new Dictionary<int, Microsoft.Xna.Framework.Graphics.Texture2D>();

        public static Microsoft.Xna.Framework.Graphics.Texture2D Get(int career)
        {
            if (career <= 0) return null;
            if (Cache.TryGetValue(career, out var tex)) return tex;
            if (!Loaded)
            {
                Loaded = true;
                Maxis = LoadMaxis();
                Seasons = LoadSeasons();
            }
            var sheet = career >= 22 ? Seasons : Maxis;
            var row = career >= 22 ? career - 22 : career;
            tex = sheet == null ? null : Cell(sheet, row);
            Cache[career] = tex;
            return tex;
        }

        private static Microsoft.Xna.Framework.Graphics.Texture2D Cell(Microsoft.Xna.Framework.Graphics.Texture2D sheet, int row)
        {
            if ((row + 1) * CellH > sheet.Height || (Column + 1) * CellW > sheet.Width) return null;
            var data = new Color[CellW * CellH];
            sheet.GetData(0, new Rectangle(Column * CellW, row * CellH, CellW, CellH), data, 0, data.Length);
            for (int i = 0; i < data.Length; i++)
            {
                var c = data[i];
                if (c.R > 240 && c.G < 16 && c.B > 240) data[i] = Color.Transparent; //magenta key
            }
            var tex = new Microsoft.Xna.Framework.Graphics.Texture2D(GameFacade.GraphicsDevice, CellW, CellH);
            tex.SetData(data);
            return tex;
        }

        private static Microsoft.Xna.Framework.Graphics.Texture2D LoadMaxis()
        {
            try
            {
                var far = new FSO.Files.FAR1.FAR1Archive(System.IO.Path.Combine(Content.Get().TS1BasePath, "UIGraphics/UIGraphics.far"), false);
                try
                {
                    var entry = far.GetAllFarEntries().FirstOrDefault(x => x.Filename.Replace('\\', '/').EndsWith("Buttons/JobIconMultiButton.BMP", StringComparison.OrdinalIgnoreCase));
                    if (entry == null) return null;
                    using (var str = new System.IO.MemoryStream(far.GetEntry(entry)))
                        return FSO.Files.ImageLoader.FromStream(GameFacade.GraphicsDevice, str);
                }
                finally { far.Close(); }
            }
            catch (Exception) { return null; }
        }

        private static Microsoft.Xna.Framework.Graphics.Texture2D LoadSeasons()
        {
            try
            {
                //in Content/TS1Extra/seasons_content.far
                var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(FSO.Common.FSOEnvironment.ContentDir, "TS1Extra", "seasons_content.far"));
                if (!System.IO.File.Exists(path)) return null;
                var far = new FSO.Files.FAR1.FAR1Archive(path, false);
                try
                {
                    var entry = far.GetAllFarEntries().FirstOrDefault(x => string.Equals(x.Filename, "seasons-career-icons.bmp", StringComparison.OrdinalIgnoreCase));
                    if (entry == null) return null;
                    using (var str = new System.IO.MemoryStream(far.GetEntry(entry)))
                        return FSO.Files.ImageLoader.FromStream(GameFacade.GraphicsDevice, str);
                }
                finally { far.Close(); }
            }
            catch (Exception) { return null; }
        }
    }
}
