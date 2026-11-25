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
using SimiOS.Client.UI.Controls;
using SimiOS.Client.Utils;
using FSO.Common;
using System.IO;
using FSO.Files.RC;

namespace SimiOS.Client.UI.Panels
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
        /// The map covers the complete game viewport. On a wide display the excess top and bottom can be
        /// reached by dragging, just like a camera over the neighbourhood.
        /// </summary>
        public void UpdatePosition()
        {
            base.GameResized();
            float w = GlobalSettings.Default.GraphicsWidth, h = GlobalSettings.Default.GraphicsHeight;
            //SimiOS: the map fills the window as before (zoomed, proportions kept); when a few houses would be
            //cut at the top or bottom, it is squashed just enough (at most 23%) for all of them to show
            var cover = Math.Max(w / 800f, h / 600f);
            var span = Math.Min(600f, LotsBottom - LotsTop + 2 * LOTS_MARGIN);
            ScaleX = cover * Zoom;
            ScaleY = MathHelper.Clamp(h / span, Math.Max(h / 600f, cover * (Mode == 7 ? 0.74f : 0.77f)), cover) * Zoom;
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

            //A bundled neighbourhood can replace the main map and optionally supply animated layers.
            var mapFolder = mode == 4 ? SaveManager.NeighbourhoodMapFolder(SaveManager.CurrentCity) : null;
            var zarbville = mode == 4 && ZarbvilleNeighborhood.IsCurrent;
            var customPositions = zarbville ? ZarbvilleNeighborhood.LotPositions : null;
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
            if (customMap != null) bg = new UIImage(customMap);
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
                if (customPositions != null && !customPositions.ContainsKey(num)) continue;
                var houseScale = zarbville ? ZarbvilleNeighborhood.HouseScale : config.Scale;
                var button = new UINeighborhoodHouseButton(num, SelectHouse, houseScale, zarbville);
                button.Position = customPositions != null ? customPositions[num] : new Vector2(x, y);
                HousePositions[num] = button.Position;
                buttons.Add(button);
            }

            var ordered = buttons.OrderBy(x => x.Y);
            foreach (var btn in ordered) Add(btn);
            //where the houses' pictures reach, top and bottom: the view starts centred on them
            LotsTop = 0; LotsBottom = 600;
            if (buttons.Count > 0)
            {
                LotsTop = Math.Max(0, buttons.Min(b => b.Y + b.PictureTop));
                LotsBottom = Math.Min(600, buttons.Max(b => b.Y + b.PictureBottom));
                //Magic Town: Old Man Lum's lot sits at the top middle, under the icon bar: room for the bar
                if (mode == 7) LotsTop = Math.Max(0, LotsTop - 45);
                _cp.Y = (LotsTop + LotsBottom) / 2;
            }

            if (customMap != null && customWaves != null && customWaves.Length > 0)
                Add(new UINeighborhoodAnimationLayer(customWaves, config.Pulsate, config.FrameDuration));
            foreach (var layer in customMap != null ? new NeighborhoodImageAnim[0] : config.FullImageAnimations)
            {
                var lelem = new UINeighborhoodAnimationLayer(layer, config.Pulsate, config.FrameDuration);
                lelem.Position = layer.Position;
                Add(lelem);
            }

            Config = config;
            PlaySounds();
            //multiplayer: one marker for each of the two possible other players
            PeerLabels.Clear();
            for (int i = 0; i < CityNet.MAX_PLAYERS - 1; i++)
            {
                var label = new UILabel();
                label.CaptionStyle = label.CaptionStyle.Clone();
                label.CaptionStyle.Size = 12;
                label.CaptionStyle.Color = SimiOS.Client.UI.Model.UIStyle.Current.Accent;
                label.CaptionStyle.Shadow = true;
                label.Alignment = TextAlignment.Center | TextAlignment.Bottom;
                label.Size = new Vector2(160, 20);
                label.Visible = false;
                PeerLabels.Add(label);
                Add(label);
            }

            Mode = mode;
            Zoom = Zoom;
            CenterPositionX = CenterPositionX;
            CenterPositionY = CenterPositionY;
            //SimiOSNeighOBJExporter.SaveOBJ(Path.Combine(FSOEnvironment.UserDir, "NeighModel" + mode + "/"), locations);
        }

        private UIImage Background;

        /// <summary>How high and low the houses' pictures reach on the map (800x600).</summary>
        private float LotsTop = 0, LotsBottom = 600;
        private const float LOTS_MARGIN = 8;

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

        private NeighborhoodViewConfig Config;

        /// <summary>The neighbourhood's music and ambience (again after the start menu, which silenced them).</summary>
        public void PlaySounds()
        {
            BgSound?.RemoveOwner(-25);
            BgSound = null;
            if (Config == null || UIMainMenu.Showing) return; //(the start menu plays its own music)
            if (Config.Music != null) FSO.HIT.HITVM.Get().PlaySoundEvent(Config.Music);
            if (Config.BGSound != null)
            {
                BgSound = HITVM.Get().PlaySoundEvent(Config.BGSound);
                BgSound?.AddOwner(-25); // null when sound is disabled (-nosound)
            }
        }

        /// <summary>Silences the neighbourhood (the start menu opens over it with its own music).</summary>
        public void StopSounds()
        {
            BgSound?.RemoveOwner(-25);
            BgSound = null;
            FSO.HIT.HITVM.Get().StopMusic();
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

        private readonly List<UILabel> PeerLabels = new List<UILabel>();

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
                        _cp = ClampCenter(DragOrigin - new Vector2(delta.X / ScaleX, delta.Y / ScaleY));
                        UpdatePosition();
                    }
                }
            }
            var players = CityNet.OtherPlayers.Where(x => x.House > 0).ToList();
            for (int i = 0; i < PeerLabels.Count; i++)
            {
                var label = PeerLabels[i];
                var pos = Vector2.Zero;
                label.Visible = CityNet.Connected && i < players.Count && HousePositions != null
                    && HousePositions.TryGetValue(players[i].House, out pos);
                if (label.Visible)
                {
                    var sameBefore = players.Take(i).Count(x => x.House == players[i].House);
                    label.Caption = players[i].Name + Lang.T(" est ici", " is here");
                    label.Position = pos - new Vector2(80, 50 + sameBefore * 16);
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

        public int HouseNumber;
        /// <summary>The middle of the lot, where the mouse finds it (local position).</summary>
        public Vector2 HitCenter;
        /// <summary>The picture's top and bottom, from its position.</summary>
        public float PictureTop, PictureBottom;
        /// <summary>A Zarbville lot drawn by SimiOS (no picture of its own yet).</summary>
        private bool GeneratedParcel;

        public UINeighborhoodHouseButton(int houseNumber, Action<int> selectionCallback, float scale, bool desertPalette = false)
        {
            HouseNumber = houseNumber;
            AlphaTime = 0;
            var house = Content.Get().Neighborhood.GetHouse(houseNumber);
            HouseTex = house.Get<BMP>(513)?.GetTexture(GameFacade.GraphicsDevice);
            if (HouseTex != null) {
                HouseOpenTex = house.Get<BMP>(512).GetTexture(GameFacade.GraphicsDevice);
                Offsets = house.Get<THMB>(512); //get offsets before scaling
            } else
            {
                var closed = house.Get<PNG>(513);
                var open = house.Get<PNG>(512);
                if (closed != null)
                {
                    HouseTex = closed.GetTexture(GameFacade.GraphicsDevice);
                    HouseOpenTex = (open ?? closed).GetTexture(GameFacade.GraphicsDevice);
                }
                else if (desertPalette)
                {
                    //Generated Zarbville lots have no borrowed TS1 thumbnail. Draw only their
                    //building, shadow and sparse landscaping: the continuous map sand remains
                    //visible below, so no hard-edged fake parcel is pasted over the road.
                    HouseTex = CreateDesertParcel(houseNumber, false);
                    HouseOpenTex = CreateDesertParcel(houseNumber, true);
                    GeneratedParcel = true;
                }
                else return;
                Offsets = new THMB() { Width = HouseTex.Width / 2, Height = HouseTex.Height / 2 };
            }

            if (desertPalette && !GeneratedParcel)
            {
                ApplyDesertPalette(HouseTex);
                ApplyDesertPalette(HouseOpenTex);
            }

            HouseScale = scale;

            var w = (int)(HouseTex.Width / HouseScale);
            var h = (int)(HouseTex.Height / HouseScale);
            HitCenter = GeneratedParcel ? Vector2.Zero : new Vector2(0, w / -4 + h / 4);
            PictureTop = (-Offsets.Height - Offsets.BaseYOff) / HouseScale;
            PictureBottom = PictureTop + h;
            var clickHandler =
                //the middle of the lot only: a lot is a diamond, and the whole picture's rectangle reached over the
                //neighbouring lots (the lower one, drawn on top, took their hover and clicks)
                ListenForMouse(GeneratedParcel ? new Rectangle((int)(w * -0.25f), (int)(h * -0.2f), (int)(w * 0.5f), (int)(h * 0.4f))
                    : new Rectangle((int)(w * -0.3f), (int)(w / -4 + h / 4 - Math.Min(w * 0.15f, h / 4f)), (int)(w * 0.6f), (int)(Math.Min(w * 0.3f, h / 2f))), (evt, state) =>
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

        /// <summary>
        /// A Zarbville lot as Simville shows its empty lots: a rectangle on the ground, aligned with the road (its
        /// front edge along it), in a paler sand with a thin outline. Drawn at the
        /// map's scale times HouseScale, centred on the lot (ZarbvilleNeighborhood.Footprint). Hover: brighter.
        /// </summary>
        private static Texture2D CreateDesertParcel(int lot, bool hover)
        {
            float hs = ZarbvilleNeighborhood.HouseScale;
            var corners = ZarbvilleNeighborhood.Footprint(lot);
            float minX = corners.Min(c => c.X), maxX = corners.Max(c => c.X), minY = corners.Min(c => c.Y), maxY = corners.Max(c => c.Y);
            //a texture centred on the lot (the button draws it centred), with room for the outline
            int width = (int)Math.Ceiling(Math.Max(-minX, maxX) * 2 * hs) + 8, height = (int)Math.Ceiling(Math.Max(-minY, maxY) * 2 * hs) + 8;
            var pixels = new Color[width * height];
            //the lot's frame: u along the road (front edge), v into the lot
            var origin = corners[0];
            var u = corners[1] - corners[0];
            var v = corners[3] - corners[0];
            float det = u.X * v.Y - u.Y * v.X;
            float uLen = u.Length() * hs, vLen = v.Length() * hs;
            //distance across an edge, in texture pixels, per unit of the lot's frame
            float acrossU = Math.Abs(det) / u.Length() * hs, acrossV = Math.Abs(det) / v.Length() * hs;
            var fill = new Color(240, 204, 156);
            var edge = hover ? new Color(255, 248, 232) : new Color(128, 84, 52);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float rx = (x + 0.5f - width / 2f) / hs - origin.X, ry = (y + 0.5f - height / 2f) / hs - origin.Y;
                    float s = (rx * v.Y - ry * v.X) / det; //0..1 along the road
                    float t = (u.X * ry - u.Y * rx) / det; //0..1 from the front
                    float inside = Math.Min(Math.Min(s, 1 - s) * acrossV, Math.Min(t, 1 - t) * acrossU); //texture pixels to the nearest edge
                    if (inside < -1) continue;
                    float cover = MathHelper.Clamp(inside + 1, 0, 1);
                    Color col; float alpha;
                    if (inside < 2.2f) { col = edge; alpha = hover ? 0.95f : 0.7f; }
                    else { col = fill; alpha = hover ? 0.6f : 0.42f; }
                    pixels[y * width + x] = col * (alpha * cover);
                }
            var texture = new Texture2D(GameFacade.GraphicsDevice, width, height);
            texture.SetData(pixels);
            return texture;
        }

        /// <summary>Turns the green lawn in TS1's embedded lot thumbnails into orange desert.</summary>
        private static void ApplyDesertPalette(Texture2D texture)
        {
            if (texture == null) return;
            try
            {
                var pixels = new Color[texture.Width * texture.Height];
                texture.GetData(pixels);
                var dark = new Color(119, 66, 35);
                var light = new Color(222, 145, 75);
                for (int i = 0; i < pixels.Length; i++)
                {
                    var color = pixels[i];
                    if (color.A == 0 || color.G <= color.R * 1.05f || color.G <= color.B * 1.08f) continue;
                    var amount = MathHelper.Clamp((color.R + color.G + color.B) / (3f * 190f), 0f, 1f);
                    var sand = Color.Lerp(dark, light, amount);
                    sand.A = color.A;
                    pixels[i] = sand;
                }
                texture.SetData(pixels);
            }
            catch (Exception) { }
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

        private Texture2D OutlineTex;

        /// <summary>A lot no family lives on, that a family can move into (not a community lot).</summary>
        private bool Vacant()
        {
            var hood = Content.Get().Neighborhood;
            if (hood.GetFamilyForHouse((short)HouseNumber) != null) return false;
            short zone = 0;
            if (hood.ZoningDictionary != null && hood.ZoningDictionary.TryGetValue((short)HouseNumber, out zone) && zone == 1) return false;
            return true;
        }

        /// <summary>
        /// The lot's outline, from its picture's edge (an empty lot's picture is its ground): empty lots would
        /// otherwise look the same hovered or not, and can't be told from the map around them.
        /// </summary>
        private Texture2D Outline()
        {
            if (OutlineTex != null || HouseTex == null) return OutlineTex;
            try
            {
                int w = HouseTex.Width, h = HouseTex.Height;
                var px = new Color[w * h];
                HouseTex.GetData(px);
                var r = Math.Max(2, (int)Math.Ceiling(HouseScale * 1.2f));
                var outPx = new Color[w * h];
                Func<int, int, bool> solid = (x, y) => x >= 0 && y >= 0 && x < w && y < h && px[y * w + x].A > 100;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        if (!solid(x, y)) continue;
                        bool edge = false;
                        for (int d = 1; d <= r && !edge; d++)
                            edge = !solid(x - d, y) || !solid(x + d, y) || !solid(x, y - d) || !solid(x, y + d);
                        outPx[y * w + x] = edge ? Color.White : Color.White * 0.18f;
                    }
                OutlineTex = new Texture2D(GameFacade.GraphicsDevice, w, h);
                OutlineTex.SetData(outPx);
            }
            catch (Exception) { }
            return OutlineTex;
        }

        public override void Draw(UISpriteBatch batch)
        {
            //empty lots a family can move into: outlined only while choosing a lot to move into (brighter when hovered)
            if (!GeneratedParcel && HouseTex != null && (UIScreen.Current as Screens.TS1GameScreen)?.MoveInFamily != null && Vacant())
            {
                var moveIn = true;
                {
                    var outline = Outline();
                    if (outline != null)
                    {
                        var pulse = 0.75f + 0.25f * (float)Math.Sin(DateTime.Now.TimeOfDay.TotalSeconds * 4);
                        var col = Hovered ? Color.White : Color.Lerp(Color.White, SimiOS.Client.UI.Model.UIStyle.Current.Accent, 0.5f) * pulse;
                        var yOffO = new Vector2(Offsets.XOff, -Offsets.BaseYOff) / HouseScale;
                        if (!HidePicture) DrawPicture(batch);
                        DrawLocalTexture(batch, outline, null, new Vector2(-Offsets.Width, -Offsets.Height) / HouseScale + yOffO, new Vector2(1f / HouseScale, 1f / HouseScale), col);
                        if (moveIn) Invalidate(); //(the pulse)
                        return;
                    }
                }
            }
            if (HidePicture) return;
            DrawPicture(batch);
        }

        private void DrawPicture(UISpriteBatch batch)
        {
            if (HouseTex == null) return; //(a house file without its map picture)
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
            OutlineTex?.Dispose();
        }
    }
}
