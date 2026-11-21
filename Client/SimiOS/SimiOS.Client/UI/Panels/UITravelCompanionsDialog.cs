using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.SimAntics;
using Microsoft.Xna.Framework;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using SimiOS.Client.Utils;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SimiOS.Client.UI.Panels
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

        public UITravelCompanionsDialog(VMAvatar leaving, List<VMAvatar> candidates) : base(true)
        {
            Current = this;
            Candidates = candidates;
            Caption = Lang.T("Qui part avec ", "Who goes with ") + leaving.Name + Lang.T(" ?", "?");
            //the household's heads, in a row (several rows if many): a click picks or unpicks one
            const float SCALE = 1.4f, STEP = 140, PER_ROW = 6, ROW_H = 150, TOP = 110 + 75;
            var rows = (int)Math.Ceiling(candidates.Count / PER_ROW);
            for (int i = 0; i < candidates.Count; i++)
            {
                var sim = candidates[i];
                var inRow = (int)Math.Min(PER_ROW, candidates.Count - (int)(i / (int)PER_ROW) * (int)PER_ROW);
                var col = i % (int)PER_ROW;
                var btn = new UIAvatarSelectButton(UIIconCache.GetObject(sim)) { Tooltip = sim.Name };
                btn.BaseScale = btn.ScaleX = btn.ScaleY = SCALE;
                btn.Position = new Vector2(Width / 2 + (col - (inRow - 1) / 2f) * STEP, TOP + (i / (int)PER_ROW) * ROW_H);
                btn.OnButtonClick += (b) =>
                {
                    if (!Chosen.Remove(sim)) Chosen.Add(sim);
                    btn.Outlined = Chosen.Contains(sim);
                };
                Add(btn);
            }

            var y = (int)(110 + rows * ROW_H + 20);
            var cancel = new UIBigButton(false) { Caption = Lang.T("Annuler", "Cancel"), Width = 280 };
            cancel.Position = new Vector2(Width / 2 - 300, y);
            cancel.OnButtonClick += (b) => Finish(null);
            Add(cancel);
            var go = new UIBigButton(true) { Caption = Lang.T("Partir", "Go"), Width = 280 };
            go.Position = new Vector2(Width / 2 + 20, y);
            go.OnButtonClick += (b) => Finish(Chosen.ToList());
            Add(go);
            SetHeight(y + 130);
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
