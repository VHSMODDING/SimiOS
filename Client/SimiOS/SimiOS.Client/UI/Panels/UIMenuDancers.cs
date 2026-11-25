using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Common;
using FSO.Common.Rendering.Framework;
using FSO.Common.Rendering.Framework.Camera;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Content;
using FSO.Content;
using FSO.Content.TS1;
using FSO.Vitaboy;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SimiOS.Client.UI.Panels
{
    public class UIMenuDancers : UIElement
    {
        private _3DTargetScene SceneLeft, SceneRight;
        private BasicCamera CamLeft, CamRight;
        private AdultVitaboyModel AvatarLeft, AvatarRight;
        private Animation WalkAnim, RunAnim;
        private List<Animation> DancePool = new List<Animation>();
        private Animation CurDanceLeft, CurDanceRight;
        private float FrameLeft, FrameRight;
        private float Elapsed;
        private bool Ready;
        private bool InitFailed;
        private Random Rng = new Random();

        private const float WALK_DURATION = 2.6f;
        private const float WALK_START_OFFSET = 0.4f;

        private enum Phase { WalkIn, Dancing, Chase }
        private Phase CurrentPhase = Phase.WalkIn;

        private float SlideLeft, SlideRight;

        public float LeftX, RightX, DancerY, DancerH;
        public float ScreenW;

        private enum MenuMode { Dance, Chase }
        private MenuMode Mode;

        private float ChaseProgress;
        private bool ChaseGoingRight = true;
        private const float CHASE_SPEED = 0.12f;
        private bool ChaseOffScreen;
        private float ChaseOffTimer;

        private static readonly string[] DanceNames =
        {
            "a2o-dance-inplace-twistloop",
            "a2o-dance-inplace-handsuploop",
            "a2o-dance-inplace-swimloop",
            "a2o-df-disco-boogie-l",
            "a2o-df-disco-boogie-r",
            "a2o-df-disco-butt-wiggle",
            "a2o-df-disco-pelvic",
            "a2o-df-disco-points",
            "a2o-df-disco-roll-hands",
            "a2o-df-disco-shimmy",
            "a2o-df-disco-turn",
        };

        private struct MascotDef
        {
            public string Body, Head, HandL, HandR;
        }

        private static readonly MascotDef[] Mascots =
        {
            new MascotDef { Body = "shark_beach",    Head = "cshark_beach",    HandL = "gmalo_shark", HandR = "gmaro_shark" },
            new MascotDef { Body = "yeti_lodge",     Head = "cyeti_lodge",     HandL = "gmalo_yeti",  HandR = "gmaro_yeti" },
            new MascotDef { Body = "b011mafit_01,BODY=b011mafitmed_lsexy", Head = "c034ma_disco,HEAD-HEAD=c034mamed_dis1", HandL = "HmLO,HAND=huaomed", HandR = "HmRO,HAND=huaomed" },
        };

        public UIMenuDancers()
        {
        }

        private bool TryInit()
        {
            if (Ready || InitFailed) return Ready;

            try
            {
                if (GameFacade.Scenes == null || Content.Get()?.AvatarSkeletons == null
                    || Content.Get()?.AvatarAnimations == null)
                    return false;

                Mode = Rng.Next(2) == 0 ? MenuMode.Dance : MenuMode.Chase;

                var gd = GameFacade.GraphicsDevice;
                var dpi = FSOEnvironment.DPIScaleFactor;
                var size = new Point(Math.Max(16, (int)(300 * dpi)), Math.Max(16, (int)(560 * dpi)));

                CamLeft = new BasicCamera(gd, new Vector3(10f, 1.8f, 0), new Vector3(4f, 1.55f, 0), new Vector3(0, 1, 0));
                CamLeft.NearPlane = 0.01f;
                SceneLeft = new _3DTargetScene(gd, CamLeft, size, (GlobalSettings.Default.AntiAlias > 0) ? 8 : 0);

                CamRight = new BasicCamera(gd, new Vector3(10f, 1.8f, 0), new Vector3(4f, 1.55f, 0), new Vector3(0, 1, 0));
                CamRight.NearPlane = 0.01f;
                SceneRight = new _3DTargetScene(gd, CamRight, size, (GlobalSettings.Default.AntiAlias > 0) ? 8 : 0);

                GameFacade.Scenes.AddExternal(SceneLeft);
                GameFacade.Scenes.AddExternal(SceneRight);

                AvatarLeft = new AdultVitaboyModel();
                AvatarLeft.Scale = Vector3.One * 0.5f;
                SceneLeft.Add(AvatarLeft);

                AvatarRight = new AdultVitaboyModel();
                AvatarRight.Scale = Vector3.One * 0.5f;
                SceneRight.Add(AvatarRight);

                LoadAnimations();

                if (Mode == MenuMode.Dance)
                    DressDancers();
                else
                    DressMascots();

                if (Mode == MenuMode.Chase)
                {
                    CurrentPhase = Phase.Chase;
                    SlideLeft = 1f;
                    SlideRight = 1f;
                    ChaseProgress = 0f;
                    ChaseGoingRight = Rng.Next(2) == 0;
                }

                Ready = true;
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Dancers] Init FAILED: {ex}");
                InitFailed = true;
                return false;
            }
        }

        private void LoadAnimations()
        {
            var anims = Content.Get().AvatarAnimations;

            WalkAnim = anims.Get("a2o-walking-loop.anim")
                    ?? anims.Get("a2o-walking-female-loop.anim")
                    ?? anims.Get("a2o-standing-loop.anim");

            RunAnim = anims.Get("a2o-running-loop.anim") ?? WalkAnim;

            foreach (var name in DanceNames)
            {
                var a = anims.Get(name + ".anim");
                if (a != null) DancePool.Add(a);
            }

            if (DancePool.Count == 0)
            {
                var fallback = anims.Get("a2o-standing-loop.anim");
                if (fallback != null) DancePool.Add(fallback);
            }
        }

        private Animation PickRandom()
        {
            if (DancePool.Count == 0) return null;
            return DancePool[Rng.Next(DancePool.Count)];
        }

        private void DressDancers()
        {
            var headF = new Outfit();
            headF.ReadHead("c038fa_rave,HEAD-HEAD=c038falgt_rave1");
            var bodyF = new Outfit();
            bodyF.Read("b020fafit_teen,BODY=b020fafitlgt_xarina1");
            bodyF.PrepareDefaultHandgroup("f");
            AvatarLeft.Head = headF;
            AvatarLeft.Body = bodyF;
            AvatarLeft.Handgroup = bodyF;

            var headM = new Outfit();
            headM.ReadHead("c425ma_partier,HEAD-HEAD=c425malgt_partier");
            var bodyM = new Outfit();
            bodyM.Read("b705mafit_ct,BODY=b705mafitlgt_ctluau08");
            bodyM.PrepareDefaultHandgroup("m");
            AvatarRight.Head = headM;
            AvatarRight.Body = bodyM;
            AvatarRight.Handgroup = bodyM;
        }

        private void DressMascots()
        {
            var picks = PickTwoMascots();
            DressAsMascot(AvatarLeft, picks[0]);
            DressAsMascot(AvatarRight, picks[1]);
        }

        private MascotDef[] PickTwoMascots()
        {
            var list = new List<MascotDef>(Mascots);
            int i0 = Rng.Next(list.Count);
            var first = list[i0];
            list.RemoveAt(i0);
            int i1 = Rng.Next(list.Count);
            var second = list[i1];
            return new[] { first, second };
        }

        private static string ToApr(string input)
        {
            return new string(input.TakeWhile(x => x != ',').ToArray()) + ".apr";
        }

        private static string ToTex(string input)
        {
            var eqIdx = input.IndexOf('=');
            return eqIdx == -1 ? null : input.Substring(eqIdx + 1);
        }

        private void DressAsMascot(AdultVitaboyModel avatar, MascotDef m)
        {
            var head = new Outfit();
            head.ReadHead(m.Head);
            var body = new Outfit();
            body.Read(m.Body);
            body.LiteralHandgroup = new HandGroup()
            {
                TS1HandSet = true,
                LightSkin = new HandSet()
                {
                    LeftHand = new Hand()
                    {
                        Idle = new Gesture() { Name = ToApr(m.HandL), TexName = ToTex(m.HandL) ?? m.HandL },
                        Pointing = new Gesture() { Name = ToApr(m.HandL), TexName = ToTex(m.HandL) ?? m.HandL },
                        Fist = new Gesture() { Name = ToApr(m.HandL), TexName = ToTex(m.HandL) ?? m.HandL }
                    },
                    RightHand = new Hand()
                    {
                        Idle = new Gesture() { Name = ToApr(m.HandR), TexName = ToTex(m.HandR) ?? m.HandR },
                        Pointing = new Gesture() { Name = ToApr(m.HandR), TexName = ToTex(m.HandR) ?? m.HandR },
                        Fist = new Gesture() { Name = ToApr(m.HandR), TexName = ToTex(m.HandR) ?? m.HandR }
                    }
                }
            };
            avatar.Head = head;
            avatar.Body = body;
            avatar.Handgroup = body;
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            if (!Visible || InitFailed) return;
            if (!Ready && !TryInit()) return;

            var dt = (float)Math.Min(0.1, state.Time.ElapsedGameTime.TotalSeconds);
            Elapsed += dt;

            switch (CurrentPhase)
            {
                case Phase.WalkIn:
                    SlideLeft = Smooth(Math.Min(1f, Elapsed / WALK_DURATION));
                    var rt = (Elapsed > WALK_START_OFFSET) ? Math.Min(1f, (Elapsed - WALK_START_OFFSET) / WALK_DURATION) : 0f;
                    SlideRight = Smooth(rt);

                    if (WalkAnim != null)
                    {
                        AdvanceAnim(ref FrameLeft, WalkAnim, dt);
                        Animator.RenderFrame(AvatarLeft, WalkAnim, (int)FrameLeft, FrameLeft % 1f, 1f);
                        AvatarLeft.ReloadSkeleton();
                        AdvanceAnim(ref FrameRight, WalkAnim, dt);
                        Animator.RenderFrame(AvatarRight, WalkAnim, (int)FrameRight, FrameRight % 1f, 1f);
                        AvatarRight.ReloadSkeleton();
                    }

                    if (SlideLeft >= 1f && SlideRight >= 1f)
                    {
                        CurrentPhase = Phase.Dancing;
                        FrameLeft = 0;
                        FrameRight = 0;
                        CurDanceLeft = PickRandom();
                        CurDanceRight = PickRandom();
                    }
                    break;

                case Phase.Dancing:
                    if (CurDanceLeft != null)
                    {
                        AdvanceAnim(ref FrameLeft, CurDanceLeft, dt);
                        if (CurDanceLeft.NumFrames > 0 && FrameLeft >= CurDanceLeft.NumFrames)
                        {
                            FrameLeft = 0;
                            CurDanceLeft = PickRandom();
                        }
                        Animator.RenderFrame(AvatarLeft, CurDanceLeft, (int)FrameLeft, FrameLeft % 1f, 1f);
                        AvatarLeft.ReloadSkeleton();
                    }
                    if (CurDanceRight != null)
                    {
                        AdvanceAnim(ref FrameRight, CurDanceRight, dt);
                        if (CurDanceRight.NumFrames > 0 && FrameRight >= CurDanceRight.NumFrames)
                        {
                            FrameRight = 0;
                            CurDanceRight = PickRandom();
                        }
                        Animator.RenderFrame(AvatarRight, CurDanceRight, (int)FrameRight, FrameRight % 1f, 1f);
                        AvatarRight.ReloadSkeleton();
                    }
                    break;

                case Phase.Chase:
                    if (ChaseOffScreen)
                    {
                        ChaseOffTimer += dt;
                        if (ChaseOffTimer >= 1.5f)
                        {
                            ChaseOffScreen = false;
                            ChaseProgress = 0f;
                            ChaseGoingRight = !ChaseGoingRight;
                        }
                        break;
                    }

                    ChaseProgress += CHASE_SPEED * dt;
                    if (ChaseProgress >= 1f)
                    {
                        ChaseOffScreen = true;
                        ChaseOffTimer = 0f;
                    }

                    if (RunAnim != null)
                    {
                        AdvanceAnim(ref FrameLeft, RunAnim, dt);
                        if (RunAnim.NumFrames > 0 && FrameLeft >= RunAnim.NumFrames)
                            FrameLeft = 0;
                        Animator.RenderFrame(AvatarLeft, RunAnim, (int)FrameLeft, FrameLeft % 1f, 1f);
                        AvatarLeft.ReloadSkeleton();

                        AdvanceAnim(ref FrameRight, RunAnim, dt);
                        if (RunAnim.NumFrames > 0 && FrameRight >= RunAnim.NumFrames)
                            FrameRight = 0;
                        Animator.RenderFrame(AvatarRight, RunAnim, (int)FrameRight, FrameRight % 1f, 1f);
                        AvatarRight.ReloadSkeleton();
                    }
                    break;
            }

            if (CurrentPhase == Phase.Chase)
            {
                float facing = ChaseGoingRight ? (float)Math.PI / 2 : -(float)Math.PI / 2;
                AvatarLeft.Position = new Vector3(4f, 0, 0);
                AvatarLeft.RotationY = (float)Math.PI / 2 + facing;
                AvatarLeft.AmbientLight = Vector4.One * 1.05f;

                AvatarRight.Position = new Vector3(4f, 0, 0);
                AvatarRight.RotationY = (float)Math.PI / 2 + facing;
                AvatarRight.AmbientLight = Vector4.One * 1.05f;
            }
            else
            {
                AvatarLeft.Position = new Vector3(4f, 0, 0);
                AvatarLeft.RotationY = (float)Math.PI / 2 + 0.35f;
                AvatarLeft.AmbientLight = Vector4.One * 1.05f;

                AvatarRight.Position = new Vector3(4f, 0, 0);
                AvatarRight.RotationY = (float)Math.PI / 2 - 0.35f;
                AvatarRight.AmbientLight = Vector4.One * 1.05f;
            }
        }

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        private static void AdvanceAnim(ref float frame, Animation anim, float dt)
        {
            frame += dt * 30f;
        }

        public override void PreDraw(UISpriteBatch batch)
        {
            base.PreDraw(batch);
            if (!Visible || !Ready || InitFailed) return;

            try
            {
                var gd = GameFacade.GraphicsDevice;
                gd.RasterizerState = RasterizerState.CullCounterClockwise;
                SceneLeft.Draw(gd);
                SceneRight.Draw(gd);
                gd.RasterizerState = RasterizerState.CullNone;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Dancers] Draw FAILED (disabling): {ex.Message}");
                InitFailed = true;
                Visible = false;
            }
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible || !Ready || DancerH <= 0) return;
            var dpi = FSOEnvironment.DPIScaleFactor;

            if (CurrentPhase == Phase.Chase)
                DrawChase(batch, dpi);
            else
            {
                DrawOne(batch, SceneLeft, SlideLeft, true, dpi);
                DrawOne(batch, SceneRight, SlideRight, false, dpi);
            }
        }

        private void DrawChase(UISpriteBatch batch, float dpi)
        {
            if (ChaseOffScreen) return;

            var texH = SceneLeft.Target?.Height ?? 1;
            var texW = SceneLeft.Target?.Width ?? 1;
            var drawScale = DancerH / (texH / dpi);
            var scaledW = (texW / dpi) * drawScale;

            float screenLeft = -scaledW * 2;
            float screenRight = ScreenW + scaledW * 2;
            float span = screenRight - screenLeft;

            float t = ChaseProgress;
            float gap = scaledW * 1.5f;

            float leaderX, followerX;
            if (ChaseGoingRight)
            {
                leaderX = screenLeft + t * span;
                followerX = leaderX - gap;
            }
            else
            {
                leaderX = screenRight - t * span;
                followerX = leaderX + gap;
            }

            if (SceneLeft.Target != null)
                DrawLocalTexture(batch, SceneLeft.Target, null, new Vector2(leaderX, DancerY),
                    new Vector2(drawScale / dpi), Color.White);
            if (SceneRight.Target != null)
                DrawLocalTexture(batch, SceneRight.Target, null, new Vector2(followerX, DancerY),
                    new Vector2(drawScale / dpi), Color.White);
        }

        private void DrawOne(UISpriteBatch batch, _3DTargetScene scene, float slide, bool left, float dpi)
        {
            if (slide <= 0 || scene.Target == null) return;
            var texH = scene.Target.Height / dpi;
            var texW = scene.Target.Width / dpi;
            var drawScale = DancerH / texH;
            var scaledW = texW * drawScale;

            var finalX = left ? (LeftX - scaledW / 2) : (RightX - scaledW / 2);
            var offscreen = left ? (finalX - scaledW) : (finalX + scaledW);
            var drawX = offscreen + (finalX - offscreen) * slide;

            DrawLocalTexture(batch, scene.Target, null, new Vector2(drawX, DancerY),
                new Vector2(drawScale / dpi), Color.White);
        }

        public override void Removed()
        {
            base.Removed();
            if (SceneLeft != null)
            {
                SceneLeft.Remove(AvatarLeft);
                SceneRight.Remove(AvatarRight);
                GameFacade.Scenes?.RemoveExternal(SceneLeft);
                GameFacade.Scenes?.RemoveExternal(SceneRight);
                SceneLeft.Dispose();
                SceneRight.Dispose();
            }
        }
    }
}
