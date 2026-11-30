using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Common;
using FSO.Common.Rendering.Framework;
using FSO.Common.Rendering.Framework.Camera;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.Content;
using FSO.Content.TS1;
using FSO.LotView.Model;
using FSO.SimAntics;
using FSO.SimAntics.Engine.TSOTransaction;
using FSO.SimAntics.NetPlay;
using FSO.SimAntics.NetPlay.Drivers;
using FSO.SimAntics.NetPlay.Model;
using FSO.Vitaboy;
using Microsoft.Xna.Framework;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Panels.WorldUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SimiOS.Client.UI.Panels.LotControls
{
    public class UISelectSkinAlert : UIMobileDialog
    {
        public UISelectSkinPanel NPanel;
        /*
        public short SelectedNeighbour
        {
            get
            {
                return NPanel.SelectedNeighbour;
            }
        }*/

        public event Action<short> OnResult;
        /// <summary>The last rain gear choice opened (tests).</summary>
        public static UISelectSkinAlert LastGear;

        public UISelectSkinAlert(VMAvatar target, string type, VM vm) : base(true) //(a popup, over the lot)
        {
            var pet = type == "cat" || type == "dog";
            Caption = pet ? SimiOS.Client.Utils.Lang.T("Adopter un animal", "Adopt a Pet") : SimiOS.Client.Utils.Lang.T("Choisir une tenue", "Choose an Outfit");
            SetHeight(600);
            NPanel = new UISelectSkinPanel(target, type, vm);
            NPanel.Position = new Microsoft.Xna.Framework.Vector2((Width - 1030) / 2, 110);
            NPanel.OnResult += (res) => { OnResult?.Invoke(res); Close(); };
            Add(NPanel);
        }

        /// <summary>
        /// "The Sims: Seasons" rain gear (the clothing dialog with clothing type 6, raincoats, or 7, umbrellas): the
        /// Sim on the carousel in each raincoat, or in its clothes holding each umbrella. Answers the chosen code.
        /// </summary>
        public UISelectSkinAlert(VMAvatar target, VM vm, bool umbrellas) : base(true)
        {
            Caption = umbrellas ? SimiOS.Client.Utils.Lang.T("Choisir un parapluie", "Choose an Umbrella") : SimiOS.Client.Utils.Lang.T("Choisir un imperméable", "Choose a Raincoat");
            SetHeight(600);
            LastGear = this;
            NPanel = new UISelectSkinPanel(target, vm, umbrellas);
            NPanel.Position = new Microsoft.Xna.Framework.Vector2((Width - 1030) / 2, 110);
            NPanel.OnResult += (res) => { OnResult?.Invoke(res); Close(); };
            Add(NPanel);
        }

        /// <summary>
        /// Head choice (growing up, growing old): the Sims on the carousel wear "body" (or the
        /// template's own body) with each of the candidate heads.
        /// </summary>
        public UISelectSkinAlert(string caption, VM vm, uint baseGUID, string simCode, List<string> heads, List<string> headTex, Outfit body, string okCaption, string cancelCaption) : base(true)
        {
            Caption = caption;
            SetHeight(110 + UISelectSkinPanel.HEAD_SCENE_H + 140);
            NPanel = new UISelectSkinPanel(vm, baseGUID, simCode, heads, headTex, body, okCaption, cancelCaption);
            NPanel.Position = new Microsoft.Xna.Framework.Vector2((Width - 1030) / 2, 110);
            NPanel.OnResult += (res) => { OnResult?.Invoke(res); Close(); };
            Add(NPanel);
        }

        public override void GameResized()
        {
            base.GameResized();
            NPanel.Position = new Microsoft.Xna.Framework.Vector2((Width - 1030) / 2, 110);
        }
    }

    public class UISelectSkinPanel : UIContainer{
        public FSO.SimAntics.VM vm { get; set; }
        public BasicCamera Camera;

        public uint BaseGUID = 0x7FD96B54; //all of our templates should be of this kind.
        public string CurrentCode;
        public string CurrentSkin; //
        
        public VMAvatar[] BodyAvatars;
        public List<string> ActiveBodies;
        public List<string> ActiveHandgroupTex;
        public List<string> ActiveBodyTex;

        public float HeadPosition = -9f;
        public float BodyPosition = -9f;

        public float HeadSpeed = 0f;
        public float BodySpeed = 0f;
        public float XLast = -1f;

        public int HeadPositionLast = 0;
        public int BodyPositionLast = 0;
        public bool Pet;
        public bool HeadMode;
        public const int HEAD_SCENE_H = 400;
        /// <summary>The 3D view: one model at a time in the middle of the popup, with an arrow on each side.</summary>
        public const int SCENE_W = 460, SCENE_X = (1030 - SCENE_W) / 2;
        private int SceneH = 500;
        private float? StepTarget;
        private UIBigButton PrevButton, NextButton;
        private Outfit HeadModeBody;

        public _3DTargetScene Scene;
        public string CollectionType = "b";

        public event Action<short> OnResult;
        public UIBigButton OKButton;
        public UIBigButton CancelButton;

        public short ResultInd
        {
            get
            {
                var i = (int)DirectionUtils.PosMod(Math.Round(BodyPosition + 8), ActiveBodies.Count);
                return (short)i;
            }
        }

        public string ResultBody
        {
            get
            {
                var i = (int)DirectionUtils.PosMod(Math.Round(BodyPosition + 8), ActiveBodies.Count);
                return ActiveBodies[i] + ",BODY=" + ActiveBodyTex[i];
            }
        }

        public UISelectSkinPanel(VMAvatar target, string type, VM vm) {
            this.vm = vm;
            if (target != null)
            {
                BaseGUID = target.Object.OBJ.GUID;
                CollectionType = type;
                var bodyStrings = target.Object.Resource.Get<FSO.Files.Formats.IFF.Chunks.STR>(target.Object.OBJ.BodyStringID);
                type = bodyStrings.GetString(1).Substring(4);
                type = type.Substring(0, type.IndexOf('_'));

                CurrentSkin = bodyStrings.GetString(14);
            } else
            {
                Pet = true;
                if (type == "cat") BaseGUID = 0x7BEA0977;
                else if (type == "dog") BaseGUID = 0x4A70DF92;
            }
            InitScene();
            InitializeLot();
            PopulateSimType(type);
            AddButtons(GameFacade.Strings.GetString("142", "0"), GameFacade.Strings.GetString("142", "1"));
        }

        /// <summary>The codes answered for each choice (rain gear), instead of the choice's index.</summary>
        private List<short> ResultCodes;
        /// <summary>Umbrellas: the accessory each choice holds (the Sims wear their own clothes).</summary>
        private List<string> Accessories;
        private Dictionary<VMAvatar, FSO.Vitaboy.Appearance> ShownAccessory = new Dictionary<VMAvatar, FSO.Vitaboy.Appearance>();

        public UISelectSkinPanel(VMAvatar target, VM vm, bool umbrellas)
        {
            this.vm = vm;
            BaseGUID = target.Object.OBJ.GUID;
            var bodyStrings = target.Object.Resource.Get<FSO.Files.Formats.IFF.Chunks.STR>(target.Object.OBJ.BodyStringID);
            var simType = bodyStrings.GetString(1).Substring(4);
            simType = simType.Substring(0, simType.IndexOf('_')); //"mafit"
            CurrentSkin = bodyStrings.GetString(14).ToLowerInvariant();
            CurrentCode = simType;
            InitScene();
            InitializeLot();
            var male = target.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.Gender) == 0;
            var age = target.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.PersonsAge);
            var child = age < 18 && age != 0;
            ActiveBodies = new List<string>(); ActiveBodyTex = new List<string>(); ResultCodes = new List<short>();
            if (umbrellas)
            {
                //everyday clothes, each umbrella in the hand
                var daywear = target.DefaultSuits.Daywear?.OftData;
                Accessories = new List<string>();
                foreach (var u in FSO.SimAntics.Utils.VMSeasons.UmbrellaChoices())
                {
                    ActiveBodies.Add((daywear?.TS1AppearanceID ?? "").Replace(".apr", ""));
                    ActiveBodyTex.Add(daywear?.TS1TextureID ?? "");
                    Accessories.Add(u.accessory);
                    ResultCodes.Add(u.code);
                }
            }
            else
            {
                var code = child ? "uchd" : (male ? "m" : "f") + simType.Substring(2);
                foreach (var c in FSO.SimAntics.Utils.VMSeasons.RainwearChoices(male, child, code, CurrentSkin))
                {
                    ActiveBodies.Add(c.body); ActiveBodyTex.Add(c.tex); ResultCodes.Add(c.code);
                }
            }
            if (ActiveBodies.Count == 0) { ActiveBodies.Add(""); ActiveBodyTex.Add(""); ResultCodes.Add(-1); }
            ActiveHandgroupTex = ActiveBodies.Select(x => CurrentSkin).ToList();
            BodyPositionLast = 0;
            PopulateReal();
            AddButtons(GameFacade.Strings.GetString("142", "0"), GameFacade.Strings.GetString("142", "1"));
        }

        /// <summary>Picks a result as if a button had been pressed (test mode).</summary>
        public void Answer(short result) => OnResult?.Invoke(ResultCodes != null && result >= 0 && result < ResultCodes.Count ? ResultCodes[result] : result);

        public UISelectSkinPanel(VM vm, uint baseGUID, string simCode, List<string> heads, List<string> headTex, Outfit body, string okCaption, string cancelCaption)
        {
            this.vm = vm;
            HeadMode = true;
            BaseGUID = baseGUID;
            HeadModeBody = body;
            SceneH = HEAD_SCENE_H;
            InitScene();
            InitializeLot();
            CurrentCode = simCode;
            ActiveBodies = heads;
            ActiveBodyTex = headTex;
            ActiveHandgroupTex = heads.Select(x => "").ToList();
            BodyPositionLast = 0;
            PopulateReal();
            AddButtons(okCaption, cancelCaption);
        }

        private void InitScene()
        {
            Camera = new BasicCamera(GameFacade.GraphicsDevice, new Vector3(5, 1, 0), new Vector3(0, 0, 0), new Vector3(0, 1, 0));
            Camera.NearPlane = 0.001f;
            Scene = new _3DTargetScene(GameFacade.GraphicsDevice, Camera, new Point(SCENE_W, SceneH), (GlobalSettings.Default.AntiAlias > 0)?8:0);
            Scene.Initialize(GameFacade.Scenes);
        }

        private void AddButtons(string okCaption, string cancelCaption)
        {
            OKButton = new UIBigButton(true);
            OKButton.Caption = okCaption;
            var buttonY = HeadMode ? SceneH + 20 : 370;
            OKButton.Position = new Microsoft.Xna.Framework.Vector2((515 + 300)-137, buttonY);
            OKButton.OnButtonClick += (btn) => { OnResult?.Invoke(ResultCodes != null ? ResultCodes[ResultInd] : ResultInd); };
            OKButton.Width = 275;
            Add(OKButton);

            CancelButton = new UIBigButton(true);
            CancelButton.Caption = cancelCaption;
            CancelButton.Position = new Microsoft.Xna.Framework.Vector2((515 - 300) - 137, buttonY);
            CancelButton.OnButtonClick += (btn) => { OnResult?.Invoke(-1); };

            //an arrow on each side of the model, for heads, outfits and pets alike
            {
                PrevButton = new UIBigButton(false) { Caption = "<", Width = 100 };
                PrevButton.Position = new Microsoft.Xna.Framework.Vector2(SCENE_X - 130, SceneH / 2 - UIBigButton.HEIGHT / 2);
                PrevButton.OnButtonClick += (btn) => Step(-1);
                Add(PrevButton);
                NextButton = new UIBigButton(false) { Caption = ">", Width = 100 };
                NextButton.Position = new Microsoft.Xna.Framework.Vector2(SCENE_X + SCENE_W + 30, SceneH / 2 - UIBigButton.HEIGHT / 2);
                NextButton.OnButtonClick += (btn) => Step(1);
                Add(NextButton);
            }
            CancelButton.Width = 275;
            Add(CancelButton);
        }

        public override void PreDraw(UISpriteBatch batch)
        {
            base.PreDraw(batch);
            if (HeadMode)
            {
                //closer, on the faces
                Camera.Position = new Vector3(7f, 2.2f, 0);
                Camera.Target = new Vector3(4f, 1.75f, 0);
            }
            else
            {
                Camera.Position = new Vector3(10f, 4f, 0);
                Camera.Target = new Vector3(4f, Pet ? 0f : 0.8f, 0);
            }
            GameFacade.GraphicsDevice.RasterizerState = Microsoft.Xna.Framework.Graphics.RasterizerState.CullCounterClockwise;
            Scene.Draw(GameFacade.GraphicsDevice);
            GameFacade.GraphicsDevice.RasterizerState = Microsoft.Xna.Framework.Graphics.RasterizerState.CullNone;
        }

        public override void Draw(UISpriteBatch batch)
        {
            //the Sims first, so the buttons stay on top of them
            DrawLocalTexture(batch, Scene.Target, new Vector2(SCENE_X, 0));
            base.Draw(batch);
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            UpdateCarousel(state);


            for (int i = 0; i < 18; i++)
            {
                var relPos = BodyPosition + i - 9;
                relPos = (float)DirectionUtils.PosMod(relPos, 18);
                //only the model in the middle shows: the others shrink away as they leave it
                var fromMiddle = Math.Min(relPos, 18 - relPos); //(the one facing the camera is at 0 on the ring)
                if (relPos > 9) relPos += 6;
                var angle = (relPos / 24) * (Math.PI * 2);
                
                var pos = new Vector3(0 + 4.5f * (float)Math.Cos(angle), 0, 0 + 4.5f * (float)Math.Sin(angle));
                BodyAvatars[i].Avatar.RotationY = -(float)angle + (float)Math.PI / 2;
                var ang2 = (float)Math.Abs(DirectionUtils.PosMod(angle + Math.PI, Math.PI*2) - Math.PI);
                //if (ang2 > Math.PI * 2) ang2 = 255;
                var ava = BodyAvatars[i].Avatar;
                ava.AmbientLight = Vector4.One * Math.Max(0, Math.Min(1, 2-ang2));
                if (i != DirectionUtils.PosMod(-Math.Round(BodyPosition + 9), 18)) ava.AmbientLight *= 0.5f;
                else ava.AmbientLight *= 1.1f;
                ava.Position = pos;
                ava.Scale = Vector3.One * (Pet ? 1 : 1 / 2f) * MathHelper.Clamp(1.15f - fromMiddle, 0, 1);
            }
            //umbrellas held up: the carousel's Sims are out of the world, so nothing else poses them with the carry overlay
            if (Accessories != null)
            {
                foreach (var body in BodyAvatars)
                {
                    var carry = body.CarryAnimationState;
                    if (carry?.Anim == null) continue;
                    FSO.Vitaboy.Animator.RenderFrame(body.Avatar, carry.Anim, 0, 0f, 1f);
                    body.Avatar.ReloadSkeleton();
                }
            }
        }

        private void PopulateSimType(string simtype) // cat / dog / (ma/fa/mc/fc/uc) + (fit/fat/skn/chd)
        {
            CurrentCode = simtype;
            var col = Content.Get().BCFGlobal.CollectionsByName[CollectionType];
            var bodies = col.ClothesByAvatarType[simtype];

            var tex = (TS1AvatarTextureProvider)Content.Get().AvatarTextures;
            var texnames = tex.GetAllNames();
            // one choice per texture, as in Create-a-Sim (new lists: the collection itself must not be edited)
            var texList = texnames.Select(RemoveExt).Distinct().OrderBy(y => y, StringComparer.Ordinal).ToList();
            ActiveBodies = new List<string>();
            ActiveBodyTex = new List<string>();
            foreach (var b in bodies)
            {
                var id = ExtractID(b, CurrentSkin);
                foreach (var t in texList.Where(y => y.StartsWith(id))) { ActiveBodies.Add(b); ActiveBodyTex.Add(t); }
            }
            ActiveHandgroupTex = ActiveBodies.Select(x => (RemoveExt(texnames.FirstOrDefault(y => y == "huao" + FindHG(x))) ?? "huao" + CurrentSkin).Substring(4)).ToList();

            for (int i = 0; i < ActiveBodies.Count; i++)
            {
                if (ActiveBodyTex[i] == null)
                {
                    ActiveBodyTex.RemoveAt(i);
                    ActiveHandgroupTex.RemoveAt(i);
                    ActiveBodies.RemoveAt(i--);
                }
            }
            
            BodyPositionLast = 0;
            PopulateReal();
        }

        private string FindHG(string item)
        {
            var ind = item.IndexOf('_');
            if (ind != -1) item = item.Substring(ind);
            return item;
        }

        private string RemoveExt(string item)
        {
            if (item == null) return null;
            var ind = item.LastIndexOf('.');
            if (ind != -1) return item.Substring(0, ind);
            return item;
        }

        private string ExtractID(string item, string skncol)
        {
            var ind = item.IndexOf('_');
            if (ind != -1) item = item.Substring(0, ind);
            return item + skncol;
        }

        private string InsertSkinColor(string name, string skncol)
        {
            var ind = name.IndexOf('_');
            if (ind != -1) name = name.Insert(ind, skncol);
            return name;
        }

        /// <summary>Turns the carousel by one Sim.</summary>
        public void Step(int dir)
        {
            StepTarget = (float)Math.Round(StepTarget ?? BodyPosition) + dir; //">" brings the Sim on the right to the middle
        }

        private void UpdateCarousel(UpdateState state)
        {
            var frac = 60f / FSOEnvironment.RefreshRate;
            var minSpeed = (Math.PI / 240f) * frac;
            var mult = (float)Math.Pow(0.95, frac);

            var moving = 0;

            if (state.MouseState.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed)
            {
                var pos = GlobalPoint(state.MouseState.Position.ToVector2());
                if (XLast == -1)
                {
                    if (pos.Y > -100)
                        XLast = state.MouseState.X;
                }
                else
                {
                    var onArrow = pos.X < SCENE_X || pos.X > SCENE_X + SCENE_W; //(dragging turns the carousel only over the model)
                    if (pos.Y > 0 && pos.Y < (HeadMode ? SceneH : 375) && !onArrow)
                    {
                        BodySpeed = ((XLast - state.MouseState.X) / 200f) * frac;
                        if (BodySpeed != 0) StepTarget = null;
                        moving = 1;
                    }
                    XLast = state.MouseState.X;
                }
            }
            else
            {
                XLast = -1;
            }

            BodySpeed = BodySpeed * mult;
            if (StepTarget != null)
            {
                //glide to the next Sim
                var diff = StepTarget.Value - BodyPosition;
                if (Math.Abs(diff) < 0.01f) { BodyPosition = StepTarget.Value; BodySpeed = 0; StepTarget = null; }
                else BodySpeed = diff * 0.2f * frac;
                moving = 1;
            }
            if (Math.Abs(BodySpeed) < minSpeed && moving != 1)
            {
                var targInt = (int)Math.Round(BodyPosition);
                BodySpeed = (float)Math.Max(-minSpeed, Math.Min(minSpeed, targInt - BodyPosition));
            }

            HeadSpeed = HeadSpeed * mult;
            if (Math.Abs(HeadSpeed) < minSpeed && moving != 2)
            {
                var targInt = (int)Math.Round(HeadPosition);
                HeadSpeed = (float)Math.Max(-minSpeed, Math.Min(minSpeed, targInt - HeadPosition));
            }

            HeadPosition += HeadSpeed;
            BodyPosition += BodySpeed;

            var room = 0;// vm.Context.GetRoomAt(LotTilePos.FromBigTile(28, 21, 1));
            foreach (var body in BodyAvatars) body.SetRoom(65534);

            var curbody = (int)BodyPosition;
            if (curbody != BodyPositionLast)
            {
                FSO.HIT.HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.Click);
                int replacePos = (int)DirectionUtils.PosMod((-BodyPositionLast), 18);
                int increment = 1;
                if (curbody < BodyPositionLast) //start adding after last position's compliment position    
                {
                    increment = -1;
                    replacePos = (int)DirectionUtils.PosMod((-BodyPositionLast), 18);
                }
                var total = Math.Abs(curbody - BodyPositionLast);
                for (int i = 0; i < total; i++)
                {
                    if (increment == -1)
                    {
                        SetBody(BodyAvatars[replacePos], BodyPositionLast - 1);
                    }
                    else
                    {
                        SetBody(BodyAvatars[replacePos], BodyPositionLast + 17);
                    }
                    BodyPositionLast += increment;
                    replacePos = ((replacePos - increment) + 18) % 18;

                }
                BodyPositionLast = curbody;
            }
        }

        private void SetBody(VMAvatar body, int i)
        {
            i = (int)DirectionUtils.PosMod(i, ActiveBodies.Count);
            if (HeadMode)
            {
                if (HeadModeBody != null) body.BodyOutfit = new FSO.SimAntics.Model.VMOutfitReference(HeadModeBody);
                body.HeadOutfit = new FSO.SimAntics.Model.VMOutfitReference(new Outfit() { TS1AppearanceID = ActiveBodies[i] + ".apr", TS1TextureID = ActiveBodyTex[i] });
                return;
            }
            var oft = new Outfit() { TS1AppearanceID = ActiveBodies[i] + ".apr", TS1TextureID = ActiveBodyTex[i] };
            
            if (!Pet)
            {
                var code = CurrentCode[0];
                if (CurrentCode[1] != 'a') code = 'u';
                var hg = ActiveHandgroupTex[i];
                oft.LiteralHandgroup = new HandGroup()
                {
                    TS1HandSet = true,
                    LightSkin = new HandSet()
                    {
                        LeftHand = new Hand()
                        {
                            Idle = new Gesture() { Name = "h" + code + "lo.apr", TexName = "huao" + hg },
                            Pointing = new Gesture() { Name = "h" + code + "lp.apr", TexName = "huap" + hg },
                            Fist = new Gesture() { Name = "h" + code + "lc.apr", TexName = "huac" + hg }
                        },
                        RightHand = new Hand()
                        {
                            Idle = new Gesture() { Name = "h" + code + "ro.apr", TexName = "huao" + hg },
                            Pointing = new Gesture() { Name = "h" + code + "rp.apr", TexName = "huap" + hg },
                            Fist = new Gesture() { Name = "h" + code + "rc.apr", TexName = "huac" + hg }
                        }
                    }
                };
            }

            body.BodyOutfit = new FSO.SimAntics.Model.VMOutfitReference(oft);
            if (Accessories != null)
            {
                if (ShownAccessory.TryGetValue(body, out var old) && old != null) body.Avatar.RemoveAccessory(old);
                var apr = Content.Get().AvatarAppearances.Get(Accessories[i] + ".apr");
                ShownAccessory[body] = apr;
                if (apr != null) body.Avatar.AddAccessory(apr);
                //held up over the head: TS1's right-arm carry overlay, as the umbrellas are carried in the rain
                if (body.CarryAnimationState == null)
                {
                    var child = CurrentCode != null && CurrentCode.Length > 1 && CurrentCode[1] == 'c';
                    var carry = Content.Get().AvatarAnimations.Get((child ? "c2o" : "a2o") + "-rarm-carry-loop.anim");
                    if (carry != null) body.CarryAnimationState = new FSO.SimAntics.Model.VMAnimationState(carry, false);
                }
            }
        }

        private void PopulateReal()
        {
            int i = 0;
            foreach (var body in BodyAvatars)
            {
                SetBody(body, 17 - i);
                i++;
            }
        }

        #region Lot Content Stuff
        public void CleanupLastWorld()
        {
            if (vm == null) return;

            foreach (var body in BodyAvatars)
            {
                body.Delete(true, vm.Context);
            }
        }

        public void InitializeLot()
        {
            BodyAvatars = new VMAvatar[18];
            for (int i = 0; i < 18; i++)
            {
                BodyAvatars[i] = (VMAvatar)vm.Context.CreateObjectInstance(BaseGUID, LotTilePos.OUT_OF_WORLD, Direction.NORTH, true).BaseObject;
                BodyAvatars[i].SetValue(FSO.SimAntics.Model.VMStackObjectVariable.Hidden, 1);
                Scene.Add(BodyAvatars[i].Avatar);
            }
        }
        #endregion
    }
}
