using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using FSO.Content;
using FSO.Files.Formats.IFF.Chunks;
using FSO.LotView.Model;
using FSO.SimAntics;
using FSO.SimAntics.Engine.TSOTransaction;
using FSO.SimAntics.Model;
using FSO.SimAntics.NetPlay.Drivers;
using Microsoft.Xna.Framework;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using SimiOS.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SimiOS.Client.UI.Panels
{
    public class UIHouseSelectPanel : UIContainer
    {
        public UIDiagonalStripe Diag;
        public UIDiagonalStripe TitleStripe;

        public UILabel StreetTitle;
        public UILabel LotTitle;
        public UILabel LotDescription;
        public UILabel SecondaryText;
        public UIHouseFamilyList FamilyDisplay;

        public UIBigButton EnterLot;
        public UIBigButton Back;
        public UIBigButton More;

        public event Action<int> OnSelected;
        public int HouseID;

        public List<UIBigButton> OptionButtons = new List<UIBigButton>();

        private float _MoreTween;
        public float MoreTween
        {
            get
            {
                return _MoreTween;
            }
            set
            {
                var nonOptionButtons = new UIElement[]
                {
                    LotDescription,
                    SecondaryText,
                    EnterLot,
                    More,
                    Back,
                };

                foreach (var btn in nonOptionButtons)
                {
                    btn.Opacity = 1 - value;
                    btn.Visible = btn.Opacity > 0;
                }

                foreach (var btn in OptionButtons)
                {
                    btn.Opacity = value;
                    btn.Visible = btn.Opacity > 0;
                }
                if (FamilyDisplay != null)
                {
                    FamilyDisplay.Opacity = 1 - value;
                    FamilyDisplay.Visible = FamilyDisplay.Opacity > 0;
                }

                _MoreTween = value;
            }
        }

        //SimiOS: the lot's details in a card opening by the lot (the hover bubble, grown)
        public const int CARD_W = 640;
        private const float BTN_SCALE = 0.72f;
        public Vector2 CardSize;
        private float _Open;
        /// <summary>0 closed, 1 open: the card grows out of the hover bubble.</summary>
        public float Open
        {
            get => _Open;
            set { _Open = value; Opacity = Math.Min(1, value * 1.6f); ScaleX = ScaleY = 0.82f + 0.18f * value; Position = Anchor + CardSize * (1 - ScaleX) / 2; }
        }
        private Vector2 Anchor;

        public UIHouseSelectPanel(int houseID, bool travel = false)
        {
            var screen = GameFacade.Screens.CurrentUIScreen;
            HouseID = houseID;
            const int PAD = 28;
            var textW = CARD_W - PAD * 2;
            //the card swallows the clicks on it
            var swallow = ListenForMouse(new Rectangle(0, 0, CARD_W, 900), (e, st) => { });

            var neigh = Content.Get().Neighborhood;

            var house = neigh.GetHouse(houseID);

            var street = neigh.StreetNames;
            var assignment = street.Get<STR>(2001).GetString(houseID - 1);

            int streetName;
            if (int.TryParse(assignment, out streetName))
            {
                StreetTitle = new UILabel();
                StreetTitle.Position = new Vector2(PAD, 22);
                InitLabel(StreetTitle);
                StreetTitle.CaptionStyle.Size = 16;
                StreetTitle.CaptionStyle.Color = UIStyle.Current.BtnActive;
                StreetTitle.Caption = street.Get<STR>(2000).GetString(streetName - 1).Replace("%s", houseID.ToString());
            }

            var nameDesc = neigh.GetHouseNameDesc(houseID);
            var name = nameDesc.Item1;
            if (name == "") name = StreetTitle?.Caption ?? "";
            if (StreetTitle != null && StreetTitle.Caption == name) StreetTitle.Visible = false; //(the same twice)

            LotTitle = new UILabel();
            var hasStreet = StreetTitle != null && StreetTitle.Visible;
            LotTitle.Position = new Vector2(PAD, hasStreet ? 44 : 22);
            InitLabel(LotTitle);
            LotTitle.CaptionStyle.Size = 30;
            LotTitle.Caption = name;

            var family = neigh.GetFamilyForHouse((short)houseID);

            LotDescription = new UILabel();
            var y = hasStreet ? 100f : 78f;
            LotDescription.Position = new Vector2(PAD, y);
            InitLabel(LotDescription);
            LotDescription.CaptionStyle.Size = 17;
            LotDescription.Size = new Vector2(textW, 100);
            LotDescription.Wrapped = true;
            LotDescription.Alignment = TextAlignment.Top | TextAlignment.Left;

            SecondaryText = new UILabel();
            InitLabel(SecondaryText);
            SecondaryText.CaptionStyle.Size = 16;
            SecondaryText.Size = new Vector2(textW, 29);
            SecondaryText.Wrapped = true;
            SecondaryText.Alignment = TextAlignment.Top | TextAlignment.Left;
            SecondaryText.CaptionStyle.Color = UIStyle.Current.SecondaryText;

            var moveInID = (UIScreen.Current as Screens.TS1GameScreen).MoveInFamily;
            var moveIn = (moveInID == null) ? null : Content.Get().Neighborhood.GetFamily((ushort)moveInID.Value);
            var buttonValid = true;

            if (family != null)
            {
                var famUI = new UIHouseFamilyList(family);
                famUI.ScaleX = famUI.ScaleY = 0.72f;
                famUI.Position = new Vector2(PAD + 35, y + 38);
                Add(famUI);
                FamilyDisplay = famUI;
                y += 112;
                LotDescription.Y = y;

                LotDescription.Caption = GameFacade.Strings.GetString("134", "0", new string[] {
                    Content.Get().Neighborhood.MainResource.Get<FAMs>(family.ChunkID)?.GetString(0) ?? "?",
                    "§" + (family.ValueInArch + family.Budget).ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat), //should include lot value eventually
                    family.FamilyFriends.ToString()
                    });

                LotDescription.CaptionStyle.Color = UIStyle.Current.SecondaryText;

                if (moveIn != null)
                {
                    SecondaryText.Caption = GameFacade.Strings.GetString("132", "15"); //house occupied
                    buttonValid = false;
                }
            } else
            {
                //LotDescription.Caption = new string(Enumerable.Range(1, 255).Select(x => 'a').ToArray());
                LotDescription.Caption = nameDesc.Item2;

                //set up the secondary text
                var zones = neigh.ZoningDictionary;
                short result = 1;
                if (!zones.TryGetValue((short)houseID, out result))
                    result = (short)((houseID >= 81 && houseID <= 89) ? 2 : 1);

                if (result > 0)
                {
                    //zone
                    string str;
                    if (moveIn != null)
                    {
                        str = GameFacade.Strings.GetString("134", "18").Substring(8); //is community, can't move in
                        buttonValid = false;
                    }
                    else
                    {
                        str = GameFacade.Strings.GetString("134", "17").Substring(8); //is community
                    }
                    SecondaryText.Caption = str;
                } else
                {
                    //show price
                    var price = house.Get<SIMI>(1)?.PurchaseValue ?? 0;
                    string str;
                    if (houseID >= 90 && houseID <= 92)
                    {
                        //also requires magicoins
                        var magicoins = neigh.GetMagicoinsForFamily(family);
                        var requiredMC = int.Parse(GameFacade.Strings.GetString("134", (32 + Math.Abs(91 - houseID)).ToString()));

                        if (moveIn != null)
                        {
                            if (magicoins >= requiredMC)
                            {
                                if (moveIn.Budget >= price)
                                {
                                    str = GameFacade.Strings.GetString("134", "31", new string[] { "", "",
                                    "§" + price.ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat),
                                    requiredMC.ToString()
                                    });
                                }
                                else
                                {
                                    //missing simoleons
                                    str = GameFacade.Strings.GetString("134", "38", new string[] { "", "",
                                        "§" + price.ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat),
                                        requiredMC.ToString(),
                                        moveIn.ChunkParent.Get<FAMs>(moveIn.ChunkID)?.GetString(0) ?? "",
                                        "§" +moveIn.Budget.ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat)
                                    }).Substring(4);
                                    buttonValid = false;
                                }
                            }
                            else
                            {
                                if (moveIn.Budget >= price)
                                {
                                    //missing magicoins
                                    str = GameFacade.Strings.GetString("134", "36", new string[] { "", "",
                                        "§" + price.ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat),
                                        requiredMC.ToString(),
                                        moveIn.ChunkParent.Get<FAMs>(moveIn.ChunkID)?.GetString(0) ?? "",
                                        magicoins.ToString()
                                    }).Substring(4);
                                }
                                else
                                {
                                    //missing both
                                    str = GameFacade.Strings.GetString("134", "37", new string[] { "", "",
                                        "§" + price.ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat),
                                        requiredMC.ToString(),
                                        moveIn.ChunkParent.Get<FAMs>(moveIn.ChunkID)?.GetString(0) ?? "",
                                        magicoins.ToString()
                                    }).Substring(4);
                                    buttonValid = false;
                                }
                                buttonValid = false;
                            }
                        }
                        else
                        {
                            //suggest move in
                            str = GameFacade.Strings.GetString("134", "29", new string[] { "", "",
                                "§" + price.ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat),
                                requiredMC.ToString()
                            }).Substring(4);
                        }
                    }
                    else
                    {
                        if (moveIn != null)
                        {
                            if (moveIn.Budget >= price)
                            {
                                str = GameFacade.Strings.GetString("134", "5", new string[] { "", "",
                                    "§" + price.ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat),
                                    "§" +(moveIn.Budget - price).ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat)
                                }).Substring(4);
                            }
                            else
                            {
                                str = GameFacade.Strings.GetString("134", "4", new string[] { "", "",
                                    "§" + price.ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat),
                                    moveIn.ChunkParent.Get<FAMs>(moveIn.ChunkID)?.GetString(0) ?? "",
                                    "§" +moveIn.Budget.ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat)
                                }).Substring(4);
                                buttonValid = false;
                            }
                        }
                        else
                        {
                            //suggest move in
                            str = GameFacade.Strings.GetString("134", "1", new string[] { "", "", "§" + price.ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat) }).Substring(4);
                        }
                    }
                        
                    SecondaryText.Caption = str;
                }
            }

            //the texts' heights decide the card's
            LotDescription.CaptionStyle.Color = UIStyle.Current.SecondaryText;
            var descLines = Lines(LotDescription.Caption, LotDescription.CaptionStyle, textW);
            LotDescription.Size = new Vector2(textW, descLines * 30 + 4);
            y += descLines * 30 + (descLines > 0 ? 12 : 0);
            var secLines = Lines(SecondaryText.Caption, SecondaryText.CaptionStyle, textW);
            SecondaryText.Position = new Vector2(PAD, y);
            SecondaryText.Size = new Vector2(textW, secLines * 29 + 4);
            y += secLines * 29 + (secLines > 0 ? 18 : 6);
            var buttonsY = y;

            //close, enter, more
            Back = Button(Utils.Lang.T("Fermer", "Close"), false, 230, PAD, buttonsY);
            Back.OnButtonClick += (b) => Close();
            EnterLot = Button((moveIn == null) ? Utils.Lang.T("Entrer", "Enter Lot") : Utils.Lang.T("Emménager", "Move In"), true, 250, 0, buttonsY);
            EnterLot.Disabled = !buttonValid;
            EnterLot.OnButtonClick += (b) => { OnSelected?.Invoke(houseID); Kill(); };
            More = Button(Utils.Lang.T("Plus", "More"), false, 230, 0, buttonsY);
            More.OnButtonClick += (btn) => { ShowMore(true); };
            if (moveIn != null || travel) { Remove(More); }
            if (travel) EnterLot.Caption = Utils.Lang.T("Y aller", "Go there");
            //spread over the card's width
            var row = new List<UIBigButton> { Back, EnterLot };
            if (More.Parent != null) row.Add(More);
            var total = row.Sum(b => b.Width * BTN_SCALE);
            var gap = (textW - total) / Math.Max(1, row.Count - 1);
            var bx = (float)PAD;
            foreach (var b in row) { b.X = bx; bx += b.Width * BTN_SCALE + gap; }
            y += 76 + PAD - 6;
            //an empty lot of the main neighbourhood can change zone (residential <-> community)
            short currentZone;
            if (!neigh.ZoningDictionary.TryGetValue((short)houseID, out currentZone)) currentZone = (short)((houseID >= 81 && houseID <= 89) ? 2 : 0);
            var canRezone = family == null && houseID < 80 && moveIn == null;
            var optionFunctions = new ButtonClickDelegate[]
            {
                (family==null)?null:(ButtonClickDelegate)((btn) => Evict(family)),
                canRezone ? (ButtonClickDelegate)((btn) => Rezone(currentZone != 1)) : null,
                null,
                (btn) => ShowMore(false)
            };
            var optionNames = new string[]
            {
                (family==null) ? Utils.Lang.T("Raser", "Bulldoze") : Utils.Lang.T("Expulser", "Evict"),
                currentZone == 1 ? Utils.Lang.T("Rendre résidentiel", "Make residential") : Utils.Lang.T("Rendre communautaire", "Make community"),
                Utils.Lang.T("Exporter", "Export"),
                Utils.Lang.T("Retour", "Back")
            };

            //two columns
            var colW = (textW - 20) / 2f;
            for (int i=0; i<optionFunctions.Length; i++)
            {
                var btn = Button(optionNames[i], i == optionFunctions.Length - 1, (int)(colW / BTN_SCALE), PAD + (i % 2) * (colW + 20), 108 + (i / 2) * 84);
                btn.CaptionStyle.Size = 22;
                btn.Disabled = optionFunctions[i] == null;
                btn.OnButtonClick += optionFunctions[i];
                OptionButtons.Add(btn);
            }
            var bY = 108 + ((optionFunctions.Length + 1) / 2) * 84f;

            CardSize = new Vector2(CARD_W, Math.Max(y, bY + 10));
            swallow.Region = new Rectangle(0, 0, CARD_W, (int)CardSize.Y);
            //by the lot, on the screen
            Anchor = CardPosition(houseID, CardSize);
            Position = Anchor;
            Open = 0;
            GameFacade.Screens.Tween.To(this, 0.22f, new Dictionary<string, float>() { { "Open", 1f } }, TweenQuad.EaseOut);
            MoreTween = MoreTween;
        }

        private UIBigButton Button(string caption, bool green, int width, float x, float y)
        {
            var b = new UIBigButton(green) { Caption = caption, Width = width };
            b.CaptionStyle.Size = 30;
            b.ScaleX = b.ScaleY = BTN_SCALE;
            b.Position = new Vector2(x, y);
            Add(b);
            return b;
        }

        private static int Lines(string text, TextStyle style, float width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int lines = 0;
            foreach (var para in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                var line = "";
                lines++;
                foreach (var word in para.Split(' '))
                {
                    var test = line.Length == 0 ? word : line + " " + word;
                    if (style.MeasureString(test).X > width && line.Length > 0) { lines++; line = word; }
                    else line = test;
                }
            }
            return lines;
        }

        /// <summary>Beside the lot on the map (right of it, or left near the right edge), kept on the screen.</summary>
        private static Vector2 CardPosition(int house, Vector2 size)
        {
            var screen = UIScreen.Current;
            var neigh = (screen as TS1GameScreen)?.TS1NeighPanel;
            var at = new Vector2(screen.ScreenWidth / 2, screen.ScreenHeight / 2);
            if (neigh != null && neigh.HousePositions != null && neigh.HousePositions.TryGetValue(house, out var hp))
                at = screen.GlobalPoint(neigh.LocalPoint(hp));
            var x = at.X + 60;
            if (x + size.X > screen.ScreenWidth - 16) x = at.X - 60 - size.X;
            var y = at.Y - size.Y / 2;
            x = Math.Clamp(x, 16, Math.Max(16, screen.ScreenWidth - size.X - 16));
            y = Math.Clamp(y, 110, Math.Max(110, screen.ScreenHeight - size.Y - 16));
            return new Vector2(x, y);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            UIRounded.DrawPanel(this, batch, Vector2.Zero, CardSize, 26,
                SimiOS.Client.UI.Controls.UITheme.Current.PanelTop * 0.96f, SimiOS.Client.UI.Controls.UITheme.Current.PanelBottom * 0.97f, Color.White * 0.14f, 0.05f, 0.45f);
            base.Draw(batch);
        }

        /// <summary>Enters the lot, as the button does (test mode).</summary>
        public void Enter() { OnSelected?.Invoke(HouseID); Kill(); }

        /// <summary>Changes the lot's zone, then shows the panel again with its new zone.</summary>
        public void Rezone(bool community)
        {
            var house = HouseID;
            if (SimiOS.Client.Utils.CityNet.Connected && house == SimiOS.Client.Utils.CityNet.PeerHouse)
            {
                SimiOS.Client.Utils.HouseRules.Explain(SimiOS.Client.Utils.HouseRules.Blocked(house));
                return;
            }
            if (!Content.Get().Neighborhood.SetZoning((short)house, community)) return;
            var neighPanel = (UIScreen.Current as TS1GameScreen)?.TS1NeighPanel;
            Close();
            if (neighPanel != null) GameThread.SetTimeout(() => neighPanel.SelectHouse(house), 600);
        }

        public void Evict(FAMI family)
        {
            if (family == null) return;
            //multiplayer: not the other player's household, nor the lot they are on
            var blocked = SimiOS.Client.Utils.HouseRules.Blocked(HouseID);
            if (blocked != null) { SimiOS.Client.Utils.HouseRules.Explain(blocked); return; }
            var familyName = family.ChunkParent.Get<FAMs>(family.ChunkID)?.GetString(0) ?? "selected";
            UIMobileAlert evictDialog = null;
            evictDialog = new UIMobileAlert(new UIAlertOptions()
            {
                Title = GameFacade.Strings.GetString("131", "2"),
                Message = GameFacade.Strings.GetString("131", "3", new string[] {
                    familyName.ToString(),
                    "§" + (family.ValueInArch + family.Budget).ToString("##,#0", SimiOS.Client.Utils.Lang.NumberFormat) }
                ),
                Buttons = UIAlertButton.YesNo(
                    (b) => { evictDialog.Close(); ((TS1GameScreen)UIScreen.Current).EvictLot(family, (short)HouseID); },
                    (b) => { evictDialog.Close(); }
                    )
            });
            UIScreen.GlobalShowDialog(evictDialog, true);
        }

        public void ShowMore(bool more)
        {
            GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "MoreTween", (more)?1f:0f } }, TweenQuad.EaseOut);
            /*
            var nonOptionButtons = new UIElement[]
            {
                LotDescription,
                SecondaryText,
                EnterLot,
                More
            };

            foreach (var btn in nonOptionButtons)
            {
                var b = btn as UIButton;
                if (b != null) b.Disabled = more;
            }

            foreach (var btn in OptionButtons)
            {
                btn.Disabled = !more;
            }
            */
        }

        /// <summary>Back to the neighbourhood: close the panel and zoom out.</summary>
        public void Close()
        {
            var neigh = (UIScreen.Current as TS1GameScreen)?.TS1NeighPanel;
            if (neigh != null && neigh.LastHS == this) neigh.ResetZoom();
            else Kill();
        }

        public void Kill()
        {
            if (Back != null) Back.Opacity = 0.99f;
            EnterLot.Opacity = 0.99f; //force an unpressable state
            More.Opacity = 0.99f;
            GameFacade.Screens.Tween.To(this, 0.15f, new Dictionary<string, float>() { { "Open", 0f } }, TweenQuad.EaseIn);
            GameThread.SetTimeout(() => { Parent?.Remove(this); }, 160);
        }

        private void InitLabel(UILabel label)
        {
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Color = UIStyle.Current.Text;
            label.CaptionStyle.Size = 19;
            Add(label);
        }
    }

    public class UIHouseFamilyList : UIContainer
    {
        public List<UIAvatarSelectButton> Btns = new List<UIAvatarSelectButton>();
        
        public UIHouseFamilyList(FAMI family)
        {
            PopulateList(family);
        }

        public void PopulateList(FAMI family)
        {
            var world = new FSO.LotView.World(GameFacade.GraphicsDevice);
            world.Initialize(GameFacade.Scenes);
            var context = new VMContext(world);
            var vm = new VM(context, new VMServerDriver(new VMTS1GlobalLinkStub()), new VMNullHeadlineProvider());
            vm.Init();
            var blueprint = new Blueprint(1, 1);

            //world.InitBlueprint(blueprint);
            context.Blueprint = blueprint;
            context.Architecture = new VMArchitecture(1, 1, blueprint, vm.Context);

            int i = 0;
            var baseX = 0;
            foreach (var sim in family.FamilyGUIDs)
            {
                var fam = vm.Context.CreateObjectInstance(sim, LotTilePos.OUT_OF_WORLD, Direction.NORTH, true).BaseObject;
                var btn = new UIAvatarSelectButton(UIIconCache.GetObject(fam));
                btn.Opacity = 1f;
                var id = i;
                btn.Name = fam.Name;
                btn.X = baseX + (i++) * 100;
                btn.Y = 0;
                btn.DeregisterHandler();
                Btns.Add(btn);
                Add(btn);
                fam.Delete(true, vm.Context);
            }
            world.Dispose();
        }
    }
}
