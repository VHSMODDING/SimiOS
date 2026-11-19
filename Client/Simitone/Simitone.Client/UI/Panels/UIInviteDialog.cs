using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Content;
using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using Simitone.Client.UI.Screens;
using Simitone.Client.Utils;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// "Invite a Sim…": the heads of the Sims the caller knows (best friends first). The other
    /// player's household, if any, is outlined and named after its player.
    /// </summary>
    public class UIInviteDialog : UIMobileDialog
    {
        /// <summary>The neighbour picked, and whether they belong to the other player.</summary>
        public event Action<short, bool> OnPick;
        private const int COLS = 5, CELL_W = 180, CELL_H = 150, MAX = 15;

        public UIInviteDialog(TS1GameScreen screen, VMAvatar caller) : base(true)
        {
            Caption = Lang.T("Inviter un Sim", "Invite a Sim");
            var neigh = Content.Get().Neighborhood;
            var me = neigh.GetNeighborByID(caller.GetPersonData(VMPersonDataVariable.NeighborId));
            var family = screen.ActiveFamily ?? screen.vm.TS1State?.CurrentFamily;
            var known = new List<Tuple<short, Neighbour, int, bool>>();
            if (me?.Relationships != null)
            {
                foreach (var rel in me.Relationships)
                {
                    var other = neigh.GetNeighborByID((short)rel.Key);
                    if (other == null || other.GUID == 0) continue;
                    if (family != null && family.FamilyGUIDs.Contains(other.GUID)) continue; //they live here
                    if (Content.Get().WorldObjects.Get(other.GUID) == null) continue;
                    var score = rel.Value.Count > 0 ? rel.Value[0] : 0;
                    var peer = false;
                    if (CityNet.Connected && other.PersonData != null)
                    {
                        var fam = other.PersonData[(int)VMPersonDataVariable.TS1FamilyNumber];
                        peer = fam > 0 && SaveManager.GetOwner(fam) == CityNet.PeerName;
                    }
                    known.Add(Tuple.Create(other.NeighbourID, other, peer ? 1000 : score, peer));
                }
            }
            var list = known.OrderByDescending(x => x.Item3).Take(MAX).ToList();

            if (list.Count == 0)
            {
                var none = new FSO.Client.UI.Controls.UILabel();
                none.CaptionStyle = none.CaptionStyle.Clone();
                none.CaptionStyle.Size = 20;
                none.CaptionStyle.Color = Color.White;
                none.Caption = Lang.T(caller.Name + " ne connaît encore personne à inviter.", caller.Name + " doesn't know anyone to invite yet.");
                none.Position = new Vector2(60, 120);
                Add(none);
            }
            var left = (Width - COLS * CELL_W) / 2 + CELL_W / 2;
            for (int i = 0; i < list.Count; i++)
            {
                var entry = list[i];
                var guid = entry.Item2.GUID;
                var obj = Content.Get().WorldObjects.Get(guid);
                var name = obj?.Resource.Get<CTSS>(obj.OBJ.CatalogStringsID)?.GetString(0);
                if (string.IsNullOrWhiteSpace(name) || name.StartsWith("user", StringComparison.OrdinalIgnoreCase)) name = entry.Item2.Name;
                var btn = new UIAvatarSelectButton(UIIconCache.GetNeighbor(guid));
                btn.Name = entry.Item4 ? name + " (" + CityNet.PeerName + ")" : name;
                btn.Outlined = entry.Item4;
                btn.Position = new Vector2(left + (i % COLS) * CELL_W, 160 + (i / COLS) * CELL_H);
                var nid = entry.Item1;
                var peerSim = entry.Item4;
                btn.OnButtonClick += (b) => { Close(); OnPick?.Invoke(nid, peerSim); };
                Add(btn);
            }
            var rows = Math.Max(1, (list.Count + COLS - 1) / COLS);
            var y = 110 + rows * CELL_H + 30;
            var cancel = new UIBigButton(false) { Caption = Lang.T("Annuler", "Cancel"), Width = 260 };
            cancel.Position = new Vector2((Width - 260) / 2, y);
            cancel.OnButtonClick += (b) => Close();
            Add(cancel);
            SetHeight(y + 130);
        }
    }
}
