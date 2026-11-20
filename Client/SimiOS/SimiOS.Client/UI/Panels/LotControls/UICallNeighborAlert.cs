using FSO.Client.UI.Framework;
using FSO.Client.UI.Controls;
using FSO.Content;
using FSO.LotView.Model;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SimiOS.Client.UI.Panels.LotControls
{
    public class UICallNeighborAlert : UIMobileDialog
    {
        public UICallNeighborPanel NPanel;
        public short SelectedNeighbour
        {
            get
            {
                return NPanel.SelectedNeighbour;
            }
        }
        
        public event Action<int> OnResult;

        public UICallNeighborAlert(short callerNID, VM vm) : base(true) //(a popup, over the lot)
        {
            Caption = SimiOS.Client.Utils.Lang.T("Appeler quelqu'un", "Call someone");
            SetHeight(540);
            NPanel = new UICallNeighborPanel(callerNID, vm);
            NPanel.Position = new Microsoft.Xna.Framework.Vector2((Width - UICallNeighborPanel.WIDTH) / 2, 150);
            NPanel.OnResult += (res) => { OnResult?.Invoke(res); Close(); };
            Add(NPanel);
        }
    }

    public class UICallNeighborPanel : UIContainer
    {
        public Dictionary<short, List<short>> NeighborsByFamilyID = new Dictionary<short, List<short>>();
        public UITouchStringList FamilyList;
        public UITouchStringList NeighbourList;
        public UIAvatarSelectButton Icon;
        public UIBigButton CallButton;
        public int SelectedFamily = -1;
        public short SelectedNeighbour = -1;
        public VM VM;
        public const int WIDTH = 910, LIST_W = 290, BUTTON_X = 650, BUTTON_W = 260;

        public event Action<int> OnResult;

        public UICallNeighborPanel(short callerNID, VM vm)
        {
            VM = vm;
            var nb = Content.Get().Neighborhood;
            var neigh = nb.GetNeighborByID(callerNID);
            var rels = neigh.Relationships.Keys;
            //(the caller's own household lives here: calling them only gets "that Sim does not have a phone")
            var ownFamily = neigh.PersonData?.ElementAt((int)VMPersonDataVariable.TS1FamilyNumber) ?? 0;

            foreach (var to in rels)
            {
                var tn = nb.GetNeighborByID((short)to);
                if (tn == null) continue;
                var family = tn.PersonData?.ElementAt((int)VMPersonDataVariable.TS1FamilyNumber) ?? 0;
                var gender = tn.PersonData?.ElementAt((int)VMPersonDataVariable.Gender) ?? 0; //can't call pets
                if (family != 0 && family != ownFamily && gender < 2)
                {
                    List<short> famList = null;
                    if (!NeighborsByFamilyID.TryGetValue(family, out famList))
                    {
                        famList = new List<short>();
                        NeighborsByFamilyID[family] = famList;
                    }

                    famList.Add((short)to);
                }
            }

            //a title over each list
            Func<string, float, UILabel> heading = (text, x) =>
            {
                var l = new UILabel { Caption = text, Position = new Microsoft.Xna.Framework.Vector2(x, -42) };
                l.CaptionStyle = l.CaptionStyle.Clone();
                l.CaptionStyle.Size = 20;
                l.CaptionStyle.Color = UIStyle.Current.Text;
                Add(l);
                return l;
            };
            var head1 = heading(SimiOS.Client.Utils.Lang.T("1. La famille", "1. The family"), 4);
            var head2 = heading(SimiOS.Client.Utils.Lang.T("2. La personne", "2. The person"), LIST_W + 34);

            FamilyList = new UITouchStringList();
            FamilyList.Size = new Microsoft.Xna.Framework.Vector2(LIST_W, 350);
            FamilyList.BackingList = NeighborsByFamilyID.Select(x => nb.GetFamilyString((ushort)x.Key).GetString(0)).ToList();
            FamilyList.Refresh();
            FamilyList.OnSelectionChange += FamilyList_OnSelectionChange;
            Add(FamilyList);

            NeighbourList = new UITouchStringList();
            NeighbourList.Size = new Microsoft.Xna.Framework.Vector2(LIST_W, 350);
            NeighbourList.Position = new Microsoft.Xna.Framework.Vector2(LIST_W + 30, 0);
            NeighbourList.OnSelectionChange += NeighbourList_OnSelectionChange;
            Add(NeighbourList);

            var cancelButton = new UIBigButton(false);
            cancelButton.Caption = SimiOS.Client.Utils.Lang.T("Annuler", "Cancel");
            cancelButton.Position = new Microsoft.Xna.Framework.Vector2(BUTTON_X, 160);
            cancelButton.OnButtonClick += (btn) => { OnResult?.Invoke(-1); };
            cancelButton.Width = BUTTON_W;
            Add(cancelButton);

            CallButton = new UIBigButton(true);
            CallButton.Caption = SimiOS.Client.Utils.Lang.T("Appeler", "Call");
            CallButton.Position = new Microsoft.Xna.Framework.Vector2(BUTTON_X, 270);
            CallButton.OnButtonClick += (btn) => { OnResult?.Invoke(SelectedNeighbour); };
            CallButton.Width = BUTTON_W;
            Add(CallButton);

            NeighbourList_OnSelectionChange(-1);
            if (NeighborsByFamilyID.Count == 0)
            {
                //nobody to call yet: say why, in place of the lists
                FamilyList.Visible = NeighbourList.Visible = head1.Visible = head2.Visible = false;
                var none = new UILabel
                {
                    Caption = SimiOS.Client.Utils.Lang.T("Ce Sim ne connaît encore personne en dehors de chez lui.\nFaites connaissance avec des voisins (en leur parlant quand ils passent)\npour pouvoir les appeler ensuite.",
                        "This Sim doesn't know anyone outside the house yet.\nGet to know some neighbours (talk to them when they drop by)\nto be able to call them."),
                    Position = new Microsoft.Xna.Framework.Vector2(0, 0),
                    Size = new Microsoft.Xna.Framework.Vector2(LIST_W * 2 + 30, 350),
                    Alignment = TextAlignment.Center | TextAlignment.Middle,
                    Wrapped = true
                };
                none.CaptionStyle = none.CaptionStyle.Clone();
                none.CaptionStyle.Size = 19;
                none.CaptionStyle.Color = UIStyle.Current.Text;
                Add(none);
            }

            OnResult += (res) => { CallButton.Disabled = true; cancelButton.Disabled = true; };
        }

        private void NeighbourList_OnSelectionChange(int obj)
        {
            if (Icon != null) { Remove(Icon); Icon = null; }
            if (obj == -1)
            {
                SelectedNeighbour = -1;
                CallButton.Disabled = true;
            } else
            {
                SelectedNeighbour = NeighborsByFamilyID.ElementAt(SelectedFamily).Value[obj];
                CallButton.Disabled = false;

                var guid = Content.Get().Neighborhood.GetNeighborByID(SelectedNeighbour).GUID;
                var temp = VM.Context.CreateObjectInstance(guid, LotTilePos.OUT_OF_WORLD, Direction.NORTH, true);
                Icon = new UIAvatarSelectButton(UIIconCache.GetObject(temp.BaseObject));
                Icon.Position = new Microsoft.Xna.Framework.Vector2(BUTTON_X + BUTTON_W / 2, 70); //(the person's head, over the buttons)
                Add(Icon);
                temp.Delete(VM.Context);
            }
        }

        private void FamilyList_OnSelectionChange(int obj)
        {
            var nb = Content.Get().Neighborhood;
            //populate the rightmost list with the selected family
            NeighbourList.BackingList.Clear();
            if (obj != -1)
            {
                var people = NeighborsByFamilyID.ElementAt(obj).Value;
                NeighbourList.BackingList = 
                    people.Select(x => {
                        var guid = nb.GetNeighborByID(x).GUID;
                        var gobj = Content.Get().WorldObjects.Get(guid);
                        var unknown = SimiOS.Client.Utils.Lang.T("Inconnu", "Unknown");
                        if (gobj == null) return unknown;
                        return gobj.Resource.Get<FSO.Files.Formats.IFF.Chunks.CTSS>(gobj.OBJ.CatalogStringsID)?.GetString(0) ?? unknown;
                        }
                    ).ToList();
            }
            NeighbourList.Refresh();
            NeighbourList_OnSelectionChange(-1);
            SelectedFamily = obj;
        }
    }
}
