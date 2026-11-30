using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Model;
using FSO.Common;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.Content;
using FSO.HIT;
using FSO.LotView.RC;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using SimiOS.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SimiOS.Client.UI.Panels.Desktop
{
    public class UIDesktopUCP : UICachedContainer
    {
        // The legacy tool glyphs are tiny at macOS/Retina scale. These multipliers
        // enlarge them around their original centres without changing their slots.
        // The HD artwork is now tightly cropped around its glyph. Keep the visual
        // controls close to their original, balanced footprint instead of scaling
        // the newly full-size silhouettes a second time.
        private const float SMALL_TOOL_SCALE = 0.27f;
        private const float WALL_TOOL_SCALE = 0.86f;
        private const float FLOOR_TOOL_SCALE = 0.78f;
        public UIImage Background;
        public UIImage FriendIcon;
        public UIButton EyedropperButton;

        public UIButton LiveButton;
        public UIButton BuyButton;
        public UIButton BuildButton;
        public UIButton OptionsButton;

        public UILabel MoneyLabel;
        private UIStencilButton SeasonButton;
        private int LastSeason = -2;
        public UILabel TimeLabel;
        public UILabel TimeLabelShadow;
        public UILabel FriendsLabel;
        public UILabel FriendsLabelShadow;
        public UILabel FloorLabel;
        public UILabel FloorLabelShadow;

        public UIButton RoofButton;
        public UIButton WallsUpButton;
        public UIButton WallsCutButton;
        public UIButton WallsDownButton;

        public UIButton FloorUpButton;
        public UIButton FloorDownButton;

        public UIButton ZoomInButton;
        public UIButton ZoomOutButton;
        public UIButton RotateCWButton;
        public UIButton RotateCCWButton;

        public UIButton[] SpeedButtons;

        private TS1GameScreen Game;
        private SimiOS.Client.UI.Controls.UIUndoButton UndoButton;

        public Func<UIMainPanelMode, bool> OnModeClick;

        public string[] FloorNames = new string[]
        {
            SimiOS.Client.Utils.Lang.T("1er", "1st"),
            SimiOS.Client.Utils.Lang.T("2e", "2nd"),
            SimiOS.Client.Utils.Lang.T("3e", "3rd"),
            SimiOS.Client.Utils.Lang.T("4e", "4th"),
            SimiOS.Client.Utils.Lang.T("5e", "5th")
        };

        public static Dictionary<int, int> RemapSpeed = new Dictionary<int, int>()
        {
            {0, 4}, //pause
            {1, 1}, //1 speed
            {3, 2}, //2 speed
            {10, 3}, //3 speed
        };

        public static Dictionary<int, int> ReverseRemap = RemapSpeed.ToDictionary(x => x.Value, x => x.Key);

        public UIDesktopUCP(TS1GameScreen screen)
        {
            Game = screen;
            var ui = Content.Get().CustomUI;
            var gd = GameFacade.GraphicsDevice;
            var sDir = new Vector3(0, 2, 0.5f);

            Background = new UIImage(UITheme.Tint(ui.Get("d_live_bg.png").Get(gd), "d_live_bg.png"));
            Background.BlockInput(); //clicks on the panel must not reach the lot behind
            Add(Background);

            FriendIcon = new UIImage(UITheme.Tint(ui.Get("d_live_friend.png").Get(gd), "d_live_friend.png")) { Position = new Vector2(156, 186) };
            Add(FriendIcon);

            // Eyedropper button - visible in Buy and Build modes
            Add(EyedropperButton = new UIStencilButton(UITheme.Tint(ui.Get("d_live_eyedropper.png").Get(gd), "d_live_eyedropper.png"))
            {
                Position = new Vector2(155, 164),
                Shadow = true,
                ShadowParam = sDir,
                Tooltip = SimiOS.Client.Utils.Lang.T("Pipette (E)", "Eyedropper Tool (E)")
            });
            EyedropperButton.OnButtonClick += ToggleEyedropper;
            EyedropperButton.Visible = false; // Hidden by default (LIVE mode)

            Add(LiveButton = new UIButton(UITheme.Tint(ui.Get("d_live_live.png").Get(gd), "d_live_live.png")) { Position = new Vector2(15, 2), Tooltip = SimiOS.Client.Utils.Lang.T("Mode vie", "Live Mode") });
            Add(BuyButton = new UIButton(UITheme.Tint(ui.Get("d_live_buy.png").Get(gd), "d_live_buy.png")) { Position = new Vector2(107, 27), Tooltip = SimiOS.Client.Utils.Lang.T("Mode achat", "Buy Mode") });
            Add(BuildButton = new UIButton(UITheme.Tint(ui.Get("d_live_build.png").Get(gd), "d_live_build.png")) { Position = new Vector2(179, 80), Tooltip = SimiOS.Client.Utils.Lang.T("Mode construction", "Build Mode") });
            //(the buy and build icons are drawn at twice their size, for sharp edges on Retina screens)
            BuyButton.ScaleX = BuyButton.ScaleY = 0.5f;
            BuildButton.ScaleX = BuildButton.ScaleY = 0.5f;
            //build and buy mode: undo the last change (up to 5)
            UndoButton = new SimiOS.Client.UI.Controls.UIUndoButton { Position = new Vector2(184, 162), Visible = false };
            UndoButton.OnStateChanged += () => Invalidate();
            Add(UndoButton);
            Add(OptionsButton = new UIButton(UITheme.Tint(ui.Get("d_live_opt.png").Get(gd), "d_live_opt.png")) { Position = new Vector2(242, 165), Tooltip = SimiOS.Client.Utils.Lang.T("Options", "Options") });
            OptionsButton.ScaleX = OptionsButton.ScaleY = 0.5f; //(drawn at twice its size, as buy and build)

            Add(FloorUpButton = new UIStencilButton(UITheme.Tint(ui.Get("d_live_floorup.png").Get(gd), "d_live_floorup.png")) { Position = new Vector2(21, 151), ScaleX = FLOOR_TOOL_SCALE, ScaleY = FLOOR_TOOL_SCALE, Shadow = true, ShadowParam = sDir, Tooltip = SimiOS.Client.Utils.Lang.T("Étage supérieur", "Floor Up") });
            Add(FloorDownButton = new UIStencilButton(UITheme.Tint(ui.Get("d_live_floordown.png").Get(gd), "d_live_floordown.png")) { Position = new Vector2(22, 200), ScaleX = FLOOR_TOOL_SCALE, ScaleY = FLOOR_TOOL_SCALE, Shadow = true, ShadowParam = sDir, Tooltip = SimiOS.Client.Utils.Lang.T("Étage inférieur", "Floor Down") });

            Add(RoofButton = new UIStencilButton(UITheme.Tint(ui.Get("d_live_w1.png").Get(gd), "d_live_w1.png")) { Position = new Vector2(11, 115), ScaleX = WALL_TOOL_SCALE, ScaleY = WALL_TOOL_SCALE, Shadow = true, ShadowParam = sDir, Tooltip = SimiOS.Client.Utils.Lang.T("Toit", "Roof") });
            Add(WallsUpButton = new UIStencilButton(UITheme.Tint(ui.Get("d_live_w2.png").Get(gd), "d_live_w2.png")) { Position = new Vector2(48, 102), ScaleX = WALL_TOOL_SCALE, ScaleY = WALL_TOOL_SCALE, Shadow = true, ShadowParam = sDir, Tooltip = SimiOS.Client.Utils.Lang.T("Murs levés", "Walls Up") });
            Add(WallsCutButton = new UIStencilButton(UITheme.Tint(ui.Get("d_live_w3.png").Get(gd), "d_live_w3.png")) { Position = new Vector2(89, 105), ScaleX = WALL_TOOL_SCALE, ScaleY = WALL_TOOL_SCALE, Shadow = true, ShadowParam = sDir, Tooltip = SimiOS.Client.Utils.Lang.T("Murs coupés", "Walls Cutaway") });
            Add(WallsDownButton = new UIStencilButton(UITheme.Tint(ui.Get("d_live_w4.png").Get(gd), "d_live_w4.png")) { Position = new Vector2(125, 120), ScaleX = WALL_TOOL_SCALE, ScaleY = WALL_TOOL_SCALE, Shadow = true, ShadowParam = sDir, Tooltip = SimiOS.Client.Utils.Lang.T("Murs baissés", "Walls Down") });

            // The circular bezel in d_live_bg is centred at (100, 185). Place all
            // four icon centres at the same 23px radius around that point.
            var cameraCenter = new Vector2(100, 185);
            var cameraHalfIcon = new Vector2(108 * SMALL_TOOL_SCALE / 2);
            Add(ZoomInButton = new UIStencilButton(UITheme.Tint(ui.Get("d_live_zoomp.png").Get(gd), "d_live_zoomp.png")) { Position = cameraCenter + new Vector2(0, -23) - cameraHalfIcon, ScaleX = SMALL_TOOL_SCALE, ScaleY = SMALL_TOOL_SCALE, Tooltip = SimiOS.Client.Utils.Lang.T("Zoom avant", "Zoom In") });
            Add(ZoomOutButton = new UIStencilButton(UITheme.Tint(ui.Get("d_live_zoomm.png").Get(gd), "d_live_zoomm.png")) { Position = cameraCenter + new Vector2(0, 23) - cameraHalfIcon, ScaleX = SMALL_TOOL_SCALE, ScaleY = SMALL_TOOL_SCALE, Tooltip = SimiOS.Client.Utils.Lang.T("Zoom arrière", "Zoom Out") });
            Add(RotateCWButton = new UIStencilButton(UITheme.Tint(ui.Get("d_live_rotcw.png").Get(gd), "d_live_rotcw.png")) { Position = cameraCenter + new Vector2(-23, 0) - cameraHalfIcon, ScaleX = SMALL_TOOL_SCALE, ScaleY = SMALL_TOOL_SCALE, Tooltip = SimiOS.Client.Utils.Lang.T("Rotation horaire", "Rotate Clockwise") });
            Add(RotateCCWButton = new UIStencilButton(UITheme.Tint(ui.Get("d_live_rotccw.png").Get(gd), "d_live_rotccw.png")) { Position = cameraCenter + new Vector2(23, 0) - cameraHalfIcon, ScaleX = SMALL_TOOL_SCALE, ScaleY = SMALL_TOOL_SCALE, Tooltip = SimiOS.Client.Utils.Lang.T("Rotation antihoraire", "Rotate Counter-Clockwise") });

            SpeedButtons = new UIButton[4];
            var speedTooltips = new string[] { SimiOS.Client.Utils.Lang.T("Vitesse normale", "Normal Speed"), SimiOS.Client.Utils.Lang.T("Rapide", "Fast"), SimiOS.Client.Utils.Lang.T("Très rapide", "Ultra Fast"), SimiOS.Client.Utils.Lang.T("Pause", "Pause") };
            for (int i=0; i<4; i++)
            {
                Add(SpeedButtons[i] = new UIStencilButton(UITheme.Tint(ui.Get($"d_live_speed{i+1}.png").Get(gd), $"d_live_speed{i+1}.png"))
                {
                    // Array indices retain their speed meanings; pause is displayed first.
                    Position = new Vector2(new[] { 183f, 212f, 244f, 155f }[i], 243),
                    ScaleX = 0.68f,
                    ScaleY = 0.68f,
                    Shadow = true,
                    ShadowParam = sDir,
                    Tooltip = speedTooltips[i]
                });
                var speed = i + 1;
                SpeedButtons[i].OnButtonClick += (btn) => SpeedClicked(speed);
            }

            // The current speed/wall mode stays visibly pressed. Floor controls
            // darken while held and retain their existing disabled-floor feedback.
            foreach (var button in new[] { RoofButton, WallsUpButton, WallsCutButton, WallsDownButton, FloorUpButton, FloorDownButton }.Concat(SpeedButtons))
                ((UIStencilButton)button).DarkenOnActive = true;

            var largeStyle = TextStyle.DefaultLabel.Clone();
            largeStyle.Size = 15;
            largeStyle.Color = UIStyle.Current.DialogTitle;
            //on the panel recoloured to a dark theme (navy), the money needs light text to stay readable
            if (UITheme.Current.Id == "magic") largeStyle.Color = UITheme.Current.Title;

            var whiteStyle = TextStyle.DefaultLabel.Clone();
            whiteStyle.Size = 11; //(the date and time fit inside the clock's frame)
            whiteStyle.Color = UIStyle.Current.Text;

            var shadowStyle = TextStyle.DefaultLabel.Clone();
            shadowStyle.Size = 11;
            shadowStyle.Color = Color.Black * 0.5f;

            var friendStyle = TextStyle.DefaultLabel.Clone();
            friendStyle.Size = 12;
            friendStyle.Color = UIStyle.Current.SecondaryText;

            Add(MoneyLabel = new UILabel()
            {
                Position = new Vector2(7, 241),
                Size = new Vector2(138, 30),
                Alignment = TextAlignment.Middle | TextAlignment.Center,
                Caption = "$0",
                CaptionStyle = largeStyle
            });

            Add(TimeLabelShadow = new UILabel()
            {
                Position = new Vector2(TimeX, 221+2),
                Size = new Vector2(114, 16),
                Alignment = TextAlignment.Middle | TextAlignment.Center,
                Caption = "12:00AM",
                CaptionStyle = shadowStyle
            });

            Add(TimeLabel = new UILabel()
            {
                Position = new Vector2(TimeX, 221),
                Size = new Vector2(114, 16),
                Alignment = TextAlignment.Middle | TextAlignment.Center,
                Caption = "12:00AM",
                CaptionStyle = whiteStyle
            });

            //the season's icon with the time (there are no months, as in The Sims 3: Seasons); a click on it (or on
            //the time) shows the calendar
            Add(SeasonButton = new UIStencilButton(SeasonIcons.Get(gd, 0, SeasonIconSize))
            {
                Position = new Vector2(SeasonIconX, 219),
                Shadow = true,
                ShadowParam = new Vector3(1, 1, 0.6f),
                Color = Color.White,
                HoverColor = new Color(255, 255, 230),
                ActiveColor = new Color(200, 200, 200),
                Visible = false
            });
            SeasonButton.OnButtonClick += (btn) => ShowSeasonCalendar();
            TimeLabel.ListenForMouse(new Rectangle(0, 0, 114, 16), (type, state) =>
            {
                if (type == FSO.Common.Rendering.Framework.IO.UIMouseEventType.MouseUp && SeasonButton.Visible) ShowSeasonCalendar();
            });

            Add(FriendsLabelShadow = new UILabel()
            {
                Position = new Vector2(176, 184+2),
                Alignment = TextAlignment.Top | TextAlignment.Left,
                Caption = "0",
                CaptionStyle = shadowStyle
            });

            Add(FriendsLabel = new UILabel()
            {
                Position = new Vector2(176, 184),
                Alignment = TextAlignment.Top | TextAlignment.Left,
                Caption = "0",
                CaptionStyle = friendStyle
            });

            Add(FloorLabelShadow = new UILabel()
            {
                Position = new Vector2(22, 182+2),
                Size = new Vector2(24, 15),
                Alignment = TextAlignment.Center | TextAlignment.Middle,
                Caption = "1st",
                CaptionStyle = shadowStyle
            });

            Add(FloorLabel = new UILabel()
            {
                Position = new Vector2(22, 182),
                Size = new Vector2(24, 15),
                Alignment = TextAlignment.Center | TextAlignment.Middle,
                Caption = "1st",
                CaptionStyle = whiteStyle
            });

            RoofButton.OnButtonClick += (btn) => SetCut(3);
            WallsUpButton.OnButtonClick += (btn) => SetCut(2);
            WallsCutButton.OnButtonClick += (btn) => SetCut(1);
            WallsDownButton.OnButtonClick += (btn) => SetCut(0);

            LiveButton.OnButtonClick += (btn) => OnModeClick?.Invoke(UIMainPanelMode.LIVE);
            BuyButton.OnButtonClick += (btn) => OnModeClick?.Invoke(UIMainPanelMode.BUY);
            BuildButton.OnButtonClick += (btn) => OnModeClick?.Invoke(UIMainPanelMode.BUILD);
            OptionsButton.OnButtonClick += (btn) => OnModeClick?.Invoke(UIMainPanelMode.OPTIONS);

            ZoomInButton.OnButtonClick += ZoomControl;
            ZoomOutButton.OnButtonClick += ZoomControl;
            RotateCWButton.OnButtonClick += RotateClockwise;
            RotateCCWButton.OnButtonClick += RotateCounterClockwise;

            FloorUpButton.OnButtonClick += (b) => { if (Game.Level < 5) Game.Level++; };
            FloorDownButton.OnButtonClick += (b) => { if (Game.Level > 1) Game.Level--; };

            Size = new Vector2(Background.Width, Background.Height);

            UpdateBuildBuy();
            UpdateMoneyDisplay();
            UpdateZoomButton();
        }

        private FSO.LotView.Utils.Camera.ICameraController GetActiveCamera()
        {
            //my god, why have you foresaken me?
            return Game.vm?.Context?.World?.State?.Cameras?.ActiveCamera;
        }

        private void ZoomControl(UIElement button)
        {
            if (GetActiveCamera()?.UseZoomHold != false && Game.InLot) return;
            Game.ZoomLevel = (Game.ZoomLevel + ((button == ZoomInButton) ? -1 : 1));
        }

        private void RotateCounterClockwise(UIElement button)
        {
            if (GetActiveCamera()?.UseRotateHold != false && Game.InLot) return;
            var newRot = (Game.Rotation - 1);
            if (newRot < 0) newRot = 3;
            Game.Rotation = newRot;
        }

        private void RotateClockwise(UIElement button)
        {
            if (GetActiveCamera()?.UseRotateHold != false && Game.InLot) return;
            Game.Rotation = (Game.Rotation + 1) % 4;
        }

        private string LastClock = "";
        private int LastSpeed = -1;
        //the time sits centred in 157..271; with the season icon it moves right to make room
        private const int TimeX = 157, SeasonIconX = 163;
        private const int TimeShift = 9, SeasonIconSize = 19;

        /// <summary>The season on lots that follow the seasons (with seasons on), else -1.</summary>
        private static int CurrentSeason(FSO.SimAntics.VM vm)
        {
            if (vm.GlobalState == null || vm.GlobalState.Length < FSO.SimAntics.Utils.VMSeasons.GlobalCount
                || !FSO.SimAntics.Utils.VMSeasons.IsSeasonalHouse(vm.GetGlobalValue(10))
                || !Utils.WeatherSettings.SeasonsOn(GlobalSettings.Default)) return -1;
            return FSO.SimAntics.Utils.VMSeasons.GetCalendar(vm).Season;
        }

        /// <summary>The icon's tooltip: "Été · jour 3 sur 7 · 18 °C".</summary>
        private static string SeasonTooltip(FSO.SimAntics.VM vm)
        {
            var cal = FSO.SimAntics.Utils.VMSeasons.GetCalendar(vm);
            var text = UISeasonClock.NameOfSeason(cal.Season) + " · " + Utils.Lang.T("jour " + cal.DayInSeason + " sur " + cal.Length, "day " + cal.DayInSeason + " of " + cal.Length);
            text += " · " + Utils.WeatherSettings.FormatTemperature(FSO.SimAntics.Utils.VMSeasons.TemperatureNow(vm));
            return text;
        }

        private void ShowSeasonCalendar() => UISeasonClock.Show(Game.vm);

        private int LastCut = -1;
        private int LastMoney = 0;
        private sbyte LastFloor = 0;
        private int LastZoom;
        public override void Update(UpdateState state)
        {
            var vm = Game.vm;
            var min = vm.Context.Clock.Minutes;
            var hour = vm.Context.Clock.Hours;

            string suffix = (hour > 11) ? "PM" : "AM";
            hour %= 12;
            if (hour == 0) hour = 12;

            //date and time, as in TS1's own clock
            var text = SimiOS.Client.Utils.WorldClock.Display(vm.Context.Clock);

            var season = CurrentSeason(vm);
            if (season != LastSeason)
            {
                LastSeason = season;
                SeasonButton.Visible = season >= 0;
                if (season >= 0) SeasonButton.Texture = SeasonIcons.Get(GameFacade.GraphicsDevice, season, SeasonIconSize);
                var x = TimeX + (season >= 0 ? TimeShift : 0);
                TimeLabel.X = x;
                TimeLabelShadow.X = x;
            }
            if (season >= 0 && text != LastClock) SeasonButton.Tooltip = SeasonTooltip(vm);

            if (text != LastClock)
            {
                LastClock = text;
                TimeLabel.Caption = text;
                TimeLabelShadow.Caption = text;
            }

            if (Game.Level != LastFloor)
            {
                LastFloor = Game.Level;
                FloorLabel.Caption = FloorNames[LastFloor - 1];
                FloorLabelShadow.Caption = FloorNames[LastFloor - 1];
                FloorDownButton.Disabled = LastFloor == 1;
                FloorUpButton.Disabled = LastFloor == 5;
            }

            var speed = RemapSpeed[Math.Max(0, vm.SpeedMultiplier)];
            if (speed != LastSpeed)
            {
                /*
                if (speed == 4) InnerBg.Texture = Content.Get().CustomUI.Get("clockinbg_pause.png").Get(GameFacade.GraphicsDevice);
                else if (LastSpeed == 4) InnerBg.Texture = Content.Get().CustomUI.Get("clockinbg.png").Get(GameFacade.GraphicsDevice);
                */

                for (int i = 0; i < 4; i++)
                {
                    SpeedButtons[i].Selected = (i + 1 == speed);
                }
                LastSpeed = speed;
            }
            
            if (LastCut != Game.LotControl.WallsMode)
            {
                LastCut = Game.LotControl.WallsMode;
                var ui = Content.Get().CustomUI;

                RoofButton.Selected = LastCut == 3;
                WallsUpButton.Selected = LastCut == 2;
                WallsCutButton.Selected = LastCut == 1;
                WallsDownButton.Selected = LastCut == 0;
            }

            var money = GetMoney();
            if (LastMoney != money)
            {
                DisplayChange(money - LastMoney);
                LastMoney = money;
                UpdateMoneyDisplay();
            }

            if (LastZoom != Game.ZoomLevel) UpdateZoomButton();

            // Sync eyedropper button state with ObjectHolder (for when it's auto-disabled after pick)
            if (EyedropperButton.Visible && Game.LotControl?.ObjectHolder != null)
            {
                EyedropperButton.Selected = Game.LotControl.ObjectHolder.EyedropperMode;
            }

            base.Update(state);

            //KEY SHORTCUTS
            var keys = state.NewKeys;
            var nofocus = state.InputManager.GetFocus() == null; // Only process shortcuts when no text input has focus
            if (Game.InLot)
            {
                if (nofocus && keys.Contains(Keys.F1) && !LiveButton.Disabled) OnModeClick?.Invoke(UIMainPanelMode.LIVE);
                if (nofocus && keys.Contains(Keys.F2) && !BuyButton.Disabled) OnModeClick?.Invoke(UIMainPanelMode.BUY);
                if (nofocus && keys.Contains(Keys.F3) && !BuildButton.Disabled) OnModeClick?.Invoke(UIMainPanelMode.BUILD);
                if (nofocus && keys.Contains(Keys.F4)) OnModeClick?.Invoke(UIMainPanelMode.OPTIONS); // Options Panel

                // E key for eyedropper (only in Buy/Build mode and when no text input is focused)
                if (nofocus && keys.Contains(Keys.E) && EyedropperButton.Visible)
                {
                    ToggleEyedropper(EyedropperButton);
                }

                if (nofocus)
                {
                    var world = Game.vm.Context.World;
                    var cameras = world.State.Cameras;
                    var activeCamera = cameras.ActiveCamera;
                    if (activeCamera.UseRotateHold)
                    {
                        //if the zoom or rotation buttons are down, gradually change their values.
                        var cam = Game.vm.Context.World.State.Cameras.Camera3D;
                        if (RotateCWButton.IsDown || state.KeyboardState.IsKeyDown(Keys.OemPeriod)) cam.RotationX += 2f / FSOEnvironment.RefreshRate;
                        if (RotateCCWButton.IsDown || state.KeyboardState.IsKeyDown(Keys.OemComma)) cam.RotationX -= 2f / FSOEnvironment.RefreshRate;
                    }
                    else
                    {
                        if (keys.Contains(Keys.OemComma)) RotateCounterClockwise(null);
                        if (keys.Contains(Keys.OemPeriod)) RotateClockwise(null);
                    }
                    if (activeCamera.UseZoomHold)
                    {
                        if (ZoomInButton.IsDown || (state.KeyboardState.IsKeyDown(Keys.OemPlus) && !state.CtrlDown)) Game.LotControl.TargetZoom = Math.Max(0.25f, Math.Min(Game.LotControl.TargetZoom + 1f / FSOEnvironment.RefreshRate, 2));
                        if (ZoomOutButton.IsDown || (state.KeyboardState.IsKeyDown(Keys.OemMinus) && !state.CtrlDown)) Game.LotControl.TargetZoom = Math.Max(0.25f, Math.Min(Game.LotControl.TargetZoom - 1f / FSOEnvironment.RefreshRate, 2));
                    }
                    else
                    {
                        if (keys.Contains(Keys.OemPlus) && !state.CtrlDown && !ZoomInButton.Disabled) { Game.ZoomLevel -= 1; UpdateZoomButton(); }
                        if (keys.Contains(Keys.OemMinus) && !state.CtrlDown && !ZoomOutButton.Disabled) { Game.ZoomLevel += 1; UpdateZoomButton(); }
                    }
                    if (keys.Contains(Keys.PageDown)) { if (Game.Level > 1) Game.Level--; }
                    if (keys.Contains(Keys.PageUp)) { if (Game.Level < 5) Game.Level++; }
                    if (keys.Contains(Keys.Home)) UpdateWallsViewKeyHandler(1);
                    if (keys.Contains(Keys.End)) UpdateWallsViewKeyHandler(0);
                }
            }
        }

        private void UpdateWallsViewKeyHandler(int type)
        {
            var mode = Game.LotControl.WallsMode;
            switch (type)
            {
                case 0:
                    if (mode > 0) Game.LotControl.WallsMode -= 1;
                    break;
                case 1:
                    if (mode < 3) Game.LotControl.WallsMode += 1;
                    break;
            }
        }

        public void UpdateZoomButton()
        {
            ZoomInButton.Disabled = (!Game.InLot) || (!FSOEnvironment.Enable3D && (Game.ZoomLevel == 1));
            ZoomOutButton.Disabled = (!FSOEnvironment.Enable3D && (Game.ZoomLevel == 3));
            LastZoom = Game.ZoomLevel;
        }

        private void ToggleEyedropper(UIElement btn)
        {
            var holder = Game.LotControl.ObjectHolder;
            holder.EyedropperMode = !holder.EyedropperMode;
            EyedropperButton.Selected = holder.EyedropperMode;
        }

        private UIMainPanelMode CurrentMode = UIMainPanelMode.LIVE;

        /// <summary>A speed button: in buy, build or options mode, a play speed goes back to live mode and plays (no need to click live mode first).</summary>
        public void SpeedClicked(int speed)
        {
            if (speed != 4 && (CurrentMode == UIMainPanelMode.BUY || CurrentMode == UIMainPanelMode.BUILD || CurrentMode == UIMainPanelMode.OPTIONS) && !LiveButton.Disabled)
            {
                OnModeClick?.Invoke(UIMainPanelMode.LIVE);
                if (Game.vm.SpeedMultiplier == -1) Game.vm.SpeedMultiplier = 0; //(buy/build mode's lock, lifted: live mode now)
            }
            SwitchSpeed(speed);
        }

        public void SetMode(UIMainPanelMode mode)
        {
            CurrentMode = mode;
            LiveButton.Selected = mode == UIMainPanelMode.LIVE;
            BuyButton.Selected = mode == UIMainPanelMode.BUY;
            BuildButton.Selected = mode == UIMainPanelMode.BUILD;
            OptionsButton.Selected = mode == UIMainPanelMode.OPTIONS;

            // Show eyedropper in BUY and BUILD modes
            EyedropperButton.Visible = (mode == UIMainPanelMode.BUY || mode == UIMainPanelMode.BUILD);
            UndoButton.Visible = EyedropperButton.Visible;
            Invalidate();
            // Reset selection when changing modes
            if (!EyedropperButton.Visible)
            {
                EyedropperButton.Selected = false;
                if (Game.LotControl?.ObjectHolder != null)
                    Game.LotControl.ObjectHolder.EyedropperMode = false;
            }
        }

        public void DisplayChange(int change)
        {
            var newLabel = new UILabel();
            newLabel.Position = MoneyLabel.Position;
            newLabel.Y += -20f;
            newLabel.CaptionStyle = MoneyLabel.CaptionStyle.Clone();
            newLabel.CaptionStyle.Size = 15;
            newLabel.CaptionStyle.Color = (change > 0) ? UIStyle.Current.Text : UIStyle.Current.NegMoney;
            newLabel.Alignment = FSO.Client.UI.Framework.TextAlignment.Right | FSO.Client.UI.Framework.TextAlignment.Middle;
            newLabel.Size = MoneyLabel.Size;

            newLabel.Caption = ((change > 0) ? "+" : "-") + "§" + Math.Abs(change);
            DynamicOverlay.Add(newLabel);

            GameFacade.Screens.Tween.To(newLabel, 1.5f, new Dictionary<string, float>() { { "Y", newLabel.Y-30 }, { "Opacity", 0 } });
            GameThread.SetTimeout(() => { Remove(newLabel); }, 1500);
        }

        private void UpdateMoneyDisplay()
        {
            MoneyLabel.Caption = "§" + LastMoney.ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat);
            MoneyLabel.Visible = Game.vm.GetGlobalValue(32) == 0;
        }

        private int GetMoney()
        {
            return Game.ActiveFamily?.Budget ?? 0;
        }

        public void UpdateBuildBuy()
        {
            var bbEnable = Game.vm.Context.Architecture.BuildBuyEnabled;
            BuyButton.Disabled = !bbEnable;
            BuildButton.Disabled = !bbEnable;
            LiveButton.Disabled = Game.vm.GetGlobalValue(32) != 0;
        }

        public void SetCut(int cut)
        {
            Game.LotControl.World.State.DrawRoofs = (cut == 3);
            Game.LotControl.WallsMode = cut;
        }

        public void SwitchSpeed(int speed)
        {
            var vm = Game.vm;
            if (vm.SpeedMultiplier == -1) return;
            switch (vm.SpeedMultiplier)
            {
                case 0:
                    switch (speed)
                    {
                        case 1:
                            HITVM.Get().PlaySoundEvent(UISounds.SpeedPTo1); break;
                        case 2:
                            HITVM.Get().PlaySoundEvent(UISounds.SpeedPTo2); break;
                        case 3:
                            HITVM.Get().PlaySoundEvent(UISounds.SpeedPTo3); break;
                    }
                    break;
                case 1:
                    switch (speed)
                    {
                        case 4:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed1ToP); break;
                        case 2:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed1To2); break;
                        case 3:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed1To3); break;
                    }
                    break;
                case 3:
                    switch (speed)
                    {
                        case 4:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed2ToP); break;
                        case 1:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed2To1); break;
                        case 3:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed2To3); break;
                    }
                    break;
                case 10:
                    switch (speed)
                    {
                        case 4:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed3ToP); break;
                        case 1:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed3To1); break;
                        case 2:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed3To2); break;
                    }
                    break;
            }

            switch (speed)
            {
                case 4: vm.SpeedMultiplier = 0; break;
                case 1: vm.SpeedMultiplier = 1; break;
                case 2: vm.SpeedMultiplier = 3; break;
                case 3: vm.SpeedMultiplier = 10; break;
            }
        }
    }
}
