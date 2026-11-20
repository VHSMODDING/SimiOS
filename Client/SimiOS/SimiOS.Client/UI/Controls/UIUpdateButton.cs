using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SimiOS.Client.Services;
using SimiOS.Client.UI.Panels;
using SimiOS.Client.Utils;
using System;

namespace SimiOS.Client.UI.Controls
{
    /// <summary>
    /// The start menu's update button (bottom right): a round button with two arrows going round. They turn while
    /// SimiOS looks for an update or downloads one; a dot shows when an update is ready to install. A click installs
    /// it (after asking), or looks again. A line beside it says where things stand.
    /// </summary>
    public class UIUpdateButton : UIContainer
    {
        public const int SIZE = 72;
        private static Texture2D Arrows;
        private UILabel Status;
        private bool Hovered, Pressed;
        private float Angle, Time;

        public UIUpdateButton()
        {
            Status = new UILabel();
            Status.CaptionStyle = Status.CaptionStyle.Clone();
            Status.CaptionStyle.Size = 17;
            Status.CaptionStyle.Color = Color.White;
            Status.CaptionStyle.Shadow = true;
            Status.Alignment = TextAlignment.Right | TextAlignment.Middle;
            Status.Size = new Vector2(420, SIZE);
            Status.Position = new Vector2(-430, 0);
            Add(Status);
            ListenForMouse(new Rectangle(0, 0, SIZE, SIZE), OnMouse);
            UpdateService.Changed += Refresh;
            Refresh();
        }

        public override void Removed()
        {
            base.Removed();
            UpdateService.Changed -= Refresh;
        }

        private void Refresh()
        {
            var latest = UpdateService.Latest?.Version;
            switch (UpdateService.State)
            {
                case UpdateService.UpdateState.Checking: Status.Caption = Lang.T("Recherche de mises à jour…", "Looking for updates…"); break;
                case UpdateService.UpdateState.Available: Status.Caption = Lang.T("Mise à jour disponible · " + latest + " (cliquer pour installer)", "Update available · " + latest + " (click to install)"); break;
                case UpdateService.UpdateState.Downloading: Status.Caption = Lang.T("Téléchargement… ", "Downloading… ") + (int)(UpdateService.Progress * 100) + " %"; break;
                case UpdateService.UpdateState.Installing: Status.Caption = Lang.T("Installation…", "Installing…"); break;
                case UpdateService.UpdateState.Failed: Status.Caption = Hovered ? Lang.T("Pas de réponse du serveur : cliquer pour réessayer", "No answer from the server: click to try again") : ""; break;
                default: Status.Caption = Lang.T("Version à jour · " + SimiOSVersion.Current, "Up to date · " + SimiOSVersion.Current); break;
            }
        }

        private void OnMouse(UIMouseEventType type, UpdateState state)
        {
            switch (type)
            {
                case UIMouseEventType.MouseOver: Hovered = true; Refresh(); break;
                case UIMouseEventType.MouseOut: Hovered = false; Pressed = false; Refresh(); break;
                case UIMouseEventType.MouseDown: Pressed = true; break;
                case UIMouseEventType.MouseUp:
                    if (Pressed && Hovered) Clicked();
                    Pressed = false;
                    break;
            }
        }

        private void Clicked()
        {
            switch (UpdateService.State)
            {
                case UpdateService.UpdateState.Available:
                    var m = UpdateService.Latest;
                    UIMobileAlert ask = null;
                    ask = new UIMobileAlert(new UIAlertOptions
                    {
                        Title = Lang.T("SimiOS " + m.Version, "SimiOS " + m.Version),
                        Message = Lang.T("Une nouvelle version est disponible (vous avez la " + SimiOSVersion.Current + ").",
                                         "A new version is available (you have " + SimiOSVersion.Current + ").")
                            + (string.IsNullOrWhiteSpace(m.Notes) ? "" : "\n\n" + m.Notes)
                            + Lang.T("\n\nInstaller maintenant ? Le jeu se fermera puis redémarrera. Vos parties sont conservées.",
                                     "\n\nInstall it now? The game will close and start again. Your saved games are kept."),
                        Buttons = UIAlertButton.YesNo((b) => { ask.Close(); UpdateService.Install(); }, (b) => ask.Close())
                    });
                    UIScreen.GlobalShowDialog(ask, true);
                    break;
                case UpdateService.UpdateState.Downloading:
                case UpdateService.UpdateState.Installing:
                case UpdateService.UpdateState.Checking:
                    break;
                default:
                    UpdateService.Check();
                    break;
            }
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            var dt = (float)state.Time.ElapsedGameTime.TotalSeconds;
            Time += dt;
            var busy = UpdateService.State == UpdateService.UpdateState.Checking || UpdateService.State == UpdateService.UpdateState.Downloading
                || UpdateService.State == UpdateService.UpdateState.Installing;
            if (busy) Angle += dt * 4.2f;
            else if (Angle % MathHelper.TwoPi > 0.01f) Angle += dt * 4.2f * 0.5f; //(finishes its turn, then stops)
            if (!busy && Angle >= MathHelper.TwoPi) Angle %= MathHelper.TwoPi;
            if (UpdateService.State == UpdateService.UpdateState.Downloading) Refresh();
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var t = UITheme.Current;
            var available = UpdateService.State == UpdateService.UpdateState.Available;
            //a soft glow behind when an update waits
            if (available)
            {
                var pulse = 0.5f + 0.5f * (float)Math.Sin(Time * 3);
                UIRounded.DrawGlow(this, batch, new Vector2(SIZE / 2f), new Vector2(SIZE * 1.9f), t.Accent * (0.25f + 0.25f * pulse));
            }
            var top = available ? t.PrimaryTop : t.ButtonTop;
            var bottom = available ? t.PrimaryBottom : t.ButtonBottom;
            if (Hovered) { top = Color.Lerp(top, Color.White, 0.1f); bottom = Color.Lerp(bottom, Color.White, 0.06f); }
            if (Pressed) { top = Color.Lerp(top, Color.Black, 0.12f); bottom = Color.Lerp(bottom, Color.Black, 0.08f); }
            UIRounded.DrawPanel(this, batch, Vector2.Zero, new Vector2(SIZE), SIZE / 2, Color.Lerp(bottom, top, 0.5f), bottom,
                Color.White * (Hovered ? 0.3f : 0.15f), 0f, 0.3f);
            var arrows = ArrowTexture();
            var scale = SIZE * 0.62f / arrows.Width;
            DrawLocalTexture(batch, arrows, null, new Vector2(SIZE / 2f), new Vector2(scale), Color.White, Angle, new Vector2(arrows.Width / 2f));
            if (available) UIRounded.Draw(this, batch, new Vector2(SIZE - 20, 2), new Vector2(16), 8, t.Title);
            base.Draw(batch);
        }

        /// <summary>Two white arrows chasing each other round a circle, drawn once.</summary>
        private static Texture2D ArrowTexture()
        {
            if (Arrows != null && !Arrows.IsDisposed) return Arrows;
            const int S = 128;
            const float R = 40, HALF = 7.5f; //ring radius and half thickness
            var data = new Color[S * S];
            Func<float, float, bool> on = (px, py) =>
            {
                float dx = px - S / 2f, dy = py - S / 2f;
                float r = (float)Math.Sqrt(dx * dx + dy * dy);
                float a = MathHelper.ToDegrees((float)Math.Atan2(dy, dx)); if (a < 0) a += 360;
                for (int k = 0; k < 2; k++)
                {
                    float start = 30 + 180 * k, end = start + 120; //each arc, clockwise
                    if (Math.Abs(r - R) <= HALF && a >= start && a <= end) return true;
                    //the arrow head at the arc's end, pointing on round the circle
                    var e = MathHelper.ToRadians(end);
                    var tip = MathHelper.ToRadians(end + 26);
                    Vector2 p1 = new Vector2((float)Math.Cos(e), (float)Math.Sin(e)) * (R - 17), p2 = new Vector2((float)Math.Cos(e), (float)Math.Sin(e)) * (R + 17);
                    Vector2 p3 = new Vector2((float)Math.Cos(tip), (float)Math.Sin(tip)) * R;
                    if (InTriangle(new Vector2(dx, dy), p1, p2, p3)) return true;
                }
                return false;
            };
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int hits = 0; //4x4 samples: smooth edges
                    for (int sy = 0; sy < 4; sy++)
                        for (int sx = 0; sx < 4; sx++)
                            if (on(x + (sx + 0.5f) / 4, y + (sy + 0.5f) / 4)) hits++;
                    data[y * S + x] = Color.White * (hits / 16f);
                }
            Arrows = new Texture2D(GameFacade.GraphicsDevice, S, S);
            Arrows.SetData(data);
            return Arrows;
        }

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.X - b.X) * (a.Y - b.Y) - (a.X - b.X) * (p.Y - b.Y);
            float d2 = (p.X - c.X) * (b.Y - c.Y) - (b.X - c.X) * (p.Y - c.Y);
            float d3 = (p.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (p.Y - a.Y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }
    }
}
