using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.SimAntics;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Controls;
using Simitone.Client.Utils;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// Replaces TS1's "leave the lot?" question: which household Sims on the lot go along with
    /// the Sim who is leaving. "OnResult" gets the chosen Sims (the leaving Sim excluded), or null
    /// when the trip is cancelled.
    /// </summary>
    public class UITravelCompanionsDialog : UIMobileDialog
    {
        public event Action<List<VMAvatar>> OnResult;
        public List<VMAvatar> Candidates;
        private HashSet<VMAvatar> Chosen = new HashSet<VMAvatar>();

        public static UITravelCompanionsDialog Current;

        public UITravelCompanionsDialog(VMAvatar leaving, List<VMAvatar> candidates)
        {
            Current = this;
            Candidates = candidates;
            Caption = Lang.T("Qui part avec ", "Who goes with ") + leaving.Name + Lang.T(" ?", "?");
            const int BTN_W = 300, GAP = 24, PER_ROW = 3;
            var rows = (candidates.Count + PER_ROW - 1) / PER_ROW;
            var scale = Math.Clamp(ScrHeight / 1000f, 0.45f, 1f);
            var body = new UIContainer();
            body.ScaleX = body.ScaleY = scale;
            body.Position = new Vector2(0, 80 - 80 * scale);
            Add(body);
            SetHeight((int)((110 + rows * 120 + 140) * scale) + 20);
            var width = (int)(Width / scale);
            var rowW = BTN_W * PER_ROW + GAP * (PER_ROW - 1);
            var left = (width - rowW) / 2;

            for (int i = 0; i < candidates.Count; i++)
            {
                var sim = candidates[i];
                var btn = new UIBigButton(false) { Caption = sim.Name, Width = BTN_W };
                btn.CaptionStyle.Size = 30;
                btn.Position = new Vector2(left + (i % PER_ROW) * (BTN_W + GAP), 110 + (i / PER_ROW) * 120);
                btn.OnButtonClick += (b) =>
                {
                    if (!Chosen.Remove(sim)) Chosen.Add(sim);
                    btn.SetGreen(Chosen.Contains(sim));
                };
                body.Add(btn);
            }

            var y = 110 + rows * 120 + 20;
            var cancel = new UIBigButton(false) { Caption = Lang.T("Annuler", "Cancel"), Width = 300 };
            cancel.Position = new Vector2(width / 2 - 320, y);
            cancel.OnButtonClick += (b) => Finish(null);
            body.Add(cancel);
            var go = new UIBigButton(true) { Caption = Lang.T("Partir", "Go"), Width = 300 };
            go.Position = new Vector2(width / 2 + 20, y);
            go.OnButtonClick += (b) => Finish(Chosen.ToList());
            body.Add(go);
        }

        /// <summary>Test mode: choose these Sims (or cancel with null) and close.</summary>
        public void Finish(List<VMAvatar> chosen)
        {
            Close();
            if (Current == this) Current = null;
            OnResult?.Invoke(chosen);
        }
    }
}
