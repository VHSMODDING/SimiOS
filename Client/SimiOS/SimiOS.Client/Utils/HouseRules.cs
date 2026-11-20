using FSO.Content;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Multiplayer: each player has their own household. A lot the other player is on, or the household they play
    /// (SaveManager's owners), can't be taken: two copies of one household would grow apart and the last one saved
    /// would overwrite the other. Visiting the other player stays possible (VisitTravel, live visits).
    /// </summary>
    public static class HouseRules
    {
        /// <summary>Why this lot can't be played (or changed) now, or null if it can.</summary>
        public static string Blocked(int house)
        {
            if (!CityNet.Connected || house <= 0) return null;
            var peer = CityNet.PeerName ?? Lang.T("l'autre joueur", "the other player");
            if (house == CityNet.PeerHouse)
                return Lang.T(peer + " joue sur ce terrain en ce moment. Pour le rejoindre, rendez-lui visite depuis votre maison (téléphone ou voiture).",
                              peer + " is playing this lot right now. To join them, visit from your own home (phone or car).");
            var owner = OwnerOf(house);
            if (owner != null && owner == CityNet.PeerName)
                return Lang.T("C'est le foyer de " + peer + " : chaque joueur a le sien.", "This is " + peer + "'s household: each player has their own.");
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
