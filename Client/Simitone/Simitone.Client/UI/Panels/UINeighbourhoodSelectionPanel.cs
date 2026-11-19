using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.IO;
using FSO.Content.Framework;
using FSO.Content.Model;
using FSO.Files.Formats.IFF.Chunks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FSO.Common.Rendering.Framework.Model;
using FSO.HIT;
using FSO.Client;
using FSO.Content;
using FSO.Common.Utils;
using Simitone.Client.UI.Controls;
using Simitone.Client.Utils;
using FSO.Common;
using System.IO;
using FSO.Files.RC;

namespace Simitone.Client.UI.Panels
{
    public class UINeighborhoodSelectionPanel : UIContainer
    {

        public static NeighborhoodViewConfig[] Neighborhoods = new NeighborhoodViewConfig[]
        {
            new NeighborhoodViewConfig()
            {
                Graphic = "Nbhd\\NScreen.BMP",
                Scale = 1f,
                FullImageAnimations = new NeighborhoodImageAnim[] {new NeighborhoodImageAnim("Nbhd\\DiffN1-N2_8.bmp", "Nbhd\\DiffN1-N3_8.bmp", "Nbhd\\DiffN1-N4_8.bmp") }
            },
            new NeighborhoodViewConfig()
            {
                Graphic = "Downtown\\DScreen.bmp",
                Music = "station_dtnhood",
                Scale = 1f,
                FullImageAnimations = new NeighborhoodImageAnim[] {new NeighborhoodImageAnim("Downtown\\dscreen00.bmp", "Downtown\\dscreen01.bmp", "Downtown\\dscreen02.bmp", "Downtown\\dscreen03.bmp", "Downtown\\dscreen04.bmp") }
            },
            new NeighborhoodViewConfig()
            {
                Graphic = "VIsland\\visland.bmp",
                Music = "station_vacation",
                Scale = 1f,
                FullImageAnimations = new NeighborhoodImageAnim[] {
                    new NeighborhoodImageAnim("VIsland\\visland_waves001.bmp", "VIsland\\visland_waves002.bmp", "VIsland\\visland_waves003.bmp", "VIsland\\visland_waves004.bmp", "VIsland\\visland_waves005.bmp"),
                    new NeighborhoodImageAnim("VIsland\\visland_port.bmp"),
                    new NeighborhoodImageAnim("VIsland\\visland_trees.bmp"),
                } //TODO: nessie
            },
            new NeighborhoodViewConfig()
            {
                Graphic = "Community\\NScreen_unleashed.bmp",
                Scale = 2f,
                Pulsate = false,
                FullImageAnimations = new NeighborhoodImageAnim[] {new NeighborhoodImageAnim("Community\\NScreen_unleashed_waves001.bmp", "Community\\NScreen_unleashed_waves002.bmp", "Community\\NScreen_unleashed_waves003.bmp", "Community\\NScreen_unleashed_waves004.bmp", "Community\\NScreen_unleashed_waves005.bmp", "Community\\NScreen_unleashed_waves006.bmp") },
                BGSound = "river_loop"
            },
            new NeighborhoodViewConfig()
            {
                Graphic = "Studiotown\\DScreen.bmp",
                Music = "station_superstar",
                Scale = 1f,
                FullImageAnimations = new NeighborhoodImageAnim[] {new NeighborhoodImageAnim("Studiotown\\DScreen_top_layer.bmp") } //TODO: cars
            },
            new NeighborhoodViewConfig(),
            new NeighborhoodViewConfig()
            {
                Graphic = "Magicland\\DScreen.bmp",
                Pulsate = false,
                Music = "music_magictown",
                BGSound = "mt_river_loop",
                Scale = 1f,
                FullImageAnimations = new NeighborhoodImageAnim[] {new NeighborhoodImageAnim(new Vector2(0, 62), "Magicland\\DScreen_waves1.bmp", "Magicland\\DScreen_waves2.bmp", "Magicland\\DScreen_waves3.bmp", "Magicland\\DScreen_waves4.bmp", "Magicland\\DScreen_waves5.bmp", "Magicland\\DScreen_waves6.bmp") } //todo: blimp
            },
        };

        public TS1Provider Provider;
        public event Action<int> OnHouseSelect;
        public HITSound BgSound;
        public Dictionary<int, Vector2> HousePositions;

        private Vector2 _cp = new Vector2(800, 600) / 2;
        public float CenterPositionX
        {
            get
            {
                return _cp.X;
            }
            set
            {
                _cp.X = value;
            }
        }

        public float CenterPositionY
        {
            get
            {
                return _cp.Y;
            }
            set
            {
                _cp.Y = value;
                UpdatePosition();
            }
        }

        private float _z = 1f;
        public float Zoom
        {
            get
            {
                return _z;
            }
            set
            {
                _z = value;
            }
        }

        public UINeighborhoodSelectionPanel(ushort mode)
        {
            Provider = Content.Get().TS1Global;
            PopulateScreen(mode);
            GameResized();
        }

        /// <summary>
        /// SimiOS: the map covers the whole window, keeping its proportions (no stretching): the
        /// part that does not fit is reached by dragging the map. The view never leaves the map.
        /// </summary>
        public void UpdatePosition()
        {
            base.GameResized();
            float w = GlobalSettings.Default.GraphicsWidth, h = GlobalSettings.Default.GraphicsHeight;
            var scale = Math.Max(w / 800f, h / 600f);
            ScaleX = ScaleY = scale * Zoom;
            var cp = ClampCenter(_cp);
            X = w / 2 - cp.X * ScaleX;
            Y = h / 2 - cp.Y * ScaleY;
        }

        private Vector2 ClampCenter(Vector2 cp)
        {
            float halfW = GlobalSettings.Default.GraphicsWidth / (2 * ScaleX), halfH = GlobalSettings.Default.GraphicsHeight / (2 * ScaleY);
            cp.X = (halfW >= 400) ? 400 : MathHelper.Clamp(cp.X, halfW, 800 - halfW);
            cp.Y = (halfH >= 300) ? 300 : MathHelper.Clamp(cp.Y, halfH, 600 - halfH);
            return cp;
        }

        //dragging the map around
        private bool Dragging;
        private Vector2 DragStart, DragOrigin;
        /// <summary>The last press moved the map: its release is not a click on a house.</summary>
        public static bool DragMoved;

        public override void GameResized()
        {
            UpdatePosition();
        }

        private Texture2D texture;
        private int Mode;

        public void PopulateScreen(ushort mode)
        {
            var childClone = new List<UIElement>(Children);
            var config = Neighborhoods[mode - 1];
            foreach (var child in childClone) Remove(child);

            var shad = new UIImage(Content.Get().CustomUI.Get("ngbh_outline.png").Get(GameFacade.GraphicsDevice))
                .With9Slice(24, 24, 24, 24);
            shad.SetSize(800 + 48, 600 + 48);
            shad.Position = new Vector2(-24);
            Add(shad);

            //Sunrise Crater: its 3D map, with the houses placed on it
            var crater = (mode == 1 || mode == 4) && SaveManager.CurrentCity == "sunrisecrater";
            Dictionary<int, Vector2> craterPositions = null;
            Texture2D craterMap = null;
            //a created world: its own 3D map and lots (same handling)
            var world = (mode == 1 || mode == 4) ? WorldMap.Current() : null;
            var worldMap = false;
            if (world != null)
            {
                craterMap = world.Render(GameFacade.GraphicsDevice, out craterPositions);
                crater = craterMap != null;
                worldMap = crater;
            }
            else if (crater)
            {
                var houses = new List<int>();
                var lotList = Content.Get().Neighborhood.LotLocations.Get<STR>(mode);
                for (int i = 0; lotList != null && i < lotList.Length; i++)
                {
                    var t = lotList.GetString(i, STRLangCode.EnglishUS);
                    if (string.IsNullOrWhiteSpace(t)) t = lotList.GetString(i);
                    var parts = t.Split(',');
                    if (parts.Length >= 3 && int.TryParse(parts[0].Trim(), out var h) && h != 99) houses.Add(h);
                }
                craterMap = SunriseCraterMap.Get(GameFacade.GraphicsDevice, houses, out craterPositions);
                crater = craterMap != null;
            }

            //SteamCity: the Sims' neighbourhood with its own (steampunk) map and waves
            var mapFolder = (!crater && mode == 4) ? SaveManager.NeighbourhoodMapFolder(SaveManager.CurrentCity) : null;
            Texture2D customMap = null;
            Texture2D[] customWaves = null;
            if (mapFolder != null)
            {
                try
                {
                    customMap = new FSO.Content.Model.FileTextureRef(Path.Combine(mapFolder, "NScreen_unleashed.bmp")).Get(GameFacade.GraphicsDevice);
                    customWaves = Enumerable.Range(1, 6)
                        .Select(i => Path.Combine(mapFolder, "NScreen_unleashed_waves" + i.ToString("000") + ".bmp"))
                        .Where(File.Exists)
                        .Select(f => new FSO.Content.Model.FileTextureRef(f).Get(GameFacade.GraphicsDevice)).ToArray();
                }
                catch (Exception e) { Console.WriteLine("neighbourhood map: " + e.Message); customMap = null; }
            }

            UIImage bg;
            if (crater)
            {
                bg = new UIImage(craterMap);
                bg.SetSize(800, 600);
            }
            else if (customMap != null) bg = new UIImage(customMap);
            else bg = new UIImage(((ITextureRef)Provider.Get(config.Graphic)).Get(GameFacade.GraphicsDevice));
            Add(bg);
            Background = bg;
            bg.ListenForMouse((evt, state) =>
            {
                if (evt == UIMouseEventType.MouseDown)
                {
                    Dragging = true;
                    DragMoved = false;
                    DragStart = new Vector2(state.MouseState.X, state.MouseState.Y);
                    DragOrigin = ClampCenter(_cp);
                }
                else if (evt == UIMouseEventType.MouseUp && !DragMoved) ResetZoom();
            });

            HousePositions = new Dictionary<int, Vector2>();
            var locationIff = Content.Get().Neighborhood.LotLocations;
            var locations = locationIff.Get<STR>(mode);
            if (locations == null) return;

            var buttons = new List<UINeighborhoodHouseButton>();

            for (int i = 0; i < locations.Length; i++)
            {
                //positions are data, not text: the translated tables are wrong in some languages (French
                //Unleashed: base game positions and placeholders), so read the English one first
                var text = locations.GetString(i, STRLangCode.EnglishUS);
                if (string.IsNullOrWhiteSpace(text)) text = locations.GetString(i);
                var loc = text.Split(',');
                //non-English language sets can carry untranslated placeholder strings instead of "num, x, y" (Maxis data)
                if (loc.Length < 3 || !int.TryParse(loc[0].TrimStart(), out var num)
                    || !int.TryParse(loc[1].TrimStart(), out var x) || !int.TryParse(loc[2].TrimStart(), out var y)) continue;
                if (num == 99) continue;
                if (crater && !craterPositions.ContainsKey(num)) continue; //no room left on the map
                var button = new UINeighborhoodHouseButton(num, SelectHouse, worldMap ? WorldMap.HOUSE_SCALE : crater ? 2.6f : config.Scale);
                if (worldMap && button.LooksEmpty()) button.HidePicture = true; //(the world's own lawn shows instead)
                button.Position = crater ? craterPositions[num] : new Vector2(x, y);
                HousePositions[num] = button.Position;
                buttons.Add(button);
            }

            var ordered = buttons.OrderBy(x => x.Y);
            foreach (var btn in ordered) Add(btn);

            if (customMap != null && customWaves != null && customWaves.Length > 0)
                Add(new UINeighborhoodAnimationLayer(customWaves, config.Pulsate, config.FrameDuration));
            foreach (var layer in (crater || customMap != null) ? new NeighborhoodImageAnim[0] : config.FullImageAnimations)
            {
                var lelem = new UINeighborhoodAnimationLayer(layer, config.Pulsate, config.FrameDuration);
                lelem.Position = layer.Position;
                Add(lelem);
            }

            BgSound?.RemoveOwner(-25);
            if (config.Music != null) FSO.HIT.HITVM.Get().PlaySoundEvent(config.Music);
            if (config.BGSound != null)
            {
                BgSound = HITVM.Get().PlaySoundEvent(config.BGSound);
                BgSound?.AddOwner(-25); // null when sound is disabled (-nosound)
            }
            //multiplayer: where the other player is
            PeerLabel = new UILabel();
            PeerLabel.CaptionStyle = PeerLabel.CaptionStyle.Clone();
            PeerLabel.CaptionStyle.Size = 12;
            PeerLabel.CaptionStyle.Color = Simitone.Client.UI.Model.UIStyle.Current.Accent;
            PeerLabel.CaptionStyle.Shadow = true;
            PeerLabel.Alignment = TextAlignment.Center | TextAlignment.Bottom;
            PeerLabel.Size = new Vector2(160, 20);
            PeerLabel.Visible = false;
            Add(PeerLabel);

            Mode = mode;
            Zoom = Zoom;
            CenterPositionX = CenterPositionX;
            CenterPositionY = CenterPositionY;
            //SimitoneNeighOBJExporter.SaveOBJ(Path.Combine(FSOEnvironment.UserDir, "NeighModel" + mode + "/"), locations);
        }

        private UIImage Background;

        /// <summary>
        /// The neighbourhood as it looks now (map and houses), 800x600, for the saves screen's
        /// preview. Only the main neighbourhood (modes 1 and 4).
        /// </summary>
        public void SavePreview(string path)
        {
            if ((Mode != 1 && Mode != 4) || Background?.Texture == null) return;
            var gd = GameFacade.GraphicsDevice;
            try
            {
                using (var rt = new RenderTarget2D(gd, 800, 600, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents))
                using (var batch = new SpriteBatch(gd))
                {
                    var old = gd.GetRenderTargets();
                    var viewport = gd.Viewport;
                    gd.SetRenderTarget(rt);
                    gd.Clear(Color.Black);
                    batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null);
                    batch.Draw(Background.Texture, new Rectangle(0, 0, 800, 600), Color.White);
                    foreach (var house in GetChildren().OfType<UINeighborhoodHouseButton>()) house.DrawPreview(batch);
                    batch.End();
                    gd.SetRenderTargets(old);
                    gd.Viewport = viewport;
                    using (var stream = File.Create(path)) rt.SaveAsPng(stream, 800, 600);
                }
            }
            catch (Exception e) { Console.WriteLine("neighbourhood preview: " + e.Message); }
        }

        public void ResetZoom()
        {
            if (LastHS == null) return;
            LastHS.Kill();
            LastHS = null; //(the map stays where it is: the card opens by the lot, no zoom)
        }

        public UIHouseSelectPanel LastHS;
        /// <summary>Choosing where to go (a trip): the house panel only offers to go there.</summary>
        public bool TravelPicker;

        public void SelectHouse(int house)
        {
            UIHouseHover.Hide();
            if (LastHS != null && LastHS.HouseID == house)
            {
                ResetZoom();
            }
            else
            {
                LastHS?.Kill();
                LastHS = new UIHouseSelectPanel(house, TravelPicker);
                GameFacade.Screens.CurrentUIScreen.Add(LastHS);

                LastHS.OnSelected += (h) =>
                {
                    OnHouseSelect?.Invoke(h);
                    //HITVM.Get().PlaySoundEvent("bkground_fade");
                };
            }
        }

        public override void Removed()
        {
            base.Removed();
            BgSound?.RemoveOwner(-25);
        }

        public override void Draw(UISpriteBatch batch)
        {
            base.Draw(batch);
            //DrawLocalTexture(batch, texture, new Vector2());
        }

        private UILabel PeerLabel;

        public override void Update(UpdateState state)
        {
            base.Update(state);
            if (Dragging)
            {
                if (state.MouseState.LeftButton != Microsoft.Xna.Framework.Input.ButtonState.Pressed) Dragging = false;
                else
                {
                    var delta = new Vector2(state.MouseState.X, state.MouseState.Y) - DragStart;
                    if (delta.Length() > 8) DragMoved = true;
                    if (DragMoved)
                    {
                        _cp = ClampCenter(DragOrigin - delta / ScaleX);
                        UpdatePosition();
                    }
                }
            }
            if (PeerLabel != null)
            {
                Vector2 pos;
                PeerLabel.Visible = CityNet.Connected && HousePositions != null && HousePositions.TryGetValue(CityNet.PeerHouse, out pos);
                if (PeerLabel.Visible && HousePositions.TryGetValue(CityNet.PeerHouse, out pos))
                {
                    PeerLabel.Caption = CityNet.PeerName + " est ici";
                    PeerLabel.Position = pos - new Vector2(80, 50);
                }
            }
        }
    }

    public class UINeighborhoodAnimationLayer : UIElement
    {

        public Texture2D[] Frames;
        public int FrameNum;
        public int SubFrame;
        public int FrameTime;
        private int TotalFrames;
        public NeighborhoodImageAnim Anim;

        public UINeighborhoodAnimationLayer(NeighborhoodImageAnim anim, bool pulsate, int frameTime)
            : this(anim.Frames.Select(x => ((ITextureRef)Content.Get().TS1Global.Get(x)).Get(GameFacade.GraphicsDevice)).ToArray(), pulsate, frameTime)
        {
            Anim = anim;
        }

        /// <summary>Frames already loaded (a neighbourhood's own map, like SteamCity's).</summary>
        public UINeighborhoodAnimationLayer(Texture2D[] frames, bool pulsate, int frameTime)
        {
            Frames = frames;
            SubFrame = frameTime;
            FrameTime = frameTime;
            FrameTime *= GlobalSettings.Default.TargetRefreshRate;
            FrameTime /= 60;
            TotalFrames = pulsate ? (Frames.Length * 2 - 2) : Frames.Length;
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            if (--SubFrame <= 0)
            {
                SubFrame = FrameTime;
                FrameNum++;
                if (TotalFrames != 0) FrameNum %= TotalFrames;
            }
        }

        public override void Draw(UISpriteBatch batch)
        {
            var realFrame = (FrameNum >= Frames.Length) ? ((Frames.Length - 2) - (FrameNum - Frames.Length)) : FrameNum;
            var fm2 = (TotalFrames != 0) ? ((FrameNum + 1) % TotalFrames) : 0;
            var realFrame2 = (fm2 >= Frames.Length) ? ((Frames.Length - 2) - (fm2 - Frames.Length)) : fm2;
            DrawLocalTexture(batch, Frames[Math.Max(0, realFrame)], Vector2.Zero);
            DrawLocalTexture(batch, Frames[Math.Max(0, realFrame2)], null, Vector2.Zero, Vector2.One, Color.White * (1 - ((float)SubFrame / FrameTime)));
        }
    }

    public class NeighborhoodViewConfig
    {
        public string Graphic;
        public float Scale;
        public NeighborhoodImageAnim[] FullImageAnimations = new NeighborhoodImageAnim[0];
        public int FrameDuration = 15;
        public bool Pulsate = true;
        public string Music = "bkground_nhood1";
        public string BGSound;
    }

    public class NeighborhoodImageAnim
    {
        public string[] Frames;
        public Vector2 Position;

        public NeighborhoodImageAnim(params string[] frames)
        {
            Frames = frames;
        }

        public NeighborhoodImageAnim(Vector2 position, params string[] frames) : this(frames)
        {
            Position = position;
        }
    }

    public class UINeighborhoodHouseButton : UIElement
    {
        private Texture2D HouseTex;
        private Texture2D HouseOpenTex;
        private float HouseScale;
        private bool Hovered;
        private THMB Offsets;
        public float AlphaTime { get; set; }

        public UINeighborhoodHouseButton(int houseNumber, Action<int> selectionCallback, float scale)
        {
            if (houseNumber == 71) { }
            AlphaTime = 0;
            var house = Content.Get().Neighborhood.GetHouse(houseNumber);
            HouseTex = house.Get<BMP>(513)?.GetTexture(GameFacade.GraphicsDevice);
            if (HouseTex != null) {
                HouseOpenTex = house.Get<BMP>(512).GetTexture(GameFacade.GraphicsDevice);
                Offsets = house.Get<THMB>(512); //get offsets before scaling
            } else
            {
                HouseTex = house.Get<PNG>(513).GetTexture(GameFacade.GraphicsDevice);
                HouseOpenTex = house.Get<PNG>(512).GetTexture(GameFacade.GraphicsDevice);
                Offsets = new THMB() { Width = HouseTex.Width / 2, Height = HouseTex.Height / 2 };
            }

            HouseScale = scale;

            var w = (int)(HouseTex.Width / HouseScale);
            var h = (int)(HouseTex.Height / HouseScale);
            var clickHandler =
                ListenForMouse(new Rectangle(w / -2, w / -4, w, h/2), (evt, state) =>
                {
                    switch (evt)
                    {
                        case UIMouseEventType.MouseDown:
                            UINeighborhoodSelectionPanel.DragMoved = false; break;
                        case UIMouseEventType.MouseUp:
                            if (UINeighborhoodSelectionPanel.DragMoved) break;
                            HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.NeighborhoodClick);
                            UIHouseHover.Hide();
                            selectionCallback(houseNumber); break;
                        case UIMouseEventType.MouseOver:
                            GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "AlphaTime", 1f } });
                            HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.NeighborhoodRollover);
                            UIHouseHover.Show(houseNumber);
                            Hovered = true; break;
                        case UIMouseEventType.MouseOut:
                            GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "AlphaTime", 0f } });
                            UIHouseHover.Hide(houseNumber);
                            Hovered = false; break;
                    }
                });
        }

        /// <summary>Not drawn (still clickable): an empty lot on a created world.</summary>
        public bool HidePicture;

        /// <summary>An empty lot: its picture is nearly all grass.</summary>
        public bool LooksEmpty()
        {
            if (HouseTex == null) return false;
            try
            {
                var px = new Color[HouseTex.Width * HouseTex.Height];
                HouseTex.GetData(px);
                int opaque = 0, green = 0;
                for (int i = 0; i < px.Length; i += 3)
                {
                    var c = px[i];
                    if (c.A < 128) continue;
                    opaque++;
                    if (c.G > c.R && c.G > c.B) green++;
                }
                return opaque > 0 && green > opaque * 0.85f;
            }
            catch (Exception) { return false; }
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (HidePicture) return;
            var yOff = new Vector2(Offsets.XOff, -Offsets.BaseYOff) / HouseScale;
            var yOff2 = yOff;
            yOff2.Y -= Offsets.AddYOff / (HouseScale);
            if (AlphaTime > 0)
            {
                DrawLocalTexture(batch, HouseOpenTex, null, new Vector2(-Offsets.Width, -Offsets.Height)/ HouseScale + yOff2, new Vector2(1f / HouseScale, 1f / HouseScale));
            }
            DrawLocalTexture(batch, HouseTex, null, new Vector2(-Offsets.Width, -Offsets.Height) / HouseScale + yOff, new Vector2(1f / HouseScale, 1f / HouseScale), Color.White * (1 - AlphaTime));
        }

        /// <summary>The closed house, as drawn on the map, into a plain sprite batch (previews).</summary>
        public void DrawPreview(SpriteBatch batch)
        {
            if (HouseTex == null || HidePicture) return;
            var yOff = new Vector2(Offsets.XOff, -Offsets.BaseYOff) / HouseScale;
            var pos = Position + new Vector2(-Offsets.Width, -Offsets.Height) / HouseScale + yOff;
            batch.Draw(HouseTex, pos, null, Color.White, 0, Vector2.Zero, 1f / HouseScale, SpriteEffects.None, 0);
        }

        public override void Removed()
        {
            UIHouseHover.Hide();
            HouseTex?.Dispose();
            HouseOpenTex?.Dispose();
        }
    }
}
