
using FSO.Client;
using FSO.Client.Debug;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Model;
using FSO.Common;
using FSO.Common.Rendering.Framework;
using FSO.Common.Utils;
using FSO.Content;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.IFF.Chunks;
using FSO.Files.RC;
using FSO.HIT;
using FSO.LotView;
using FSO.LotView.Model;
using FSO.SimAntics;
using FSO.SimAntics.Engine.TSOTransaction;
using FSO.SimAntics.Marshals;
using FSO.SimAntics.Model;
using FSO.SimAntics.NetPlay;
using FSO.SimAntics.NetPlay.Drivers;
using FSO.SimAntics.NetPlay.Model;
using FSO.SimAntics.NetPlay.Model.Commands;
using FSO.SimAntics.Utils;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Panels;
using SimiOS.Client.UI.Panels.WorldUI;
using SimiOS.Client.Utils;
using SimiOS.Client.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SimiOS.Client.UI.Screens
{
    public class TS1GameScreen : FSO.Client.UI.Framework.GameScreen
    {
        public UIContainer WindowContainer;
        public bool Downtown;
        public bool Desktop = !FSOEnvironment.SoftwareKeyboard;

        public UILotControl LotControl { get; set; }
        public UISimiOSFrontend Frontend { get; set; }
        public FSO.LotView.World World;
        public FSO.SimAntics.VM vm { get; set; }
        public VMNetDriver Driver;
        public UISimiOSBg Bg;
        public uint VisualBudget { get; set; }

        //for TS1 hybrid mode
        public UINeighborhoodSelectionPanel TS1NeighPanel;
        public UINeighbourhoodSwitcher NeighSwitcher; //(the map's dock)
        public FAMI ActiveFamily;
        private ushort CurrentNeighborhoodMode = 4; // default to Normal/Old Town

        // Weather effects state tracking
        private float LastSoundIntensity = -1;
        private WeatherType LastWeatherType = WeatherType.Rain;
        private bool LastThunder = false;
        private bool TerrainSnowApplied = false;
        private int SnowCheck = 59;
        private float ThunderTimer = 0f;
        private Random ThunderRandom = new Random();
        private short? PendingWeatherData = null;

        public bool InLot
        {
            get
            {
                return (vm != null);
            }
        }

        private int m_ZoomLevel;
        public int ZoomLevel
        {
            get
            {
                return m_ZoomLevel;
            }
            set
            {
                value = Math.Max(1, Math.Min(3, value));

                if (value < 4)
                {
                    if (vm == null)
                    {

                    }
                    else
                    {
                        var targ = (WorldZoom)(4 - value); //near is 3 for some reason... will probably revise
                        //HITVM.Get().PlaySoundEvent(UIMusic.None);
                        LotControl.Visible = true;
                        Bg.Visible = false;
                        World.Visible = true;
                        //ucp.SetMode(UIUCP.UCPMode.LotMode);
                        LotControl.SetTargetZoom(targ);
                        if (m_ZoomLevel != value) vm.Context.World.InitiateSmoothZoom(targ);
                        vm.Context.World.State.Zoom = targ;
                        m_ZoomLevel = value;
                    }
                }
                else //cityrenderer! we'll need to recreate this if it doesn't exist...
                {
                    if (m_ZoomLevel < 4)
                    { //coming from lot view... snap zoom % to 0 or 1
                        if (World != null)
                        {
                            LotControl.Visible = false;
                        }
                    }
                    m_ZoomLevel = value;
                }
            }
        }

        private int _Rotation = 0;
        public int Rotation
        {
            get
            {
                return _Rotation;
            }
            set
            {
                _Rotation = value;
                World.State.CenterTile = World.EstTileAtPosWithScroll(new Vector2(
                    World.State.Device.Viewport.Width / 2f, World.State.Device.Viewport.Height / 2f));
                if (World != null)
                {
                    switch (_Rotation)
                    {
                        case 0:
                            World.State.Rotation = WorldRotation.TopLeft; break;
                        case 1:
                            World.State.Rotation = WorldRotation.TopRight; break;
                        case 2:
                            World.State.Rotation = WorldRotation.BottomRight; break;
                        case 3:
                            World.State.Rotation = WorldRotation.BottomLeft; break;
                    }
                }
                World.RestoreTerrainToCenterTile();
            }
        }

        public sbyte Level
        {
            get
            {
                if (World == null) return 1;
                else return World.State.Level;
            }
            set
            {
                if (World != null)
                {
                    World.State.Level = value;
                }
            }
        }

        public sbyte Stories
        {
            get
            {
                if (World == null) return 2;
                return World.Stories;
            }
        }

        private static bool TestNewCityDone;
        private int GhostCheck;

        /// <summary>
        /// A tombstone's ghost showing a Sim who is alive (the grave points at another neighbour
        /// than the one who died, e.g. in a town started from the game's template): it goes away.
        /// </summary>
        private void RemoveLivingGhosts()
        {
            HashSet<uint> living = null;
            foreach (var ghost in vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>().ToList())
            {
                if (ghost.IsPet || ghost.GetPersonData(VMPersonDataVariable.IsGhost) == 0) continue;
                if (living == null)
                {
                    living = new HashSet<uint>();
                    foreach (var fam in Content.Get().Neighborhood.MainResource.List<FAMI>() ?? new List<FAMI>())
                        foreach (var guid in fam.FamilyGUIDs) living.Add(guid);
                }
                if (!living.Contains(ghost.Object.OBJ.GUID)) continue;
                TestMode.Log("ghost of a living Sim removed: " + ghost.Name);
                try { ghost.Delete(true, vm.Context); } catch (Exception) { }
            }
        }
        /// <summary>Skills (cooking..logic) and job performance: what a live visit can change.</summary>
        private static readonly int[] CarriedPersonData = { 10, 11, 12, 13, 14, 15, 16, 17, 18, 63, 240, 241 }; //(240, 241: the raincoat and umbrella bought, "The Sims: Seasons")
        public VMAvatar SelectedAvatar
        {
            get
            {
                return vm.GetAvatarByPersist(vm.MyUID);
            }
        }

        private ushort GetNeighborhoodModeFromHouse(short house)
        {
            // House number ranges match the lot types
            if (house >= 21 && house <= 31) return 2;  // Downtown
            else if (house >= 40 && house <= 49) return 3;  // Vacation
            else if (house >= 81 && house <= 90) return 5;  // Studiotown
            else if (house >= 90 && house <= 99) return 7;  // Magictown
            else return 4;  // Normal/Old Town (default)
        }

        public TS1GameScreen(NeighSelectionMode mode) : base()
        {
            Bg = new UISimiOSBg();
            Bg.Position = (new Vector2(ScreenWidth, ScreenHeight)) / 2;
            Add(Bg);

            WindowContainer = new UIContainer();
            Add(WindowContainer);

            NetStatus = new UINetNotch();
            NetStatus.Visible = false;
            Add(NetStatus);

            Notifications = new UINotifications();
            Add(Notifications);

            //multiplayer: who paused the city
            PauseBanner = new UILabel();
            PauseBanner.CaptionStyle = PauseBanner.CaptionStyle.Clone();
            PauseBanner.CaptionStyle.Size = 22;
            PauseBanner.CaptionStyle.Color = new Color(255, 220, 90);
            PauseBanner.CaptionStyle.Shadow = true;
            PauseBanner.Alignment = TextAlignment.Center | TextAlignment.Top;
            PauseBanner.Position = new Vector2(0, 40);
            PauseBanner.Visible = false;
            Add(PauseBanner);

            if (Content.Get().TS1)
            {
                //the game starts with the original neighbourhood: switch to the save being played
                SaveManager.EnsureCurrentLoaded();
                Vehicles.Register(); //the vehicles sold in buy mode
                Weekend.Register(); //no school bus or carpool on weekends
                SeasonDialogs.Register(); //the Seasons Controller's status messages, in SimiOS's calendar
                var testCity = Environment.GetEnvironmentVariable("SIMIOS_TEST_NEWCITY");
                if (testCity != null && !TestNewCityDone) { TestNewCityDone = true; SaveManager.Create(testCity); }
                if (mode == NeighSelectionMode.Normal && !MainMenuShown && (!TestMode.Enabled || TestMode.ShowMenu))
                {
                    //start menu once per launch: city, play, settings, quit
                    MainMenuShown = true;
                    var menu = new UIMainMenu();
                    menu.OnPlay += () =>
                    {
                        Remove(menu);
                        NeighSelection(mode);
                    };
                    Add(menu);
                }
                else NeighSelection(mode);

                //an update on GitHub? once per launch (the menu's update button shows the result); test runs
                //stay offline unless SIMIOS_TEST_UPDATE is set
                if (SimiOS.Client.Services.UpdateService.State == SimiOS.Client.Services.UpdateService.UpdateState.Idle
                    && (!TestMode.Enabled || Environment.GetEnvironmentVariable("SIMIOS_TEST_UPDATE") != null))
                    SimiOS.Client.Services.UpdateService.Check();
            }
        }
        private UINetNotch NetStatus;
        private UILabel PauseBanner;
        public UINotifications Notifications;
        private static string CitySynced;
        private static DateTime CitySyncedAt;
        static TS1GameScreen()
        {
            NpcRegistry.Install();
            CityNet.OnFamilySynced += (text) => { CitySynced = Lang.T("partie enregistrée chez l'hôte", "game saved at the host"); CitySyncedAt = DateTime.Now; };
        }
        private static int DebugUpdates;
        private int ControlFixWait;

        /// <summary>Multiplayer: who is in the city, shown at the top of the screen.</summary>
        private DateTime? SameLotSince;
        /// <summary>
        /// Both players chose the same lot at the same moment (each saw it free): two copies of one household would grow
        /// apart. The guest gives way after a few seconds (the host's city wins), back to the neighbourhood, told why.
        /// A live visit is not this (the visitor is on the host's lot through LotNet).
        /// </summary>
        private void CheckSameLot()
        {
            var house = vm != null && vm.Ready && !RemoteVisit && !Downtown ? vm.GetGlobalValue(10) : 0;
            var collidingPlayer = CityNet.PlayerAtHouse(house);
            var clash = CityNet.Connected && CityNet.Mode == CityNet.NetMode.Guest && house > 0 && collidingPlayer != null && !LotNet.HasVisitors;
            if (!clash) { SameLotSince = null; return; }
            if (SameLotSince == null) { SameLotSince = DateTime.Now; return; }
            if ((DateTime.Now - SameLotSince.Value).TotalSeconds < 6) return;
            SameLotSince = null;
            var peer = collidingPlayer.Name;
            ExitLot();
            HouseRules.Explain(Lang.T(peer + " est arrivé sur ce terrain juste avant vous. Choisissez votre propre foyer, ou rendez-lui visite.",
                                      peer + " got to this lot just before you. Pick your own household, or visit them."));
        }

        private void UpdateNetStatus()
        {
            if (NetStatus == null) return;
            //both players connected: the lot we play is open to the other's visits
            if (CityNet.Connected && !RemoteVisit && vm != null && vm.Ready && !LotNet.Hosting && Driver is VMServerDriver sd)
                LotNet.Host(sd);
            NetStatus.Visible = CityNet.Active;
            CheckSameLot();
            if (!CityNet.Active)
            {
                if (PauseBanner != null) PauseBanner.Visible = false;
                if (NetStatus != null) NetStatus.Visible = false;
                UINotifications.TopOffset = 0;
                return;
            }
            //stay above the neighbourhood map and the lot, which are added later
            var children = GetChildren();
            if (children.Count > 0 && children[children.Count - 1] != NetStatus) { Remove(NetStatus); Add(NetStatus); }
            //the tab on the right: hosting or a guest, the city, who is there and where
            var host = CityNet.Mode == CityNet.NetMode.Host;
            var title = host ? Lang.T("Multijoueur · vous hébergez", "Multiplayer · hosting") : Lang.T("Multijoueur · invité", "Multiplayer · guest");
            var lines = new List<string>();
            lines.Add(host ? "« " + CityNet.SaveName + " »" : Lang.T("Ville de ", "City of ") + CityNet.PeerName);
            if (CityNet.Connected)
            {
                foreach (var player in CityNet.OtherPlayers)
                {
                    var where = player.House > 0
                        ? (vm != null && vm.GetGlobalValue(10) == player.House && !Downtown ? Lang.T(" est chez vous", " is at your place") : Lang.T(" est au terrain ", " is at lot ") + player.House)
                        : Lang.T(" est dans le quartier", " is in the neighbourhood");
                    lines.Add(player.Name + where);
                }
            }
            else lines.Add(CityNet.PendingName != null ? CityNet.PendingName + Lang.T(" demande à entrer…", " asks to come in…") : CityNet.Status);
            if (CitySynced != null && (DateTime.Now - CitySyncedAt).TotalSeconds < 8) lines.Add(CitySynced);
            NetStatus.Visible = true;
            NetStatus.Set(title, lines, ScreenWidth, 12);
            UINotifications.TopOffset = (int)NetStatus.Size.Y + 10;
            //multiplayer: normal speed, or paused when either player paused the city
            var cityTarget = CityNet.Paused ? 0 : (TestMode.CitySpeed == 3 ? 10 : TestMode.CitySpeed == 2 ? 3 : 1); //(as a multiplier)
            if (CityNet.Connected && !RemoteVisit && vm != null && vm.Ready && vm.SpeedMultiplier != cityTarget && vm.SpeedMultiplier != -1)
                ChangeSpeedTo(CityNet.Paused ? 0 : TestMode.CitySpeed);
            if (PauseBanner != null)
            {
                PauseBanner.Visible = CityNet.Connected && CityNet.Paused;
                if (PauseBanner.Visible)
                {
                    PauseBanner.Caption = CityNet.PausedBy == CityNet.PlayerName
                        ? Lang.T("PAUSE · vous avez mis la ville en pause", "PAUSED · you paused the city")
                        : Lang.T("PAUSE · " + CityNet.PausedBy + " a mis la ville en pause (appuyez sur lecture pour reprendre)", "PAUSED · " + CityNet.PausedBy + " paused the city (press play to resume)");
                    PauseBanner.Size = new Vector2(ScreenWidth, 30);
                    var kids = GetChildren();
                    if (kids.Count > 0 && kids[kids.Count - 1] != PauseBanner) { Remove(PauseBanner); Add(PauseBanner); }
                }
            }
        }

        public int? MoveInFamily;

        public void StartMoveIn(int familyID)
        {
            MoveInFamily = familyID;
        }

        public void NeighSelection(NeighSelectionMode mode)
        {
            var nbd = (ushort)((mode == NeighSelectionMode.MoveInMagic) ? 7 : 4);
            NeighSelection(nbd, mode != NeighSelectionMode.Normal);
        }

        public void NeighSelection(ushort neighborhoodMode, bool moveInMode = false)
        {
            CityNet.SetPresence(0);
            Content.Get().Neighborhood.PreparePersonDataFromObject = PersonGeneratorHelper.PreparePersonDataFromObject;
            PatchFamilies.Import(); //(the expansions' households, once per save)
            Content.Get().Neighborhood.AddMissingNeighbors();
            PatchFamilies.HotDateTownies(); //(the townie family: Hot Date's townies...)
            PatchFamilies.AgnesTownie(); //(...and Agnes, whose neighbour entry comes from AddMissingNeighbors)
            TS1NeighPanel = new UINeighborhoodSelectionPanel(neighborhoodMode);
            //the saves screen shows the neighbourhood as it was last seen
            var previewPanel = TS1NeighPanel;
            if (!moveInMode) GameThread.NextUpdate((st) => previewPanel.SavePreview(SaveManager.CurrentPreviewPath));
            var switcher = new UINeighbourhoodSwitcher(TS1NeighPanel, neighborhoodMode, moveInMode);
            NeighSwitcher = switcher;
            TS1NeighPanel.OnHouseSelect += (house) =>
            {
                var occupied = CityNet.PlayerAtHouse(house);
                if (MoveInFamily == null && occupied != null && !string.IsNullOrEmpty(occupied.Address))
                {
                    StartSharedHousehold(occupied.Address, (short)house, switcher, occupied.UID);
                    return;
                }
                //a household owned elsewhere but not currently played cannot be opened concurrently
                var blocked = HouseRules.Blocked(house);
                if (blocked != null) { HouseRules.Explain(blocked); return; }
                if (MoveInFamily == null && !CityNet.Connected && HouseRules.OtherOwner(house) is string otherOwner)
                {
                    //offline: another player's household in this city; taking it over is the player's choice
                    UIMobileAlert takeOver = null;
                    takeOver = new UIMobileAlert(new UIAlertOptions()
                    {
                        Title = Lang.T("Foyer de " + otherOwner, otherOwner + "'s household"),
                        Message = Lang.T("Ce foyer est celui de " + otherOwner + " dans cette ville. Le jouer quand même ? Il deviendra le vôtre, et si "
                            + otherOwner + " joue aussi ce foyer, vos parties s'écraseront l'une l'autre.",
                            "This household is " + otherOwner + "'s in this city. Play it anyway? It becomes yours, and if " + otherOwner
                            + " plays it too, your games will overwrite each other."),
                        Buttons = UIAlertButton.YesNo((b) => { takeOver.Close(); PlayHouse((short)house, switcher); }, (b) => takeOver.Close())
                    });
                    UIScreen.GlobalShowDialog(takeOver, true);
                    return;
                }
                if (MoveInFamily != null)
                {
                    //move them in first
                    //confirm it
                    UIMobileAlert confirmDialog = null;
                    confirmDialog = new UIMobileAlert(new UIAlertOptions()
                    {
                        Title = GameFacade.Strings.GetString("132", "0"),
                        Message = GameFacade.Strings.GetString("132", "1"),
                        Buttons = UIAlertButton.YesNo((b) =>
                        {
                            confirmDialog.Close();
                            MoveInAndPlay((short)house, MoveInFamily.Value, switcher);
                        },
                        (b) => confirmDialog.Close())
                    });
                    UIScreen.GlobalShowDialog(confirmDialog, true);
                }
                else
                {
                    PlayHouse((short)house, switcher);
                }
            };
            Add(TS1NeighPanel);
            Add(switcher);
            if (TestMode.TakeLot(out var testLot)) PlayHouse(testLot, switcher);
        }

        public void PlayHouse(short house, UIElement switcher)
        {
            ActiveFamily = Content.Get().Neighborhood.GetFamilyForHouse((short)house);
            //this household is the player's now (the map shows "Foyer de ..." over it)
            if (ActiveFamily != null && ActiveFamily.FamilyGUIDs.Length > 0) SaveManager.SetOwner((int)ActiveFamily.ChunkID, CityNet.PlayerName);
            CurrentNeighborhoodMode = GetNeighborhoodModeFromHouse(house);
            FSO.SimAntics.Primitives.VMGenericTS1Call.AvailableVacationLots = () => VacationStay.Available(ActiveFamily);
            if (!ResumeVacation(house))
                InitializeLot(Content.Get().Neighborhood.GetHousePath(house), false);// "UserData/Houses/House21.iff"
            Remove(TS1NeighPanel);
            if (switcher != null) Remove(switcher);
        }

        public void MoveInAndPlay(short house, int family, UIElement switcher)
        {
            MoveInFamily = null;
            var neigh = Content.Get().Neighborhood;
            var fami = neigh.GetFamily((ushort)family);
            neigh.SetFamilyForHouse(house, fami, true);
            PlayHouse(house, switcher);
        }

        public void EvictLot(FAMI family, short houseID)
        {
            family.Budget += family.ValueInArch;
            family.ValueInArch = 0;
            Content.Get().Neighborhood.MoveOut(houseID);
            TS1NeighPanel.SelectHouse(houseID);
        }

        public override void GameResized()
        {
            base.GameResized();
            Bg.Position = (new Vector2(ScreenWidth, ScreenHeight)) / 2;
            World?.GameResized();
        }

        public void Initialize(string propertyName, bool external)
        {
            GameFacade.CurrentCityName = propertyName;
            ZoomLevel = 1; //screen always starts at near zoom
            InitializeLot(propertyName, external);
        }

        private int SwitchLot = -1;

        // As in TS1: while none of the household's Sims are on the lot (all at work, school...),
        // run at ultra speed, then go back to the previous speed when one of them returns.
        private bool AutoFastForward;
        private int SpeedBeforeAutoFastForward;
        private bool AutoFastForwardDeclined; // the user changed speed while everyone was away

        private void UpdateAutoFastForward()
        {
            if (CityNet.Connected) return; //the city's time is shared
            var family = vm?.TS1State?.CurrentFamily;
            if (vm == null || !vm.Ready || family == null) return;
            var present = vm.Context.ObjectQueries.Avatars.Any(x => !x.Dead && family.RuntimeSubset.Contains(x.Object.OBJ.GUID));

            if (present) AutoFastForwardDeclined = false;

            if (!AutoFastForward)
            {
                // only while running: never override pause (0), menus (-1) or speed changes the user made
                if (!present && !AutoFastForwardDeclined && vm.SpeedMultiplier > 0 && vm.SpeedMultiplier != 10)
                {
                    SpeedBeforeAutoFastForward = vm.SpeedMultiplier;
                    ChangeSpeedTo(3);
                    AutoFastForward = true;
                }
            }
            else if (vm.SpeedMultiplier > 0 && vm.SpeedMultiplier != 10)
            {
                AutoFastForward = false; // the user picked a speed themselves; leave it until someone is home
                AutoFastForwardDeclined = true;
            }
            else if (present && vm.SpeedMultiplier == 10)
            {
                ChangeSpeedTo((SpeedBeforeAutoFastForward == 3) ? 2 : 1);
                AutoFastForward = false;
            }
        }

        public void ChangeSpeedTo(int speed)
        {
            //multiplayer: one time for the whole city, at normal speed; pausing (or resuming) pauses
            //(or resumes) it for both players
            if (CityNet.Connected)
            {
                if (speed == 0 && !CityNet.Paused) CityNet.SetPaused(true);
                else if (speed > 0 && CityNet.Paused) CityNet.SetPaused(false);
                speed = CityNet.Paused ? 0 : TestMode.CitySpeed; //(1; long tests run the city faster)
            }
            if (RemoteVisit) return; //the lot's host sets the speed
            //0 speed is 0x
            //1 speed is 1x
            //2 speed is 3x
            //3 speed is 10x

            if (vm == null) return;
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
                        case 0:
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
                        case 0:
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
                        case 0:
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
                case 0: vm.SpeedMultiplier = 0; break;
                case 1: vm.SpeedMultiplier = 1; break;
                case 2: vm.SpeedMultiplier = 3; break;
                case 3: vm.SpeedMultiplier = 10; break;
            }
            vm.ResetTickAlign();
        }

        public override void Update(FSO.Common.Rendering.Framework.Model.UpdateState state)
        {
            GameFacade.Game.IsFixedTimeStep = (vm == null || vm.Ready);
            //visiting the other player: our money panel follows what we spend on their lot
            if (RemoteVisit && ActiveFamily != null) { var visitMoney = VisitBudget(); if (visitMoney != null) ActiveFamily.Budget = visitMoney.Value; }
            
            Visible = World?.Visible != false && World?.State.Cameras.HideUI != true;
            GameFacade.Game.IsMouseVisible = Visible;
            if (TestMode.Enabled && ++DebugUpdates % 300 == 0) Console.WriteLine("TS1GameScreen update " + DebugUpdates);
            try { TestMode.Update(this); }
            catch (Exception e) { Console.WriteLine("test mode error: " + e); }

            var nofocus = state.InputManager.GetFocus() == null;
            if (nofocus && state.NewKeys.Contains(Keys.D1)) ChangeSpeedTo(1);
            if (nofocus && state.NewKeys.Contains(Keys.D2)) ChangeSpeedTo(2);
            if (nofocus && state.NewKeys.Contains(Keys.D3)) ChangeSpeedTo(3);
            if (nofocus && state.NewKeys.Contains(Keys.P)) ChangeSpeedTo(0);
            if (nofocus && state.NewKeys.Contains(Keys.D0))
            {
                //frame advance
                ChangeSpeedTo(1);
                GameThread.NextUpdate((FSO.Common.Rendering.Framework.Model.UpdateState ustate) => ChangeSpeedTo(0));
            }
            base.Update(state);
            UpdateAutoFastForward();
            //notifications above the lot and its panels, which are added later
            if (Notifications != null)
            {
                var kids = GetChildren();
                if (kids.Count > 0 && kids[kids.Count - 1] != Notifications && kids[kids.Count - 1] != NetStatus) { Remove(Notifications); Add(Notifications); }
            }
            UpdateNetStatus();
            NpcRegistry.Update(this);
            VehicleTravel.Update(this); //a Sim walking to their car
            if (vm != null && vm.Ready && ++GhostCheck % 120 == 0) RemoveLivingGhosts();
            if (VisitTravel.Visiting && !SharedHousehold && vm?.Context?.Architecture != null && vm.Context.Architecture.BuildBuyEnabled)
                vm.Context.Architecture.BuildBuyEnabled = false; //not our house
            //visiting: the player only controls their own Sims, never the household living here.
            //anywhere: if none of the household is controlled (e.g. back from a live visit), take one
            if (vm != null && vm.Ready && vm.TS1 && ActiveFamily != null && !RemoteVisit && --ControlFixWait <= 0)
            {
                var selected = SelectedAvatar;
                //a Sim who isn't on the lot any more (gone to work or school): the camera would stay on nothing
                Func<VMEntity, bool> present = (x) => x.Position != FSO.LotView.Model.LotTilePos.OUT_OF_WORLD
                    && ((x as VMAvatar)?.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.TS1AtWorkSchool) ?? 0) == 0
                    && (x.PersistID < 65537 || x.PersistID == vm.MyUID);
                var gone = selected != null && !present(selected);
                if ((VisitTravel.Visiting && (selected == null || !ActiveFamily.FamilyGUIDs.Contains(selected.Object.OBJ.GUID)))
                    || (!VisitTravel.Visiting && selected == null) || gone)
                {
                    var mine = vm.Context.ObjectQueries.Avatars.FirstOrDefault(x => ActiveFamily.FamilyGUIDs.Contains(x.Object.OBJ.GUID) && x.Object.OBJ.GUID == Content.Get().Neighborhood.GameState.DowntownSimGUID && present(x))
                        ?? vm.Context.ObjectQueries.Avatars.FirstOrDefault(x => ActiveFamily.FamilyGUIDs.Contains(x.Object.OBJ.GUID) && present(x));
                    if (mine != null)
                    {
                        vm.SendCommand(new VMNetChangeControlCmd() { TargetID = mine.ObjectID });
                        ControlFixWait = 30; //give the change a moment
                    }
                }
            }

            // Update weather effects (sounds and terrain)
            UpdateSettingsWeather();
            UpdateWeatherEffects();

            // Ambient traffic stops when the game is paused
            if (Traffic != null && vm != null)
            {
                //real time, so cars drive at a believable speed whatever the game speed
                var speed = Math.Min(Math.Max((int)vm.SpeedMultiplier, 0), 3);
                Traffic.Update((float)state.Time.ElapsedGameTime.TotalSeconds, speed == 0);
            }
            if (!RemoteVisit) Aging?.Update();
            if (Downtown && !RemoteVisit && ++StrandedCheck % 30 == 0) PlaceStrandedTravellers();

            if (state.NewKeys.Contains(Microsoft.Xna.Framework.Input.Keys.F12) && GraphicsModeControl.Mode != GlobalGraphicsMode.Full2D)
            {
                GraphicsModeControl.ChangeMode((GraphicsModeControl.Mode == GlobalGraphicsMode.Full3D) ? GlobalGraphicsMode.Hybrid2D : GlobalGraphicsMode.Full3D);
            }

            /*
            if (state.NewKeys.Contains(Keys.F12))
            {
                ChangeSpeedTo(1);
                //running 10000 ticks
                var timer = new System.Diagnostics.Stopwatch();
                timer.Start();

                for (int i=0; i<10000; i++)
                {
                    vm.Tick();
                }

                timer.Stop();
                UIScreen.GlobalShowDialog(new UIMobileAlert(new UIAlertOptions() {
                    Title = "Benchmark",
                    Message = "10000 ticks took " + timer.ElapsedMilliseconds + "ms."
                }), true);
            }
            */

            if (World != null)
            {
                //stub smooth zoom?
            }

            if (SwitchLot > 0)
            {
                //the travellers keep their names (a Sim made anew on the other lot takes its character file's name in
                //the game's language, which may not be the one the household knows it by)
                TravelNames.Clear();
                if (ActiveFamily != null)
                    foreach (var sim in vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>())
                        if (ActiveFamily.FamilyGUIDs.Contains(sim.Object.OBJ.GUID) && !string.IsNullOrEmpty(sim.Name)) TravelNames[sim.Object.OBJ.GUID] = sim.Name;
                //another household's house is always a visit, however the Sims got there (taxi, the trolley then a
                //house in Old Town, the game's own trips): the player keeps their household. Changing household is
                //only done from the title screen or the neighbourhood.
                if (ActiveFamily != null && SwitchLot != ActiveFamily.HouseNumber && VisitTravel.IsOtherHousehold((short)SwitchLot, ActiveFamily))
                {
                    var travellers = vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>()
                        .Where(x => ActiveFamily.FamilyGUIDs.Contains(x.Object.OBJ.GUID) && !x.Dead && x.Position != FSO.LotView.Model.LotTilePos.OUT_OF_WORLD)
                        .ToList();
                    var cross = Content.Get().Neighborhood.GameState;
                    var leader = travellers.FirstOrDefault(x => x.Object.OBJ.GUID == cross.DowntownSimGUID) ?? travellers.FirstOrDefault();
                    //the other player is there: join them live instead
                    var occupant = CityNet.PlayerAtHouse(SwitchLot);
                    if (occupant != null && occupant.Address != null && leader != null)
                    {
                        var visitHouse = (short)SwitchLot;
                        SwitchLot = -1;
                        TestMode.Log("visit: joining " + occupant.Name + " live at house " + visitHouse);
                        StartRemoteVisit(occupant.Address, leader, visitHouse, travellers.Where(x => x != leader).ToList(), occupant.UID);
                        return;
                    }
                    VisitTravel.VisitedHouse = (short)SwitchLot;
                    if (cross.LotTransitInfo != 1 || cross.TravelSubset == null || cross.TravelSubset.Length == 0)
                    {
                        //(a trip of the game's own: everyone of the household who is here goes along)
                        cross.ActiveFamily = ActiveFamily;
                        cross.LotTransitInfo = 1;
                        cross.TravelSubset = travellers.Select(x => x.Object.OBJ.GUID).ToArray();
                        if (leader != null) cross.DowntownSimGUID = leader.Object.OBJ.GUID;
                    }
                    TestMode.Log("visit: house " + SwitchLot + " with " + string.Join(", ", travellers.Select(x => x.Name)));
                }
                else if (ActiveFamily != null && SwitchLot != ActiveFamily.HouseNumber) VisitTravel.VisitedHouse = 0; //(a public lot)
                if (!Downtown) SavedLot = vm.Save();
                else LeaveVacationLot();
                if (SwitchLot == ActiveFamily.HouseNumber && SavedLot != null)
                {
                    Downtown = false;
                    VisitTravel.VisitedHouse = 0;
                    InitializeLot(SavedLot);
                    SavedLot = null;
                }
                else
                {
                    Downtown = true;
                    InitializeLot(Content.Get().Neighborhood.GetHousePath(SwitchLot), false);
                }
                SwitchLot = -1;
            }
            //vm.Context.Clock.Hours = 12;
            if (vm != null) vm.Update();

            //SaveHouseButton_OnButtonClick(null);
        }

        /// <summary>
        /// The camera follows this Sim (a right click on its head in the household panel) until the player clicks on the
        /// lot or moves the view (UILotControl drops the anchor then).
        /// </summary>
        public void FollowSim(VMAvatar sim)
        {
            if (sim?.WorldUI is FSO.LotView.Components.AvatarComponent comp && World != null)
            {
                FollowStarted = DateTime.Now;
                World.State.ScrollAnchor = comp;
                World.CenterTo(comp);
                TestMode.Log("follow " + sim.Name);
            }
        }
        /// <summary>When following started: the right click that started it must not count as moving the view.</summary>
        public static DateTime FollowStarted;

        private static readonly Dictionary<uint, bool> SeasonalArt = new Dictionary<uint, bool>();
        /// <summary>The object has its own drawings per season (DGRPs named "... autumn", as "The Sims: Seasons" ships).</summary>
        private static bool HasSeasonalArt(FSO.SimAntics.VMEntity entity)
        {
            var guid = entity.Object.OBJ.GUID;
            if (!SeasonalArt.TryGetValue(guid, out var own))
            {
                var dgrps = entity.Object.Resource?.List<FSO.Files.Formats.IFF.Chunks.DGRP>();
                own = dgrps != null && dgrps.Any(x => (x.ChunkLabel ?? "").IndexOf(" autumn", StringComparison.OrdinalIgnoreCase) >= 0);
                SeasonalArt[guid] = own;
            }
            return own;
        }

        private void UpdateWeatherEffects()
        {
            // Apply deferred weather state once Blueprint is available
            if (PendingWeatherData.HasValue && vm?.Context?.Blueprint?.Weather != null)
            {
                vm.Context.Blueprint.Weather.SetWeather(PendingWeatherData.Value);
                PendingWeatherData = null;
            }

            if (vm?.Context?.Blueprint?.Weather == null) return;

            var weather = vm.Context.Blueprint.Weather;
            var currentType = weather.WeatherType;
            var currentThunder = weather.IsThunder;
            var currentIntensity = weather.WeatherIntensity;

            // Thunder timer runs every frame regardless of state changes
            if (LastThunder && LastWeatherType == WeatherType.Rain && LastSoundIntensity > 0.1f && vm?.SpeedMultiplier > 0)
            {
                ThunderTimer -= 1f / 60f;
                if (ThunderTimer <= 0)
                {
                    WeatherSounds.PlayThunder(LastSoundIntensity * 0.8f);
                    ThunderTimer = 5f + (float)ThunderRandom.NextDouble() * 10f;
                }
            }

            // Pause/resume rain sound to match game speed
            // SpeedMultiplier is 0 when explicitly paused, -1 in build/buy/options mode
            if (vm.SpeedMultiplier <= 0)
                WeatherSounds.PauseRain();
            else
                WeatherSounds.ResumeRain();

            bool stateChanged = currentType != LastWeatherType ||
                              currentThunder != LastThunder ||
                              Math.Abs(currentIntensity - LastSoundIntensity) > 0.05f;

            // Snow cover outlives snowfall and is reconstructed from the shared game clock.
            var terrain = vm.Context.Blueprint.Terrain;
            if (terrain != null && vm.SpeedMultiplier > 0)
            {
                var wetTarget = currentType == WeatherType.Rain ? currentIntensity : 0f;
                var rate = wetTarget > terrain.WeatherWetness ? 0.0015f : 0.00025f;
                terrain.WeatherWetness = Math.Clamp(terrain.WeatherWetness + Math.Clamp(wetTarget - terrain.WeatherWetness, -rate, rate), 0f, 1f);
            }
            if (terrain != null && ++SnowCheck >= 60)
            {
                SnowCheck = 0;
                var foliageSeason = WeatherSettings.FoliageSeason(GlobalSettings.Default, vm);
                //with the Seasons controller, the leaves on the ground follow its leaf cover (they fall during autumn)
                var leafGround = !WeatherSettings.SeasonsMod(vm) || vm.GlobalState[FSO.SimAntics.Utils.VMSeasons.LeafCover] >= 10;
                terrain.FallenLeafTrees.Clear();
                foreach (var entity in vm.Entities)
                {
                    if (!(entity.WorldUI is FSO.LotView.Components.ObjectComponent tree)) continue;
                    var name = (entity.Name ?? "").ToLowerInvariant();
                    var resource = (entity.Object?.Resource?.Name ?? "").ToLowerInvariant();
                    var isTree = name.Contains("tree") || name.Contains("arbre") || resource.StartsWith("trees");
                    var evergreen = name.Contains("pine") || name.Contains("fir ") || name.Contains("spruce") ||
                        name.Contains("palm") || name.Contains("cypress") || name.Contains("cedar") || name.Contains("evergreen") || name.Contains("christmas") || name.Contains("snow");
                    //plants drawn for every season ("The Sims: Seasons") change their own look: no tint over that art
                    var ownArt = HasSeasonalArt(entity);
                    tree.FoliageSeason = isTree && !evergreen && !ownArt ? foliageSeason : 0;
                    if (foliageSeason == 1 && leafGround && isTree && !evergreen && tree.Position.X >= 0 && tree.Position.Y >= 0)
                        terrain.FallenLeafTrees.Add(new Vector2(tree.Position.X, tree.Position.Y));
                }
                var snowy = WeatherSettings.HasSnow(GlobalSettings.Default, vm);
                if (snowy != TerrainSnowApplied)
                {
                    terrain.SetSeasonalSnow(snowy);
                    TerrainSnowApplied = snowy;
                }
            }

            if (!stateChanged) return;
            if (currentType == WeatherType.Rain && currentIntensity > 0.1f)
                WeatherSounds.PlayRain(currentIntensity);
            else
            {
                WeatherSounds.StopRain();
                ThunderTimer = 0f;
            }

            LastWeatherType = currentType;
            LastThunder = currentThunder;
            LastSoundIntensity = currentIntensity;
        }

        public override void PreDraw(UISpriteBatch batch)
        {
            base.PreDraw(batch);
            vm?.PreDraw();
        }

        public void CleanupLastWorld()
        {
            LotNet.StopHosting();
            if (vm == null) return;

            //clear our cache too, if the setting lets us do that
            TimedReferenceController.Clear();
            TimedReferenceController.Clear();

            if (ZoomLevel < 4) ZoomLevel = 5;
            WeatherSounds.StopRain();
            LastSoundIntensity = -1;
            LastWeatherType = WeatherType.Rain;
            LastThunder = false;
            vm.Context.Ambience.Kill();
            foreach (var ent in vm.Entities)
            { //stop object sounds
                var threads = ent.SoundThreads;
                for (int i = 0; i < threads.Count; i++)
                {
                    threads[i].Sound.RemoveOwner(ent.ObjectID);
                }
                threads.Clear();
            }
            vm.CloseNet(VMCloseNetReason.LeaveLot);
            GameFacade.Scenes.Remove(World);
            World.Dispose();
            //LotControl.Dispose();
            this.Remove(LotControl);
            this.Remove(Frontend);
            vm.SuppressBHAVChanges();
            vm = null;
            World = null;
            Driver = null;
            LotControl = null;
        }

        private VMMarshal SavedLot;

        public void InitializeLot() => InitializeLot((VMNetDriver)null);

        /// <param name="driver">Null: this computer simulates the lot. A client driver: the lot is
        /// simulated by the other player's computer (live visit).</param>
        public void InitializeLot(VMNetDriver driver)
        {
            //the lot being left gives the neighbourhood's time to the next one
            if (vm != null && vm.Ready && !RemoteVisit) WorldClock.Remember(vm);
            CleanupLastWorld();
            World = new FSO.LotView.World(GameFacade.GraphicsDevice);

            World.Opacity = 1;
            GameFacade.Scenes.Add(World);

            var globalLink = new VMTS1GlobalLinkStub();
            Driver = driver ?? new VMServerDriver(globalLink);

            vm = new VM(new VMContext(World), Driver, new UIHeadlineRendererProvider());
            vm.ListenBHAVChanges();
            vm.Init();

            LastSoundIntensity = -1;
            LastWeatherType = WeatherType.Rain;
            LastThunder = false;
            TerrainSnowApplied = false;
            SnowCheck = 59;
            ThunderTimer = 0f;
            PendingWeatherData = null;

            LotControl = new UILotControl(vm, World);
            this.AddAt(0, LotControl);
            //the morning fog, over the lot and under everything else
            if (Fog == null) Fog = new SimiOS.Client.UI.Panels.UIFogOverlay(() => (LotControl != null && LotControl.Visible) ? vm : null);
            if (Fog.Parent != null) Remove(Fog);
            this.AddAt(0, Fog);

            if (m_ZoomLevel > 3)
            {
                World.Visible = false;
                LotControl.Visible = false;
            }

            ZoomLevel = Math.Max(ZoomLevel, 4);

            if (IDEHook.IDE != null) IDEHook.IDE.StartIDE(vm);

            vm.OnFullRefresh += VMRefreshed;
            //vm.OnEODMessage += LotControl.EODs.OnEODMessage;
            vm.OnRequestLotSwitch += VMLotSwitch;
            vm.OnGenericVMEvent += Vm_OnGenericVMEvent;
        }

        public void InitializeLot(VMMarshal marshal)
        {
            InitializeLot();
            vm.MyUID = 65537;
            vm.Load(marshal);
            //coming back home: the house was frozen while away, but time went on
            WorldClock.Apply(vm);
            CityNet.SetPresence(vm.GetGlobalValue(10));
            if (CityNet.Connected) LotNet.Host(Driver as VMServerDriver);
            Content.Get().Neighborhood.GameState.TravelSubset = null;

            vm.TS1State.ActivateFamily(vm, ActiveFamily);

            var settings = GlobalSettings.Default;
            var myClient = new VMNetClient
            {
                PersistID = 1,
                RemoteIP = "local",
                AvatarState = new VMNetAvatarPersistState()
                {
                    Name = settings.LastUser ?? "",
                    DefaultSuits = new VMAvatarDefaultSuits(settings.DebugGender),
                    BodyOutfit = settings.DebugBody,
                    HeadOutfit = settings.DebugHead,
                    PersistID = 1,
                    SkinTone = (byte)settings.DebugSkin,
                    Gender = (short)(settings.DebugGender ? 1 : 0),
                    Permissions = FSO.SimAntics.Model.TSOPlatform.VMTSOAvatarPermissions.Admin,
                    Budget = 1000000
                }

            };

            var server = (VMServerDriver)Driver;
            server.ConnectClient(myClient);

            GameFacade.Cursor.SetCursor(CursorType.Normal);
            ZoomLevel = 1;

            Frontend = new UISimiOSFrontend(this);
            this.Add(Frontend);
        }

        public void ShowLoadErrors(List<VMLoadError> errors, bool verbose)
        {
            var errorMsg = GameFacade.Strings.GetString("153", "16");

            if (verbose)
            {
                errorMsg += "\n";
                foreach (var error in errors)
                {
                    errorMsg += "\n" + error.ToString();
                }
            }

            //signal thru the VM so we can stop time appropriately
            vm.LastSpeedMultiplier = vm.SpeedMultiplier;
            vm.SpeedMultiplier = 0;
            vm.SignalDialog(new VMDialogInfo
            {
                Block = true,
                Caller = null,
                Yes = "OK",
                DialogID = 0,
                Title = GameFacade.Strings.GetString("153", "17"),
                Message = errorMsg,
            });

            /*
            CloseAlert = new UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
            {
                Title = GameFacade.Strings.GetString("153", "17"), //missing objects!
                Message = errorMsg,
                Buttons = UIAlertButton.Ok(
                        (b) => { CloseAlert.Close(); CloseAlert = null; }
                        )
            });
            */
        }

        public void InitializeLot(string lotName, bool external)
        {
            if (lotName == "" || lotName[0] == '!') return;
            InitializeLot();
            
            if (!external)
            {
                // Old Town/Vacation whole-family trips set LotTransitInfo = 1; a date uses > 1 and
                // must stay caller-only. The lot's script only spawns the caller, so activate the
                // household here and let VerifyFamily add the missing members (and pets).
                var crossState = Content.Get().Neighborhood?.GameState;
                var tripInProgress = (crossState?.LotTransitInfo ?? 0) == 1 || (crossState?.TravelSubset?.Length ?? 0) > 1; //(companions chosen)
                if (ActiveFamily != null && (!Downtown || tripInProgress))
                {
                    //SimiOS: on a trip, only the Sims the player chose to take along
                    var cross = Content.Get().Neighborhood.GameState;
                    var arriving = (Downtown && tripInProgress) ? cross.TravelSubset : null;
                    if (arriving != null && arriving.Length > 0)
                        ActiveFamily.RuntimeSubset = arriving;
                    else
                        ActiveFamily.SelectWholeFamily();
                    //back home: the trip is over
                    if (!Downtown) cross.TravelSubset = null;
                    vm.TS1State.ActivateFamily(vm, ActiveFamily);
                    var tripScreen = this;
                    GameThread.NextUpdate((state) =>
                    {
                        if (tripScreen.vm != null)
                        {
                            var strangers = VacationStay.RemoveStrangers(tripScreen.vm, ActiveFamily);
                            if (strangers > 0) TestMode.Log("vacation: removed " + strangers + " Sims of other households from the hotel");
                            tripScreen.vm.TS1State.VerifyFamily(tripScreen.vm);
                            foreach (var sim in tripScreen.vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>())
                                if (TravelNames.TryGetValue(sim.Object.OBJ.GUID, out var travelName) && sim.Name != travelName) sim.Name = travelName;
                            //the travellers arrive with the motives they left with
                            if (arriving != null)
                                foreach (var guid in arriving)
                                    if (tripScreen.vm.Context.ObjectQueries.GetObjectsByGUID(guid)?.FirstOrDefault() is VMAvatar traveller)
                                        FSO.SimAntics.Utils.VMTS1Travel.RestoreMotives(traveller);
                            //visiting: the house was saved with one of its own Sims selected; the
                            //player controls the Sim who travelled
                            if (VisitTravel.Visiting)
                            {
                                var leader = tripScreen.vm.Context.ObjectQueries.GetObjectsByGUID(Content.Get().Neighborhood.GameState.DowntownSimGUID)?.FirstOrDefault();
                                if (leader != null)
                                {
                                    tripScreen.vm.SetGlobalValue(3, leader.ObjectID);
                                    tripScreen.vm.SendCommand(new VMNetChangeControlCmd() { TargetID = leader.ObjectID });
                                }
                            }
                        }
                    });
                }
                BlueprintReset(lotName, null);
                // Read saved weather state now; apply it deferred in UpdateWeatherEffects
                // once Blueprint is available (BlueprintReset queues a command, so Blueprint
                // may still be null when this line runs).
                //weather comes from the settings (seasons, off, or fixed), see UpdateSettingsWeather
                PendingWeatherData = null;
                LastWeatherHour = -1;

                if (vm.LoadErrors.Count > 0) GameThread.NextUpdate((state) => ShowLoadErrors(vm.LoadErrors, true));

                vm.MyUID = 65537;
                var settings = GlobalSettings.Default;
                var myClient = new VMNetClient
                {
                    PersistID = 1,
                    RemoteIP = "local",
                    AvatarState = new VMNetAvatarPersistState()
                    {
                        Name = settings.LastUser ?? "",
                        DefaultSuits = new VMAvatarDefaultSuits(settings.DebugGender),
                        BodyOutfit = settings.DebugBody,
                        HeadOutfit = settings.DebugHead,
                        PersistID = 1,
                        SkinTone = (byte)settings.DebugSkin,
                        Gender = (short)(settings.DebugGender ? 1 : 0),
                        Permissions = FSO.SimAntics.Model.TSOPlatform.VMTSOAvatarPermissions.Admin,
                        Budget = 1000000
                    }
                };

                //with the neighbourhood clock, downtown is simply at the neighbourhood's time
                if (Downtown && !WorldClock.Exists)
                {
                    var ngbh = Content.Get().Neighborhood;
                    var crossData = ngbh.GameState;
                    var neigh = ngbh.GetNeighborIDForGUID(crossData.DowntownSimGUID);
                    if (neigh != null) {
                        var inv = ngbh.GetInventoryByNID(neigh.Value);
                        if (inv != null) {
                            var hr = inv.FirstOrDefault(x => x.Type == 2 && x.GUID == 7)?.Count ?? 0;
                            var min = inv.FirstOrDefault(x => x.Type == 2 && x.GUID == 8)?.Count ?? 0;
                            Driver.SendCommand(new VMNetSetTimeCmd()
                            {
                                Hours = hr,
                                Minutes = min,
                            });
                        }
                    }
                }

                var server = (VMServerDriver)Driver;
                server.ConnectClient(myClient);
                //one continuous time on every lot
                WorldClock.Apply(vm);
                CityNet.SetPresence(vm.GetGlobalValue(10));
                if (CityNet.Connected) LotNet.Host(Driver as VMServerDriver);
                LoadSurrounding(short.Parse(lotName.Substring(lotName.Length - 6, 2)));
                var gameSettings = GlobalSettings.Default;
                BuildUndo.Attach(vm, Driver); //(build and buy mode undo: a fresh history for this lot)
                FreeWill.Apply(this); //(the free will setting, in the lot's state)
                //TS1's "activate the help system?" question: only at the very first game (not on shared lots, where
                //both players' VMs must read the same values)
                FSO.SimAntics.Engine.Utils.VMMemory.HelpQuestionAsked = gameSettings.HelpQuestionAsked && !CityNet.Connected && !RemoteVisit;
                FSO.SimAntics.Engine.Utils.VMMemory.OnHelpQuestion = () =>
                {
                    if (GlobalSettings.Default.HelpQuestionAsked) return;
                    GlobalSettings.Default.HelpQuestionAsked = true;
                    GlobalSettings.Default.Save();
                };
                Traffic = new TrafficController(vm)
                {
                    Enabled = gameSettings.TrafficEnabled,
                    //car sounds only in Studio Town (Superstar's town, lots 81-90), where the street is busy: no setting
                    Sound = vm.GetGlobalValue(10) >= 81 && vm.GetGlobalValue(10) <= 90,
                    MinInterval = Math.Max(1, gameSettings.TrafficIntervalSeconds) * 0.5f,
                    MaxInterval = Math.Max(1, gameSettings.TrafficIntervalSeconds) * 1.5f,
                };
                Aging = new AgingController(vm, ActiveFamily);

                GameFacade.Cursor.SetCursor(CursorType.Normal);
                ZoomLevel = 1;
            }

            Frontend = new UISimiOSFrontend(this);
            this.Add(Frontend);
        }

        public TrafficController Traffic;
        public static bool MainMenuShown;

        /// <summary>
        /// Applies changed settings to the game in progress.
        /// </summary>
        public void ApplySettings()
        {
            var settings = GlobalSettings.Default;
            if (Traffic != null)
            {
                Traffic.Enabled = settings.TrafficEnabled;
                Traffic.MinInterval = Math.Max(1, settings.TrafficIntervalSeconds) * 0.5f;
                Traffic.MaxInterval = Math.Max(1, settings.TrafficIntervalSeconds) * 1.5f;
            }
            Aging?.ForceCheck();
            LastWeatherHour = -1; //re-apply the weather now
        }

        private int LastWeatherHour = -1;
        private int WeatherCheck;

        /// <summary>
        /// Applies the weather from the settings once per in-game hour.
        /// </summary>
        private void UpdateSettingsWeather()
        {
            var weather = vm?.Context?.Blueprint?.Weather;
            if (weather == null || !vm.Ready) return;
            var clock = vm.Context.Clock;
            var hour = (clock.DayOfMonth * 24) + clock.Hours;
            if (hour == LastWeatherHour && ++WeatherCheck % 60 != 0) return; //(also once a second: settings, or the host's, may change)
            LastWeatherHour = hour;
            var code = WeatherSettings.Code(GlobalSettings.Default, vm);
            if (weather.WeatherData != code) weather.SetWeather(code);
        }
        public AgingController Aging;
        private SimiOS.Client.UI.Panels.UIFogOverlay Fog;
        /// <summary>The names of the household Sims who left the last lot (see SwitchLot).</summary>
        private static readonly Dictionary<uint, string> TravelNames = new Dictionary<uint, string>();

        public void LoadSurrounding(short houseID)
        {
            //Zarbville's lots stand alone in the desert: the neighbours from TS1's lot table are Simville's
            //(their trees and hedges showed around a Zarbville lot)
            if (ZarbvilleNeighborhood.IsCurrent) return;
            return;
            var surrounding = new NBHm(new OBJ(File.OpenRead(@"C:\Users\Rhys\Desktop\fso 2018\nb4.obj")));
            NBHmHouse myH = null;
            var myHeight = vm.Context.Blueprint.InterpAltitude(new Vector3(0, 0, 0));
            if (!surrounding.Houses.TryGetValue(houseID, out myH)) return;
            foreach (var house in surrounding.Houses)
            {
                if (house.Key == houseID) continue;
                var h = house.Value;
                //let's make their lot as a surrounding lot
                var gd = World.State.Device;
                var subworld = World.MakeSubWorld(gd);
                subworld.Initialize(gd);
                var tempVM = new VM(new VMContext(subworld), new VMServerDriver(new VMTSOGlobalLinkStub()), new VMNullHeadlineProvider());
                tempVM.Init();
                BlueprintReset(Content.Get().Neighborhood.GetHousePath(house.Key), tempVM);
                subworld.State.Level = 5;
                var subHeight = tempVM.Context.Blueprint.InterpAltitude(new Vector3(0, 0, 0));
                tempVM.Context.Blueprint.BaseAlt = (int)Math.Round(((subHeight - myHeight) + myH.Position.Y - h.Position.Y) / tempVM.Context.Blueprint.TerrainFactor);
                subworld.UseFade = false;
                subworld.GlobalPosition = new Vector2((myH.Position.X - h.Position.X), (myH.Position.Z - h.Position.Z));

                foreach (var obj in tempVM.Entities)
                {
                    obj.Position = obj.Position;
                }

                vm.Context.Blueprint.SubWorlds.Add(subworld);
            }
            vm.Context.World.InitSubWorlds();
        }

        public void BlueprintReset(string path, VM vm)
        {
            string filename = Path.GetFileName(path);
            bool isSurrounding = true;
            if (vm == null)
            {
                isSurrounding = false;
                vm = this.vm;
            }
            try
            {
                using (var file = new BinaryReader(File.OpenRead(Path.Combine(FSOEnvironment.UserDir, "LocalHouse/") + filename.Substring(0, filename.Length - 4) + ".fsov")))
                {
                    var marshal = new FSO.SimAntics.Marshals.VMMarshal();
                    marshal.Deserialize(file);
                    //vm.SendCommand(new VMStateSyncCmd()
                    //{
                    //    State = marshal
                    //});

                    vm.Load(marshal);
                    vm.Reset();
                }
            }
            catch (Exception)
            {
                var floorClip = Rectangle.Empty;
                var offset = new Point();
                var targetSize = 0;

                var isIff = path.EndsWith(".iff");
                short jobLevel = -1;
                if (isIff) jobLevel = short.Parse(path.Substring(path.Length - 6, 2));
                vm.SendCommand(new VMBlueprintRestoreCmd
                {
                    JobLevel = jobLevel,
                    XMLData = File.ReadAllBytes(path),
                    IffData = isIff,

                    FloorClipX = floorClip.X,
                    FloorClipY = floorClip.Y,
                    FloorClipWidth = floorClip.Width,
                    FloorClipHeight = floorClip.Height,
                    OffsetX = offset.X,
                    OffsetY = offset.Y,
                    TargetSize = targetSize
                });
            }

            var isSimless = (ActiveFamily == null && !isSurrounding);
            vm.SpeedMultiplier = -1;
            vm.Tick();
            vm.SpeedMultiplier = 1;

            //Zarbville lots use their own orange desert terrain, including lots restored from a save.
            ZarbvilleNeighborhood.ApplyDesertTerrain(vm);

            if (isSimless)
            {
                vm.SpeedMultiplier = -1;
            }
            vm.SetGlobalValue(32, (short)(isSimless ? 1 : 0));
        }


        private void Vm_OnGenericVMEvent(VMEventType type, object data)
        {
            switch (type)
            {
                case VMEventType.TS1BuildBuyChange:
                    Frontend?.ModeSwitcher?.UpdateBuildBuy();
                    Frontend?.DesktopUCP?.UpdateBuildBuy();
                    break;
            }
        }

        private void VMLotSwitch(uint lotId)
        {
            vm.SpeedMultiplier = 0;
            if ((short)lotId == -1)
            {
                lotId = (uint)ActiveFamily.HouseNumber;
            }
            SwitchLot = (int)lotId;
        }

        private void VMRefreshed()
        {
            if (vm == null) return;
            LotControl.ActiveEntity = null;
            LotControl.RefreshCut();
            if (RemoteVisit && !RemoteVisitShown)
            {
                //the other player's lot has arrived: show it like any lot, on our Sim
                RemoteVisitShown = true;
                GameFacade.Cursor.SetCursor(CursorType.Normal);
                if (Frontend != null) Remove(Frontend);
                Frontend = new UISimiOSFrontend(this);
                Add(Frontend);
                ZoomLevel = 1;
                var me = SelectedAvatar;
                if (me?.WorldUI != null) vm.Context.World.CenterTo((FSO.LotView.Components.EntityComponent)me.WorldUI);
            }
        }
        private bool RemoteVisitShown;

        private void SaveHouseButton_OnButtonClick(UIElement button)
        {
            if (vm == null) return;

            var exporter = new VMWorldExporter();
            Directory.CreateDirectory(Path.Combine(FSOEnvironment.UserDir, "Blueprints/cas.xml"));
            exporter.SaveHouse(vm, Path.Combine(FSOEnvironment.UserDir, "Blueprints/cas.xml"));
            var marshal = vm.Save();
            Directory.CreateDirectory(Path.Combine(FSOEnvironment.UserDir, "LocalHouse/"));
            using (var output = new FileStream(Path.Combine(FSOEnvironment.UserDir, "LocalHouse/cas.fsov"), FileMode.Create))
            {
                marshal.SerializeInto(new BinaryWriter(output));
            }
            var weatherData = vm.Context.Blueprint?.Weather?.WeatherData ?? (short)(1 << 8);
            File.WriteAllBytes(Path.Combine(FSOEnvironment.UserDir, "LocalHouse/cas.weather"), BitConverter.GetBytes(weatherData));
        }

        private int StrandedCheck;

        /// <summary>
        /// The Sims who came along on a trip are made on arrival next to the lot's mailbox; Studio Town's and some
        /// Downtown lots have none, and they stayed outside the lot. Once the lot has placed the Sim who led the
        /// trip, they join them.
        /// </summary>
        private void PlaceStrandedTravellers()
        {
            var subset = Content.Get().Neighborhood?.GameState?.TravelSubset;
            if (vm == null || !vm.Ready || subset == null || subset.Length < 2) return;
            //(a change made here, outside the lot's commands: not while another player's game shares this lot)
            if (LotNet.HasVisitors) return;
            var leader = SelectedAvatar;
            if (leader == null || leader.Position == LotTilePos.OUT_OF_WORLD) return;
            foreach (var sim in vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>())
            {
                if (sim == leader || sim.Dead || sim.Position != LotTilePos.OUT_OF_WORLD || Array.IndexOf(subset, sim.Object.OBJ.GUID) < 0) continue;
                if (FSO.SimAntics.Primitives.VMFindLocationFor.FindLocationFor(sim, leader, vm.Context, FSO.SimAntics.Model.VMPlaceRequestFlags.Default))
                {
                    vm.Scheduler.RescheduleInterrupt(sim);
                    TestMode.Log("trip: " + sim.Name + " joins " + leader.Name + " at " + sim.Position);
                }
            }
        }

        private UIMobileAlert CloseAlert;
        public override bool CloseAttempt()
        {
            if (CloseAlert != null) return true;

            GameThread.NextUpdate(x =>
            {
                if (CloseAlert == null)
                {
                    var canSave = vm != null;
                    CloseAlert = new UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
                    {
                        Title = GameFacade.Strings.GetString("153", "1"), //quit?
                        Message = GameFacade.Strings.GetString("153", canSave?"6":"2"), //are you sure (2), save before quitting (3)
                        Buttons = 
                        canSave?
                        UIAlertButton.YesNoCancel(
                            (b) => { Save(); GameFacade.Game.Exit(); },
                            (b) => { GameFacade.Game.Exit(); },
                            (b) => { CloseAlert.Close(); CloseAlert = null; }
                            )
                        :
                        UIAlertButton.YesNo(
                            (b) => { GameFacade.Game.Exit(); },
                            (b) => { CloseAlert.Close(); CloseAlert = null; }
                            )
                    });
                    GlobalShowDialog(CloseAlert, true);
                }
            });
            return false;
        }

        public void ReturnToNeighbourhood()
        {
            if (CloseAlert == null)
            {
                CloseAlert = new UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
                {
                    Title = GameFacade.Strings.GetString("153", "3"), //save
                    Message = GameFacade.Strings.GetString("153", "4"), //Do you want to save the game?
                    Buttons =
                    UIAlertButton.YesNoCancel(
                        (b) => { Save(); ExitLot(); CloseAlert.Close(); CloseAlert = null; },
                        (b) => { ExitLot(); CloseAlert.Close(); CloseAlert = null; },
                        (b) => { CloseAlert.Close(); CloseAlert = null; }
                        )
                });
                GlobalShowDialog(CloseAlert, true);
            }
        }

        public void Save()
        {
            var lotHouse = vm?.GetGlobalValue(10) ?? 0;
            var onVacation = Downtown && !RemoteVisit && VisitTravel.VisitedHouse == 0 && VacationStay.IsVacationLot(lotHouse) && ActiveFamily != null;
            if (onVacation && CityNet.Connected)
            {
                //multiplayer: the other player's game would not know the household stays at this hotel (and a guest
                //would send the hotel, with the family in it, into the host's city): saved back home, as on a visit
                UIMobileAlert mpAlert = null;
                mpAlert = new UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
                {
                    Title = Lang.T("Enregistrer", "Save"),
                    Message = Lang.T("En multijoueur, on n'enregistre pas en vacances : la partie s'enregistrera de retour à la maison.",
                                     "In multiplayer, the game isn't saved on vacation: it will be saved back home."),
                    Buttons = FSO.Client.UI.Controls.UIAlertButton.Ok((b) => mpAlert.Close())
                });
                UIScreen.GlobalShowDialog(mpAlert, true);
                return;
            }
            if (Downtown && !onVacation && !VisitTravel.Visiting && VisitTravel.VisitedHouse == 0)
            {
                //as in TS1: Downtown, Studio Town, Magic Town and Old Town's shops can't be saved (the Sim would be
                //saved into the community lot, and found there by every household after); only home and vacation
                UIMobileAlert awayAlert = null;
                awayAlert = new UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
                {
                    Title = Lang.T("Enregistrer", "Save"),
                    Message = Lang.T("On ne peut pas enregistrer sur un terrain communautaire : la partie s'enregistrera de retour à la maison (ou en vacances).",
                                     "Community lots can't be saved: the game will be saved back home (or on vacation)."),
                    Buttons = FSO.Client.UI.Controls.UIAlertButton.Ok((b) => awayAlert.Close())
                });
                UIScreen.GlobalShowDialog(awayAlert, true);
                return;
            }
            if (VisitTravel.Visiting || Downtown && VisitTravel.VisitedHouse != 0)
            {
                //this is another household's house: the visitors must not be saved into it
                UIMobileAlert visitAlert = null;
                visitAlert = new UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
                {
                    Title = Lang.T("Enregistrer", "Save"),
                    Message = Lang.T("Vous êtes en visite : la partie s'enregistrera de retour à la maison.", "You are visiting: the game will be saved back home."),
                    Buttons = FSO.Client.UI.Controls.UIAlertButton.Ok((b) => visitAlert.Close())
                });
                UIScreen.GlobalShowDialog(visitAlert, true);
                return;
            }
            //save the house first
            var iff = new IffFile();
            vm.TS1State.UpdateSIMI(vm);
            var marshal = vm.Save();
            var fsov = new FSOV();
            fsov.ChunkLabel = "SimiOS Lot Data";
            fsov.ChunkID = 1;
            fsov.ChunkProcessed = true;
            fsov.ChunkType = "FSOV";
            fsov.AddedByPatch = true;

            using (var stream = new MemoryStream())
            {
                marshal.SerializeInto(new BinaryWriter(stream));
                fsov.Data = stream.ToArray();
            }

            iff.AddChunk(fsov);

            var simi = vm.TS1State.SimulationInfo;
            simi.ChunkProcessed = true;
            simi.AddedByPatch = true;
            iff.AddChunk(simi);

            Texture2D roofless = null;
            var thumb = World.GetLotThumb(GameFacade.GraphicsDevice, (tex) => roofless = FSO.Common.Utils.TextureUtils.Decimate(tex, GameFacade.GraphicsDevice, 2, false));
            thumb = FSO.Common.Utils.TextureUtils.Decimate(thumb, GameFacade.GraphicsDevice, 2, false);

            var tPNG = GeneratePNG(thumb);
            tPNG.ChunkID = 513;
            iff.AddChunk(tPNG);

            var rPNG = GeneratePNG(roofless);
            rPNG.ChunkID = 512;
            iff.AddChunk(rPNG);

            Content.Get().Neighborhood.SaveHouse(vm.GetGlobalValue(10), iff);
            if (onVacation)
            {
                //the household stays at its hotel; its home, kept as it was left, is saved too
                if (SavedLot != null) SaveLotFile(ActiveFamily.HouseNumber, SavedLot);
                VacationStay.Set(ActiveFamily, lotHouse);
            }
            Content.Get().Neighborhood.SaveNeighbourhood(true);
            WorldClock.Save(vm);
            //multiplayer guest: our household goes into the host's city save too
            if (CityNet.Mode == CityNet.NetMode.Guest && CityNet.Connected && ActiveFamily != null)
                CityNet.SendFamily(ActiveFamily, vm.GetGlobalValue(10));

            // Write weather sidecar alongside the save
            var weatherData = vm.Context.Blueprint?.Weather?.WeatherData ?? (short)(1 << 8);
            Directory.CreateDirectory(Path.Combine(FSOEnvironment.UserDir, "LocalHouse/"));
            File.WriteAllBytes(Path.Combine(FSOEnvironment.UserDir, "LocalHouse/cas.weather"), BitConverter.GetBytes(weatherData));
            SaveManager.AskNameIfNeeded(); //first save of a new game: the player names it
        }

        /// <summary>
        /// Writes a lot that isn't the one on screen (a household's home, kept while it is away) into its house file;
        /// its pictures and simulation info stay those of the file.
        /// </summary>
        private void SaveLotFile(int house, FSO.SimAntics.Marshals.VMMarshal lot)
        {
            try
            {
                var path = Content.Get().Neighborhood.GetHousePath(house);
                var old = File.Exists(path) ? new IffFile(path, true) : null; //(kept data: THMB has no writer)
                var iff = new IffFile();
                var fsov = new FSOV { ChunkLabel = "SimiOS Lot Data", ChunkID = 1, ChunkProcessed = true, ChunkType = "FSOV", AddedByPatch = true };
                using (var stream = new MemoryStream())
                {
                    lot.SerializeInto(new BinaryWriter(stream));
                    fsov.Data = stream.ToArray();
                }
                iff.AddChunk(fsov);
                var simi = (lot.PlatformState as FSO.SimAntics.Model.TS1Platform.VMTS1LotState)?.SimulationInfo ?? old?.List<SIMI>()?.FirstOrDefault();
                if (simi != null) { simi.ChunkProcessed = true; simi.AddedByPatch = true; iff.AddChunk(simi); }
                //the map's pictures: SimiOS's (PNG) or TS1's own (BMP with their THMB offsets)
                var pictures = new List<IffChunk>();
                if (old != null)
                {
                    pictures.AddRange(old.List<PNG>() ?? new List<PNG>());
                    pictures.AddRange(old.List<BMP>() ?? new List<BMP>());
                    pictures.AddRange(old.List<THMB>() ?? new List<THMB>());
                }
                foreach (var picture in pictures) { picture.AddedByPatch = true; iff.AddChunk(picture); }
                Content.Get().Neighborhood.SaveHouse(house, iff);
            }
            catch (Exception e)
            {
                TestMode.Log("vacation: could not save house " + house + ": " + e.Message);
            }
        }

        /// <summary>
        /// The household goes home from the hotel it was saved in: the hotel is saved again without it, and is free.
        /// </summary>
        private void LeaveVacationLot()
        {
            if (vm == null || ActiveFamily == null) return;
            var hotel = vm.GetGlobalValue(10);
            if (!VacationStay.IsVacationLot(hotel) || VacationStay.LotOf(ActiveFamily) != hotel) return;
            foreach (var sim in vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>().ToList())
                if (ActiveFamily.FamilyGUIDs.Contains(sim.Object.OBJ.GUID)) sim.Delete(true, vm.Context);
            SaveLotFile(hotel, vm.Save());
            VacationStay.Clear(ActiveFamily);
            TestMode.Log("vacation: " + ActiveFamily.ChunkID + " left hotel " + hotel);
        }

        /// <summary>The household was saved on vacation: it plays on at its hotel (its home waits in SavedLot).</summary>
        private bool ResumeVacation(short house)
        {
            var hotel = VacationStay.LotOf(ActiveFamily);
            if (hotel == null) return false;
            if (!File.Exists(Content.Get().Neighborhood.GetHousePath(hotel.Value))) { VacationStay.Clear(ActiveFamily); return false; }
            var cross = Content.Get().Neighborhood.GameState;
            cross.ActiveFamily = ActiveFamily;
            cross.DowntownSimGUID = ActiveFamily.FamilyGUIDs.FirstOrDefault();
            cross.LotTransitInfo = 1; //the whole household (see InitializeLot)
            cross.TravelSubset = null;
            SavedLot = VacationStay.ReadLot(house);
            Downtown = true;
            VisitTravel.VisitedHouse = 0;
            TestMode.Log("vacation: " + ActiveFamily.ChunkID + " resumes at hotel " + hotel.Value + (SavedLot == null ? " (no saved home)" : ""));
            InitializeLot(Content.Get().Neighborhood.GetHousePath(hotel.Value), false);
            return true;
        }

        public PNG GeneratePNG(Texture2D data)
        {
            var png = new PNG();
            using (var stream = new MemoryStream())
            {
                data.SaveAsPng(stream, data.Width, data.Height);
                png.data = stream.ToArray();
            }

            png.ChunkLabel = "Lot Thumbnail";
            png.ChunkProcessed = true;
            png.ChunkType = "PNG_";
            png.AddedByPatch = true;

            return png;
        }

        /// <summary>Live visit: this computer runs the other player's lot as a client.</summary>
        public bool RemoteVisit;
        public bool SharedHousehold;

        /// <summary>
        /// Joins the lot the other player is on, as "sim". The home lot is kept aside (as for any
        /// trip) and comes back with GoHomeFromRemote.
        /// </summary>
        public void StartRemoteVisit(string address, VMAvatar sim, short house, List<VMAvatar> companions = null, uint hostCityID = 70000)
        {
            if (vm == null) return;
            if (!Downtown) SavedLot = vm.Save();
            WorldClock.Remember(vm);
            var avatar = new VMNetAvatarPersistState
            {
                Name = sim.Name,
                PersistID = CityNet.LocalPlayerID,
                CustomGUID = sim.Object.OBJ.GUID,
                CompanionGUIDs = (companions ?? new List<VMAvatar>()).Select(x => x.Object.OBJ.GUID).ToArray(),
                CompanionNames = (companions ?? new List<VMAvatar>()).Select(x => x.Name).ToArray(),
                Permissions = FSO.SimAntics.Model.TSOPlatform.VMTSOAvatarPermissions.Owner,
                DefaultSuits = new VMAvatarDefaultSuits(false),
                Budget = (uint)Math.Max(0, ActiveFamily?.Budget ?? 0) //our household's money comes along (spent from it there)
            };
            var driver = LotNet.Join(address, CityNet.LocalPlayerID, avatar, (state, progress) => { }, hostCityID);
            LotNet.OnVisitEnded -= GoHomeFromRemote;
            LotNet.OnVisitEnded += GoHomeFromRemote;
            Downtown = true;
            RemoteVisit = true;
            SharedHousehold = false;
            RemoteVisitShown = false;
            VisitTravel.VisitedHouse = house;
            InitializeLot(driver);
            vm.MyUID = CityNet.LocalPlayerID;
            CityNet.SetPresence(house, false);
            Traffic = null;
            Aging = null;
        }

        /// <summary>Asks to join an occupied household and, when accepted by its host, controls a free resident.</summary>
        public void StartSharedHousehold(string address, short house, UIElement switcher, uint hostCityID = 70000)
        {
            ActiveFamily = Content.Get().Neighborhood.GetFamilyForHouse(house);
            if (ActiveFamily == null || ActiveFamily.FamilyGUIDs.Length == 0) return;
            CurrentNeighborhoodMode = GetNeighborhoodModeFromHouse(house);
            var uid = CityNet.LocalPlayerID;
            var avatar = new VMNetAvatarPersistState
            {
                Name = CityNet.PlayerName,
                PersistID = uid,
                CustomGUID = 0,
                Permissions = FSO.SimAntics.Model.TSOPlatform.VMTSOAvatarPermissions.Owner,
                DefaultSuits = new VMAvatarDefaultSuits(false)
            };
            var driver = LotNet.Join(address, uid, avatar, (state, progress) => { }, hostCityID);
            LotNet.OnVisitEnded -= GoHomeFromRemote;
            LotNet.OnVisitEnded += GoHomeFromRemote;
            Downtown = true;
            RemoteVisit = true;
            SharedHousehold = true;
            RemoteVisitShown = false;
            VisitTravel.VisitedHouse = house;
            InitializeLot(driver);
            vm.MyUID = uid;
            CityNet.SetPresence(house, false);
            if (TS1NeighPanel != null) Remove(TS1NeighPanel);
            if (switcher != null) Remove(switcher);
            Traffic = null;
            Aging = null;
        }

        /// <summary>Visiting the other player: our household's money on their lot (VMTS1LotState.VisitorBudgets).</summary>
        private int? VisitBudget()
        {
            var state = vm?.TS1State;
            if (!RemoteVisit || state?.VisitorOf == null || ActiveFamily == null) return null;
            foreach (var guid in ActiveFamily.FamilyGUIDs)
                if (state.VisitorOf.TryGetValue(guid, out var key) && state.VisitorBudgets.TryGetValue(key, out var money)) return money;
            return null;
        }

        public void GoHomeFromRemote()
        {
            if (!RemoteVisit) return;
            var sharedJoinFailed = SharedHousehold && (vm == null || !vm.Ready);
            var visitMoney = VisitBudget(); //what we spent or won there
            //what the visit changed (needs, skills, job performance) comes home with the Sims;
            //relationships are already in the neighbourhood, which the visit's lot updates directly
            var carried = new Dictionary<uint, Tuple<short[], short[]>>();
            if (vm != null && ActiveFamily != null)
                foreach (var sim in vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>())
                    if (ActiveFamily.FamilyGUIDs.Contains(sim.Object.OBJ.GUID) && !carried.ContainsKey(sim.Object.OBJ.GUID))
                        carried[sim.Object.OBJ.GUID] = new Tuple<short[], short[]>(
                            Enumerable.Range(0, 16).Select(i => sim.GetMotiveData((FSO.SimAntics.Model.VMMotive)i)).ToArray(),
                            CarriedPersonData.Select(i => sim.GetPersonData((FSO.SimAntics.Model.VMPersonDataVariable)i)).ToArray());
            LotNet.OnVisitEnded -= GoHomeFromRemote;
            LotNet.LeaveVisit();
            RemoteVisit = false;
            SharedHousehold = false;
            VisitTravel.VisitedHouse = 0;
            Downtown = false;
            if (SavedLot != null)
            {
                var home = SavedLot;
                SavedLot = null;
                InitializeLot(home);
                if (visitMoney != null && ActiveFamily != null)
                {
                    ActiveFamily.Budget = visitMoney.Value;
                    if (vm?.TS1State?.CurrentFamily != null) vm.TS1State.CurrentFamily.Budget = visitMoney.Value;
                }
                if (vm != null)
                    foreach (var sim in vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>())
                    {
                        if (!carried.TryGetValue(sim.Object.OBJ.GUID, out var state)) continue;
                        for (int i = 0; i < 16; i++) sim.SetMotiveData((FSO.SimAntics.Model.VMMotive)i, state.Item1[i]);
                        for (int i = 0; i < CarriedPersonData.Length; i++) sim.SetPersonData((FSO.SimAntics.Model.VMPersonDataVariable)CarriedPersonData[i], state.Item2[i]);
                    }
                TestMode.Log("carried home: " + string.Join(", ", carried.Select(x => x.Key + " hunger " + x.Value.Item1[7] + " charisma " + x.Value.Item2[1])));
            }
            else
            {
                ExitLot();
                if (sharedJoinFailed) HouseRules.Explain(Lang.T("La demande a été refusée, a expiré, ou aucun Sim n'est libre dans ce foyer.",
                    "The request was refused, expired, or no Sim is free in this household."));
            }
        }

        public void ExitLot()
        {
            VisitTravel.VisitedHouse = 0;
            if (RemoteVisit) { RemoteVisit = false; SharedHousehold = false; LotNet.LeaveVisit(); }
            CleanupLastWorld();
            NeighSelection(CurrentNeighborhoodMode);
            Downtown = false;
            SavedLot = null;
        }
    }

    public enum NeighSelectionMode
    {
        Normal,
        MoveIn,
        MoveInMagic
    }
}
