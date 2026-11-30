using FSO.Client;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using FSO.SimAntics.NetPlay.Model.Commands;
using FSO.SimAntics.Primitives;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.UI.Panels;
using SimiOS.Client.UI.Panels.LiveSubpanels;
using SimiOS.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Opt-in automation for development testing, so a test run needs no clicks, keys or window focus.
    /// Nothing changes unless one of these environment variables is set:
    ///   SIMIOS_TEST_LOT=5          play this house straight away instead of showing the neighbourhood
    ///   SIMIOS_TEST_DIALOGS=auto   answer game dialogs automatically (see AnswerDialog)
    ///   SIMIOS_TEST_SCRIPT=file    run the commands in this file once the lot is ready (see RunCommand)
    ///   SIMIOS_TEST_OUT=dir        where "shot" saves screenshots (default: the working directory)
    /// Dialogs, SimAntics exceptions, the game hour and script steps are logged to the console as "TEST ..." lines.
    /// (To keep the window from taking focus on macOS, also set SDL_MAC_BACKGROUND_APP=1.)
    /// </summary>
    public static class TestMode
    {
        public static readonly bool Enabled;
        public static bool AutoDialogs;
        public static bool Quitting; //"quit": exit without the lot's save prompt

        private static int Lot;
        private static Queue<string> Script = new Queue<string>();
        private static int[] AutoWall;
        private static string OutDir;

        private static string NextText = "";
        private static byte NextAnswer = 0;
        private static int NextMapLot = 0;
        private static Func<TS1GameScreen, bool> Waiting;

        [System.Runtime.InteropServices.DllImport("libSDL2-2.0.0.dylib", CallingConvention = System.Runtime.InteropServices.CallingConvention.Cdecl)]
        private static extern void SDL_SetWindowSize(IntPtr window, int w, int h);
        private static string PendingShot;
        /// <summary>A screenshot at the next frame (any screen, e.g. the loading screen).</summary>
        public static void Shot(string name) { PendingShot = Path.Combine(OutDir ?? Environment.GetEnvironmentVariable("SIMIOS_TEST_OUT") ?? ".", name + ".png"); }
        private static FSO.SimAntics.VMEntity PlacedTest;
        private static int LastHour = -1;

        static TestMode()
        {
            int.TryParse(Environment.GetEnvironmentVariable("SIMIOS_TEST_LOT"), out Lot);
            AutoDialogs = Environment.GetEnvironmentVariable("SIMIOS_TEST_DIALOGS") == "auto";
            var script = Environment.GetEnvironmentVariable("SIMIOS_TEST_SCRIPT");
            OutDir = Environment.GetEnvironmentVariable("SIMIOS_TEST_OUT") ?? Directory.GetCurrentDirectory();

            if (script != null)
            {
                foreach (var line in File.ReadAllLines(script))
                {
                    var cmd = line.Trim();
                    if (cmd != "" && !cmd.StartsWith("#")) Script.Enqueue(cmd);
                }
                //a script can start with "lot 5" to choose its house
                if (Script.Count > 0 && Script.Peek().StartsWith("lot ")) int.TryParse(Script.Dequeue().Substring(4), out Lot);
            }
            Enabled = Lot > 0 || AutoDialogs || script != null;
        }

        public static void Log(string message)
        {
            Console.WriteLine("TEST " + message);
            if (Enabled && OutDir != null)
            {
                File.AppendAllText(Path.Combine(OutDir, "simios-test.log"), "TEST " + message + Environment.NewLine);
            }
        }

        /// <summary>
        /// The house to play instead of showing the neighbourhood, once per run.
        /// </summary>
        public static bool TakeLot(out short house)
        {
            house = (short)Lot;
            if (Lot <= 0) return false;
            Lot = 0;
            Log("playing house " + house + " (" + (long)(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds + " ms after the game started)");
            return true;
        }

        /// <summary>
        /// Logs a dialog from the VM. Returns true when test mode answered it, so the UI should not show it.
        /// </summary>
        public static bool HandleDialog(VM vm, VMDialogInfo info)
        {
            if (!Enabled) return false;
            var type = (info.Operand == null) ? VMDialogType.Message : info.Operand.Type;
            var message = (info.Message ?? "").Replace("\r", "").Replace("\n", " ");
            Log("dialog " + type + " \"" + info.Title + "\": " + message + " [id 0x" + info.DialogID.ToString("X16") + " caller " + info.Caller + " icon " + info.Icon + "]");
            if (!AutoDialogs) return false;
            //the rain gear choice (clothing types 6 / 7) opens for real, so "gearchoice" can answer it
            if (type == VMDialogType.TS1Clothes && info.Caller?.Thread != null && info.Caller.Thread.TempRegisters[0] >= 6) return false;
            if (info.Block) AnswerDialog(vm, info, type);
            return true;
        }

        /// <summary>
        /// Answers a blocking dialog: the button chosen with "answer" (default the first), the text from "text"
        /// for text entry, the first option for pet and clothes choices, and cancel for map and phone dialogs.
        /// </summary>
        private static void AnswerDialog(VM vm, VMDialogInfo info, VMDialogType type)
        {
            byte code = NextAnswer;
            string text = "";
            switch (type)
            {
                case VMDialogType.TextEntry:
                    code = 0;
                    text = NextText;
                    NextText = "";
                    break;
                case VMDialogType.TS1PetChoice:
                case VMDialogType.TS1Clothes:
                    code = 1;
                    text = "0";
                    break;
                case VMDialogType.TS1Vacation:
                case VMDialogType.TS1Neighborhood:
                case VMDialogType.TS1StudioTown:
                case VMDialogType.TS1Magictown:
                    //"maplot N" picks lot N on the next map, otherwise cancel
                    code = (byte)(NextMapLot > 0 ? 1 : 0);
                    text = NextMapLot > 0 ? NextMapLot.ToString() : "";
                    NextMapLot = 0;
                    break;
                case VMDialogType.NumericEntry:
                case VMDialogType.TS1PhoneBook:
                    code = 0;
                    break;
            }
            Log("answered " + code + ((text == "") ? "" : " \"" + text + "\""));
            vm.SendCommand(new VMNetDialogResponseCmd
            {
                ActorUID = info.Caller?.PersistID ?? 0,
                ResponseCode = code,
                ResponseText = text
            });
        }

        /// <summary>
        /// Called every frame by the game screen: logs the game hour and runs the script.
        /// </summary>
        /// <summary>
        /// SIMIOS_TEST_MENU=1: show the start menu even in test mode, screenshot it ("menu"),
        /// open the settings ("settings"), screenshot again, then quit.
        /// </summary>
        public static readonly bool MenuTest = Environment.GetEnvironmentVariable("SIMIOS_TEST_MENU") == "1";
        /// <summary>
        /// SIMIOS_TEST_NET=host: host the city straight away (with SIMIOS_TEST_LOT, from that lot).
        /// SIMIOS_TEST_NET=guest or guest2: from the start menu, join the first city found, then
        /// run the guest scenario. Separate values allow three-instance test sandboxes.
        /// </summary>
        public static readonly string NetTest = Environment.GetEnvironmentVariable("SIMIOS_TEST_NET");
        public static bool ShowMenu => MenuTest || NetTest == "guest" || NetTest == "guest2";
        private static bool NetHostStarted;
        private static int NetFrames;

        private static System.Threading.Timer NetWatchdog;

        private static DateTime NetStart;
        private static int NetStep;

        /// <summary>
        /// Guest test: join the first city found, play house 7, visit the host live at house 5,
        /// log who is there, come back home, quit. Steps are timed in seconds.
        /// </summary>
        private static void UpdateNetGuest(TS1GameScreen screen)
        {
            NetFrames++;
            if (NetStart == default)
            {
                NetStart = DateTime.Now;
                //(the short test's safety net; a scripted guest runs as long as its script)
                if (!GuestScripted) NetWatchdog = new System.Threading.Timer((o) => { CityNet.Stop(); Environment.Exit(0); }, null, 170000, System.Threading.Timeout.Infinite);
            }
            var t = (DateTime.Now - NetStart).TotalSeconds;
            Func<string> lotSims = () => screen.vm == null ? "no lot" : "lot " + screen.vm.GetGlobalValue(10) + " remote=" + screen.RemoteVisit
                + " me=" + screen.SelectedAvatar?.Name + " sims=" + string.Join(", ", screen.vm.Context.ObjectQueries.Avatars.Select(x => x.Name)) + " weather=" + screen.vm.Context.Blueprint?.Weather?.WeatherData + " paused=" + CityNet.Paused + (CityNet.Paused ? " by " + CityNet.PausedBy : "") + " clock " + screen.vm.Context.Clock.Hours + ":" + screen.vm.Context.Clock.Minutes;
            switch (NetStep)
            {
                case 0: if (t > 3) { FSO.Client.UI.Framework.UIScreen.GlobalShowDialog(new SimiOS.Client.UI.Panels.UIJoinDialog(() => SimiOS.Client.UI.Panels.UIMainMenu.Current?.Play()), true); NetStep++; } break;
                case 1: if (t > 6) { PendingShot = Path.Combine(OutDir, "join.png"); NetStep++; } break;
                case 2:
                    if (SimiOS.Client.UI.Panels.UIJoinDialog.Current != null && !CityNet.Active && NetFrames % 60 == 0)
                        Log("join: " + (SimiOS.Client.UI.Panels.UIJoinDialog.Current.JoinFirst() ? "joining" : "no city yet"));
                    if (CityNet.Connected && screen.TS1NeighPanel != null && SimiOS.Client.UI.Panels.UIJoinDialog.Current == null && t > 15)
                    {
                        var switcher = screen.GetChildren().FirstOrDefault(x => x is SimiOS.Client.UI.Panels.UINeighbourhoodSwitcher);
                        Log("guest rules: house 5 -> " + (SimiOS.Client.Utils.HouseRules.Blocked(5) ?? "free") + " | house 7 -> " + (SimiOS.Client.Utils.HouseRules.Blocked(7) ?? "free"));
                        var occupied = CityNet.PlayerAtHouse(7);
                        if (NetTest == "guest2" && occupied != null)
                        {
                            Log("guest2: requesting shared household 7 from " + occupied.Name);
                            screen.StartSharedHousehold(occupied.Address, 7, switcher, occupied.UID);
                        }
                        else
                        {
                            Log("guest: playing house 7");
                            screen.PlayHouse(7, switcher);
                        }
                        NetStep++;
                    }
                    break;
                case 3:
                    if (NetTest == "guest2" && screen.vm != null && screen.vm.Ready && screen.SelectedAvatar != null)
                    {
                        Log("guest2 shared household: " + lotSims() + " persists="
                            + string.Join(",", screen.vm.Context.ObjectQueries.Avatars.Select(x => x.Name + ":" + x.PersistID)));
                        NetStep = 30; NetStart2 = DateTime.Now;
                        break;
                    }
                    if (Environment.GetEnvironmentVariable("SIMIOS_TEST_NPC") != null && screen.vm != null && screen.vm.Ready && screen.SelectedAvatar != null && t > 35)
                    {
                        //NPC registry test: the host's Sims cannot come here, ours can
                        Log("guest registry: peer has " + CityNet.PeerBusy.Count + " Sims");
                        foreach (var guid in Environment.GetEnvironmentVariable("SIMIOS_TEST_NPC").Split(','))
                            RunCommand(screen, "spawnguid " + (guid == "own" ? screen.ActiveFamily.FamilyGUIDs.Last().ToString("X") : guid));
                        NetStep = 20; NetStart2 = DateTime.Now;
                        break;
                    }
                    if (Environment.GetEnvironmentVariable("SIMIOS_TEST_SYNC") == "1" && screen.vm != null && screen.vm.Ready && screen.SelectedAvatar != null && t > 35)
                    {
                        //household sync test: earn money, save at home, let the host merge it
                        screen.ActiveFamily.Budget += 12345;
                        Log("guest: budget now " + screen.ActiveFamily.Budget + ", saving");
                        screen.Save();
                        NetStep = 20; NetStart2 = DateTime.Now;
                        break;
                    }
                    if (screen.vm != null && screen.vm.Ready && screen.SelectedAvatar != null && t > 35)
                    {
                        Log("guest at home: " + lotSims() + " ; host is at house " + CityNet.PeerHouse);
                        VisitTravel.VisitNow(screen, (short)CityNet.PeerHouse, true);
                        NetStep++; NetStart2 = DateTime.Now;
                    }
                    break;
                case 4:
                    if ((DateTime.Now - NetStart2).TotalSeconds > 20)
                    {
                        Log("guest visiting: " + lotSims());
                        Log("guest seasons: " + SeasonsLine(screen.vm));
                        PendingShot = Path.Combine(OutDir, "guest_visit.png");
                        //control: another Sim of ours (allowed), then one of the host's (refused)
                        var mineOther = screen.vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>().FirstOrDefault(x => screen.ActiveFamily.FamilyGUIDs.Contains(x.Object.OBJ.GUID) && x != screen.SelectedAvatar);
                        var theirs = screen.vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>().FirstOrDefault(x => !screen.ActiveFamily.FamilyGUIDs.Contains(x.Object.OBJ.GUID) && x.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.TS1FamilyNumber) != 0);
                        NetMine = mineOther; NetTheirs = theirs;
                        if (mineOther != null) screen.vm.SendCommand(new VMNetChangeControlCmd() { TargetID = mineOther.ObjectID });
                        //money test: the visitor buys 5 chips (§50): from their own household, not the host's
                        Log("guest money before: mine=" + screen.ActiveFamily?.Budget + " host family=" + screen.vm.TS1State?.CurrentFamily?.Budget);
                        if (screen.SelectedAvatar != null) screen.vm.SendCommand(new FSO.SimAntics.NetPlay.Model.Commands.VMNetCasinoCmd { ActorUID = screen.SelectedAvatar.PersistID, Action = FSO.SimAntics.NetPlay.Model.Commands.VMNetCasinoCmd.CasinoAction.BuyChips, Count = 5 });
                        NetStep++;
                    }
                    break;
                case 5 when NetSubStep == 0:
                    if ((DateTime.Now - NetStart2).TotalSeconds > 25)
                    {
                        Log("guest control after switching to " + NetMine?.Name + ": me=" + screen.SelectedAvatar?.Name);
                        Log("guest money after: mine=" + screen.ActiveFamily?.Budget + " host family=" + screen.vm.TS1State?.CurrentFamily?.Budget);
                        if (NetTheirs != null) screen.vm.SendCommand(new VMNetChangeControlCmd() { TargetID = NetTheirs.ObjectID });
                        NetSubStep = 1;
                    }
                    break;
                case 5: if ((DateTime.Now - NetStart2).TotalSeconds > 35) { if (CityNet.Paused) { Log("guest: resuming the city"); screen.ChangeSpeedTo(1); } Log("guest control after trying " + NetTheirs?.Name + ": me=" + screen.SelectedAvatar?.Name); Log("guest visiting: " + lotSims() + " time " + screen.vm?.Context.Clock.Hours + ":" + screen.vm?.Context.Clock.Minutes); PendingShot = Path.Combine(OutDir, "guest_visit2.png"); NetStep++; } break;
                case 6: if ((DateTime.Now - NetStart2).TotalSeconds > 40) { Log("guest: going home"); screen.GoHomeFromRemote(); NetStep++; } break;
                case 7: if ((DateTime.Now - NetStart2).TotalSeconds > 55) { Log("guest money at home: " + screen.ActiveFamily?.Budget + " lot=" + screen.vm?.TS1State?.CurrentFamily?.Budget); Log("guest back: " + lotSims() + " myUID=" + screen.vm?.MyUID + " persists=" + string.Join(",", screen.vm?.Context.ObjectQueries.Avatars.Select(x => x.Name + ":" + x.PersistID) ?? new string[0])); NetStep++; } break;
                case 8: if ((DateTime.Now - NetStart2).TotalSeconds > 58) { CityNet.Stop(); Quitting = true; FSO.Client.GameFacade.Game.Exit(); NetStep++; } break;
                case 20: if ((DateTime.Now - NetStart2).TotalSeconds > 15) { CityNet.Stop(); Quitting = true; FSO.Client.GameFacade.Game.Exit(); NetStep++; } break;
                case 30: if ((DateTime.Now - NetStart2).TotalSeconds > 8) { CityNet.Stop(); Quitting = true; FSO.Client.GameFacade.Game.Exit(); NetStep++; } break;
            }
        }
        /// <summary>The "The Sims: Seasons" state of a lot, to compare the host's and a visitor's.</summary>
        public static string SeasonsLine(FSO.SimAntics.VM vm)
        {
            if (vm == null) return "no lot";
            var g = vm.GlobalState;
            return "time " + vm.Context.Clock.Hours + ":" + vm.Context.Clock.Minutes + " days=" + g[28] + " season=" + g[38] + " weather=" + g[39] + "/" + g[40]
                + " snow=" + g[41] + "(" + g[50] + ") leaves=" + g[42] + "(" + g[51] + ") heartbeat=" + g[43] + " off=" + g[52] + " edition=0x" + g[20].ToString("X")
                + " controllers=" + vm.Entities.Count(x => x.Object.OBJ.GUID == FSO.SimAntics.Utils.VMSeasons.ControllerGUID);
        }
        private static FSO.LotView.Model.LotTilePos? GoOutFrom;
        private static List<FSO.SimAntics.VMEntity> SeasonsPlaced = new List<FSO.SimAntics.VMEntity>();
        private static Dictionary<string, string> SeasonsUsed = new Dictionary<string, string>();
        private static HashSet<string> SeasonsRan = new HashSet<string>();
        /// <summary>seasonsuse: notes which queued interactions became active (called every frame while a test runs).</summary>
        private static void TrackSeasonsRan(FSO.SimAntics.VM vm)
        {
            if (SeasonsUsed.Count == 0 || vm == null) return;
            foreach (var sim in vm.Context.ObjectQueries.Avatars.OfType<FSO.SimAntics.VMAvatar>())
            {
                var act = sim.Thread?.ActiveAction;
                if (act?.Callee == null) continue;
                var key = act.Callee.MultitileGroup.BaseObject + " / " + act.Name;
                if (SeasonsUsed.ContainsKey(key)) SeasonsRan.Add(key);
            }
        }
        private static DateTime NetStart2;
        private static int NetSubStep;
        private static VMAvatar NetMine, NetTheirs;
        private static int MenuFrames;
        private static SimiOS.Client.UI.Panels.UISettingsDialog MenuDialog;

        /// <summary>SIMIOS_TEST_CAS=1 (with the menu test): from the neighbourhood into Create-a-Sim, with screenshots.</summary>
        public static readonly bool CasTest = Environment.GetEnvironmentVariable("SIMIOS_TEST_CAS") == "1";
        private static int CasFrames;

        public static void UpdateCAS(SimiOS.Client.UI.Screens.TS1CASScreen cas)
        {
            if (!CasTest) return;
            CasFrames++;
            if (CasFrames == 20) Log("CAS assets:\n" + cas.AssetReport());
            if (CasFrames == 240) PendingShot = Path.Combine(OutDir, "cas_families.png");
            if (CasFrames == 250) cas.SetMode(SimiOS.Client.UI.Screens.UICASMode.FamilyEdit);
            if (CasFrames == 340) PendingShot = Path.Combine(OutDir, "cas_family.png");
            if (CasFrames == 350) cas.ModifySim(false, -1);
            if (CasFrames == 470) PendingShot = Path.Combine(OutDir, "cas_sim.png");
            if (CasFrames == 480)
            {
                cas.HeadPosition += 3; cas.BodyPosition += 5; cas.CASPanel.FirstNameTextBox.CurrentText = "Test";
                // SIMIOS_TEST_CASFIND=head,body: show the first head / body whose name starts with these
                var find = Environment.GetEnvironmentVariable("SIMIOS_TEST_CASFIND")?.Split(',');
                if (find != null)
                {
                    var h = cas.ActiveHeads.FindIndex(x => x.StartsWith(find[0]));
                    if (h >= 0) cas.HeadPosition = h - 8;
                    var b = find.Length > 1 ? cas.ActiveBodies.FindIndex(x => x.StartsWith(find[1])) : -1;
                    if (b >= 0) cas.BodyPosition = b - 8;
                    Log($"CASFIND head {h} {(h >= 0 ? cas.ActiveHeads[h] + "/" + cas.ActiveHeadTex[h] : "")} body {b} {(b >= 0 ? cas.ActiveBodies[b] + "/" + cas.ActiveBodyTex[b] : "")}");
                }
            }
            if (CasFrames == 560) PendingShot = Path.Combine(OutDir, "cas_sim2.png");
            if (CasFrames == 570) { cas.AcceptMember(); cas.SetMode(SimiOS.Client.UI.Screens.UICASMode.FamilyEdit); }
            if (CasFrames == 600) { cas.ModifySim(false, -1); }
            if (CasFrames == 620) { cas.HeadPosition += 7; cas.CASPanel.FirstNameTextBox.CurrentText = "Deux"; cas.AcceptMember(); cas.SetMode(SimiOS.Client.UI.Screens.UICASMode.FamilyEdit); }
            if (CasFrames == 720) PendingShot = Path.Combine(OutDir, "cas_family2.png");
            if (CasFrames == 760) { Quitting = true; FSO.Client.GameFacade.Game.Exit(); }
        }

        private static void UpdateMenuTest(TS1GameScreen screen)
        {
            MenuFrames++;
            if (CasTest && MenuFrames == 862) { GameController.EnterCAS(); return; }
            if (CasTest && MenuFrames > 862) return;
            if (Environment.GetEnvironmentVariable("SIMIOS_TEST_CREDITS") == "1")
            {
                //the credits (3D remeshes and their links), then the settings as during a game (greyed, tooltip)
                if (MenuFrames == 300) SimiOS.Client.UI.Panels.UIMainMenu.Current?.ShowCredits();
                if (MenuFrames == 380) PendingShot = Path.Combine(OutDir, "credits.png");
                if (MenuFrames == 390) SimiOS.Client.UI.Panels.UIMainMenu.LastCredits?.Close();
                if (MenuFrames == 420) { MenuDialog = new SimiOS.Client.UI.Panels.UISettingsDialog(); FSO.Client.UI.Framework.UIScreen.GlobalShowDialog(MenuDialog, true); }
                if (MenuFrames == 500)
                {
                    var btn = SimiOS.Client.UI.Panels.UISettingsDialog.LastMenuOnly;
                    if (btn != null)
                    {
                        var at = btn.LocalPoint(new Microsoft.Xna.Framework.Vector2(40, 30));
                        FSO.Common.Rendering.Framework.GameScreen.TestMouse = new Microsoft.Xna.Framework.Input.MouseState((int)at.X, (int)at.Y, 0,
                            Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released,
                            Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released);
                    }
                }
                if (MenuFrames == 560) PendingShot = Path.Combine(OutDir, "settings_ingame.png");
                if (MenuFrames == 570) { FSO.Common.Rendering.Framework.GameScreen.TestMouse = null; MenuDialog?.Close(); }
                if (MenuFrames == 600) { MenuDialog = new SimiOS.Client.UI.Panels.UISettingsDialog(true); FSO.Client.UI.Framework.UIScreen.GlobalShowDialog(MenuDialog, true); }
                if (MenuFrames == 680) PendingShot = Path.Combine(OutDir, "settings_menu.png");
                if (MenuFrames == 700) { Quitting = true; FSO.Client.GameFacade.Game.Exit(); }
                return;
            }
            if (MenuFrames == 300) PendingShot = Path.Combine(OutDir, "menu.png");
            if (MenuFrames == 310) SimiOS.Client.UI.Panels.UIMainMenu.Current?.NextCity();
            if (MenuFrames == 360) PendingShot = Path.Combine(OutDir, "menu2.png");
            if (MenuFrames == 370) { MenuDialog = new SimiOS.Client.UI.Panels.UISettingsDialog(true); FSO.Client.UI.Framework.UIScreen.GlobalShowDialog(MenuDialog, true); }
            if (MenuFrames == 470) PendingShot = Path.Combine(OutDir, "settings.png");
            if (MenuFrames == 480) { MenuDialog?.Close(); SimiOS.Client.UI.Panels.UIMainMenu.Current?.NextCity(); }
            if (MenuFrames == 500) SimiOS.Client.UI.Panels.UIMainMenu.Current?.ShowSaves();
            if (MenuFrames == 580) PendingShot = Path.Combine(OutDir, "saves.png");
            if (MenuFrames == 590) { SimiOS.Client.UI.Panels.UIGamesPage.Current?.Close(); SimiOS.Client.UI.Panels.UIMainMenu.Current?.ShowSaves(true); }
            if (MenuFrames == 670) PendingShot = Path.Combine(OutDir, "multi.png");
            if (MenuFrames == 680) { SimiOS.Client.UI.Panels.UIGamesPage.Current?.Close(); SimiOS.Client.UI.Panels.UIMainMenu.Current?.Play(); }
            if (MenuFrames == 684) PendingShot = Path.Combine(OutDir, "trans.png");
            if (MenuFrames == 860) PendingShot = Path.Combine(OutDir, "neighbourhood.png");
            if (MenuFrames == 862 && screen.TS1NeighPanel != null && screen.TS1NeighPanel.HousePositions.TryGetValue(5, out var h5))
            {
                //the mouse over house 5: its hover (the house's middle, a little above its anchor)
                var at = screen.TS1NeighPanel.LocalPoint(h5 + new Microsoft.Xna.Framework.Vector2(0, -10));
                FSO.Common.Rendering.Framework.GameScreen.TestMouse = new Microsoft.Xna.Framework.Input.MouseState((int)at.X, (int)at.Y, 0,
                    Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released,
                    Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released);
            }
            if (MenuFrames == 868) PendingShot = Path.Combine(OutDir, "hover.png");
            if (MenuFrames == 870) { FSO.Common.Rendering.Framework.GameScreen.TestMouse = null; screen.TS1NeighPanel?.SelectHouse(5); }
            if (MenuFrames == 960) PendingShot = Path.Combine(OutDir, "house.png");
            if (Environment.GetEnvironmentVariable("SIMIOS_TEST_ENTER") == "1")
            {
                if (MenuFrames == 965) screen.TS1NeighPanel?.LastHS?.Enter();
                foreach (var f in new[] { 968, 972, 978, 990, 1010, 1040, 1080 })
                    if (MenuFrames == f) PendingShot = Path.Combine(OutDir, "load" + f + ".png");
                if (MenuFrames == 1100) { Quitting = true; FSO.Client.GameFacade.Game.Exit(); }
                if (MenuFrames >= 965) return;
            }
            if (MenuFrames == 970 && screen.TS1NeighPanel != null)
            {
                var empty = screen.TS1NeighPanel.HousePositions.Keys.FirstOrDefault(h => FSO.Content.Content.Get().Neighborhood.GetFamilyForHouse((short)h) == null);
                if (empty > 0) screen.TS1NeighPanel.SelectHouse(empty);
            }
            if (MenuFrames == 1010) PendingShot = Path.Combine(OutDir, "lot.png");
            if (MenuFrames == 1015) screen.TS1NeighPanel?.LastHS?.ShowMore(true);
            if (MenuFrames == 1060) PendingShot = Path.Combine(OutDir, "lotmore.png");
            if (MenuFrames == 1080) { Quitting = true; FSO.Client.GameFacade.Game.Exit(); }
        }

        /// <summary>
        /// The script goes on when the neighbourhood map is shown (after "exitlot"), with map commands:
        /// wait, log, shot, mousexy, hoverhouse N (mouse over that house), hoverstate, playhouse N, quit.
        /// </summary>
        private static void UpdateMap(TS1GameScreen screen)
        {
            while (PendingShot == null)
            {
                if (Waiting != null) { if (!Waiting(screen)) return; Waiting = null; }
                if (Script.Count == 0) return;
                var cmd = Script.Dequeue().Trim();
                Log("> " + cmd);
                var sp = cmd.IndexOf(' ');
                var name = sp < 0 ? cmd : cmd.Substring(0, sp);
                var arg = sp < 0 ? "" : cmd.Substring(sp + 1);
                try
                {
                    switch (name)
                    {
                        case "wait":
                            var end = DateTime.Now.AddSeconds(double.Parse(arg, CultureInfo.InvariantCulture));
                            Waiting = (s) => DateTime.Now >= end; break;
                        case "log": Log(arg); break;
                        case "shot": PendingShot = Path.Combine(OutDir, arg + ".png"); break;
                        case "quit": Quitting = true; GameFacade.Game.Exit(); break;
                        case "hoverhouse":
                            {
                                var btn = screen.TS1NeighPanel.GetChildren().OfType<SimiOS.Client.UI.Panels.UINeighborhoodHouseButton>()
                                    .FirstOrDefault(b => b.HouseNumber == int.Parse(arg));
                                if (btn == null) { Log("hoverhouse: no house " + arg); break; }
                                var at = btn.LocalPoint(btn.HitCenter);
                                //(LocalPoint is already in window pixels)
                                FSO.Common.Rendering.Framework.GameScreen.TestMouse = new Microsoft.Xna.Framework.Input.MouseState((int)at.X, (int)at.Y, 0,
                                    Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released,
                                    Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released);
                                Log("hoverhouse " + arg + " at " + at);
                            }
                            break;
                        case "hoverstate":
                            Log("hoverstate: card " + (SimiOS.Client.UI.Panels.UIHouseHover.ShownHouse) + ", panels on screen: "
                                + string.Join(", ", screen.GetChildren().Select(c => c.GetType().Name + (c.Visible ? "" : "(hidden)"))));
                            break;
                        case "playhouse": screen.PlayHouse(short.Parse(arg), null); break;
                        case "nbmode": screen.NeighSwitcher?.PopMode(ushort.Parse(arg)); Log("nbmode " + arg); break;
                        case "movein": screen.StartMoveIn(int.Parse(arg)); screen.NeighSelection(NeighSelectionMode.MoveIn); Log("movein " + arg); break;
                        case "hoverlot": //hoverlot N: the mouse over lot N's button (its hover look)
                            {
                                var hb = screen.GetChildren().SelectMany(c => (c as FSO.Client.UI.Framework.UIContainer)?.GetChildren() ?? new List<FSO.Client.UI.Framework.UIElement>())
                                    .OfType<SimiOS.Client.UI.Panels.UINeighborhoodHouseButton>().FirstOrDefault(b => b.HouseNumber == int.Parse(arg));
                                Log("hoverlot " + arg + ": " + (hb == null ? "not found" : "found"));
                            }
                            break;
                        default: Log("map: unknown command " + name); break;
                    }
                }
                catch (Exception e) { Log("command failed: " + e.Message); }
            }
        }

        public static readonly bool MaxMotives = Environment.GetEnvironmentVariable("SIMIOS_TEST_MOTIVES") == "max";
        /// <summary>The city's speed in multiplayer: normal (1), or faster for long tests (SIMIOS_TEST_CITYSPEED=2 or 3).</summary>
        public static int CitySpeed => int.TryParse(Environment.GetEnvironmentVariable("SIMIOS_TEST_CITYSPEED"), out var cs) && Enabled ? Math.Clamp(cs, 1, 3) : 1;
        /// <summary>The guest runs its own script (SIMIOS_TEST_SCRIPT) once it has joined and is at home.</summary>
        private static readonly bool GuestScripted = Environment.GetEnvironmentVariable("SIMIOS_TEST_SCRIPT") != null;

        public static void Update(TS1GameScreen screen)
        {
            if (MenuTest) { UpdateMenuTest(screen); return; }
            if ((NetTest == "guest" || NetTest == "guest2") && !(GuestScripted && NetStep >= 3)) { UpdateNetGuest(screen); return; }
            if (NetTest == "host" && !NetHostStarted) { NetHostStarted = true; CityNet.StartHost("Ville de test"); }
            var vm = screen.vm;
            if (Enabled && vm == null && screen.TS1NeighPanel?.Parent != null) { UpdateMap(screen); return; }
            if (!Enabled || vm == null || !vm.Ready) return;
            TrackSeasonsRan(vm);

            //SIMIOS_TEST_MOTIVES=max: the household's needs stay full, so long tests don't tire them out (or kill them)
            //(not on a visitor's copy of a lot: changing it apart from the lot's host breaks the lockstep)
            //(nor while hosting a visitor: changes made outside the lot's ticks would desync their copy)
            if (MaxMotives && !screen.RemoteVisit && !LotNet.HasVisitors)
                foreach (var ava in vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>())
                    if (ava.IsPet == false && vm.TS1State.CurrentFamily?.RuntimeSubset.Contains(ava.Object.OBJ.GUID) == true)
                        foreach (var m in new[] { VMMotive.Energy, VMMotive.Comfort, VMMotive.Hunger, VMMotive.Hygiene, VMMotive.Bladder, VMMotive.Room, VMMotive.Social, VMMotive.Fun })
                            ava.SetMotiveData(m, 100);

            var clock = vm.Context.Clock;
            if (clock.Hours != LastHour)
            {
                LastHour = clock.Hours;
                Log("time " + clock.Hours + ":" + clock.Minutes.ToString("00") + " speed " + vm.SpeedMultiplier);
            }

            while (PendingShot == null)
            {
                if (Waiting != null)
                {
                    if (!Waiting(screen)) return;
                    Waiting = null;
                }
                if (Script.Count == 0) return;
                var cmd = Script.Dequeue();
                Log("> " + cmd);
                try
                {
                    RunCommand(screen, cmd);
                }
                catch (Exception e)
                {
                    Log("command failed: " + e.Message);
                }
            }
        }

        /// <summary>
        /// Script commands, one per line (# starts a comment):
        ///   lot 5                      (first line only) the house to play, like SIMIOS_TEST_LOT
        ///   speed 0-3                  pause, normal, fast, ultra
        ///   wait 5                     wait 5 seconds of real time
        ///   ticks 300                  wait 300 VM ticks
        ///   until 14:30                wait for that time of day in the game
        ///   select Bella               control this Sim (name prefix)
        ///   interact Mailbox | Get Mail   make the controlled Sim use an object (both are name matches)
        ///   dialogs auto|manual        answer dialogs automatically or show them
        ///   answer 1                   button for later automatic answers (0 yes/ok, 1 no, 2 cancel)
        ///   text Biscuit               text for the next text entry dialog
        ///   shot name                  save a screenshot as name.png
        ///   sims                       log the Sims on the lot and what each is doing
        ///   log message                write a line to the log
        ///   mode buy                   switch to live, buy, build or options mode
        ///   category 1                 open that category of the current mode
        ///   subcategory 1 1            open a Build catalog subcategory (category, then its index)
        ///   search lamp                type this into the catalog search
        ///   time category 1            run a step and log how long it took
        ///   namecheck                  compare every catalog item's saved name with the name from loading its object
        ///   scanreport                 log how the startup object scan went (catalog index use) and a fingerprint of its result
        ///   catcount                   log how many catalog items each category has
        ///   frames 30                  log how long the next 30 frames take (slowest and average)
        ///   quit                       exit without saving
        /// </summary>
        private static void RunCommand(TS1GameScreen screen, string cmd)
        {
            var vm = screen.vm;
            var space = cmd.IndexOf(' ');
            var name = (space == -1) ? cmd : cmd.Substring(0, space);
            var arg = (space == -1) ? "" : cmd.Substring(space + 1).Trim();

            switch (name)
            {
                case "sprites":
                    var pianoItems = new List<FSO.LotView.Utils.DGRPRendererItem>();
                    foreach (var entity in vm.Entities.Where(x => x.Object?.Resource.Name?.ToLowerInvariant().Contains(string.IsNullOrEmpty(arg) ? "piano" : arg.ToLowerInvariant()) == true))
                    {
                        if (!(entity.WorldUI is FSO.LotView.Components.ObjectComponent component)) continue;
                        component.ValidateSprite(vm.Context.World.State);
                        var renderer = typeof(FSO.LotView.Components.ObjectComponent).GetField("dgrp",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(component);
                        pianoItems.AddRange((List<FSO.LotView.Utils.DGRPRendererItem>)renderer.GetType().GetField("Items",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(renderer));
                    }
                    if (pianoItems.Count > 0)
                    {
                        var bounds = pianoItems.Select(x => x.Sprite.AbsoluteDestRect).Aggregate(Rectangle.Union);
                        var pixels = new Color[bounds.Width * bounds.Height];
                        foreach (var item in pianoItems)
                        {
                            Log("piano part rect=" + item.Sprite.AbsoluteDestRect + " offset=" + item.DGRPSprite.SpriteOffset
                                + " objectOffset=" + item.DGRPSprite.ObjectOffset + " world=" + item.Sprite.AbsoluteWorldPosition
                                + " id=" + item.DGRPSprite.SpriteID + ":" + item.DGRPSprite.SpriteFrameIndex);
                            var texture = item.Sprite.Pixel;
                            var sourcePixels = new Color[texture.Width * texture.Height];
                            texture.GetData(sourcePixels);
                            var rect = item.Sprite.AbsoluteDestRect;
                            for (var py = 0; py < rect.Height; py++)
                            for (var px = 0; px < rect.Width; px++)
                            {
                                var sx = item.Sprite.FlipHorizontally ? rect.Width - 1 - px : px;
                                var color = sourcePixels[py * texture.Width + sx];
                                if (color.A != 0) pixels[(py + rect.Y - bounds.Y) * bounds.Width + px + rect.X - bounds.X] = color;
                            }
                        }
                        using (var texture = new Texture2D(vm.Context.World.State.Device, bounds.Width, bounds.Height))
                        using (var output = File.Create(Path.Combine(OutDir, (string.IsNullOrEmpty(arg) ? "piano" : arg) + "-without-depth.png")))
                        {
                            texture.SetData(pixels);
                            texture.SaveAsPng(output, bounds.Width, bounds.Height);
                        }
                    }
                    var shaderFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    var shaders = (Array)typeof(Effect).GetField("_shaders", shaderFlags)
                        .GetValue(FSO.LotView.WorldContent._2DWorldBatchEffect);
                    for (var shaderIndex = 0; shaderIndex < shaders.Length; shaderIndex++)
                    {
                        var shader = shaders.GetValue(shaderIndex);
                        var source = shader.GetType().GetField("_glslCode", shaderFlags)?.GetValue(shader) as string;
                        if (source != null) File.WriteAllText(Path.Combine(OutDir, "world-shader-" + shaderIndex + ".glsl"), source);
                    }
                    // Export CPU-decoded pixels without world shaders, lighting,
                    // scaling or depth testing to separate asset and GPU defects.
                    var exported = 0;
                    var resources = vm.Entities.Where(x => x.Object != null)
                        .Select(x => x.Object.Resource).Distinct();
                    foreach (var resource in resources)
                    {
                        var frames = resource.List<FSO.Files.Formats.IFF.Chunks.SPR2>()?
                            .SelectMany(x => x.Frames).Where(x => x.Width > 60 && x.Height > 60);
                        if (frames == null) continue;
                        var frame = frames.OrderByDescending(x => x.Width * x.Height).FirstOrDefault();
                        if (frame == null) continue;
                        frame.DecodeIfRequired(false);
                        if (frame.PixelData == null) continue;
                        var filename = Path.Combine(OutDir, "sprite-" + exported + ".png");
                        using (var texture = new Texture2D(vm.Context.World.State.Device, frame.Width, frame.Height))
                        using (var output = File.Create(filename))
                        {
                            texture.SetData(frame.PixelData);
                            texture.SaveAsPng(output, frame.Width, frame.Height);
                        }
                        Log("sprite " + filename + " resource=" + resource.Name);
                        if (++exported >= 20) break;
                    }
                    break;
                case "zoom":
                    screen.ZoomLevel = int.Parse(arg);
                    break;
                case "targetzoom":
                    screen.LotControl.TargetZoom = float.Parse(arg, CultureInfo.InvariantCulture);
                    break;
                case "rotate":
                    screen.Rotation = int.Parse(arg);
                    break;
                case "weatherinfo":
                    var wClock = vm.Context.Clock;
                    var wData = vm.Context.Blueprint?.Weather?.WeatherData ?? -1;
                    Log("weather date " + wClock.DayOfMonth + "/" + wClock.Month + "/" + wClock.Year + " " + wClock.Hours + "h house " + vm.GetGlobalValue(10)
                        + " data 0x" + wData.ToString("X4") + " manual " + ((wData >> 8) & 1) + " type " + ((wData >> 9) & 3) + " thunder " + ((wData >> 11) & 1) + " intensity " + (wData & 0xFF));
                    break;
                case "seasons": //"The Sims: Seasons": the globals it shares with objects, the calendar and its controllers
                    {
                        var g = vm.GlobalState;
                        var cal = FSO.SimAntics.Utils.VMSeasons.GetCalendar(vm);
                        Log("seasons installed=" + FSO.SimAntics.Utils.VMSeasons.Installed + " globals=" + g.Length + " edition=0x" + g[20].ToString("X")
                            + " days=" + g[28] + " season=" + g[38] + " weather=" + g[39] + " intensity=" + g[40] + " snow=" + g[41] + " leaves=" + g[42]
                            + " heartbeat=" + g[43] + " winterwear=" + g[44] + " loaded=" + g[45] + " rainwear=" + g[48]
                            + " controllerActive=" + FSO.SimAntics.Utils.VMSeasons.ControllerActive(vm)
                            + " controllers=" + vm.Entities.Count(x => x.Object.OBJ.GUID == FSO.SimAntics.Utils.VMSeasons.ControllerGUID)
                            + " | calendar season " + cal.Season + " day " + cal.DayInSeason + "/" + cal.Length + " holiday=" + cal.Holiday
                            + " toHoliday=" + cal.DaysToHoliday + " toNext=" + cal.DaysToNextSeason + " forced=" + cal.Forced + " ctl=" + cal.Controller
                            + " | seasons objects: " + string.Join(", ", vm.Entities.Where(x => (x.Object.Resource?.Name ?? "").IndexOf("seasons_objects", StringComparison.OrdinalIgnoreCase) >= 0 || x.Object.OBJ.GUID == FSO.SimAntics.Utils.VMSeasons.ControllerGUID)
                                .GroupBy(x => x.ToString()).Select(x => x.Key + " x" + x.Count())));
                        foreach (var ctl in vm.Entities.Where(x => x.Object.OBJ.GUID == FSO.SimAntics.Utils.VMSeasons.ControllerGUID))
                        {
                            var stack = ctl.Thread?.Stack;
                            Log("seasons controller " + ctl.ObjectID + " pos=" + ctl.Position + " attrs=" + string.Join(",", Enumerable.Range(0, 45).Select(i => ctl.GetAttribute(i)))
                                + " stack=" + (stack == null ? "none" : string.Join(" > ", stack.Select(f => f.Routine?.Rti?.Name?.TrimEnd('\0') + ":" + f.InstructionPointer)))
                                + " queue=" + (ctl.Thread?.Queue?.Count ?? -1) + " dead=" + ctl.Dead);
                        }
                    }
                    break;
                case "jobs": //the career tracks the game knows
                    {
                        var jobs = FSO.Content.Content.Get().Jobs;
                        var list = new List<string>();
                        for (short id = jobs.SetToNext(-1); id >= 0; id = jobs.SetToNext(id)) list.Add(id + " " + jobs.GetJob((ushort)id)?.Name + " (" + jobs.GetJobLevel(id, 1)?.JobName + ")");
                        Log("jobs " + list.Count + ": " + string.Join(" | ", list));
                    }
                    break;
                case "seasonsline": Log("host seasons: " + SeasonsLine(vm)); break;
                case "setglobal": //setglobal I V
                    {
                        var p2 = arg.Split(' ');
                        vm.GlobalState[int.Parse(p2[0])] = short.Parse(p2[1]);
                        Log("setglobal " + arg);
                    }
                    break;
                case "outfits": //each Sim's outfit and its side of the door (person data 8, 242, 243)
                    Log("outfits (door spins " + FSO.SimAntics.Utils.VMSeasons.DoorSpins + "): " + string.Join(" | ", vm.Context.ObjectQueries.Avatars.OfType<FSO.SimAntics.VMAvatar>().Select(x => x.Name + " outfit=" + x.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.CurrentOutfit)
                        + " tryon=" + x.GetPersonData((FSO.SimAntics.Model.VMPersonDataVariable)244) + " coat=" + x.GetPersonData((FSO.SimAntics.Model.VMPersonDataVariable)240) + " before=" + x.GetPersonData((FSO.SimAntics.Model.VMPersonDataVariable)242) + " side=" + x.GetPersonData((FSO.SimAntics.Model.VMPersonDataVariable)243)
                        + " body=" + x.BodyOutfit?.OftData?.TS1AppearanceID)));
                    break;
                case "outfit": //outfit N: the selected Sim changes into person outfit N
                    screen.SelectedAvatar?.SetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.CurrentOutfit, short.Parse(arg));
                    Log("outfit " + arg + " -> " + screen.SelectedAvatar?.BodyOutfit?.OftData?.TS1AppearanceID + " / " + screen.SelectedAvatar?.BodyOutfit?.OftData?.TS1TextureID);
                    Log("outfit body now: " + screen.SelectedAvatar?.Avatar?.Body?.TS1AppearanceID + " tex=" + screen.SelectedAvatar?.Avatar?.Body?.TS1TextureID
                        + " at " + screen.SelectedAvatar?.Position);
                    break;
                case "apr": //apr name: can the game load this appearance (and the BCF file listed for it)?
                    {
                        object apr = null; string err = "";
                        try { apr = FSO.Content.Content.Get().AvatarAppearances.Get(arg + ".apr"); } catch (Exception e) { err = e.Message; }
                        var names = FSO.Content.Content.Get().BCFGlobal.BCFProvider.GetAllNames().Where(x => x.Contains(arg)).ToList();
                        Log("apr " + arg + ": " + (apr != null) + " " + err + " files=" + string.Join(",", names));
                    }
                    break;
                case "mesh": //mesh name: can the game load this skin mesh / texture?
                    {
                        object m = null, t = null; string err = "";
                        try { m = FSO.Content.Content.Get().AvatarMeshes.Get(arg); } catch (Exception e) { err += " mesh: " + e.GetType().Name + " " + e.Message; }
                        try { t = FSO.Content.Content.Get().AvatarTextures.Get(arg); } catch (Exception e) { err += " tex: " + e.Message; }
                        Log("mesh " + arg + ": mesh=" + (m != null) + " tex=" + (t != null) + err);
                    }
                    break;
                case "goout": //goout / goin: the selected Sim to a free outdoor tile, or back to where it was
                case "goin":
                    {
                        var goSim = screen.SelectedAvatar;
                        if (goSim == null) break;
                        var arch = vm.Context.Architecture;
                        if (name == "goin" && GoOutFrom.HasValue)
                        {
                            goSim.SetPosition(GoOutFrom.Value, goSim.Direction, vm.Context);
                        }
                        else
                        {
                            GoOutFrom = goSim.Position;
                            for (int i = 0; i < 2000; i++)
                            {
                                var x = (short)(2 + (i * 7) % (arch.Width - 4)); var y = (short)(2 + (i * 13) % (arch.Height - 4));
                                var pos = FSO.LotView.Model.LotTilePos.FromBigTile(x, y, 1);
                                var room = vm.Context.GetRoomAt(pos);
                                if (room >= arch.RoomData.Count || !arch.RoomData[room].IsOutside) continue;
                                if (goSim.SetPosition(pos, goSim.Direction, vm.Context).Status == FSO.SimAntics.Model.VMPlacementError.Success) break;
                            }
                        }
                        Log(name + ": " + goSim.Name + " at " + goSim.Position + " room " + vm.Context.GetObjectRoom(goSim));
                    }
                    break;
                case "livepanel": //livepanel N: open live mode's subpanel N (0 needs, 1 job, 2 personality, 3 relationships, 4 inventory)
                    screen.Frontend?.MainPanel?.SetMode(UIMainPanelMode.LIVE);
                    screen.Frontend?.MainPanel?.Open();
                    screen.Frontend?.MainPanel?.Switcher_OnCategorySelect(int.Parse(arg));
                    break;
                case "seasonsplace": //seasonsplace FROM TO: place "The Sims: Seasons" catalog objects FROM..TO-1 near the selected Sim
                    {
                        var spSe = arg.Split(' ').Select(int.Parse).ToArray();
                        var spProv = FSO.Content.Content.Get().WorldObjects as FSO.Content.TS1.TS1ObjectProvider;
                        var spItems = spProv.All().Where(x => spProv.Entries.TryGetValue(x.GUID, out var r) && (r.FileName ?? "").IndexOf("seasons_objects", StringComparison.OrdinalIgnoreCase) >= 0)
                            .OrderBy(x => x.GUID).ToList();
                        var spAnchor = screen.SelectedAvatar;
                        var spPlaced = new List<string>(); var spFailed = new List<string>();
                        for (int i = spSe[0]; i < Math.Min(spSe[1], spItems.Count); i++)
                        {
                            var spIt = spItems[i];
                            var spG = vm.Context.CreateObjectInstance(spIt.GUID, FSO.LotView.Model.LotTilePos.OUT_OF_WORLD, FSO.LotView.Model.Direction.NORTH);
                            if (spG == null) { spFailed.Add(spIt.Name + "(create)"); continue; }
                            //spread over the lot (random free tiles), so the Sims are not boxed in; else next to the Sim
                            var spOk = false;
                            var spArch = vm.Context.Architecture;
                            for (int tries = 0; tries < 60 && !spOk; tries++)
                            {
                                var tx = (short)(2 + vm.Context.NextRandom((ulong)Math.Max(1, spArch.Width - 4)));
                                var ty = (short)(2 + vm.Context.NextRandom((ulong)Math.Max(1, spArch.Height - 4)));
                                spOk = spG.BaseObject.SetPosition(FSO.LotView.Model.LotTilePos.FromBigTile(tx, ty, 1), FSO.LotView.Model.Direction.NORTH, vm.Context).Status == FSO.SimAntics.Model.VMPlacementError.Success;
                            }
                            if (!spOk) spOk = FSO.SimAntics.Primitives.VMFindLocationFor.FindLocationFor(spG.BaseObject, spAnchor, vm.Context, FSO.SimAntics.Model.VMPlaceRequestFlags.Default);
                            if (spOk) { spPlaced.Add(spIt.Name); SeasonsPlaced.Add(spG.BaseObject); }
                            else { spFailed.Add(spIt.Name + "(no spot)"); spG.Delete(vm.Context); }
                        }
                        Log("seasonsplace " + arg + " of " + spItems.Count + ": spPlaced " + spPlaced.Count + " [" + string.Join(", ", spPlaced) + "] spFailed " + spFailed.Count + " [" + string.Join(", ", spFailed) + "]");
                    }
                    break;
                case "seasonsuse": //seasonsuse: every Sim of the household queues the interactions of what seasonsplace placed (2 per object, round robin)
                    {
                        var sims = vm.Context.ObjectQueries.Avatars.OfType<FSO.SimAntics.VMAvatar>()
                            .Where(x => screen.ActiveFamily != null && screen.ActiveFamily.FamilyGUIDs.Contains(x.Object.OBJ.GUID)).ToList();
                        if (sims.Count == 0) { Log("seasonsuse: no Sims"); break; }
                        int n = 0;
                        var queued = new List<string>();
                        foreach (var o in SeasonsPlaced)
                        {
                            if (o.Dead) continue;
                            var who = sims[n % sims.Count];
                            var menu = o.MultitileGroup.Objects.SelectMany(p => p.GetPieMenu(vm, who, false, true).Select(m => (p, m)))
                                .Where(x => !System.Text.RegularExpressions.Regex.IsMatch(x.m.Name ?? "", "^(Repair|Réparer|Clean|Nettoyer|Sell|Vendre|Debug|Déboguer)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                                .Take(2).ToList();
                            if (menu.Count == 0) { queued.Add(o + ": -"); continue; }
                            foreach (var pick in menu)
                            {
                                var actor = sims[n++ % sims.Count];
                                vm.SendCommand(new VMNetInteractionCmd { Interaction = pick.m.ID, ActorUID = actor.PersistID, CalleeID = pick.p.ObjectID, Param0 = pick.m.Param0, Global = pick.m.Global });
                                SeasonsUsed[o.ToString() + " / " + pick.m.Name] = actor.Name;
                            }
                            queued.Add(o + ": " + string.Join(", ", menu.Select(x => x.m.Name)));
                        }
                        Log("seasonsuse " + sims.Count + " Sims: " + string.Join(" | ", queued));
                    }
                    break;
                case "seasonsdone": //what the Sims ran from seasonsuse (an interaction counts once it has been active)
                    {
                        var ran = SeasonsRan.Count;
                        Log("seasonsdone entities=" + vm.Entities.Count + " goto=" + vm.Entities.Count(x => x.Object.OBJ.GUID == 0x000007C4) + " ran " + ran + " of " + SeasonsUsed.Count + "; not run: " + string.Join(" | ", SeasonsUsed.Keys.Where(k => !SeasonsRan.Contains(k)).Take(60)));
                        SeasonsUsed.Clear(); SeasonsRan.Clear();
                    }
                    break;
                case "seasonsclear": //removes what seasonsplace placed
                    foreach (var o in SeasonsPlaced) if (!o.Dead) o.MultitileGroup.Delete(vm.Context);
                    Log("seasonsclear " + SeasonsPlaced.Count);
                    SeasonsPlaced.Clear();
                    break;
                case "settingstab": //settingstab N: the settings dialog on tab N (0 game, 1 seasons, 2 display)
                    if (SimiOS.Client.UI.Panels.UISettingsDialog.Current == null)
                        FSO.Client.UI.Framework.UIScreen.GlobalShowDialog(new SimiOS.Client.UI.Panels.UISettingsDialog(), true);
                    SimiOS.Client.UI.Panels.UISettingsDialog.Current.ShowTab(int.Parse(arg));
                    break;
                case "seasondays": //seasondays SUMMER,AUTUMN,WINTER,SPRING[,WEATHEROFF]: the season settings (0 = off), sent to the lot
                    {
                        var p = arg.Split(',').Select(int.Parse).ToArray();
                        var st = GlobalSettings.Default;
                        st.SeasonSummerDays = p[0]; st.SeasonAutumnDays = p[1]; st.SeasonWinterDays = p[2]; st.SeasonSpringDays = p[3];
                        if (p.Length > 4) { st.WeatherRain = (p[4] & 1) == 0; st.WeatherSnow = (p[4] & 2) == 0; st.WeatherHail = (p[4] & 4) == 0; st.WeatherFog = (p[4] & 8) == 0; }
                        SimiOS.Client.Utils.FreeWill.Apply(GameFacade.Screens.CurrentUIScreen as SimiOS.Client.UI.Screens.TS1GameScreen);
                        Log("seasondays " + arg);
                    }
                    break;
                case "calsweep": //calsweep A B: SimiOS's calendar for days A..B (weekday, season, day, holiday, controller day, weather, fog, temperature)
                    {
                        var p = arg.Split(' ').Select(int.Parse).ToArray();
                        var len = FSO.SimAntics.Utils.VMSeasons.Lengths(vm.GlobalState);
                        var off = FSO.SimAntics.Utils.VMSeasons.WeatherOffFlags(vm.GlobalState);
                        var names = new[] { "Sum", "Aut", "Win", "Spr" };
                        for (int d = p[0]; d <= p[1]; d++)
                        {
                            var sd = FSO.SimAntics.Utils.VMSeasons.DayOf(d, len);
                            var (h, hl) = FSO.SimAntics.Utils.VMSeasons.HolidayDays(sd.Length);
                            var cday = FSO.SimAntics.Utils.VMSeasons.ControllerDay(sd);
                            var f = FSO.SimAntics.Utils.VMSeasons.FrontOf(d, len, off);
                            int cs = ((cday - 1) / 90) % 4, cin = (cday - 1) % 90 + 1;
                            Log("cal day " + d + " " + (System.DayOfWeek)(((d - 1) % 7 + 7) % 7) + " " + names[sd.Season] + " " + (sd.Index + 1) + "/" + sd.Length + " y" + sd.Year
                                + (sd.Index >= h && sd.Index <= hl ? " HOLIDAY" : "") + " ctlDay " + cday + " (ctl season " + names[cs] + " day " + cin + (cin == 24 || cin == 25 ? " holiday" : "") + ")"
                                + " front " + (f.Duration == 0 ? "-" : (f.Hail ? "hail" : f.Snow ? "snow" : f.Storm ? "storm" : "rain") + "@" + f.Start.ToString("0"))
                                + " fog8h " + FSO.SimAntics.Utils.VMSeasons.FogPercent(d, 8, len, off) + " t15h " + FSO.SimAntics.Utils.VMSeasons.Temperature(d, 15, len, off));
                        }
                    }
                    break;
                case "seasonstatus": //the thermostat's status messages as SimiOS words them, and the routine hooks so far
                    Log("status: " + FSO.SimAntics.Utils.VMSeasons.DialogText?.Invoke(vm, 4115, null)?.Replace("\n", " | "));
                    Log("winterlights: " + FSO.SimAntics.Utils.VMSeasons.DialogText?.Invoke(vm, 4256, new short[] { 5, 0, 0, 0, 0, 0, 0, 0, 0, 8, 12 })?.Replace("\n", " | "));
                    Log("hooks season_of/leaves/apple: " + string.Join("/", FSO.SimAntics.Utils.VMSeasons.HookHits)
                        + " calendar file: " + (File.Exists(Path.Combine(FSO.Content.Content.Get().Neighborhood.UserPath ?? "", "SimiOSSeasons.txt")) ? File.ReadAllText(Path.Combine(FSO.Content.Content.Get().Neighborhood.UserPath, "SimiOSSeasons.txt")).Trim() : "none"));
                    break;
                case "clockline": //the clock's caption and the season icon's tooltip
                    Log("clock " + SimiOS.Client.Utils.WorldClock.Display(vm.Context.Clock) + " weekend=" + SimiOS.Client.Utils.Weekend.IsWeekend(vm.Context.Clock)
                        + " fog=" + WeatherSettings.Fog(GlobalSettings.Default, vm) + " temp=" + WeatherSettings.FormatTemperature(FSO.SimAntics.Utils.VMSeasons.TemperatureNow(vm))
                        + " code=0x" + WeatherSettings.Code(GlobalSettings.Default, vm).ToString("X4") + " hailG=" + vm.GlobalState[59] + " fogG=" + vm.GlobalState[60]
                        + " g54-58=" + string.Join(",", Enumerable.Range(54, 5).Select(i => vm.GlobalState[i])));
                    break;
                case "calendar": //the flip clock calendar
                    SimiOS.Client.UI.Panels.UISeasonClock.Show(vm);
                    break;
                case "waitgear": //wait until a raincoat / umbrella choice is open
                    Waiting = (sc) => SimiOS.Client.UI.Panels.LotControls.UISelectSkinAlert.LastGear != null;
                    break;
                case "gearchoice": //gearchoice N: answer the open raincoat / umbrella choice with carousel entry N
                    {
                        var gear = SimiOS.Client.UI.Panels.LotControls.UISelectSkinAlert.LastGear;
                        if (gear == null) { Log("gearchoice: none open"); break; }
                        Log("gearchoice " + arg + " of " + gear.NPanel.ActiveBodies.Count + ": " + string.Join(" ", gear.NPanel.ActiveBodyTex.Take(12)));
                        gear.NPanel.Answer(short.Parse(arg));
                        SimiOS.Client.UI.Panels.LotControls.UISelectSkinAlert.LastGear = null;
                    }
                    break;
                case "ctlattr": //ctlattr I V: set attribute I of the Seasons Controller (1 = weather mode: 0 clear, 1 rain, 2 snow, 3 auto, 4 storm)
                    {
                        var p = arg.Split(' ');
                        foreach (var ctl in vm.Entities.Where(x => x.Object.OBJ.GUID == FSO.SimAntics.Utils.VMSeasons.ControllerGUID))
                            ctl.SetAttribute(int.Parse(p[0]), short.Parse(p[1]));
                        Log("ctlattr " + arg);
                    }
                    break;
                case "setday": //setday N: move the clock to DaysRunning N (day 1 = 1 June 1997), same hour
                    {
                        var c = vm.Context.Clock;
                        var dayIndex = 1997 * 360 + 5 * 30 + int.Parse(arg) - 1;
                        c.Year = dayIndex / 360; c.Month = (dayIndex % 360) / 30 + 1; c.DayOfMonth = dayIndex % 30 + 1;
                        Log("setday " + arg + " -> " + c.DayOfMonth + "/" + c.Month + "/" + c.Year);
                    }
                    break;
                case "weatherstats":
                    //weather over a simulated year on this lot (clock restored afterwards)
                    var sClock = vm.Context.Clock;
                    int oMonth = sClock.Month, oDay = sClock.DayOfMonth, oHour = sClock.Hours;
                    for (int m = 1; m <= 12; m++)
                    {
                        int clear = 0, rain = 0, storm = 0, snow = 0;
                        for (int d = 1; d <= 28; d++)
                            for (int h = 0; h < 24; h += 6)
                            {
                                sClock.Month = m; sClock.DayOfMonth = d; sClock.Hours = h;
                                var c = WeatherSettings.Code(GlobalSettings.Default, vm);
                                if ((c & 0xFF) == 0) clear++;
                                else if (((c >> 9) & 3) == 1) snow++;
                                else if (((c >> 11) & 1) == 1) storm++;
                                else rain++;
                            }
                        Log("weather month " + m + ": clear " + clear + " rain " + rain + " storm " + storm + " snow " + snow);
                    }
                    sClock.Month = oMonth; sClock.DayOfMonth = oDay; sClock.Hours = oHour;
                    break;
                case "lifespan":
                    //old age after arg days (0: now), for this run only
                    AgingController.LifespanOverride = int.Parse(arg);
                    screen.Aging?.ForceCheck();
                    break;
                case "floorstats":
                    //log the two most common ground floor patterns of every row and column
                    var fArch = vm.Context.Architecture;
                    var fFloors = fArch.Floors[0];
                    for (int axis = 0; axis < 2; axis++)
                    {
                        for (int line = 0; line < (axis == 0 ? fArch.Height : fArch.Width); line++)
                        {
                            var fCounts = new Dictionary<ushort, int>();
                            var fLen = axis == 0 ? fArch.Width : fArch.Height;
                            for (int i = 0; i < fLen; i++)
                            {
                                var p = (axis == 0 ? fFloors[line * fArch.Width + i] : fFloors[i * fArch.Width + line]).Pattern;
                                fCounts.TryGetValue(p, out var fc);
                                fCounts[p] = fc + 1;
                            }
                            Log((axis == 0 ? "row " : "col ") + line + ": " + string.Join(", ",
                                fCounts.OrderByDescending(x => x.Value).Take(3).Select(x => x.Key + "x" + x.Value)));
                        }
                    }
                    foreach (var portal in vm.Entities.Where(x => x.Object?.Resource.Name?.ToLowerInvariant().Contains("carportal") == true))
                        Log("carportal " + portal.Object.OBJ.GUID.ToString("X8") + " at " + portal.Position + " dir " + portal.Direction);
                    break;
                case "spawn":
                    //create the object whose catalog name contains arg next to the first sim, and center on it
                    var spawnCatalog = FSO.Content.Content.Get().WorldObjects.Entries.Values;
                    var spawnRef = spawnCatalog.FirstOrDefault(x => x.Name?.IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0);
                    var anchor = vm.Context.ObjectQueries.Avatars.FirstOrDefault();
                    if (spawnRef == null || anchor == null) { Log("spawn: nothing matching " + arg); break; }
                    var spawnPos = anchor.Position;
                    spawnPos.x += 16;
                    var spawned = vm.Context.CreateObjectInstance((uint)spawnRef.ID, spawnPos, FSO.LotView.Model.Direction.SOUTH, false);
                    var spawnedEnt = spawned?.BaseObject;
                    Log("spawn " + spawnRef.Name + " (" + spawnRef.FileName + ") -> " + (spawnedEnt == null ? "failed" : spawnedEnt.ToString()));
                    if (spawnedEnt is VMAvatar spawnedAvatar)
                    {
                        Log("spawned avatar body=" + spawnedAvatar.BodyOutfit + " head=" + spawnedAvatar.HeadOutfit);
                    }
                    if (spawnedEnt?.WorldUI != null) vm.Context.World.CenterTo(spawnedEnt.WorldUI);
                    break;
                case "window":
                    //resize the window, in points: "window 1512 852"
                    var wsz = arg.Split(' ');
                    SDL_SetWindowSize(FSO.Client.GameFacade.Game.Window.Handle, int.Parse(wsz[0]), int.Parse(wsz[1]));
                    break;
                case "pie":
                    //pie menu of the objects matching arg, for the selected Sim, and where the object can be clicked
                    foreach (var pieObj in vm.Entities.Where(x => x.ToString().IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0).ToList())
                    {
                        var pieCaller = screen.SelectedAvatar;
                        var pieItems = pieCaller == null ? null : pieObj.GetPieMenu(vm, pieCaller, false, true);
                        Log("pie " + pieObj + " id=" + pieObj.ObjectID + " for " + pieCaller?.Name + ": " + (pieItems == null ? "no Sim" : string.Join(" | ", pieItems.Select(x => x.Name))));
                        if (pieObj.WorldUI == null) continue;
                        var pieSp = pieObj.WorldUI.GetScreenPos(screen.World.State);
                        int hits = 0; var hitAt = "";
                        for (int dy = -300; dy <= 60; dy += 12)
                            for (int dx = -120; dx <= 120; dx += 12)
                            {
                                var id = screen.World.GetObjectIDAtScreenPos((int)pieSp.X + dx, (int)pieSp.Y + dy, FSO.Client.GameFacade.GraphicsDevice);
                                if (id == pieObj.ObjectID) { hits++; if (hitAt == "") hitAt = ((int)pieSp.X + dx) + "," + ((int)pieSp.Y + dy); }
                            }
                        Log("pie clickable points=" + hits + " first=" + hitAt);
                    }
                    break;
                case "pickcheck":
                    //feed objects' screen positions through the mouse path and compare with their real tile
                    {
                        var world = screen.World;
                        Log("pickcheck dpi=" + FSO.Common.FSOEnvironment.DPIScaleFactor + " input=" + FSO.Common.FSOEnvironment.InputScaleFactor
                            + " viewport=" + FSO.Client.GameFacade.GraphicsDevice.Viewport.Width + "x" + FSO.Client.GameFacade.GraphicsDevice.Viewport.Height
                            + " backbuffer=" + FSO.Common.Utils.PPXDepthEngine.GetWidthHeight() + " worldpx=" + world.State.WorldSpace.WorldPx
                            + " ui=" + FSO.Client.GlobalSettings.Default.GraphicsWidth + "x" + FSO.Client.GlobalSettings.Default.GraphicsHeight
                            + " zoom=" + world.BackbufferScale);
                        int pcCount = 0;
                        foreach (var pcEnt in vm.Entities)
                        {
                            if (!(pcEnt is VMGameObject) || pcEnt.Position == FSO.LotView.Model.LotTilePos.OUT_OF_WORLD || pcEnt.Position.Level != world.State.Level) continue;
                            if (pcEnt.MultitileGroup.BaseObject != pcEnt || pcEnt.MultitileGroup.Objects.Count > 1) continue;
                            var sp = pcEnt.WorldUI.GetScreenPos(world.State);
                            var asSimiOS = world.EstTileAtPosWithScroll(sp); //what the game uses now
                            var asPixels = world.EstTileAtPosWithScroll(sp);
                            var picked = world.GetObjectIDAtScreenPos((int)sp.X, (int)sp.Y, FSO.Client.GameFacade.GraphicsDevice);
                            Log("pick " + pcEnt.ToString() + " tile=" + pcEnt.Position.TileX + "," + pcEnt.Position.TileY + " screen=" + (int)sp.X + "," + (int)sp.Y
                                + " est=" + asSimiOS.X.ToString("0.0") + "," + asSimiOS.Y.ToString("0.0")
                                + " est/px=" + asPixels.X.ToString("0.0") + "," + asPixels.Y.ToString("0.0")
                                + " pickedID=" + picked + " id=" + pcEnt.ObjectID);
                            if (++pcCount >= 6) break;
                        }
                    }
                    break;
                case "guid":
                    {
                        var gid = Convert.ToUInt32(arg, 16);
                        var gobj = FSO.Content.Content.Get().WorldObjects.Get(gid);
                        Log("guid " + arg + ": " + (gobj == null ? "none" : gobj.OBJ.ChunkLabel + " file=" + gobj.Resource.Name + " semiglobal=" + gobj.Resource.SemiGlobal?.Iff?.Filename));
                    }
                    break;
                case "targetzoom2":
                    screen.LotControl.TargetZoom = float.Parse(arg, CultureInfo.InvariantCulture);
                    break;
                case "mouseobj":
                    {
                        //move the simulated mouse onto a clickable point of the first object matching arg
                        var moObj = vm.Entities.FirstOrDefault(x => x.ToString().IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0 && x.WorldUI != null && x.Position != FSO.LotView.Model.LotTilePos.OUT_OF_WORLD);
                        if (moObj == null) { Log("mouseobj: no " + arg); break; }
                        screen.World.CenterTo((FSO.LotView.Components.EntityComponent)moObj.WorldUI);
                        screen.World.State.InvalidateCamera();
                        var moSp = moObj.WorldUI.GetScreenPos(screen.World.State);
                        Point? moHit = null;
                        for (int dy = -300; dy <= 60 && moHit == null; dy += 6)
                            for (int dx = -120; dx <= 120 && moHit == null; dx += 6)
                                if (screen.World.GetObjectIDAtScreenPos((int)moSp.X + dx, (int)moSp.Y + dy, FSO.Client.GameFacade.GraphicsDevice) == moObj.ObjectID)
                                    moHit = new Point((int)moSp.X + dx, (int)moSp.Y + dy);
                        if (moHit == null) { Log("mouseobj: " + moObj + " not clickable on screen"); break; }
                        //the world point as seen on screen (near zoom magnifies around the middle)
                        var moScale = screen.World.BackbufferScale;
                        var moSize = FSO.Common.Utils.PPXDepthEngine.GetWidthHeight();
                        var moMid = new Vector2(moSize.X / 2f, moSize.Y / 2f);
                        moHit = ((moHit.Value.ToVector2() - moMid) * moScale + moMid).ToPoint();
                        FSO.Common.Rendering.Framework.GameScreen.TestMouse = new Microsoft.Xna.Framework.Input.MouseState(moHit.Value.X, moHit.Value.Y, 0,
                            Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released,
                            Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released);
                        Log("mouseobj " + moObj + " id=" + moObj.ObjectID + " at " + moHit.Value);
                    }
                    break;
                case "mousexy":
                    {
                        //"mousexy x y" in UI units (as laid out on screen)
                        var mxy = arg.Split(' ');
                        var mscale = FSO.Common.FSOEnvironment.DPIScaleFactor;
                        FSO.Common.Rendering.Framework.GameScreen.TestMouse = new Microsoft.Xna.Framework.Input.MouseState((int)(float.Parse(mxy[0], CultureInfo.InvariantCulture) * mscale), (int)(float.Parse(mxy[1], CultureInfo.InvariantCulture) * mscale), 0,
                            Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released,
                            Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released);
                    }
                    break;
                case "rpress": //rpress / rrelease: the right mouse button at the test mouse position
                case "rrelease":
                    {
                        var rcur = FSO.Common.Rendering.Framework.GameScreen.TestMouse ?? new Microsoft.Xna.Framework.Input.MouseState();
                        var rbtn = name == "rpress" ? Microsoft.Xna.Framework.Input.ButtonState.Pressed : Microsoft.Xna.Framework.Input.ButtonState.Released;
                        FSO.Common.Rendering.Framework.GameScreen.TestMouse = new Microsoft.Xna.Framework.Input.MouseState(rcur.X, rcur.Y, 0, Microsoft.Xna.Framework.Input.ButtonState.Released,
                            Microsoft.Xna.Framework.Input.ButtonState.Released, rbtn,
                            Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released);
                    }
                    break;
                case "camera": //what the camera follows and where it looks
                    {
                        var camAnchor = screen.World?.State.ScrollAnchor;
                        var followed = camAnchor == null ? null : vm.Context.ObjectQueries.Avatars.FirstOrDefault(x => x.WorldUI == camAnchor);
                        Log("camera follows " + (followed?.Name ?? "nobody") + " center " + screen.World?.State.CenterTile
                            + (followed != null ? " sim at " + followed.VisualPosition : ""));
                    }
                    break;
                case "press":
                case "release":
                    {
                        var mcur = FSO.Common.Rendering.Framework.GameScreen.TestMouse ?? new Microsoft.Xna.Framework.Input.MouseState();
                        var mbtn = name == "press" ? Microsoft.Xna.Framework.Input.ButtonState.Pressed : Microsoft.Xna.Framework.Input.ButtonState.Released;
                        FSO.Common.Rendering.Framework.GameScreen.TestMouse = new Microsoft.Xna.Framework.Input.MouseState(mcur.X, mcur.Y, 0, mbtn,
                            Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released,
                            Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released);
                    }
                    break;
                case "mousepie":
                    {
                        //move the simulated mouse onto the pie menu button whose caption contains arg
                        var mpPie = screen.LotControl.PieMenu;
                        var mpBtn = mpPie?.m_PieButtons.FirstOrDefault(b => (b.Caption ?? "").IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0);
                        if (mpBtn == null) { Log("mousepie: no button " + arg + " in " + string.Join(" | ", mpPie?.m_PieButtons.Select(b => b.Caption) ?? new string[0])); break; }
                        var mpB = mpBtn.GetBounds();
                        var mpAt = mpBtn.LocalPoint(new Vector2(mpB.X + mpB.Width / 2f, mpB.Y + mpB.Height / 2f));
                        FSO.Common.Rendering.Framework.GameScreen.TestMouse = new Microsoft.Xna.Framework.Input.MouseState((int)mpAt.X, (int)mpAt.Y, 0,
                            Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released,
                            Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released);
                        Log("mousepie '" + mpBtn.Caption + "' at " + mpAt);
                    }
                    break;
                case "queues":
                    foreach (var qa in vm.Context.ObjectQueries.Avatars)
                        Log("queue " + qa.Name + ": " + string.Join(" | ", qa.Thread.Queue.Select(q => q.Name + (q.Callee != null ? "@" + q.Callee : ""))));
                    break;
                case "stripes":
                    {
                        var stack = new Stack<FSO.Client.UI.Framework.UIElement>();
                        stack.Push(screen);
                        while (stack.Count > 0)
                        {
                            var el = stack.Pop();
                            if (el is SimiOS.Client.UI.Controls.UIDiagonalStripe st)
                                Log("stripe in " + st.Parent?.GetType().Name + "/" + st.Parent?.Parent?.GetType().Name + " size=" + st.BodySize + " start=" + st.StartOff + " color=" + st.Color + " visible=" + st.Visible + " pos=" + st.Position);
                            if (el is FSO.Client.UI.Framework.UIContainer c) foreach (var ch in c.GetChildren()) stack.Push(ch);
                        }
                    }
                    break;
                case "objcount":
                    Log("objcount " + arg + "=" + vm.Entities.Count(x => x.ToString().IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0 && x.MultitileGroup.BaseObject == x)
                        + " budget=" + vm.TS1State?.CurrentFamily?.Budget + " holding=" + screen.LotControl.ObjectHolder.Holding?.Group?.BaseObject
                        + " screen=" + FSO.Client.UI.Framework.UIScreen.Current.ScreenWidth + "x" + FSO.Client.UI.Framework.UIScreen.Current.ScreenHeight);
                    break;
                case "strscan":
                    {
                        //translated string tables whose entries are data (names of animations, files...)
                        //that differ from the English ones
                        var lang = FSO.Files.Formats.IFF.Chunks.STR.DefaultLangCode;
                        var en = FSO.Files.Formats.IFF.Chunks.STRLangCode.EnglishUS;
                        var dataRx = new System.Text.RegularExpressions.Regex(@"^[A-Za-z0-9_\-\.,=;:\$#]+$");
                        var iffs = new Dictionary<FSO.Files.Formats.IFF.IffFile, string>();
                        Action<FSO.Files.Formats.IFF.IffFile, string> addIff = (f, n) => { if (f != null && !iffs.ContainsKey(f)) iffs[f] = n; };
                        try { addIff(vm.Context.Globals?.Resource?.MainIff, "global"); } catch (Exception) { }
                        foreach (var entry in FSO.Content.Content.Get().WorldObjects.Entries.Values.ToList())
                        {
                            try
                            {
                                var go = FSO.Content.Content.Get().WorldObjects.Get(entry.ID);
                                if (go == null) continue;
                                addIff(go.Resource.MainIff, System.IO.Path.GetFileName(go.Resource.Name ?? entry.FileName ?? "?"));
                                addIff(go.Resource.SemiGlobal?.MainIff, "semi:" + go.Resource.SemiGlobal?.MainIff?.Filename);
                            }
                            catch (Exception) { }
                        }
                        var ngh = FSO.Content.Content.Get().Neighborhood;
                        addIff(ngh.MainResource, "Neighborhood.iff");
                        addIff(ngh.LotLocations, "LotLocations.iff");
                        var hits = new List<string>();
                        int tables = 0;
                        foreach (var kv in iffs)
                        {
                            foreach (var str in kv.Key.List<FSO.Files.Formats.IFF.Chunks.STR>() ?? new List<FSO.Files.Formats.IFF.Chunks.STR>())
                            {
                                try { if (str.LanguageSets == null || str.LanguageSets.Length < (int)lang || str.LanguageSets[(int)lang - 1] == null || !str.IsSetInit(lang)) continue; }
                                catch (Exception) { continue; }
                                tables++;
                                int diff = 0; string sample = null;
                                for (int si = 0; si < str.Length; si++)
                                {
                                    string e, f;
                                    try { e = str.GetString(si, en); f = str.GetString(si, lang); } catch (Exception) { continue; }
                                    if (string.IsNullOrEmpty(e) || e == f || !dataRx.IsMatch(e)) continue;
                                    diff++;
                                    if (sample == null) sample = "[" + si + "] en=" + e + " fr=" + f;
                                }
                                if (diff > 0) hits.Add(kv.Value + " STR#" + str.ChunkID + " '" + str.ChunkLabel + "' x" + diff + " " + sample);
                            }
                        }
                        Log("strscan " + iffs.Count + " files, " + tables + " translated tables, " + hits.Count + " with data differences");
                        foreach (var h in hits.Take(80)) Log("strscan " + h);
                    }
                    break;
                case "notestate":
                    {
                        var ns = screen.Notifications;
                        var kids = screen.GetChildren();
                        Log("notestate parent=" + (ns?.Parent == screen) + " index=" + kids.IndexOf(ns) + "/" + kids.Count + " visible=" + ns?.Visible + " items=" + ns?.GetChildren().Count
                            + " first=" + string.Join(",", ns?.GetChildren().Take(2).Select(c => c.Position + " op=" + c.Opacity + " vis=" + c.Visible) ?? new string[0]) + " screenW=" + screen.ScreenWidth
                            + " last=" + kids.LastOrDefault()?.GetType().Name);
                    }
                    break;
                case "notesoff": //hide the notifications (screenshots)
                    screen.Notifications.Visible = false;
                    break;
                case "notify":
                    var nParts = arg.Split('|');
                    screen.Notifications.Add(nParts[0], nParts.Length > 1 ? nParts[1] : "");
                    break;
                case "closepie":
                    screen.LotControl.ClosePie();
                    break;
                case "piestate":
                    Log("piestate mouseOn=" + screen.LotControl.MouseIsOn + " selected=" + screen.SelectedAvatar?.Name + "#" + screen.SelectedAvatar?.PersistID + " active=" + screen.LotControl.ActiveEntity?.ToString() + "#" + screen.LotControl.ActiveEntity?.PersistID
                        + " myUID=" + vm.MyUID + " pie=" + (screen.LotControl.PieMenu == null ? "none" : screen.LotControl.PieMenu.m_Obj + " for " + screen.LotControl.PieMenu.m_Caller)
                        + " holding=" + screen.LotControl.ObjectHolder.Holding?.Group?.BaseObject);
                    break;
                case "carlist": //the game's vehicle objects
                    {
                        var objs = (FSO.Content.TS1.TS1ObjectProvider)FSO.Content.Content.Get().WorldObjects;
                        foreach (var entry in objs.Entries.Values.Where(x => x.Name != null && System.Text.RegularExpressions.Regex.IsMatch(x.Name, "car|limo|taxi|bus|wagon|trolley|truck|jeep|suv|squad|bentley|van", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).OrderBy(x => x.Name))
                        {
                            var o = objs.Get(entry.ID);
                            if (o == null) continue;
                            var d = o.OBJ;
                            Log("car " + entry.Name + " file=" + System.IO.Path.GetFileName(o.Resource?.Name ?? entry.FileName ?? "") + " guid=" + entry.ID.ToString("X8") + " label=" + d.ChunkLabel + " price=" + d.Price + " master=" + d.MasterID + " sub=" + d.SubIndex + " type=" + d.ObjectType + " func=" + d.FunctionFlags);
                        }
                    }
                    break;
                case "place": //place <guid hex> <x> <y>: an object on that tile, then its state
                    {
                        var pl = arg.Split(' ');
                        var plGuid = Convert.ToUInt32(pl[0], 16);
                        var plGroup = vm.Context.CreateObjectInstance(plGuid, FSO.LotView.Model.LotTilePos.FromBigTile(short.Parse(pl[1]), short.Parse(pl[2]), 1), pl.Length > 3 ? (FSO.LotView.Model.Direction)Enum.Parse(typeof(FSO.LotView.Model.Direction), pl[3], true) : FSO.LotView.Model.Direction.NORTH);
                        Log("place " + pl[0] + " -> " + (plGroup == null ? "refused" : plGroup.BaseObject + " objects=" + plGroup.Objects.Count + " at " + plGroup.BaseObject.Position));
                        if (plGroup != null) PlacedTest = plGroup.BaseObject;
                    }
                    break;
                case "placed": //what became of the last placed object
                    Log("placed: " + (PlacedTest == null ? "none" : (PlacedTest.Dead ? "deleted" : PlacedTest + " at " + PlacedTest.Position + " thread=" + string.Join(">", PlacedTest.Thread?.Stack?.Select(f => f.Routine?.Rti?.Name ?? "?") ?? new string[0]))));
                    break;
                case "spawnguid":
                    {
                        //create the Sim (or object) with this GUID at the mailbox; logs whether it was allowed
                        var sgGuid = Convert.ToUInt32(arg, 16);
                        var sgGroup = vm.Context.CreateObjectInstance(sgGuid, FSO.LotView.Model.LotTilePos.OUT_OF_WORLD, FSO.LotView.Model.Direction.NORTH);
                        Log("spawnguid " + arg + " -> " + (sgGroup == null ? "refused" : "created " + sgGroup.BaseObject));
                    }
                    break;
                case "famsetdisk":
                    {
                        //repair: set family N's money in the save's Neighborhood.iff on disk only
                        var fsArgs = arg.Split(' ');
                        var fsPath = System.IO.Path.Combine(FSO.Content.Content.Get().Neighborhood.UserPath, "Neighborhood.iff");
                        var fsIff = new FSO.Files.Formats.IFF.IffFile(fsPath);
                        var fsFam = fsIff.Get<FSO.Files.Formats.IFF.Chunks.FAMI>(ushort.Parse(fsArgs[0]));
                        var fsOld = fsFam?.Budget;
                        if (fsFam != null)
                        {
                            fsFam.Budget = int.Parse(fsArgs[1]);
                            using (var fsStream = new System.IO.FileStream(fsPath, System.IO.FileMode.Create)) fsIff.Write(fsStream);
                        }
                        Log("famsetdisk " + fsPath + " family " + fsArgs[0] + ": " + fsOld + " -> " + fsFam?.Budget);
                    }
                    break;
                case "famcheck":
                    {
                        //family N's money in memory and on disk
                        var fcId = ushort.Parse(arg);
                        var fcMem = FSO.Content.Content.Get().Neighborhood.MainResource.Get<FSO.Files.Formats.IFF.Chunks.FAMI>(fcId);
                        var fcDisk = new FSO.Files.Formats.IFF.IffFile(System.IO.Path.Combine(FSO.Content.Content.Get().Neighborhood.UserPath, "Neighborhood.iff")).Get<FSO.Files.Formats.IFF.Chunks.FAMI>(fcId);
                        Log("famcheck " + fcId + " memory=" + fcMem?.Budget + " disk=" + fcDisk?.Budget);
                    }
                    break;
                case "families":
                    Log("families: " + string.Join(" | ", FSO.Content.Content.Get().Neighborhood.FamilyForHouse
                        .Where(f => f.Key > 0).Select(f => f.Key + "=" + f.Value.ChunkID + "(" + f.Value.FamilyGUIDs.Length + ")")));
                    break;
                case "visit":
                    //"visit N": the selected Sim visits house N alone; "visit N all" with the household
                    var visitArgs = arg.Split(' ');
                    SimiOS.Client.Utils.VisitTravel.VisitNow(screen, short.Parse(visitArgs[0]), visitArgs.Length > 1);
                    break;
                case "gohome":
                    if (screen.SelectedAvatar != null) SimiOS.Client.Utils.VisitTravel.GoHome(screen, screen.SelectedAvatar);
                    break;
                case "bulldozewall":
                    {
                        var bz = new SimiOS.Client.UI.Panels.UIBulldozer(vm, screen.LotControl);
                        Log("bulldozewall: " + bz.TestKnockDownWall());
                    }
                    break;
                case "bulldozearea": //bulldozearea x0 y0 x1 y1: clears it ("count" first to see what it holds)
                case "countarea":
                    {
                        var ba = arg.Split(' ').Select(int.Parse).ToArray();
                        var rect = new Microsoft.Xna.Framework.Rectangle(ba[0], ba[1], ba[2] - ba[0], ba[3] - ba[1]);
                        var bz = new SimiOS.Client.UI.Panels.UIBulldozer(vm, screen.LotControl);
                        Log(name + " " + arg + ": " + (name == "countarea" ? bz.TestCount(rect) : bz.ClearArea(rect)));
                    }
                    break;
                case "findobj": //findobj text: objects whose name contains it, with their GUID
                    {
                        var prov = FSO.Content.Content.Get().WorldObjects as FSO.Content.Interfaces.AbstractObjectProvider;
                        var hits = prov?.Entries.Values.Where(x => ((x.Name ?? "") + " " + (x.FileName ?? "")).IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0)
                            .Select(x => "0x" + x.ID.ToString("X8") + " " + x.Name + " (" + x.FileName + ")").Take(40).ToList();
                        Log("findobj " + arg + ": " + (hits == null ? "no provider" : string.Join(" | ", hits)));
                    }
                    break;
                case "status": //the household's day: time, money, each Sim's job, school, action, where we are
                    {
                        var c = vm.Context.Clock;
                        var fam = screen.ActiveFamily;
                        var sims = vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>().Where(x => fam != null && fam.FamilyGUIDs.Contains(x.Object.OBJ.GUID)).ToList();
                        Log("status " + arg + " | day " + c.DayOfMonth + "/" + c.Month + " " + c.Hours + ":" + c.Minutes.ToString("00")
                            + " | lot " + vm.GetGlobalValue(10) + (screen.RemoteVisit ? " (visiting " + CityNet.PeerName + ")" : "") + (screen.Downtown ? " downtown" : "")
                            + " | money " + fam?.Budget + " | peer at " + CityNet.PeerHouse + " | visitors " + LotNet.HasVisitors
                            + " | " + string.Join("; ", sims.Select(x => x.Name + " job " + x.GetPersonData(VMPersonDataVariable.JobType) + "/" + x.GetPersonData(VMPersonDataVariable.JobPromotionLevel)
                                + " perf " + x.GetPersonData(VMPersonDataVariable.JobPerformance) + " away " + x.GetPersonData(VMPersonDataVariable.TS1AtWorkSchool)
                                + " (" + (x.Thread.ActiveAction?.Name ?? "idle") + ")" + " at " + (x.Position == FSO.LotView.Model.LotTilePos.OUT_OF_WORLD ? "outside" : x.Position.TileX + "," + x.Position.TileY)
                                + (x.WorldUI?.Visible == false ? " hidden" : "")))
                            + " | family members home " + sims.Count + "/" + (fam?.FamilyGUIDs.Length ?? 0));
                    }
                    break;
                case "untilday": //untilday D: wait until the day of the month is D
                    {
                        var day = int.Parse(arg);
                        Waiting = (s) => s.vm != null && s.vm.Context.Clock.DayOfMonth >= day;
                    }
                    break;
                case "buildwall": //buildwall x y length (or "buildwall auto length": the first free spot inside the buildable area)
                    {
                        var bwa = arg.Split(' ');
                        int[] bw;
                        if (bwa[0] == "auto")
                        {
                            var len = int.Parse(bwa[1]);
                            var ar = vm.Context.Architecture;
                            var area = new Rectangle(1, 1, ar.Width - 2, ar.Height - 2); //(stock lots: the fine buildable mask decides, OutsideClip)
                            var taken = new HashSet<(int, int)>(vm.Entities.Where(e => e.Position.Level == 1 && e.Position != FSO.LotView.Model.LotTilePos.OUT_OF_WORLD).Select(e => ((int)e.Position.TileX, (int)e.Position.TileY)));
                            bw = null;
                            for (int yy = area.Y + 2; yy < area.Bottom - 2 && bw == null; yy++)
                                for (int xx = area.X + 2; xx < area.Right - len - 2 && bw == null; xx++)
                                {
                                    bool free = true;
                                    for (int k = -1; k <= len && free; k++)
                                        for (int dy = -1; dy <= 1 && free; dy++)
                                            if (taken.Contains((xx + k, yy + dy)) || ar.OutsideClip((short)(xx + k), (short)(yy + dy), 1)
                                                || ar.GetWall((short)(xx + k), (short)(yy + dy), 1).Segments != 0) free = false;
                                    if (free) bw = new[] { xx, yy, len };
                                }
                            if (bw == null) { Log("buildwall: no free spot"); break; }
                            AutoWall = bw;
                        }
                        else bw = bwa.Select(int.Parse).ToArray();
                        vm.SendCommand(new VMNetArchitectureCmd { Commands = new List<VMArchitectureCommand> { new VMArchitectureCommand {
                            Type = VMArchitectureCommandType.WALL_LINE, level = 1, x = bw[0], y = bw[1], x2 = bw[2], y2 = 0, pattern = 1, style = 1 } } });
                        var archv = vm.Context.Architecture;
                        Log("buildwall " + string.Join(",", bw) + " sent (money " + screen.ActiveFamily?.Budget + ") clip=" + archv.OutsideClip((short)bw[0], (short)bw[1], 1)
                            + " verify=" + FSO.SimAntics.Utils.VMArchitectureTools.VerifyDrawWall(archv, new Microsoft.Xna.Framework.Point(bw[0], bw[1]), bw[2], 0, 1)
                            + " buildable=" + archv.BuildableArea + " lot " + archv.Width + "x" + archv.Height);
                    }
                    break;
                case "visitpeer": //visit the other player's lot (live), with the household if "all"
                    Log("visitpeer: peer at " + CityNet.PeerHouse);
                    if (CityNet.PeerHouse > 0) SimiOS.Client.Utils.VisitTravel.VisitNow(screen, (short)CityNet.PeerHouse, arg == "all");
                    break;
                case "trybuild": //try build mode now (a visitor must be kept out)
                    screen.Frontend?.SwitchMode(UIMainPanelMode.BUILD);
                    Log("trybuild: mode now " + screen.Frontend?.MainPanel?.Mode + (screen.RemoteVisit ? " (visiting)" : ""));
                    screen.Frontend?.SwitchMode(UIMainPanelMode.LIVE);
                    break;
                case "setjob": //setjob type level: the selected Sim gets this job if they have none
                    {
                        var js = screen.SelectedAvatar;
                        var ja = arg.Split(' ').Select(short.Parse).ToArray();
                        if (js != null && js.GetPersonData(VMPersonDataVariable.JobType) == 0) { js.SetPersonData(VMPersonDataVariable.JobType, ja[0]); js.SetPersonData(VMPersonDataVariable.JobPromotionLevel, ja[1]); }
                        Log("setjob " + js?.Name + " -> " + js?.GetPersonData(VMPersonDataVariable.JobType) + "/" + js?.GetPersonData(VMPersonDataVariable.JobPromotionLevel));
                    }
                    break;
                case "savegame":
                    screen.Save();
                    Log("savegame done");
                    break;
                case "catalogfind": //catalogfind text: buy-mode items whose name contains it
                    {
                        var buyCatalog = FSO.Content.Content.Get().WorldObjects as FSO.Content.TS1.TS1ObjectProvider;
                        var hits = buyCatalog?.All().Where(x => (x.Name ?? "").IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0)
                            .Select(x => "0x" + x.GUID.ToString("X8") + " " + x.Name + " cat" + x.Category + "/" + x.Subsort).Take(40).ToList();
                        Log("catalogfind " + arg + ": " + (hits == null ? "no catalog" : string.Join(" | ", hits)));
                    }
                    break;
                case "objinfo": //objinfo GUID GUID...: what these objects are (label, catalog name)
                    foreach (var g in arg.Split(' '))
                    {
                        var guid = Convert.ToUInt32(g.Replace("0x", ""), 16);
                        var go = FSO.Content.Content.Get().WorldObjects.Get(guid);
                        Log("objinfo " + g + ": " + (go == null ? "none" : go.OBJ.ChunkLabel + " [" + go.Resource?.Name + "]"));
                    }
                    break;
                case "floorprofile": //the floors from each edge inwards (the street profile of a stock lot)
                    {
                        var ar = vm.Context.Architecture;
                        int w = ar.Width, h = ar.Height, mx = w / 2, my = h / 2;
                        Func<int, int, string> f = (fx, fy) => ar.GetFloor((short)fx, (short)fy, 1).Pattern.ToString();
                        Log("floorprofile size " + w + "x" + h + " buildable " + ar.BuildableArea);
                        Log("  bottom (y=h-1..h-12 at mid x): " + string.Join(",", Enumerable.Range(1, 12).Select(i => f(mx, h - i))));
                        Log("  top (y=0..11): " + string.Join(",", Enumerable.Range(0, 12).Select(i => f(mx, i))));
                        Log("  right (x=w-1..w-12): " + string.Join(",", Enumerable.Range(1, 12).Select(i => f(w - i, my))));
                        Log("  left (x=0..11): " + string.Join(",", Enumerable.Range(0, 12).Select(i => f(i, my))));
                        for (int r = 1; r <= 8; r++) Log("  row y=h-" + r + " along x: " + string.Join("", Enumerable.Range(0, w).Select(xx => { var pt = ar.GetFloor((short)xx, (short)(h - r), 1).Pattern; return pt == 0 ? "." : (pt % 36).ToString("x1").Substring(0, 1); })));
                    }
                    break;
                case "wallat": //wallat x y dir: is there a wall? ("wallat auto": the last automatic wall)
                    {
                        var wa = arg == "auto" && AutoWall != null ? new[] { AutoWall[0].ToString(), AutoWall[1].ToString(), "0" } : arg.Split(' ');
                        var wt = vm.Context.Architecture.GetWall(short.Parse(wa[0]), short.Parse(wa[1]), 1);
                        var wf = wa[2] == "0" ? FSO.LotView.Model.WallSegments.TopRight : FSO.LotView.Model.WallSegments.TopLeft;
                        Log("wallat " + arg + ": " + ((wt.Segments & wf) > 0));
                    }
                    break;
                case "invitetest":
                    Log("invitetest: " + SimiOS.Client.Utils.PhoneInvite.CallFirstKnown(screen));
                    break;
                case "pielist": //pielist <object name>: every interaction it offers the selected Sim
                    {
                        var plObj = vm.Entities.FirstOrDefault(x => x.ToString().IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0);
                        var plMenu = plObj?.GetPieMenu(vm, screen.SelectedAvatar, false, true) ?? new List<VMPieMenuInteraction>();
                        Log("pielist " + plObj + ": " + string.Join(" | ", plMenu.Select(x => x.Name + "#" + x.ID + "/" + x.Param0)));
                    }
                    break;
                case "nativetrip": //nativetrip H: a trip of the game's own (as the trolley, then a house in Old Town) to house H
                    {
                        var cross = FSO.Content.Content.Get().Neighborhood.GameState;
                        cross.LotTransitInfo = 0;
                        cross.TravelSubset = null;
                        if (screen.SelectedAvatar != null) cross.DowntownSimGUID = screen.SelectedAvatar.Object.OBJ.GUID;
                        Log("nativetrip " + arg);
                        vm.SignalLotSwitch((uint)short.Parse(arg));
                    }
                    break;
                case "whoami": //the household played, the house, the visit, the Sim controlled and who is on the lot
                    Log("whoami family=" + screen.ActiveFamily?.ChunkID + " house=" + vm.GetGlobalValue(10) + " visiting=" + SimiOS.Client.Utils.VisitTravel.VisitedHouse
                        + " downtown=" + screen.Downtown + " selected=" + screen.SelectedAvatar?.Name + " lotFamily=" + vm.TS1State?.CurrentFamily?.ChunkID
                        + " buildbuy=" + vm.Context.Architecture?.BuildBuyEnabled
                        + " sims=" + string.Join(", ", vm.Context.ObjectQueries.Avatars.Select(x => x.Name + "#" + x.Object.OBJ.GUID.ToString("X8") + "/n" + ((VMAvatar)x).GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.NeighborId) + (screen.ActiveFamily?.FamilyGUIDs.Contains(x.Object.OBJ.GUID) == true ? "*" : ""))));
                    break;
                case "gamecars": //gamecars N: N samples (one a second) of every vehicle of the game on the lot: tick, position, facing
                    {
                        var carFiles = new[] { "car", "bus", "taxi", "trolley", "limo", "truck", "wagon" };
                        Func<FSO.SimAntics.VMEntity, bool> isCar = (e) =>
                        {
                            FSO.Content.Content.Get().WorldObjects.Entries.TryGetValue(e.Object.OBJ.GUID, out var wo);
                            var f = System.IO.Path.GetFileName((wo?.FileName ?? "").Replace('\\', '/').Split('\n').Last()).ToLowerInvariant();
                            return e is VMGameObject && e.MultitileGroup?.BaseObject == e && !f.StartsWith("cart") && carFiles.Any(f.Contains) && (e.Position != FSO.LotView.Model.LotTilePos.OUT_OF_WORLD || screen.Traffic?.Owns(e) == true);
                        };
                        var line = "gamecars tick " + vm.Scheduler.CurrentTickID + " speed " + vm.SpeedMultiplier + ":";
                        foreach (var e in vm.Entities.Where(isCar))
                            line += " | " + e.ToString() + " " + e.ObjectID + " pos " + e.VisualPosition.X.ToString("0.00") + "," + e.VisualPosition.Y.ToString("0.00")
                                + " dir " + e.Direction + (screen.Traffic?.Owns(e) == true ? " (ours)" : "");
                        //vehicles overlapping (their tiles, a little smaller than a tile so neighbours don't count)
                        var vehicles = vm.Entities.Where(isCar).Where(e => !e.ToString().StartsWith("*")).ToList();
                        if (screen.Traffic != null) vehicles.AddRange(screen.Traffic.ActiveGroups.Where(g => g.BaseObject != null).Select(g => g.BaseObject));
                        foreach (var g in screen.Traffic?.ActiveGroups ?? new FSO.SimAntics.Entities.VMMultitileGroup[0])
                            if (g.BaseObject != null) line += " | ours " + g.BaseObject + " pos " + g.BaseObject.VisualPosition.X.ToString("0.00") + "," + g.BaseObject.VisualPosition.Y.ToString("0.00") + " dir " + g.BaseObject.Direction;
                        var boxes = vehicles.Select(e =>
                        {
                            float x0 = 999, x1 = -999, y0 = 999, y1 = -999;
                            foreach (var part in e.MultitileGroup.Objects)
                            {
                                var p = part.VisualPosition;
                                x0 = Math.Min(x0, p.X - 0.35f); x1 = Math.Max(x1, p.X + 0.35f); y0 = Math.Min(y0, p.Y - 0.35f); y1 = Math.Max(y1, p.Y + 0.35f);
                            }
                            return (e, x0, x1, y0, y1, ours: screen.Traffic?.Owns(e) == true);
                        }).ToList();
                        for (int i = 0; i < boxes.Count; i++)
                            for (int j = i + 1; j < boxes.Count; j++)
                            {
                                var A = boxes[i]; var Bx = boxes[j];
                                if (A.x0 < Bx.x1 && Bx.x0 < A.x1 && A.y0 < Bx.y1 && Bx.y0 < A.y1)
                                    Log("gamecars OVERLAP " + A.e + (A.ours ? "(ours)" : "") + " [" + A.x0.ToString("0.0") + "-" + A.x1.ToString("0.0") + "," + A.y0.ToString("0.0") + "-" + A.y1.ToString("0.0") + "] x "
                                        + Bx.e + (Bx.ours ? "(ours)" : "") + " [" + Bx.x0.ToString("0.0") + "-" + Bx.x1.ToString("0.0") + "," + Bx.y0.ToString("0.0") + "-" + Bx.y1.ToString("0.0") + "]");
                            }
                        Log(line);
                    }
                    break;
                case "phonemenu":
                    {
                        var ph = vm.Entities.FirstOrDefault(x => SimiOS.Client.Utils.VisitTravel.IsPhone(x) && !x.ToString().StartsWith("*"));
                        var phMenu = ph?.GetPieMenu(vm, screen.SelectedAvatar, false, true) ?? new List<VMPieMenuInteraction>();
                        SimiOS.Client.Utils.VisitTravel.AddPieEntries(screen, phMenu, ph, screen.SelectedAvatar); SimiOS.Client.Utils.VehicleTravel.AddPieEntries(screen, phMenu, ph, screen.SelectedAvatar); SimiOS.Client.Utils.PhoneInvite.AddPieEntries(screen, phMenu, ph, screen.SelectedAvatar);
                        Log("phonemenu " + ph + " semi=" + ph?.Object.Resource.SemiGlobal?.Iff?.Filename + ": " + string.Join(" | ", phMenu.Select(x => x.Name)));
                    }
                    break;
                case "maplot":
                    NextMapLot = int.Parse(arg);
                    break;
                case "companions":
                    //answer "who goes along?": all, none (leave alone) or cancel
                    var compDialog = SimiOS.Client.UI.Panels.UITravelCompanionsDialog.Current;
                    if (compDialog == null) { Log("companions: no question open"); break; }
                    var compChoice = arg == "cancel" ? null : arg == "all" ? compDialog.Candidates : arg == "first" ? compDialog.Candidates.Take(1).ToList() : new List<VMAvatar>();
                    Log("companions " + arg + ": " + (compChoice == null ? "cancelled" : string.Join(", ", compChoice.Select(x => x.Name))));
                    compDialog.Finish(compChoice);
                    break;
                case "townies": //the townies (family 2000) on the lot now, and all the Sims there
                    {
                        var tf = FSO.Content.Content.Get().Neighborhood.GetFamily(2000);
                        var tset = new HashSet<uint>(tf?.FamilyGUIDs ?? new uint[0]);
                        var tav = vm.Context.ObjectQueries.Avatars.ToList();
                        Log("townies at " + vm.Context.Clock.Hours + ":" + vm.Context.Clock.Minutes.ToString("00") + ": "
                            + tav.Count(x => tset.Contains(x.Object.OBJ.GUID)) + " of " + tset.Count + " [" + string.Join(", ", tav.Where(x => tset.Contains(x.Object.OBJ.GUID)).Select(x => x.Name)) + "]"
                            + " | all sims: " + string.Join(", ", tav.Select(x => x.Name)));
                    }
                    break;
                case "agnes": //Agnes Crumplebottom: her neighbour entry and how many of her are on the lot
                    {
                        var nb = FSO.Content.Content.Get().Neighborhood.Neighbors.Entries.FirstOrDefault(x => x.GUID == 0xD0DCA5AE);
                        var fam2000 = FSO.Content.Content.Get().Neighborhood.GetFamily(2000);
                        var here = vm.Context.ObjectQueries.Avatars.Count(x => x.Object.OBJ.GUID == 0xD0DCA5AE);
                        Log("agnes: neighbour " + nb?.NeighbourID + " family " + nb?.PersonData?[61] + " fam2000 members " + (fam2000?.FamilyGUIDs.Length ?? -1)
                            + " on lot " + vm.GetGlobalValue(10) + ": " + here + " at " + vm.Context.Clock.Hours + ":" + vm.Context.Clock.Minutes);
                    }
                    break;
                case "golot": //golot N: the household on the lot leaves for lot N (-1: home), as a trip does
                    {
                        var fam = vm.TS1State?.CurrentFamily;
                        var goers = vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>()
                            .Where(x => fam != null && fam.FamilyGUIDs.Contains(x.Object.OBJ.GUID)).ToList();
                        var sel = screen.SelectedAvatar;
                        if (sel != null && goers.Remove(sel)) goers.Insert(0, sel);
                        Log("golot " + arg + ": " + string.Join(", ", goers.Select(x => x.Name)));
                        FSO.SimAntics.Utils.VMTS1Travel.Depart(vm, short.Parse(arg), goers);
                    }
                    break;
                case "fame": //fame N: TS1's "Adjust Stack Object's Fame" (global 484) on the selected Sim, by N
                    {
                        var fs = screen.SelectedAvatar;
                        if (fs == null) { Log("fame: no Sim"); break; }
                        string FameOf() => "job " + fs.GetPersonData(VMPersonDataVariable.JobType) + " score " + fs.GetPersonData(VMPersonDataVariable.TS1FameScore) + " stars " + fs.GetPersonData(VMPersonDataVariable.TS1FameStarPower)
                            + " best " + fs.GetPersonData(VMPersonDataVariable.TS1FameStarHighWatermark);
                        //(signed with the talent agency: on the fame track with its first point)
                        if (fs.GetPersonData(VMPersonDataVariable.TS1FameScore) == 0) fs.SetPersonData(VMPersonDataVariable.TS1FameScore, 1);
                        var was = FameOf();
                        var fr = fs.GetRoutineWithOwner(484, vm.Context);
                        var res = fr == null ? "no routine" : FSO.SimAntics.Engine.VMThread.EvaluateCheck(vm.Context, fs, new FSO.SimAntics.Engine.VMStackFrame
                        {
                            Caller = fs, Callee = fs, CodeOwner = fr.owner, StackObject = fs, Routine = fr.routine, Args = new short[] { short.Parse(arg), 0, 0, 0 }
                        }).ToString();
                        Log("fame " + fs.Name + " " + arg + ": " + was + " -> " + FameOf() + " (" + res + ")");
                    }
                    break;
                case "famequeue": //famequeue N: the same script queued on the selected Sim as an action (its dialogs show)
                    {
                        var fq = screen.SelectedAvatar;
                        var fqr = fq?.GetRoutineWithOwner(484, vm.Context);
                        if (fqr?.routine == null) { Log("famequeue: no Sim or routine"); break; }
                        if (fq.GetPersonData(VMPersonDataVariable.TS1FameScore) == 0) fq.SetPersonData(VMPersonDataVariable.TS1FameScore, 1);
                        var fargs = new short[Math.Max(1, (int)fqr.routine.Arguments)];
                        fargs[0] = short.Parse(arg);
                        fq.Thread.EnqueueAction(new FSO.SimAntics.Engine.VMQueuedAction
                        {
                            Callee = fq, StackObject = fq, CodeOwner = fqr.owner, ActionRoutine = fqr.routine, Name = "Fame test", Args = fargs,
                            Priority = (short)FSO.SimAntics.Engine.VMQueuePriority.Maximum, Flags = FSO.Files.Formats.IFF.Chunks.TTABFlags.FSOSkipPermissions, Mode = FSO.SimAntics.Engine.VMQueueMode.Normal
                        });
                        Log("famequeue " + fq.Name + " " + arg);
                    }
                    break;
                case "famestate":
                    {
                        Log("famestate " + string.Join(", ", vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>().Where(x => x.GetPersonData(VMPersonDataVariable.TS1FamilyNumber) > 0)
                            .Select(f => f.Name + "#" + f.ObjectID + (f == screen.SelectedAvatar ? "*" : "") + " score " + f.GetPersonData(VMPersonDataVariable.TS1FameScore)
                            + " stars " + f.GetPersonData(VMPersonDataVariable.TS1FameStarPower) + " best " + f.GetPersonData(VMPersonDataVariable.TS1FameStarHighWatermark)
                            + " doing " + (f.Thread.ActiveAction?.Name ?? "-") + " at " + f.Position + " fam " + f.GetPersonData(VMPersonDataVariable.TS1FamilyNumber) + " type " + f.GetPersonData(VMPersonDataVariable.PersonType) + " lotfam " + vm.TS1State?.CurrentFamily?.ChunkID)));
                    }
                    break;
                case "stackof": //stackof Name: where this Sim's script is (routine and instruction of each frame)
                    {
                        var so = vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>().FirstOrDefault(x => x.Name.StartsWith(arg, StringComparison.OrdinalIgnoreCase));
                        Log("stackof " + arg + ": " + (so == null ? "none" : string.Join(" > ", so.Thread.Stack.Select(f => (f.Routine?.Rti?.Name ?? "?") + ":" + f.InstructionPointer)))
                            + " clock " + vm.Context.Clock.Hours + ":" + vm.Context.Clock.Minutes + " speed " + vm.SpeedMultiplier);
                    }
                    break;
                case "motives": //the household's needs (and the lot's needs speed)
                    Log("motives slow=" + vm.TS1State?.SlowNeeds + " time=" + vm.Context.Clock.Hours + ":" + vm.Context.Clock.Minutes + " "
                        + string.Join(" | ", vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>()
                            .Where(x => !x.IsPet && vm.TS1State.CurrentFamily?.RuntimeSubset.Contains(x.Object.OBJ.GUID) == true)
                            .Select(x => x.Name + " " + string.Join(",", new[] { VMMotive.Hunger, VMMotive.Comfort, VMMotive.Hygiene, VMMotive.Bladder, VMMotive.Energy, VMMotive.Fun, VMMotive.Social }
                                .Select(m => x.GetMotiveData(m))))));
                    break;
                case "vacstate":
                    Log("vacstate lot=" + vm.GetGlobalValue(10) + " family=" + screen.ActiveFamily?.ChunkID + " stay=" + SimiOS.Client.Utils.VacationStay.LotOf(screen.ActiveFamily)
                        + " available=" + SimiOS.Client.Utils.VacationStay.Available(screen.ActiveFamily));
                    break;
                case "travel":
                    //who is on the lot, and the subset waiting to travel
                    Log("travel lot=" + vm.GetGlobalValue(10) + " family=" + vm.TS1State?.CurrentFamily?.ChunkID + " global9=" + vm.GetGlobalValue(9) + " mine=" + screen.ActiveFamily?.ChunkID
                        + " sims=" + string.Join(", ", vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>().Select(x => x.Name + "#" + x.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.TS1FamilyNumber) + (x == screen.SelectedAvatar ? "*" : "")))
                        + " subset=" + string.Join(",", FSO.Content.Content.Get().Neighborhood.GameState.TravelSubset ?? new uint[0])
                        + " time=" + vm.Context.Clock.DayOfMonth + "/" + vm.Context.Clock.Month + " " + vm.Context.Clock.Hours + ":" + vm.Context.Clock.Minutes);
                    break;
                case "worldclock":
                    //"worldclock" logs the neighbourhood and lot times; "worldclock save" saves the lot time
                    if (arg == "save") SimiOS.Client.Utils.WorldClock.Save(vm);
                    var worldLotClock = vm.Context.Clock;
                    Log("worldclock saved=" + (SimiOS.Client.Utils.WorldClock.Read()?.ToString() ?? "none")
                        + " lot=" + worldLotClock.DayOfMonth + "/" + worldLotClock.Month + "/" + worldLotClock.Year + " " + worldLotClock.Hours + ":" + worldLotClock.Minutes);
                    break;
                case "rezone": //rezone <lot> <1 community|0 residential>, then reload the neighbourhood and read it back
                    {
                        var rz = arg.Split(' ');
                        var lot = short.Parse(rz[0]);
                        var neigh = FSO.Content.Content.Get().Neighborhood;
                        var ok = neigh.SetZoning(lot, rz[1] == "1");
                        neigh.InitFolder(neigh.UserPath);
                        neigh.ZoningDictionary.TryGetValue(lot, out var zone);
                        Log("rezone " + lot + ": saved=" + ok + " after reload zone=" + zone + " (zones " + neigh.ZoningDictionary.Count + ")");
                    }
                    break;
                case "zoning":
                    {
                        var zIff = new FSO.Files.Formats.IFF.IffFile(System.IO.Path.Combine(FSO.Content.Content.Get().Neighborhood.UserPath, "LotZoning.iff"));
                        var zStr = zIff.Get<FSO.Files.Formats.IFF.Chunks.STR>(1);
                        var zLocal = new List<string>(); var zEn = new List<string>();
                        for (int zi = 0; zStr != null && zi < zStr.Length; zi++)
                        {
                            zLocal.Add(zStr.GetString(zi));
                            zEn.Add(zStr.GetString(zi, FSO.Files.Formats.IFF.Chunks.STRLangCode.EnglishUS));
                        }
                        Log("zoning local: " + string.Join(" | ", zLocal));
                        Log("zoning en: " + string.Join(" | ", zEn));
                        Log("zoning dictionary: " + string.Join(" ", FSO.Content.Content.Get().Neighborhood.ZoningDictionary.Where(z => z.Value == 1).Select(z => z.Key)));
                    }
                    break;
                case "nbinfo":
                    //neighbourhood picture size and house positions for each neighbourhood view
                    for (ushort nbMode = 1; nbMode <= 8; nbMode++)
                    {
                        var nbCfg = SimiOS.Client.UI.Panels.UINeighborhoodSelectionPanel.Neighborhoods[nbMode - 1];
                        if (nbCfg.Graphic == null) continue;
                        var nbTex = ((FSO.Content.Model.ITextureRef)FSO.Content.Content.Get().TS1Global.Get(nbCfg.Graphic))?.Get(FSO.Client.GameFacade.GraphicsDevice);
                        var nbLocs = FSO.Content.Content.Get().Neighborhood.LotLocations.Get<FSO.Files.Formats.IFF.Chunks.STR>(nbMode);
                        var nbPts = new List<string>();
                        for (int li = 0; nbLocs != null && li < nbLocs.Length; li++) nbPts.Add(nbLocs.GetString(li).Replace(" ", ""));
                        var nbEn = new List<string>();
                        for (int li = 0; nbLocs != null && li < nbLocs.Length; li++) nbEn.Add(nbLocs.GetString(li, FSO.Files.Formats.IFF.Chunks.STRLangCode.EnglishUS).Replace(" ", ""));
                        Log("nb-en " + nbMode + " : " + string.Join(" ", nbEn));
                        Log("nb " + nbMode + " " + nbCfg.Graphic + " " + nbTex?.Width + "x" + nbTex?.Height + " scale=" + nbCfg.Scale + " : " + string.Join(" ", nbPts));
                    }
                    break;
                case "agestep":
                    AgingController.Current?.NPanel.Step(int.Parse(arg));
                    Log("agestep " + arg + " -> " + AgingController.Current?.NPanel.ResultInd);
                    break;
                case "agechoice":
                    //answer the head choice: index on the carousel, or -1 for the cancel button
                    var ageAlert = AgingController.Current;
                    if (ageAlert == null) { Log("agechoice: no head choice open"); break; }
                    Log("agechoice " + arg + " of " + ageAlert.NPanel.ActiveBodies.Count + ": " + string.Join(" ", ageAlert.NPanel.ActiveBodies));
                    ageAlert.NPanel.Answer(short.Parse(arg));
                    break;
                case "bodystr":
                    foreach (var bsSim in vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>().Where(x => x.Name.IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        var bs = SimiOS.Client.Utils.AgeChange.BodyStrings(bsSim);
                        for (int bi = 0; bs != null && bi < 15; bi++)
                            Log("bodystr " + bsSim.Name + " [" + bi + "] fr=" + bs.GetString(bi) + " | en=" + bs.GetString(bi, FSO.Files.Formats.IFF.Chunks.STRLangCode.EnglishUS));
                    }
                    break;
                case "ages":
                    {
                        var headCol = FSO.Content.Content.Get().BCFGlobal.CollectionsByName["c"];
                        var texAll = ((FSO.Content.TS1.TS1AvatarTextureProvider)FSO.Content.Content.Get().AvatarTextures).GetAllNames();
                        Log("heads keys: " + string.Join(" ", headCol.ClothesByAvatarType.Select(x => x.Key + "=" + x.Value.Count)));
                        Log("heads fa sample: " + string.Join(" ", headCol.ClothesByAvatarType["fa"].Take(8)));
                        Log("tex sample: " + string.Join(" ", texAll.Where(x => x.ToLowerInvariant().StartsWith("c0")).Take(12)));
                    }
                    foreach (var ageSim in vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>())
                        Log("age " + ageSim.Name + " age=" + ageSim.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.PersonsAge)
                            + " child=" + ageSim.IsChild + " head=" + SimiOS.Client.Utils.AgeChange.BodyStrings(ageSim)?.GetString(2)
                            + " body=" + SimiOS.Client.Utils.AgeChange.BodyStrings(ageSim)?.GetString(1)
                            + " gender=" + ageSim.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.Gender) + " guid=" + ageSim.Object.OBJ.GUID.ToString("X8")
                            + " file=" + ageSim.Object.Resource.Name + " type=" + SimiOS.Client.Utils.AgeChange.BodyStrings(ageSim)?.GetString(0)
                            + " names=" + SimiOS.Client.Utils.AgeChange.BodyStrings(ageSim)?.GetString(11) + " g12=" + SimiOS.Client.Utils.AgeChange.BodyStrings(ageSim)?.GetString(12));
                    break;
                case "objects": //every object on the lot (base tiles), with its GUID
                    foreach (var ent in vm.Entities.Where(x => x.MultitileGroup.BaseObject == x))
                        Log("obj " + ent.ToString() + " guid=" + ent.Object.OBJ.GUID.ToString("X8") + " at " + ent.Position);
                    break;
                case "uidump": //every avatar head button on the screen and its parents
                    {
                        void Walk(FSO.Client.UI.Framework.UIElement el, string path)
                        {
                            if (el is SimiOS.Client.UI.Panels.UIAvatarSelectButton b)
                                Log("head " + b.Name + " at " + el.LocalPoint(Microsoft.Xna.Framework.Vector2.Zero) + " scale " + el.ScaleX + " visible " + el.Visible + " in " + path);
                            if (el is FSO.Client.UI.Framework.UIContainer c)
                                foreach (var ch in c.GetChildren()) Walk(ch, path + "/" + el.GetType().Name);
                        }
                        Walk(FSO.Client.UI.Framework.UIScreen.Current, "");
                    }
                    break;
                case "day": //day <day of the month>
                    vm.Context.Clock.DayOfMonth = int.Parse(arg);
                    Log("day " + SimiOS.Client.Utils.WorldClock.Display(vm.Context.Clock));
                    break;
                case "clock": //clock <hour>: the lot's time
                    vm.Context.Clock.Hours = int.Parse(arg);
                    vm.Context.Clock.Minutes = 0;
                    Log("clock " + vm.Context.Clock.Hours);
                    break;
                case "roadinfo": //the road's rows, the game's car portals and every car's parts
                    {
                        var arch = vm.Context.Architecture;
                        var mid = arch.Width / 2;
                        var rowsY = string.Join(" ", Enumerable.Range(0, arch.Width).Select(x => x + ":" + arch.GetFloor((short)x, (short)mid, 1).Pattern).Where(t => !t.EndsWith(":0")));
                        var rowsX = string.Join(" ", Enumerable.Range(0, arch.Height).Select(y => y + ":" + arch.GetFloor((short)mid, (short)y, 1).Pattern).Where(t => !t.EndsWith(":0")));
                        Log("road floors at y=" + mid + " by x: " + rowsY);
                        Log("road floors at x=" + mid + " by y: " + rowsX);
                        foreach (var e in vm.Entities.Where(x => (x.Object.Resource?.Name ?? "").IndexOf("car", StringComparison.OrdinalIgnoreCase) >= 0 || x.ToString().IndexOf("portal", StringComparison.OrdinalIgnoreCase) >= 0 || x.ToString().IndexOf("taxi", StringComparison.OrdinalIgnoreCase) >= 0 || x.ToString().IndexOf("bus", StringComparison.OrdinalIgnoreCase) >= 0))
                            Log("road obj " + e + " guid=" + e.Object.OBJ.GUID.ToString("X8") + " pos=" + e.Position + " vis=" + e.VisualPosition + " dir=" + e.Direction + " traffic=" + (screen.Traffic?.Owns(e) ?? false));
                    }
                    break;
                case "traffic":
                    //"traffic spawn" sends a car now; "traffic" logs the cars and their render layer
                    if (arg == "spawn") screen.Traffic?.SpawnNow();
                    if (arg == "spawn+") screen.Traffic?.SpawnNow(1);
                    if (arg == "spawn-") screen.Traffic?.SpawnNow(-1);
                    if (arg == "block") Log("traffic " + screen.Traffic?.PlaceTestBlocker());
                    if (arg.StartsWith("car ")) Log("traffic " + screen.Traffic?.SpawnCar(arg.Substring(4)));
                    Log("traffic " + (screen.Traffic?.DebugInfo() ?? "none"));
                    break;
                case "center":
                    //center the camera on the first object whose resource name contains arg
                    var centerTarget = vm.Entities.FirstOrDefault(x => x.Object?.Resource.Name?.ToLowerInvariant().Contains(arg.ToLowerInvariant()) == true);
                    if (centerTarget?.WorldUI != null) vm.Context.World.CenterTo(centerTarget.WorldUI);
                    else Log("center: no object matching " + arg);
                    break;
                case "walls":
                    screen.LotControl.WallsMode = int.Parse(arg);
                    break;
                case "ucpspeed": //ucpspeed N: a click on the panel's speed button N (1-3 play, 4 pause)
                    screen.Frontend.DesktopUCP?.SpeedClicked(int.Parse(arg));
                    Log("ucpspeed " + arg + ": mode=" + screen.Frontend.MainPanel.Mode + " speed=" + vm.SpeedMultiplier);
                    break;
                case "has": //has <guid hex>: how many of these objects are on the lot, at what game time
                    {
                        var hg = Convert.ToUInt32(arg, 16);
                        var hs = vm.Entities.Where(x => x.Object.OBJ.GUID == hg).ToList();
                        Log("has " + arg + ": " + hs.Count + " at " + vm.Context.Clock.Hours + ":" + vm.Context.Clock.Minutes.ToString("00") + (hs.Count > 0 ? " " + hs[0].Position + " thread=" + string.Join(">", hs[0].Thread?.Stack?.Select(f => f.Routine?.Rti?.Name ?? "?") ?? new string[0]) : ""));
                    }
                    break;
                case "movein": //movein <family id>: the neighbourhood, choosing a lot for this family to move into
                    screen.StartMoveIn(int.Parse(arg));
                    screen.NeighSelection(NeighSelectionMode.MoveIn);
                    Log("movein " + arg);
                    break;
                case "speednow":
                    Log("speednow mode=" + screen.Frontend.MainPanel.Mode + " speed=" + vm.SpeedMultiplier);
                    break;
                case "speed":
                    screen.ChangeSpeedTo(int.Parse(arg));
                    break;
                case "wait":
                    var end = DateTime.Now.AddSeconds(double.Parse(arg, CultureInfo.InvariantCulture));
                    Waiting = (s) => DateTime.Now >= end;
                    break;
                case "ticks":
                    var endTick = vm.Scheduler.CurrentTickID + uint.Parse(arg);
                    Waiting = (s) => s.vm.Scheduler.CurrentTickID >= endTick;
                    break;
                case "until":
                    var parts = arg.Split(':');
                    var target = int.Parse(parts[0]) * 60 + int.Parse(parts[1]);
                    var last = TimeOfDay(vm);
                    Waiting = (s) =>
                    {
                        //the clock can skip minutes at high speed, so wait until it passes the target
                        var now = TimeOfDay(s.vm);
                        var passed = (last <= now) ? (last < target && target <= now) : (last < target || target <= now);
                        last = now;
                        return passed;
                    };
                    break;
                case "select":
                    var sim = vm.Context.ObjectQueries.Avatars.FirstOrDefault(x => x.Name.StartsWith(arg, StringComparison.OrdinalIgnoreCase));
                    if (sim == null) throw new Exception("no Sim called " + arg);
                    vm.SendCommand(new VMNetChangeControlCmd() { TargetID = sim.ObjectID });
                    //the change happens on a later tick; wait for it so the next command acts as this Sim
                    Waiting = (s) => s.SelectedAvatar == sim;
                    break;
                case "interact":
                    Interact(screen, arg);
                    break;
                case "placefree": //placefree <guid hex> <x> <y>: place on the first free tile around x y (spiral), facing each way
                    {
                        var pf = arg.Split(' ');
                        var pfGuid = Convert.ToUInt32(pf[0], 16);
                        short cx = short.Parse(pf[1]), cy = short.Parse(pf[2]);
                        PlacedTest = null;
                        for (int r = 0; r <= 8 && PlacedTest == null; r++)
                            for (int dx = -r; dx <= r && PlacedTest == null; dx++)
                                for (int dy = -r; dy <= r && PlacedTest == null; dy++)
                                {
                                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                                    foreach (var dir in new[] { FSO.LotView.Model.Direction.NORTH, FSO.LotView.Model.Direction.EAST })
                                    {
                                        var g = vm.Context.CreateObjectInstance(pfGuid, FSO.LotView.Model.LotTilePos.FromBigTile((short)(cx + dx), (short)(cy + dy), 1), dir);
                                        if (g == null) continue;
                                        if (g.BaseObject.Position != FSO.LotView.Model.LotTilePos.OUT_OF_WORLD) { PlacedTest = g.BaseObject; break; }
                                        g.Delete(vm.Context);
                                    }
                                }
                        Log("placefree " + pf[0] + " -> " + (PlacedTest == null ? "no room" : PlacedTest + " at " + PlacedTest.Position));
                    }
                    break;
                case "undo": //take back the last build/buy change
                    Log("undo: can=" + BuildUndo.CanUndo);
                    BuildUndo.Undo();
                    break;
                case "watchtype":
                    FSO.SimAntics.VMAvatar.DebugPersonType = (a, v) => { if (a.Name != null && a.Name.StartsWith(arg)) Log("persontype " + a.Name + " := " + v + " in " + string.Join(" < ", a.Thread.Stack.AsEnumerable().Reverse().Take(5).Select(f => (f.CodeOwner?.OBJ?.ChunkLabel ?? "?") + ":" + f.Routine?.Rti?.Name + "#" + f.InstructionPointer))); };
                    break;
                case "watchsound":
                    FSO.HIT.HITVM.DebugEvent = (e, known) => Log("sound " + e + (known ? "" : " (unknown)"));
                    FSO.HIT.HITThread.DebugOp = (n, pc, op) => Log("op " + n + " pc " + pc + " " + op);
                    FSO.HIT.HITThread.DebugNote = (n, patch, found) => Log("note " + n + " patch " + patch + (found ? "" : " (no sample)"));
                    break;
                case "activesounds":
                    Log("activesounds " + FSO.HIT.HITVM.Get().DebugActive());
                    break;
                case "soundinfo":
                    {
                        var au = FSO.Content.Content.Get().Audio;
                        if (au.Events == null || !au.Events.TryGetValue(arg, out var ev)) { Log("soundinfo " + arg + ": unknown"); break; }
                        var tr = au.GetTrack(ev.TrackID, 0, ev.ResGroup);
                        Log("soundinfo " + arg + ": type " + ev.EventType + " track " + ev.TrackID + " -> " + (tr == null ? "none" : ("sub " + tr.SubroutineID + " sound " + tr.SoundID)) + " group " + (ev.ResGroup?.hit != null));
                    }
                    break;
                case "dumpicon": //dumpicon <object>: its action icon, before and after the background is taken off
                    {
                        var io = vm.Entities.FirstOrDefault(x => x.ToString().IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0);
                        var ic = io == null ? null : SimiOS.Client.UI.Model.UIIconCache.GetObject(io);
                        if (ic == null) { Log("dumpicon: none"); break; }
                        using (var f1 = File.Create(Path.Combine(OutDir, "icon_raw.png"))) ic.SaveAsPng(f1, ic.Width, ic.Height);
                        var k2 = SimiOS.Client.UI.Controls.UIInteraction.WithoutBackground(ic);
                        using (var f2 = File.Create(Path.Combine(OutDir, "icon_keyed.png"))) k2.SaveAsPng(f2, k2.Width, k2.Height);
                        Log("dumpicon " + io + " " + ic.Width + "x" + ic.Height + " keyed=" + (k2 != ic));
                    }
                    break;
                case "resize": //resize w h: the window, in points
                    {
                        var rs = arg.Split(' ');
                        SimiOS.Client.SimiOSGame.TestResize(int.Parse(rs[0]), int.Parse(rs[1]));
                        Log("resize " + arg);
                    }
                    break;
                case "uisize":
                    Log("uisize screen " + screen.ScreenWidth + "x" + screen.ScreenHeight + " client " + FSO.Client.GameFacade.Game.Window.ClientBounds + " backbuffer " + FSO.Client.GameFacade.GraphicsDevice.PresentationParameters.BackBufferWidth + "x" + FSO.Client.GameFacade.GraphicsDevice.PresentationParameters.BackBufferHeight + " ucp " + screen.Frontend?.DesktopUCP?.Position);
                    break;
                case "simvars": //the selected Sim's id against global 3 (the selected Sim), age, mood
                    {
                        var sv = screen.SelectedAvatar;
                        Log("simvars global3=" + vm.GetGlobalValue(3) + " me=" + sv?.ObjectID + " age=" + sv?.GetPersonData((FSO.SimAntics.Model.VMPersonDataVariable)58)
                            + " mood=" + sv?.GetMotiveData(FSO.SimAntics.Model.VMMotive.Mood) + " persontype=" + sv?.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.PersonType));
                    }
                    break;
                case "nbmode": //nbmode <2 downtown, 3 vacation, 4 home, 5 studio, 7 magic>: as the map's dock buttons do
                    screen.NeighSwitcher?.PopMode(ushort.Parse(arg));
                    Log("nbmode " + arg);
                    break;
                case "exitlot": //back to the neighbourhood map, as the game does on leaving
                    screen.ExitLot();
                    break;
                case "casino": //casino <entry index>: the casino entries of the last placed object, then click that one
                    {
                        var cm = new List<VMPieMenuInteraction>();
                        SimiOS.Client.Utils.Casino.AddPieEntries(screen, cm, PlacedTest, screen.SelectedAvatar);
                        Log("casino menu: " + string.Join(" | ", cm.Select(x => x.Name)) + " ; chips " + FSO.SimAntics.NetPlay.Model.Commands.VMNetCasinoCmd.ChipsOf(vm, screen.SelectedAvatar) + " ; budget " + vm.TS1State.CurrentFamily?.Budget);
                        var ci = int.Parse(arg);
                        if (ci < cm.Count) cm[ci].ClientAction?.Invoke();
                    }
                    break;
                case "deletelast": //remove the last placed object (object tests one after another)
                    if (PlacedTest != null && !PlacedTest.Dead) PlacedTest.Delete(true, vm.Context);
                    PlacedTest = null;
                    break;
                case "uselast": //the selected Sim uses the last placed object: its first interaction other than repair/learn/manage
                    {
                        if (PlacedTest == null || PlacedTest.Dead || PlacedTest.Position == FSO.LotView.Model.LotTilePos.OUT_OF_WORLD) { Log("uselast: not placed"); break; }
                        var caller = screen.SelectedAvatar;
                        var menu = PlacedTest.MultitileGroup.Objects.SelectMany(o => o.GetPieMenu(vm, caller, false, true).Select(m => (o, m))).ToList();
                        Log("uselast menu: " + string.Join(" | ", menu.Select(x => x.m.Name)));
                        var pick = menu.FirstOrDefault(x => !System.Text.RegularExpressions.Regex.IsMatch(x.m.Name, "^(Repair|Learn|Manage|Clean)", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
                        if (pick.m == null) { Log("uselast: nothing to do"); break; }
                        Log("uselast queue " + pick.m.Name);
                        vm.SendCommand(new VMNetInteractionCmd { Interaction = pick.m.ID, ActorUID = caller.PersistID, CalleeID = pick.o.ObjectID, Param0 = pick.m.Param0, Global = pick.m.Global });
                    }
                    break;
                case "doing": //what the selected Sim is doing
                    Log("doing: " + (screen.SelectedAvatar?.Thread.ActiveAction?.Name ?? "idle") + " queue=" + (screen.SelectedAvatar?.Thread.Queue.Count ?? 0));
                    break;
                case "selectlast": //control the last placed Sim (e.g. "place 7fd96b54 x y" on a lot with no family)
                    {
                        var av = PlacedTest as VMAvatar;
                        if (av == null) throw new Exception("the last placed object is not a Sim");
                        vm.SendCommand(new VMNetChangeControlCmd() { TargetID = av.ObjectID });
                        Waiting = (s) => s.SelectedAvatar == av;
                    }
                    break;
                case "dialogs":
                    AutoDialogs = arg == "auto";
                    break;
                case "answer":
                    NextAnswer = byte.Parse(arg);
                    break;
                case "text":
                    NextText = arg;
                    break;
                case "shot":
                    PendingShot = Path.Combine(OutDir, arg + ".png");
                    break;
                case "log":
                    Log(arg);
                    break;
                case "sims":
                    Log("sims on lot: " + string.Join(", ", vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>()
                        .Select(x => x.Name + " (" + (x.Thread.ActiveAction?.Name ?? "idle") + ")")));
                    break;
                case "mode":
                    screen.Frontend.SwitchMode((UIMainPanelMode)Enum.Parse(typeof(UIMainPanelMode), arg, true));
                    break;
                case "category":
                    screen.Frontend.MainPanel.Switcher_OnCategorySelect(int.Parse(arg));
                    break;
                case "buysub": //buysub <index>: a subcategory of the open buy category
                    {
                        var bb = screen.Frontend.MainPanel.SubPanel as UIBuyBrowsePanel;
                        if (bb == null) { Log("buysub: no catalog open"); break; }
                        var subs = UIBuyBrowsePanel.Categories[bb.Category];
                        var sc = subs[int.Parse(arg)];
                        bb.InitSubcategory(sc);
                        Log("buysub " + (sc.Label ?? sc.MaskBit.ToString()) + ": " + bb.FilterCategory.Count() + " items: " + string.Join(", ", bb.FilterCategory.Take(30).Select(x => x.DisplayName + " §" + x.Item.Price)));
                    }
                    break;
                case "buy": //buy <guid hex> <tile x> <tile y>: buys and places an object as the game does
                    {
                        var bu = arg.Split(' ');
                        var buGuid = Convert.ToUInt32(bu[0], 16);
                        vm.SendCommand(new FSO.SimAntics.NetPlay.Model.Commands.VMNetBuyObjectCmd { GUID = buGuid, x = (short)(short.Parse(bu[1]) * 16 + 8), y = (short)(short.Parse(bu[2]) * 16 + 8), level = 1, dir = FSO.LotView.Model.Direction.NORTH });
                        Log("buy " + bu[0] + " sent");
                    }
                    break;
                case "cartrip": //cartrip <house>: the selected Sim drives the household there
                    Log("cartrip " + arg + ": " + SimiOS.Client.Utils.VehicleTravel.TripNow(screen, short.Parse(arg)));
                    break;
                case "carpie": //the pie menu of the first parked vehicle, for the selected Sim
                    {
                        var car = vm.Entities.FirstOrDefault(x => x.IsParkedVehicle && x == x.MultitileGroup.BaseObject);
                        if (car == null) { Log("carpie: no parked vehicle"); break; }
                        var cm = car.GetPieMenu(vm, screen.SelectedAvatar, false, true);
                        SimiOS.Client.Utils.VehicleTravel.AddPieEntries(screen, cm, car, screen.SelectedAvatar);
                        Log("carpie " + car + ": " + string.Join(" | ", cm.Select(x => x.Name)));
                        if (arg != "" && int.TryParse(arg, out var pick) && pick < cm.Count) cm[pick].ClientAction?.Invoke();
                    }
                    break;
                case "vehicles": //the vehicles on the lot: parked or not, and what they run
                    foreach (var ent in vm.Entities.Where(x => SimiOS.Client.Utils.Vehicles.Is(x) && x == x.MultitileGroup.BaseObject))
                        Log("vehicle " + ent + " price=" + ent.MultitileGroup.InitialPrice + " parked=" + ent.IsParkedVehicle + " at " + ent.Position + " thread=" + string.Join(">", ent.Thread?.Stack?.Select(f => f.Routine?.Rti?.Name ?? "?") ?? new string[0]));
                    break;
                case "subcategory":
                    var browse = screen.Frontend.MainPanel.SubPanel as UIBuyBrowsePanel;
                    if (browse == null) throw new Exception("no catalog open");
                    var sub = arg.Split(' ');
                    browse.InitSubcategory(UIBuyBrowsePanel.BuildCategories[int.Parse(sub[0])][int.Parse(sub[1])]);
                    break;
                case "search":
                    var catalog = screen.Frontend.MainPanel.SubPanel as UIBuyBrowsePanel;
                    if (catalog == null) throw new Exception("no catalog open");
                    catalog.ApplyNameFilter(arg);
                    break;
                case "time":
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    RunCommand(screen, arg);
                    Log("took " + watch.Elapsed.TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture) + " ms: " + arg);
                    break;
                case "frames":
                    //log how long the next N frames take (the slowest and the average), e.g. right after a search
                    var count = int.Parse(arg);
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var times = new List<double>();
                    var lastFrame = 0.0;
                    Waiting = (s) =>
                    {
                        var now = clock.Elapsed.TotalMilliseconds;
                        times.Add(now - lastFrame);
                        lastFrame = now;
                        if (times.Count < count) return false;
                        Log("frames: slowest " + times.Max().ToString("0.0", CultureInfo.InvariantCulture) + " ms, average "
                            + times.Average().ToString("0.0", CultureInfo.InvariantCulture) + " ms over " + count);
                        return true;
                    };
                    break;
                case "catpick": //catpick <guid hex>: click that item in the open catalog, as a player would
                    {
                        var bb = screen.Frontend.MainPanel.SubPanel as UIBuyBrowsePanel;
                        if (bb == null) { Log("catpick: no catalog open"); break; }
                        var g = Convert.ToUInt32(arg, 16);
                        var list = bb.FilterCategory.ToList();
                        var idx = list.FindIndex(x => x.Item.GUID == g);
                        if (idx < 0) { Log("catpick: " + arg + " not in this list"); break; }
                        try { bb.Selected(idx); }
                        catch (Exception ex) { Log("catpick " + arg + " FAILED: " + ex); break; }
                        Log("catpick " + arg + " " + list[idx].DisplayName + " ok");
                    }
                    break;
                case "tsoreport": //objects imported from TSO: how many, where buy mode shows them, which it doesn't
                    {
                        var tsoWo = (FSO.Content.TS1.TS1ObjectProvider)FSO.Content.Content.Get().WorldObjects;
                        var imported = tsoWo.Entries.Values.Where(x => FSO.Content.TS1.TSOImport.IsImported(x.FileName)).ToList();
                        var wcat = FSO.Content.Content.Get().WorldCatalog;
                        var inCat = imported.Select(x => wcat.GetItemByGUID((uint)x.ID)).Where(x => x != null).Select(x => x.Value).ToList();
                        Log("tso objects: " + imported.Count + ", in catalog: " + inCat.Count + ", working: " + inCat.Count(x => FSO.Content.TS1.TSOImport.Working.Contains(x.GUID)));
                        Log("tso by category: " + string.Join(", ", inCat.GroupBy(x => x.Category).OrderBy(x => x.Key).Select(g => g.Key + "=" + g.Count())));
                        Log("tso home/community: " + inCat.Count(x => x.Subsort > 0) + "/" + inCat.Count(x => x.CommunitySort > 0));
                        foreach (var i in inCat.OrderBy(x => x.Category)) Log("  tso item c" + i.Category + " sub" + i.Subsort + " comm" + i.CommunitySort + " " + i.GUID.ToString("X8") + " " + (string.IsNullOrEmpty(i.CatalogName) ? i.Name : i.CatalogName));
                    }
                    break;
                case "catcount":
                    //how many catalog items each category has (custom content shows up here)
                    var cat = FSO.Content.Content.Get().WorldCatalog;
                    Log("catalog: " + string.Join(", ", Enumerable.Range(0, 30).Select(c => c + "=" + cat.GetItemsByCategory((sbyte)c).Count).Where(x => !x.EndsWith("=0"))));
                    break;
                case "scanreport":
                    //how the object scan at startup went, and a fingerprint of what it found (to compare runs)
                    var scanned = FSO.Content.Content.Get().WorldObjects as FSO.Content.TS1.TS1ObjectProvider;
                    Log("scan: " + FSO.Content.TS1.TS1ObjectProvider.LastScanReport + " | fingerprint " + scanned?.ScanFingerprint());
                    break;
                case "namecheck":
                    //compares every catalog item's name from the scan (the catalog index) with the name the old way gave:
                    //loading the whole object and asking its resources
                    var wc = FSO.Content.Content.Get().WorldCatalog;
                    var wo = FSO.Content.Content.Get().WorldObjects;
                    int total = 0, same = 0, noName = 0; var odd = new List<string>();
                    for (sbyte c = 0; c < 30; c++)
                    {
                        foreach (var item in wc.GetItemsByCategory(c))
                        {
                            total++;
                            string oldName = null;
                            var go = wo.Get(item.GUID);
                            if (go != null) oldName = go.Resource.Get<FSO.Files.Formats.IFF.Chunks.CTSS>(go.OBJ.CatalogStringsID)?.GetString(0);
                            var newName = string.IsNullOrEmpty(item.CatalogName) ? null : item.CatalogName;
                            if (string.IsNullOrEmpty(oldName)) oldName = null;
                            if (oldName == null) noName++;
                            if (oldName == newName) same++;
                            else if (odd.Count < 8) odd.Add(item.GUID.ToString("x8") + " old '" + oldName + "' new '" + newName + "'");
                        }
                    }
                    Log("names: " + total + " catalog items, " + same + " the same (" + noName + " have no name), " + (total - same) + " differ" + (odd.Count > 0 ? ": " + string.Join("; ", odd) : ""));
                    break;
                case "type":
                    screen.Frontend.MainPanel.SetSearchText(arg); //typing into the catalog search box (no text clears it)
                    break;
                case "focus":
                    screen.Frontend.MainPanel.TestFocus = arg != "off"; //draw the search box as focused
                    break;
                case "quit":
                    Quitting = true;
                    GameFacade.Game.Exit();
                    break;
                default:
                    throw new Exception("unknown command");
            }
        }

        private static int TimeOfDay(VM vm)
        {
            return vm.Context.Clock.Hours * 60 + vm.Context.Clock.Minutes;
        }

        private static void Interact(TS1GameScreen screen, string arg)
        {
            var vm = screen.vm;
            var split = arg.Split('|');
            if (split.Length != 2) throw new Exception("expected: interact object | interaction");
            var objName = split[0].Trim();
            var actionName = split[1].Trim();

            var caller = screen.SelectedAvatar;
            if (caller == null) throw new Exception("no Sim is selected");
            foreach (var obj in vm.Entities.Where(x => x.ToString().IndexOf(objName, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var action = obj.GetPieMenu(vm, caller, false, true)
                    .FirstOrDefault(x => x.Name.IndexOf(actionName, StringComparison.OrdinalIgnoreCase) >= 0);
                if (action == null) continue;
                Log("queueing \"" + action.Name + "\" on " + obj + " for " + caller.Name);
                vm.SendCommand(new VMNetInteractionCmd
                {
                    Interaction = action.ID,
                    ActorUID = caller.PersistID,
                    CalleeID = obj.ObjectID,
                    Param0 = action.Param0,
                    Global = action.Global
                });
                return;
            }
            throw new Exception("no " + objName + " offers " + actionName);
        }

        /// <summary>
        /// Called after each frame is drawn: saves the screenshot requested by "shot".
        /// </summary>
        public static void AfterDraw(GraphicsDevice gd)
        {
            if (PendingShot == null) return;
            var w = gd.PresentationParameters.BackBufferWidth;
            var h = gd.PresentationParameters.BackBufferHeight;
            var data = new Color[w * h];
            gd.GetBackBufferData(data);
            for (int i = 0; i < data.Length; i++) data[i].A = 255;
            using (var tex = new Texture2D(gd, w, h))
            using (var file = File.Create(PendingShot))
            {
                tex.SetData(data);
                tex.SaveAsPng(file, w, h);
            }
            Log("saved " + PendingShot);
            PendingShot = null;
        }
    }
}
