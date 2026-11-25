using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Common;
using FSO.Common.Utils;
using FSO.SimAntics;
using FSO.SimAntics.Engine.TSOTransaction;
using FSO.SimAntics.NetPlay;
using FSO.SimAntics.NetPlay.Drivers;
using FSO.SimAntics.NetPlay.Model;
using SimiOS.Client.UI.Panels.WorldUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Rendering.Framework.Camera;
using Microsoft.Xna.Framework;
using FSO.LotView.RC;
using FSO.LotView.Utils;
using FSO.LotView.Model;
using FSO.Content;
using FSO.Vitaboy;
using FSO.Content.TS1;
using SimiOS.Client.UI.Panels.CAS;
using SimiOS.Client.UI.Controls;
using FSO.SimAntics.Model;
using FSO.Files.Formats.IFF.Chunks;
using SimiOS.Client.UI.Panels;
using FSO.Client.UI.Controls;
using SimiOS.Client.Utils;
using FSO.SimAntics.Utils;
using FSO.SimAntics.Model.TS1Platform;
using FSO.LotView;

namespace SimiOS.Client.UI.Screens
{
    public class TS1CASScreen : UIScreen
    {
        private FSO.LotView.World World;
        public FSO.SimAntics.VM vm { get; set; }
        public VMNetDriver Driver;
        public BasicCamera Cam;
        public bool Initialized;
        public VMAvatar[] HeadAvatars;
        public VMAvatar[] BodyAvatars;
        public List<string> ActiveHeads;
        public List<string> ActiveBodies;
        public List<string> ActiveHeadTex;
        public List<string> ActiveHandgroupTex;
        public List<string> ActiveBodyTex;

        public static int NeighTypeFrom = 4;
        private bool Dead;

        private float _FamilySimInterp = -2;
        public float FamilySimInterp
        {
            set
            {
                CameraInterp(value);
                CASPanel.Position = new Vector2(ScreenWidth - 560 + 640 * Math.Max(0, 1 - value), (ScreenHeight - 282) / 2 - 40);
                if (Preview != null) Preview.Fade = (float)Math.Max(0, 1 - Math.Abs(value - Math.Round(value)) * 2);
                FamilyPanel.ShowI = 1-Math.Abs(value);
                FamiliesPanel.TitleI = 1 - Math.Abs(value+1);

                _FamilySimInterp = value;
            }
            get
            {
                return _FamilySimInterp;
            }
        }

        public float HeadPosition = -9f;
        public float BodyPosition = -9f;

        public float HeadSpeed = 0f;
        public float BodySpeed = 0f;
        public float XLast = -1f;

        public int HeadPositionLast = 0;
        public int BodyPositionLast = 0;

        public string CurrentCode = "ma";
        public string CurrentSkin = "lgt";
        private bool CurrentChild;

        private int? MoveInFamily;
        private FAMI EditingFamily;

        private UICASMode Mode = UICASMode.FamilyEdit;

        public List<CASFamilyMember> WIPFamily = new List<CASFamilyMember>();
        public List<VMAvatar> RepresentFamily = new List<VMAvatar>();

        public UISimCASPanel CASPanel;
        //SimiOS: the stage (no more house) and the Sim being made, big, in the middle
        public UICASBackground Stage;
        public UICASPreview Preview;
        public VMAvatar PreviewSim;
        private UICASArrows HeadArrows, BodyArrows;
        private string PreviewKey;
        private UICASMode PreviewMode = (UICASMode)(-2);
        private int PreviewFamilyCount = -1;
        public UIFamilyCASPanel FamilyPanel;
        public UIFamiliesCASPanel FamiliesPanel;
        public UITwoStateButton BackButton;
        public UITwoStateButton AcceptButton;

        public Vector3[] ModePositions = new Vector3[]
        {
            new Vector3(177.3843f, 150.92333f, 3.25105f),
            new Vector3(157.3843f, 28.92333f, 23.25105f),
            new Vector3(119.5611f, 6.122346f, 104.0364f),
            new Vector3(114.0793f, 10f, 64.67827f)
        };

        public Vector3[] ModeTargets = new Vector3[]
        {
            new Vector3(177.3843f-7f, 130.92333f, 3.25105f+5f),
            new Vector3(150.3057f, 26.01005f, 29.6858f),
            new Vector3(111.7678f, 3.936443f, 98.164f),
            new Vector3(104.5736f, 6.896059f, 64.59684f)
        };

        public Vector3[] Mode2D = new Vector3[]
        {
            new Vector3(104, 0, 57),
            new Vector3(104, 0, 57),
            new Vector3(103.5611f, 0, 92.0364f),
            new Vector3(84.0793f+6, 0, 64f-6)
        };

        public Vector3[] SinTransitions = new Vector3[]
        {
            new Vector3(0, 0, 0),
            new Vector3(12f, 0, 0),
            new Vector3(-6f, 0, 0),
            new Vector3()
        };

        public void CameraInterp(float value)
        {
            if (value < -2) value = -2;
            var prev = (int)(value + 2);
            var next = (int)(Math.Ceiling(value) + 2);
            if (next > 3) next = 3;

            if (Cam == null)
            {
                //2d
                var pos1 = Mode2D[prev];
                var pos2 = Mode2D[next];

                if (World != null) World.State.PreciseZoom = 1 + Math.Min(0, value * 0.5f);
                value = (float)DirectionUtils.PosMod(value, 1.0);
                var campos = Vector3.Lerp(pos1, pos2, value);
                campos += (float)Math.Sin(value * Math.PI) * SinTransitions[prev];



                if (World != null)
                    World.State.CenterTile = new Vector2(campos.X, campos.Z) / 3f;
            }
            else
            {

                var pos1 = ModePositions[prev];
                var pos2 = ModePositions[next];
                var targ1 = ModeTargets[prev] - pos1;
                var targ2 = ModeTargets[next] - pos2;

                value = (float)DirectionUtils.PosMod(value, 1.0);
                var camvec = Vector3.Lerp(targ1, targ2, value);
                var campos = Vector3.Lerp(pos1, pos2, value);

                campos += (float)Math.Sin(value * Math.PI) * SinTransitions[prev];

                Cam.Position = campos;
                Cam.Target = campos + camvec;
            }
        }

        private string MissingFallback(string x, IEnumerable<string> texnames)
        {
            return null; //no texture for this skin: the outfit is left out (it showed as a grey checkerboard)
        }

        private void PopulateSimType(string simtype)
        {
            CurrentCode = simtype;
            var heads = Content.Get().BCFGlobal.CollectionsByName["c"].ClothesByAvatarType[simtype];
            if (simtype[1] == 'c') simtype += "chd";
            var bodies = Content.Get().BCFGlobal.CollectionsByName["b"].GeneralAvatarType(simtype);

            var tex = (TS1AvatarTextureProvider)Content.Get().AvatarTextures;
            var texnames = tex.GetAllNames();
            // every texture of a head or body is its own choice (TS1 and TSO put several textures on one
            // mesh: c001falgt_alt, c001falgt_marian...). Only the first one used to be shown.
            var texList = texnames.Select(RemoveExt).Distinct().OrderBy(y => y, StringComparer.Ordinal).ToList();
            ActiveHeads = new List<string>(); ActiveHeadTex = new List<string>();
            foreach (var h in heads)
            {
                var id = ExtractID(h, CurrentSkin);
                foreach (var t in texList.Where(y => y.StartsWith(id))) { ActiveHeads.Add(h); ActiveHeadTex.Add(t); }
            }
            ActiveBodies = new List<string>(); ActiveBodyTex = new List<string>();
            foreach (var b in bodies)
            {
                var id = ExtractID(b, CurrentSkin);
                var found = texList.Where(y => y.StartsWith(id)).ToList();
                if (found.Count == 0)
                {
                    var any = texList.FirstOrDefault(y => y.StartsWith(ExtractID(b, ""))) ?? MissingFallback(b, texnames);
                    if (any != null) found.Add(any);
                }
                foreach (var t in found) { ActiveBodies.Add(b); ActiveBodyTex.Add(t); }
            }
            ActiveHandgroupTex = ActiveBodyTex.Select(x => x == null ? CurrentSkin : (RemoveExt(texnames.FirstOrDefault(y => RemoveExt(y) == "huao"+FindHG(x))) ?? "huao"+ CurrentSkin).Substring(4)).ToList();

            for (int i=0; i<ActiveHeads.Count; i++)
            {
                if (ActiveHeadTex[i] == null)
                {
                    ActiveHeadTex.RemoveAt(i);
                    ActiveHeads.RemoveAt(i--);
                }
            }

            for (int i = 0; i < ActiveBodies.Count; i++)
            {
                if (ActiveBodyTex[i] == null)
                {
                    ActiveBodyTex.RemoveAt(i);
                    ActiveHandgroupTex.RemoveAt(i);
                    ActiveBodies.RemoveAt(i--);
                }
            }

            HeadPositionLast = 0;
            BodyPositionLast = 0;
            PopulateReal();
        }

        /// <summary>Test mode: what Create-a-Sim finds for each kind of Sim and skin, and samples of names.</summary>
        public string AssetReport()
        {
            var sb = new StringBuilder();
            var tex = (TS1AvatarTextureProvider)Content.Get().AvatarTextures;
            var texnames = tex.GetAllNames().ToList();
            var cols = Content.Get().BCFGlobal.CollectionsByName;
            sb.AppendLine("head types: " + string.Join(",", cols["c"].ClothesByAvatarType.Select(x => x.Key + "=" + x.Value.Count)));
            sb.AppendLine("body types: " + string.Join(",", cols["b"].ClothesByAvatarType.Select(x => x.Key + "=" + x.Value.Count)));
            foreach (var code in new[] { "mc", "fc", "uc" })
            {
                if (cols["c"].ClothesByAvatarType.TryGetValue(code, out var hl)) sb.AppendLine(code + " heads: " + string.Join(" ", hl.Take(30)));
                var bl = cols["b"].GeneralAvatarType(code + "chd");
                sb.AppendLine(code + "chd bodies: " + string.Join(" ", bl.Take(30)));
            }
            foreach (var code in new[] { "mc", "fc" })
            {
                foreach (var h in cols["c"].ClothesByAvatarType[code]) { var id = h.Substring(0, h.IndexOf('_')); sb.AppendLine("  " + h + " -> " + string.Join(" ", texnames.Where(n => n.StartsWith(id)))); }
                foreach (var b in cols["b"].GeneralAvatarType(code + "chd")) { var id = b.Substring(0, b.IndexOf('_')); sb.AppendLine("  " + b + " -> " + string.Join(" ", texnames.Where(n => n.StartsWith(id)))); }
            }
            sb.AppendLine("child tex: " + string.Join(" ", texnames.Where(x => x.Length > 5 && (x.Substring(4).StartsWith("mc") || x.Substring(4).StartsWith("fc") || x.Substring(4).StartsWith("uc"))).Take(80)));
            return sb.ToString();
        }

        /// <summary>Position of a mesh + texture choice (a mesh now appears once per texture).</summary>
        private static int PairIndex(List<string> meshes, List<string> texes, string mesh, string tex)
        {
            for (int i = 0; i < meshes.Count; i++)
                if (meshes[i] == mesh && string.Equals(texes[i], tex, StringComparison.OrdinalIgnoreCase)) return i;
            return meshes.IndexOf(mesh);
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

        private void UpdateCarousel(UpdateState state)
        {
            var frac = 60f / FSOEnvironment.RefreshRate;
            var minSpeed = (Math.PI / 240f) * frac;
            var mult = (float)Math.Pow(0.95, frac);

            var moving = 0;

            if (state.MouseStates.Count(x => x.MouseState.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed) > 0)
            {
                if (XLast == -1)
                {
                    if (state.MouseState.Y > 282)
                        XLast = state.MouseState.X;
                }
                else
                {
                    if (state.MouseState.Y / (float)UIScreen.Current.ScreenHeight > 0.625f)
                    {
                        BodySpeed = ((XLast - state.MouseState.X) / 200f) * frac;
                        moving = 1;
                    }
                    else
                    {
                        HeadSpeed = ((XLast - state.MouseState.X) / 200f) * frac;
                        moving = 2;
                    }
                    XLast = state.MouseState.X;
                }
            }
            else
            {
                XLast = -1;
            }

            BodySpeed = BodySpeed * mult;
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

            var room = vm.Context.GetRoomAt(LotTilePos.FromBigTile(28, 21, 1));
            foreach (var body in BodyAvatars) body.SetRoom(room);
            foreach (var head in HeadAvatars) head.SetRoom(65534);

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
                for (int i=0; i<total; i++)
                {
                    if (increment == -1)
                    {
                        SetBody(BodyAvatars[replacePos], BodyPositionLast-1);
                    } else
                    {
                        SetBody(BodyAvatars[replacePos], BodyPositionLast + 17);
                    }
                    BodyPositionLast += increment;
                    replacePos = ((replacePos - increment) + 18) % 18;

                }
                BodyPositionLast = curbody;
            }

            var curhead = (int)HeadPosition;
            if (curhead != HeadPositionLast)
            {
                FSO.HIT.HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.Click);
                int replacePos = (int)DirectionUtils.PosMod(-HeadPositionLast, 18);
                int increment = 1;
                if (curhead < HeadPositionLast) //start adding after last position's compliment position    
                {
                    increment = -1;
                    replacePos = (int)DirectionUtils.PosMod((-HeadPositionLast), 18);
                }
                var total = Math.Abs(curhead - HeadPositionLast);
                for (int i = 0; i < total; i++)
                {
                    if (increment == -1)
                    {
                        SetHead(HeadAvatars[replacePos], HeadPositionLast - 1);
                    }
                    else
                    {
                        SetHead(HeadAvatars[replacePos], HeadPositionLast + 17);
                    }
                    HeadPositionLast += increment;
                    replacePos = ((replacePos - increment) + 18) % 18;

                }
                HeadPositionLast = curhead;
            }
        }

        private void SetBody(VMAvatar body, int i)
        {
            i = (int)DirectionUtils.PosMod(i, ActiveBodies.Count);
            var code = CurrentCode[0];
            if (CurrentCode[1] != 'a') code = 'u';
            var oft = new Outfit() { TS1AppearanceID = ActiveBodies[i] + ".apr", TS1TextureID = ActiveBodyTex[i] };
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

            body.BodyOutfit = new FSO.SimAntics.Model.VMOutfitReference(oft);
        }

        private void SetHead(VMAvatar head, int i)
        {
            i = (int)DirectionUtils.PosMod(i, ActiveHeads.Count);
            head.HeadOutfit = new FSO.SimAntics.Model.VMOutfitReference(new Outfit() { TS1AppearanceID = ActiveHeads[i] + ".apr", TS1TextureID = ActiveHeadTex[i] });
        }

        private void PopulateReal()
        {
            var child = CurrentCode[1] == 'c';
            //var animSource = HeadAvatars[0].Avatar.Skeleton;

            int i = 0;
            foreach (var head in HeadAvatars)
            {
                SetHead(head, 17-i);
                //head.Avatar.Skeleton = animSource;
                if (child != CurrentChild)
                {
                    head.Avatar.Skeleton = Content.Get().AvatarSkeletons.Get(child ? "child.skel" : "adult.skel");
                    head.Avatar.ReloadSkeleton();
                }
                i++;
            }
            i = 0;
            foreach (var body in BodyAvatars)
            {
                SetBody(body, 17-i);
                //body.Avatar.Skeleton = animSource;
                if (child != CurrentChild)
                {
                    body.Avatar.Skeleton = Content.Get().AvatarSkeletons.Get(child ? "child.skel" : "adult.skel");
                    body.Avatar.ReloadSkeleton();
                }
                i++;
            }
            CurrentChild = child;
        }

        public TS1CASScreen()
        {
            var ui = Content.Get().CustomUI;
            var gd = GameFacade.GraphicsDevice;

            Stage = new UICASBackground();
            Add(Stage);
            Preview = new UICASPreview(new Vector2(600, 800));
            Add(Preview);
            HeadArrows = new UICASArrows(Lang.T("Tête", "Head"), (d) => StepPart(true, d));
            Add(HeadArrows);
            BodyArrows = new UICASArrows(Lang.T("Tenue", "Outfit"), (d) => StepPart(false, d));
            Add(BodyArrows);

            CASPanel = new UISimCASPanel();
            CASPanel.OnCollectionChange += CASPanel_OnCollectionChange;
            CASPanel.Position = new Vector2(0, -400);
            CASPanel.OnRandom += CASPanel_OnRandom;
            Add(CASPanel);

            FamilyPanel = new UIFamilyCASPanel(RepresentFamily);
            FamilyPanel.ModifySim = ModifySim;
            Add(FamilyPanel);

            FamiliesPanel = new UIFamiliesCASPanel();
            FamiliesPanel.OnNewFamily += () => { SetMode(UICASMode.FamilyEdit); };
            FamiliesPanel.OnDeleteFamily += DeleteFamily;
            FamiliesPanel.OnExtractFamily += ExtractFamily;
            FamiliesPanel.OnEditFamily += EditFamily;
            FamiliesPanel.OnImportFamily += ImportFamily;
            Add(FamiliesPanel);

            BackButton = new UIThemedIconButton(ui.Get("btn_back.png").Get(gd));
            BackButton.Position = new Vector2(25, ScreenHeight - 140);
            Add(BackButton);

            AcceptButton = new UIThemedIconButton(ui.Get("btn_accept.png").Get(gd), true);
            AcceptButton.Position = new Vector2(ScreenWidth-140, ScreenHeight - 140);
            Add(AcceptButton);

            BackButton.OnButtonClick += GoBack;
            AcceptButton.OnButtonClick += Accept;
            LayoutStage();
        }

        /// <summary>The Sim (or the family) on the left, the editor on the right.</summary>
        private void LayoutStage()
        {
            float w = ScreenWidth, h = ScreenHeight;
            bool familyList = Mode == UICASMode.FamilySelect;
            if (BackButton is UIThemedIconButton back) back.Circular = familyList;
            if (AcceptButton is UIThemedIconButton accept) accept.Circular = familyList;
            BackButton.ScaleX = BackButton.ScaleY = familyList ? 0.8f : 1f;
            AcceptButton.ScaleX = AcceptButton.ScaleY = familyList ? 0.8f : 1f;
            BackButton.Position = familyList ? new Vector2(w / 2 - 311, h - 118) : new Vector2(25, h - 140);
            AcceptButton.Position = familyList ? new Vector2(w / 2 + 219, h - 118) : new Vector2(w - 140, h - 140);
            var single = Mode == UICASMode.SimEdit;
            var size = single ? new Vector2(Math.Min(w * 0.5f, 760), h * 0.86f) : new Vector2(w * 0.9f, h * 0.62f);
            if (Preview.Size != size) Preview.SetSize(size);
            Preview.Position = single ? new Vector2(Math.Max(20, (w - 560 - size.X) / 2), h * 0.05f) : new Vector2((w - size.X) / 2, h * 0.17f);
            Stage.StageCenter = Preview.Position + new Vector2(size.X / 2, size.Y * 0.885f);
            Stage.ShowStage = Mode != UICASMode.FamilySelect;
            Stage.StageWidth = single ? size.X * 0.8f : size.X * 0.7f;
            HeadArrows.Visible = BodyArrows.Visible = single;
            HeadArrows.Layout(Preview.Position.X, size.X, Preview.Position.Y + size.Y * 0.16f);
            BodyArrows.Layout(Preview.Position.X, size.X, Preview.Position.Y + size.Y * 0.55f);
        }

        /// <summary>The previous or next head or outfit.</summary>
        private void StepPart(bool head, int dir)
        {
            FSO.HIT.HITVM.Get().PlaySoundEvent(FSO.Client.UI.Model.UISounds.Click);
            if (head) HeadPosition = (float)Math.Round(HeadPosition) + dir;
            else BodyPosition = (float)Math.Round(BodyPosition) + dir;
        }

        /// <summary>The Sim shown: the chosen head and outfit, the family in a row, or nobody.</summary>
        private void UpdatePreview()
        {
            if (PreviewSim == null) return;
            if (Mode != PreviewMode || (Mode == UICASMode.FamilyEdit && RepresentFamily.Count != PreviewFamilyCount))
            {
                PreviewMode = Mode;
                PreviewFamilyCount = RepresentFamily.Count;
                Preview.Single = Mode == UICASMode.SimEdit;
                if (Mode == UICASMode.SimEdit) Preview.SetAvatars(new[] { PreviewSim });
                else if (Mode == UICASMode.FamilyEdit) Preview.SetAvatars(RepresentFamily);
                else Preview.SetAvatars(new VMAvatar[0]);
                LayoutStage();
            }
            if (Mode != UICASMode.SimEdit || ActiveHeads == null || ActiveHeads.Count == 0 || ActiveBodies.Count == 0) return;
            var h = (int)Math.Round(HeadPosition + 8);
            var b = (int)Math.Round(BodyPosition + 8);
            var key = CurrentCode + CurrentSkin + h + "/" + b;
            if (key == PreviewKey) return;
            var child = CurrentCode[1] == 'c';
            if (PreviewKey == null || (PreviewKey[1] == 'c') != child)
            {
                PreviewSim.Avatar.Skeleton = Content.Get().AvatarSkeletons.Get(child ? "child.skel" : "adult.skel").Clone();
                PreviewSim.Avatar.BaseSkeleton = PreviewSim.Avatar.Skeleton.Clone();
                PreviewSim.Avatar.ReloadSkeleton();
            }
            PreviewKey = key;
            SetHead(PreviewSim, h);
            SetBody(PreviewSim, b);
        }

        private int EditIndex = -1;

        public void ModifySim(bool delete, int index)
        {
            if (index == -1)
            {
                PrepareEdit(index);
                SetMode(UICASMode.SimEdit);
            } else
            {
                if (delete)
                {
                    var fam = RepresentFamily[index];
                    fam.Delete(true, vm.Context);
                    RepresentFamily.RemoveAt(index);
                    WIPFamily.RemoveAt(index);

                    foreach (var fam2 in RepresentFamily)
                    {
                        fam2.SetPosition(LotTilePos.OUT_OF_WORLD, Direction.NORTH, vm.Context);
                    }
                    for (int i=0; i<RepresentFamily.Count; i++)
                    {
                        SetFamilyMember(i);
                    }
                    FamilyPanel.Reset();
                } else
                {
                    //prepare sim edit mode with old sim's parameters
                    PrepareEdit(index);
                    SetMode(UICASMode.SimEdit);
                }
            }
        }

        private void PrepareEdit(int i)
        {
            EditIndex = i;
            if (i > -1)
            {
                var sim = WIPFamily[i];

                //load this family member's traits into the editor
                CASPanel.FirstNameTextBox.CurrentText = sim.Name;
                CASPanel.BioEdit.CurrentText = sim.Bio;
                switch (sim.Gender)
                {
                    case 0: CurrentCode = "ma"; break;
                    case 1: CurrentCode = "fa"; break;
                    case 2: CurrentCode = "mc"; break;
                    case 3: CurrentCode = "fc"; break;
                }
                for (int j = 0; j < 5; j++)
                {
                    CASPanel.Personalities[j].Points = sim.Personality[j] / 100;
                }
                CurrentSkin = sim.SkinColor;

                PopulateSimType(CurrentCode);

                //find index for the sims body and head

                BodyPosition = PairIndex(ActiveBodies, ActiveBodyTex, sim.Body, sim.BodyTex) - 8;
                HeadPosition = PairIndex(ActiveHeads, ActiveHeadTex, sim.Head, sim.HeadTex) - 8;
            } else
            {
                CASPanel.FirstNameTextBox.CurrentText = "";
                CASPanel.BioEdit.CurrentText = "";
                CurrentCode = "ma";
                CurrentSkin = "lgt";
                for (int j = 0; j < 5; j++)
                {
                    CASPanel.Personalities[j].Points = 0;
                }
                PopulateSimType(CurrentCode);
                BodyPosition = - 8;
                HeadPosition = - 8;
            }
            CASPanel.AType = CurrentCode;
            CASPanel.SkinType = CurrentSkin;
            CASPanel.UpdateTotalPoints();
            CASPanel.UpdateType();
        }

        public UIMobileAlert ConfirmDialog;

        private void Accept(UIElement button)
        {
            switch (Mode)
            {
                case UICASMode.SimEdit:
                    //add or replace the sim in the family
                    AcceptMember();
                    break;
                case UICASMode.FamilyEdit:
                    //add or replace the family in the neighbourhood
                    //need to generate an actual FAMI and save it for this
                    try { SaveFamily(); }
                    catch (Exception e)
                    {
                        UIScreen.GlobalShowDialog(new UIMobileAlert(new UIAlertOptions { Title = Lang.T("Enregistrement impossible", "Could not save"), Message = e.Message, Buttons = UIAlertButton.Ok() }), true);
                        return;
                    }
                    break;
                case UICASMode.FamilySelect:
                    //accept button here is move in. notify the neighbourhood screen that we're moving in now.
                    MoveInFamily = FamiliesPanel.Families[FamiliesPanel.Selection].ChunkID;
                    break;
            }
            SetMode((UICASMode)(((int)Mode) - 1));
        }

        private void GoBack(UIElement button)
        {
            if (Mode == UICASMode.FamilyEdit)
            {
                if (ConfirmDialog == null)
                {
                    ConfirmDialog = new UIMobileAlert(new UIAlertOptions()
                    {
                        Title = GameFacade.Strings.GetString("129", "7"),
                        Message = GameFacade.Strings.GetString("129", "8"),
                        Buttons = UIAlertButton.YesNo(
                            (ybtn) => { ConfirmDialog.Close(); GoBack(ybtn); ConfirmDialog = null; },
                            (nbtn) => { ConfirmDialog.Close(); ConfirmDialog = null; }
                        )
                    });
                    UIScreen.GlobalShowDialog(ConfirmDialog, true);
                    return;
                }
                else
                {
                    ClearFamily();
                }
            }
            SetMode((UICASMode)(((int)Mode) - 1));
        }

        public void SetMode(UICASMode mode)
        {
            if (mode == UICASMode.ToNeighborhood)
            {
                //todo: animate into this
                
                Dead = true;
                var dialog = new UITransDialog("normal", () => {
                    CleanupLastWorld();
                    if (MoveInFamily == null)
                        GameController.EnterGameMode("", false);
                    else
                        GameController.EnterGameMode("!"+((NeighTypeFrom == 7)?'m':'n')+MoveInFamily.Value.ToString(), false);
                });
                return;
            } else if (mode == UICASMode.FamilyEdit)
            {
                FamilyPanel.Reset();
            }

            FamiliesPanel.SetSelection(-1);
            var acceptIcon = Content.Get().CustomUI.Get(mode == UICASMode.FamilySelect ? "btn_movein.png" : "btn_accept.png").Get(GameFacade.GraphicsDevice);
            if (AcceptButton is UIThemedIconButton themed) themed.SetIcon(acceptIcon); else AcceptButton.Texture = acceptIcon;

            GameFacade.Screens.Tween.To(this, 1f, new Dictionary<string, float> { { "FamilySimInterp", (int)mode-1 } }, TweenQuad.EaseInOut);
            Mode = mode;
        }

        private void CASPanel_OnRandom()
        {
            var rand = new Random();
            HeadPosition = rand.Next(ActiveHeads.Count);
            BodyPosition = rand.Next(ActiveBodies.Count);
            PopulateReal();
            HeadPositionLast = 0;
            BodyPositionLast = 0;
        }

        private void CASPanel_OnCollectionChange()
        {
            if (CurrentSkin == CASPanel.SkinType && CurrentCode == CASPanel.AType) return;
            CurrentSkin = CASPanel.SkinType;
            if (vm == null) return;
            PopulateSimType(CASPanel.AType);
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            ModePositions[3].Y = 11;
            ModeTargets[3].Y = 7.896059f;
            if (Dead) return;
            if (vm == null) InitializeLot();
            vm.Update();
            if (World != null && !Initialized)
            {
                World.State.DisableSmoothRotation = true;
                if (GraphicsModeControl.Mode == GlobalGraphicsMode.Full3D)
                {
                    World.State.SetCameraType(World, FSO.LotView.Utils.Camera.CameraControllerType.FirstPerson, 0);
                    var fp = World.State.Cameras.CameraFirstPerson;
                    Cam = fp.Camera;
                    fp.FixedCam = true;
                }
                SetMode(UICASMode.FamilySelect);
                SetFamilies();
                Initialized = true;
                //FamilySimInterp = FamilySimInterp;
            }

            if (World.State.PreciseZoom != 1) World.State.PreciseZoom = World.State.PreciseZoom;
            switch (Mode)
            {
                case UICASMode.FamilySelect:
                    if (World.State.Level != 2)
                    {
                        World.State.Level = 2;
                        World.State.DrawRoofs = true;
                        vm.Context.Blueprint.Cutaway = new bool[vm.Context.Blueprint.Cutaway.Length];
                        vm.Context.Blueprint.Changes.SetFlag(BlueprintGlobalChanges.WALL_CUT_CHANGED);
                    }
                    break;
                default:
                    if (World.State.Level != 1 && Cam == null)
                    {
                        World.State.Level = 1;
                        World.State.DrawRoofs = false;
                        vm.Context.Blueprint.Cutaway = VMArchitectureTools.GenerateRoomCut(vm.Context.Architecture, World.State.Level, World.State.CutRotation, 
                            new HashSet<uint>(vm.Context.RoomInfo.Where(x => x.Room.IsOutside == false).Select(x => (uint)x.Room.RoomID)));
                        vm.Context.Blueprint.Changes.SetFlag(BlueprintGlobalChanges.WALL_CUT_CHANGED);
                    }
                    break;
            }

            vm.Context.Clock.Minutes = 0;
            vm.Context.Clock.Hours = 12;

            var disableAccept = false;
            switch (Mode)
            {
                case UICASMode.SimEdit:
                    if (CASPanel.FirstNameTextBox.CurrentText.Length == 0) disableAccept = true;
                    break;
                case UICASMode.FamilySelect:
                    if (FamiliesPanel.Selection == -1) disableAccept = true;
                    break;
                case UICASMode.FamilyEdit:
                    if (WIPFamily.Count == 0) disableAccept = true;
                    break;
            }

            AcceptButton.Disabled = disableAccept;
            //AcceptButton.ForceState = disableAccept ? 0 : -1;
            //AcceptButton.Opacity = disableAccept ? 0.5f : 1;

            UpdatePreview();
            TestMode.UpdateCAS(this);

            for (int i=0; i<18; i++)
            {
                var relPos = HeadPosition + i - 9;
                relPos = (float)DirectionUtils.PosMod(relPos, 18);
                if (relPos > 9) relPos += 6;
                var angle = (relPos / 24) * (Math.PI * 2);
                var pos = new Vector3(28.5f + 4.5f*(float)Math.Cos(angle), 21.5f+ 4.5f * (float)Math.Sin(angle), 0);
                HeadAvatars[i].RadianDirection = (float)angle + (float)Math.PI/2;
                HeadAvatars[i].VisualPosition = pos;
            }

            for (int i = 0; i < 18; i++)
            {
                var relPos = BodyPosition + i - 9;
                relPos = (float)DirectionUtils.PosMod(relPos, 18);
                if (relPos > 9) relPos += 6;
                var angle = (relPos / 24) * (Math.PI * 2);
                var pos = new Vector3(28.5f + 4.5f * (float)Math.Cos(angle), 21.5f + 4.5f * (float)Math.Sin(angle), 0);
                BodyAvatars[i].RadianDirection = (float)angle + (float)Math.PI / 2;
                BodyAvatars[i].VisualPosition = pos;
            }

            foreach (var fam in RepresentFamily)
            {
                for (int i = 0; i < 16; i++)
                {
                    fam.SetMotiveData((VMMotive)i, 100);
                }
                var q = new List<FSO.SimAntics.Engine.VMQueuedAction>(fam.Thread.Queue);
                foreach (var action in q)
                    fam.Thread.CancelAction(action.UID);
            }
        }

        public void DeleteFamily()
        {
            if (FamiliesPanel.Selection == -1) return;
            
            var selectedFamily = FamiliesPanel.Families[FamiliesPanel.Selection];
            var familyName = Content.Get().Neighborhood.MainResource.Get<FAMs>(selectedFamily.ChunkID)?.GetString(0) ?? "this family";
            
            if (ConfirmDialog == null)
            {
                ConfirmDialog = new UIMobileAlert(new UIAlertOptions()
                {
                    Title = Lang.T("Supprimer la famille", "Delete Family"),
                    Message = Lang.T($"Voulez-vous vraiment supprimer la famille {familyName} ? C'est définitif.", $"Are you sure you want to delete the {familyName} family? This cannot be undone."),
                    Buttons = UIAlertButton.YesNo(
                        (ybtn) => { 
                            ConfirmDialog.Close(); 
                            ConfirmDialog = null;
                            var neigh = Content.Get().Neighborhood;
                            var fami = selectedFamily;
                            var fams = neigh.MainResource.Get<FAMs>(fami.ChunkID);

                            // Detach the members first, like the engine's remove-from-family call does.
                            // Otherwise they keep pointing at this family's chunk ID, which gets reused
                            // by the next family created and would pull them in as phantom members.
                            foreach (var guid in fami.FamilyGUIDs)
                            {
                                var nid = neigh.GetNeighborIDForGUID(guid);
                                if (nid == null) continue;
                                var member = neigh.GetNeighborByID(nid.Value);
                                if (member?.PersonData != null && member.PersonData[(int)VMPersonDataVariable.TS1FamilyNumber] == fami.ChunkID)
                                    member.PersonData[(int)VMPersonDataVariable.TS1FamilyNumber] = 0;
                            }
                            fami.FamilyGUIDs = new uint[0];

                            fami.ChunkParent.FullRemoveChunk(fami);
                            if (fams != null) fams.ChunkParent.FullRemoveChunk(fams);
                            
                            neigh.SaveNeighbourhood(true);
                            
                            FamiliesPanel.SetSelection(-1);
                            SetFamilies();
                        },
                        (nbtn) => { ConfirmDialog.Close(); ConfirmDialog = null; }
                    )
                });
                UIScreen.GlobalShowDialog(ConfirmDialog, true);
            }
        }

        public void ExtractFamily()
        {
            if (FamiliesPanel.Selection == -1) return;

            var selectedFamily = FamiliesPanel.Families[FamiliesPanel.Selection];
            var browser = new UIFolderBrowser(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), true);
            browser.OnChosen += destination => ExportFamilyTo(selectedFamily, destination);
            UIScreen.GlobalShowDialog(browser, true);
        }

        private void ImportFamily()
        {
            var browser = new UIFolderBrowser(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), familyFile: true);
            browser.OnChosen += path =>
            {
                try
                {
                    PatchFamilies.ImportSelectedFamily(path);
                    FamiliesPanel.SetSelection(-1);
                    SetFamilies();
                    UIScreen.GlobalShowDialog(new UIMobileAlert(new UIAlertOptions { Title = Lang.T("Famille importée", "Family imported"), Message = Lang.T("La famille est disponible dans la liste.", "The family is available in the list."), Buttons = UIAlertButton.Ok() }), true);
                }
                catch (Exception e)
                {
                    UIScreen.GlobalShowDialog(new UIMobileAlert(new UIAlertOptions { Title = Lang.T("Importation impossible", "Import failed"), Message = e.Message, Buttons = UIAlertButton.Ok() }), true);
                }
            };
            UIScreen.GlobalShowDialog(browser, true);
        }

        private void EditFamily()
        {
            if (FamiliesPanel.Selection < 0) return;
            var family = FamiliesPanel.Families[FamiliesPanel.Selection];
            try
            {
                var members = family.FamilyGUIDs.Select(ReadFamilyMember).ToList();
                ClearFamily();
                EditingFamily = family;
                FamilyPanel.SecondName.CurrentText = family.ChunkParent.Get<FAMs>(family.ChunkID)?.GetString(0) ?? "";
                WIPFamily.AddRange(members);
                for (int i = 0; i < WIPFamily.Count; i++) SetFamilyMember(i);
                SetMode(UICASMode.FamilyEdit);
            }
            catch (Exception e)
            {
                UIScreen.GlobalShowDialog(new UIMobileAlert(new UIAlertOptions { Title = Lang.T("Modification impossible", "Cannot edit family"), Message = e.Message, Buttons = UIAlertButton.Ok() }), true);
            }
        }

        private CASFamilyMember ReadFamilyMember(uint guid)
        {
            var neigh = Content.Get().Neighborhood;
            var obj = Content.Get().WorldObjects.Get(guid);
            var body = obj?.Resource.Get<STR>(200);
            var person = neigh.Neighbors.Entries.FirstOrDefault(x => x.GUID == guid);
            var kind = body?.GetString(0, STRLangCode.EnglishUS)?.ToLowerInvariant();
            if (body == null || person?.PersonData == null || (kind != "adult" && kind != "child"))
                throw new InvalidOperationException(Lang.T("Cette famille contient un personnage que le CAS ne peut pas modifier (par exemple un animal).", "This family contains a character that CAS cannot edit (for example a pet)."));
            if (!Content.Get().WorldObjects.Entries.TryGetValue(guid, out var reference) || reference.Source != GameObjectSource.User)
                throw new InvalidOperationException(Lang.T("Le fichier d'un membre de cette famille ne peut pas être modifié.", "A family member's character file cannot be edited."));
            string[] Part(int index)
            {
                var value = body.GetString(index, STRLangCode.EnglishUS) ?? "";
                var split = value.Split(new[] { ',' }, 2);
                if (split.Length != 2 || !split[1].Contains('=')) throw new InvalidOperationException(Lang.T("L'apparence d'un membre ne peut pas être chargée.", "A family member's appearance cannot be loaded."));
                return new[] { split[0], split[1].Substring(split[1].IndexOf('=') + 1) };
            }
            var outfit = Part(1);
            var head = Part(2);
            var names = obj.Resource.Get<CTSS>(obj.OBJ.CatalogStringsID);
            var pd = person.PersonData;
            var hand = body.GetString(17, STRLangCode.EnglishUS) ?? "";
            var handIndex = hand.IndexOf("huao", StringComparison.OrdinalIgnoreCase);
            return new CASFamilyMember {
                RefGUID = guid, Name = names?.GetString(0) ?? person.Name, Bio = names?.GetString(1) ?? "",
                Body = outfit[0], BodyTex = outfit[1], Head = head[0], HeadTex = head[1],
                SkinColor = body.GetString(14, STRLangCode.EnglishUS) ?? "lgt",
                Gender = (short)((pd[65] == 1 ? 1 : 0) | (kind == "child" ? 2 : 0)),
                HandgroupTex = handIndex < 0 ? (body.GetString(14, STRLangCode.EnglishUS) ?? "lgt") : hand.Substring(handIndex + 4),
                Personality = new[] { pd[2], pd[3], pd[5], pd[6], pd[7] }
            };
        }

        private void ExportFamilyTo(FAMI selectedFamily, string destination)
        {
            try
            {
                var path = FamilyExporter.Export(selectedFamily, destination);
                UIScreen.GlobalShowDialog(new UIMobileAlert(new UIAlertOptions()
                {
                    Title = Lang.T("Famille extraite", "Family Extracted"),
                    Message = Lang.T("La famille a été enregistrée dans :\n", "The family was saved to:\n") + path +
                        Lang.T("\n\nPlacez ce fichier .FAM dans le dossier Patch d'un quartier pour l'importer.", "\n\nPut this .FAM file in a neighbourhood's Patch folder to import it."),
                    Buttons = UIAlertButton.Ok()
                }), true);
            }
            catch (Exception e)
            {
                UIScreen.GlobalShowDialog(new UIMobileAlert(new UIAlertOptions()
                {
                    Title = Lang.T("Extraction impossible", "Extraction Failed"),
                    Message = e.Message,
                    Buttons = UIAlertButton.Ok()
                }), true);
            }
        }

        public void SetFamilies()
        {
            //get all families that don't have a house from neighbourhood, and populate the list
            //i think house number -1 is townies, so only select 0
            var all = Content.Get().Neighborhood.MainResource.List<FAMI>();
            
            // Filter: HouseNumber == 0 (not moved into a house)
            // AND ChunkID < 1000 (exclude NPCs/townies which have IDs like 2000, 3000+, 4000, 5000, 6000)
            // AND ChunkID > 0 (exclude "Default Family" which is ChunkID=0 with 0 members)
            // AND FamilyGUIDs.Length > 0 (must have at least one member)
            var families = all.Where(x => x.HouseNumber == 0 && x.ChunkID > 0 && x.ChunkID < 1000 && x.FamilyGUIDs.Length > 0).ToList();

            FamiliesPanel.UpdateFamilies(families, vm);
        }

        public void SetFamilyMember(int index)
        {
            if (RepresentFamily.Count <= index)
            {
                var member = (VMAvatar)vm.Context.CreateObjectInstance(0x7FD96B54, LotTilePos.OUT_OF_WORLD
                    
                    , Direction.EAST, false).BaseObject;

                RepresentFamily.Add(member);
            }

            var fam = RepresentFamily[index];

            fam.SetPosition(LotTilePos.FromBigTile(34, 31, 1) +
                    new LotTilePos((short)((((index + 1) / 2) % 2) * 8), (short)(((index % 2) * 2 - 1) * ((index + 1) / 2) * 10), 0), Direction.EAST, vm.Context, VMPlaceRequestFlags.AllowIntersection);
            var data = WIPFamily[index];
            //set this person's body and head

            fam.Name = data.Name;
            fam.Avatar.Skeleton = Content.Get().AvatarSkeletons.Get((data.Gender>1) ? "child.skel" : "adult.skel").Clone();
            fam.Avatar.BaseSkeleton = fam.Avatar.Skeleton.Clone();
            fam.Avatar.ReloadSkeleton();

            fam.SetPersonData(VMPersonDataVariable.PersonsAge, (short)((data.Gender > 1) ? 12 : 21));
            fam.InitBodyData(vm.Context);

            var oft = new Outfit() { TS1AppearanceID = data.Body + ".apr", TS1TextureID = data.BodyTex };
            var code = (data.Gender > 1) ? "u" : ((data.Gender == 0) ? "m" : "f");
            var hg = data.HandgroupTex;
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

            fam.BodyOutfit = new FSO.SimAntics.Model.VMOutfitReference(oft);
            fam.HeadOutfit = new FSO.SimAntics.Model.VMOutfitReference(new Outfit() { TS1AppearanceID = data.Head+".apr", TS1TextureID = data.HeadTex });
        }

        private SimTemplateCreateInfo CASToNeighGen(CASFamilyMember x)
        {
            var code = ((x.Gender & 1) == 0) ? "m" : "f";
            code += (x.Gender > 1) ? "c" : "a";
            var ind = x.Body.IndexOf("_");
            var bodyType = x.Body.Substring(ind - 3, 3);
            code += bodyType;
            var info = new SimTemplateCreateInfo(code, x.SkinColor);
            info.Name = x.Name;
            info.Bio = x.Bio;
            info.PersonalityPoints = x.Personality;

            info.BodyStringReplace[1] = x.Body + ",BODY=" + x.BodyTex;
            info.BodyStringReplace[2] = x.Head + ",HEAD-HEAD=" + x.HeadTex;

            var hand = (x.Gender > 1) ? "u" : ((x.Gender == 0) ? "m" : "f");
            info.BodyStringReplace[17] = "H" + hand + "LO,HAND=" + "huao" + x.HandgroupTex;
            info.BodyStringReplace[18] = "H" + hand + "RO,HAND=" + "huao" + x.HandgroupTex;
            info.BodyStringReplace[19] = "H" + hand + "LP,HAND=" + "huao" + x.HandgroupTex;
            info.BodyStringReplace[20] = "H" + hand + "RP,HAND=" + "huao" + x.HandgroupTex;
            info.BodyStringReplace[21] = "H" + hand + "LO,HAND=" + "huao" + x.HandgroupTex;
            info.BodyStringReplace[22] = "H" + hand + "RC,HAND=" + "huao" + x.HandgroupTex;
            return info;
        }

        public void ClearFamily()
        {
            var count = WIPFamily.Count;
            FamilyPanel.SecondName.CurrentText = "";
            for (int i = count-1; i >= 0; i--)
                ModifySim(true, i);
            EditingFamily = null;
        }

        public void SaveFamily()
        {
            if (EditingFamily == null)
                SimiOSNeighbourGenerator.CreateFamily(FamilyPanel.SecondName.CurrentText, WIPFamily.Count, WIPFamily.Select(CASToNeighGen).ToArray());
            else
                SaveEditedFamily();
            SetFamilies();
            ClearFamily();
        }

        private void SaveEditedFamily()
        {
            var neigh = Content.Get().Neighborhood;
            var family = EditingFamily;
            var guids = new List<uint>();
            foreach (var member in WIPFamily)
            {
                if (member.RefGUID == 0)
                {
                    var info = CASToNeighGen(member);
                    info.FamilyID = (short)family.ChunkID;
                    var guid = SimiOSNeighbourGenerator.GenerateGUID(guids.ToArray());
                    SimiOSNeighbourGenerator.CreateNeighbor(guid, info);
                    guids.Add(guid);
                    continue;
                }
                guids.Add(member.RefGUID);
                if (!member.Modified) continue;
                var obj = Content.Get().WorldObjects.Get(member.RefGUID);
                var body = obj.Resource.Get<STR>(200);
                var name = obj.Resource.Get<CTSS>(obj.OBJ.CatalogStringsID);
                var neighbour = neigh.Neighbors.Entries.First(x => x.GUID == member.RefGUID);
                if (body == null || name == null || neighbour.PersonData == null)
                    throw new InvalidOperationException(Lang.T("Les données d'un Sim sont incomplètes.", "A Sim's data is incomplete."));
                var info2 = CASToNeighGen(member);
                var wasChild = string.Equals(body.GetString(0, STRLangCode.EnglishUS), "child", StringComparison.OrdinalIgnoreCase);
                foreach (var index in new[] { 0, 1, 2, 12, 13, 14, 17, 18, 19, 20, 21, 22 })
                    if (info2.BodyStringReplace.TryGetValue(index, out var value)) body.SetStringAllLanguages(index, value);
                name.SetStringAllLanguages(0, member.Name);
                name.SetStringAllLanguages(1, member.Bio);
                var pd = neighbour.PersonData;
                var fields = new[] { 2, 3, 5, 6, 7 };
                for (var i = 0; i < fields.Length; i++) pd[fields[i]] = member.Personality[i];
                if (wasChild != info2.Child) pd[58] = (short)(info2.Child ? 9 : 27);
                pd[60] = info2.SkinTone;
                pd[65] = info2.Gender;
                neigh.AvatarChanged(member.RefGUID);
            }
            foreach (var guid in family.FamilyGUIDs.Except(guids))
            {
                var removed = neigh.Neighbors.Entries.FirstOrDefault(x => x.GUID == guid);
                if (removed?.PersonData != null && removed.PersonData.Length > 61 && removed.PersonData[61] == family.ChunkID)
                    removed.PersonData[61] = 0;
            }
            family.FamilyGUIDs = guids.ToArray();
            var familyName = family.ChunkParent.Get<FAMs>(family.ChunkID);
            familyName?.SetStringAllLanguages(0, FamilyPanel.SecondName.CurrentText);
            neigh.SaveNeighbourhood(true);
        }

        public void AcceptMember()
        {
            var mem = BuildMember();
            if (EditIndex == -1)
            {
                WIPFamily.Add(mem);
                SetFamilyMember(WIPFamily.Count - 1);
            } else
            {
                mem.RefGUID = WIPFamily[EditIndex].RefGUID;
                mem.Modified = true;
                WIPFamily[EditIndex] = mem;
                SetFamilyMember(EditIndex);
            }
        }

        public CASFamilyMember BuildMember()
        {
            //build the object out of the contents of various menus
            var i = (int)DirectionUtils.PosMod(Math.Round(BodyPosition+8), ActiveBodies.Count);
            var j = (int)DirectionUtils.PosMod(Math.Round(HeadPosition+8), ActiveHeads.Count);
            var sim = new CASFamilyMember()
            {
                Name = CASPanel.FirstNameTextBox.CurrentText,
                Bio = CASPanel.BioEdit.CurrentText,
                Body = ActiveBodies[i],
                BodyTex = ActiveBodyTex[i],
                HandgroupTex = ActiveHandgroupTex[i],
                Head = ActiveHeads[j],
                HeadTex = ActiveHeadTex[j],
                Gender = (short)(((CurrentCode[0] == 'm') ? 0 : 1) | ((CurrentCode[1] == 'c') ? 2 : 0)),
                Personality = CASPanel.Personalities.Select(x => (short)(x.Points * 100)).ToArray(),
                SkinColor = CurrentSkin
            };
            return sim;
        }

        public override void GameResized()
        {
            base.GameResized();
            World?.GameResized();
            BackButton.Position = new Vector2(25, ScreenHeight - 140);
            AcceptButton.Position = new Vector2(ScreenWidth - 140, ScreenHeight - 140);
            FamilySimInterp = FamilySimInterp;
            LayoutStage();
        }

        public override void PreDraw(UISpriteBatch batch)
        {
            base.PreDraw(batch);
            vm?.PreDraw();
        }

        public override void Draw(UISpriteBatch batch)
        {
            base.Draw(batch);
        }

        public void CleanupLastWorld()
        {
            if (vm == null) return;

            //clear our cache too, if the setting lets us do that
            TimedReferenceController.Clear();
            TimedReferenceController.Clear();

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
            vm.SuppressBHAVChanges();
            vm = null;
            World = null;
            Driver = null;
        }

        public void InitializeLot()
        {
            CleanupLastWorld();
            
            World = new FSO.LotView.World(GameFacade.GraphicsDevice);

            World.Opacity = 1;
            GameFacade.Scenes.Add(World);

            var globalLink = new VMTS1GlobalLinkStub();
            Driver = new VMServerDriver(globalLink);

            vm = new VM(new VMContext(World), Driver, new UIHeadlineRendererProvider());
            vm.ListenBHAVChanges();
            vm.Init();

            using (var file = new BinaryReader(File.OpenRead(Path.Combine(FSOEnvironment.ContentDir, "cas.fsov"))))
            {
                var marshal = new FSO.SimAntics.Marshals.VMMarshal();
                marshal.Deserialize(file);
                marshal.PlatformState = new VMTS1LotState();
                vm.Load(marshal);
                vm.Reset();
            }
            vm.Tick();

            vm.Context.Clock.Hours = 12;
            vm.MyUID = uint.MaxValue;
            var settings = GlobalSettings.Default;
            var myClient = new VMNetClient
            {
                PersistID = uint.MaxValue,
                RemoteIP = "local",
                AvatarState = new VMNetAvatarPersistState()
                {
                    Name = settings.LastUser ?? "",
                    DefaultSuits = new VMAvatarDefaultSuits(settings.DebugGender),
                    BodyOutfit = settings.DebugBody,
                    HeadOutfit = settings.DebugHead,
                    PersistID = uint.MaxValue,
                    SkinTone = (byte)settings.DebugSkin,
                    Gender = (short)(settings.DebugGender ? 1 : 0),
                    Permissions = FSO.SimAntics.Model.TSOPlatform.VMTSOAvatarPermissions.Admin,
                    Budget = 1000000
                }

            };

            var server = (VMServerDriver)Driver;
            server.ConnectClient(myClient);

            HeadAvatars = new VMAvatar[18];
            for (int i=0; i<18; i++)
            {
                HeadAvatars[i] = (VMAvatar)vm.Context.CreateObjectInstance(0x7FD96B54, LotTilePos.OUT_OF_WORLD, Direction.NORTH, true).BaseObject;
            }

            BodyAvatars = new VMAvatar[18];
            for (int i = 0; i < 18; i++)
            {
                BodyAvatars[i] = (VMAvatar)vm.Context.CreateObjectInstance(0x7FD96B54, LotTilePos.OUT_OF_WORLD, Direction.NORTH, true).BaseObject;
            }

            PreviewSim = (VMAvatar)vm.Context.CreateObjectInstance(0x7FD96B54, LotTilePos.OUT_OF_WORLD, Direction.NORTH, true).BaseObject;
            PreviewKey = null;
            PreviewMode = (UICASMode)(-2);

            PopulateSimType("ma");
        }
    }

    public class CASFamilyMember
    {
        public string Name;
        public string SkinColor;
        public short Gender; //adult 0,1... child 2,3

        public string Head;
        public string HeadTex;
        public string Body;
        public string BodyTex;
        public string HandgroupTex;

        public short[] Personality = new short[5];
        public string Bio;
        public uint RefGUID; //for family editing. TODO.
        public bool Modified;
        public int ReplaceIndex; //for editing existing sims
    }

    public enum UICASMode : int
    {
        ToNeighborhood = -1,
        FamilySelect = 0,
        FamilyEdit = 1,
        SimEdit = 2,
    }
}
