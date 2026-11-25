using FSO.Content;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Multiplayer: an occupied household is joined through its authoritative live lot. A household owned by
    /// another player but currently offline cannot be opened as a second copy, because the last save would win.
    /// </summary>
    public static class HouseRules
    {
        /// <summary>Why this lot can't be played (or changed) now, or null if it can.</summary>
        public static string Blocked(int house)
        {
            if (!CityNet.Connected || house <= 0) return null;
            var occupant = CityNet.PlayerAtHouse(house);
            var peer = occupant?.Name ?? CityNet.PeerName ?? Lang.T("l'autre joueur", "the other player");
            if (occupant != null)
                return Lang.T(peer + " joue sur ce terrain en ce moment.", peer + " is playing this lot right now.");
            var owner = OwnerOf(house);
            if (owner != null && CityNet.OtherPlayers.Any(x => x.Name == owner))
                return Lang.T("C'est le foyer de " + owner + ".", "This is " + owner + "'s household.");
            return null;
        }

        /// <summary>Offline: the household belongs to another player (they played it last in this city), or null.</summary>
        public static string OtherOwner(int house)
        {
            var owner = OwnerOf(house);
            return (owner != null && owner != CityNet.PlayerName) ? owner : null;
        }

        private static string OwnerOf(int house)
        {
            var family = Content.Get().Neighborhood.GetFamilyForHouse((short)house);
            if (family == null || family.FamilyGUIDs.Length == 0) return null;
            return SaveManager.GetOwner((int)family.ChunkID);
        }

        public static void Explain(string why)
        {
            if (string.IsNullOrEmpty(why)) return;
            UI.Panels.UIMobileAlert alert = null;
            alert = new UI.Panels.UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
            {
                Title = Lang.T("Terrain occupé", "Lot taken"),
                Message = why,
                Buttons = FSO.Client.UI.Controls.UIAlertButton.Ok((b) => alert.Close())
            });
            FSO.Client.UI.Framework.UIScreen.GlobalShowDialog(alert, true);
        }
    }
}
