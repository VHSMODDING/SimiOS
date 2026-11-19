using FSO.Content;
using FSO.Content.Interfaces;
using FSO.Content.TS1;
using FSO.SimAntics;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// SimiOS: the game's vehicles (the cars it drives itself: carpools, taxis, limos...) sold in
    /// buy mode, Miscellaneous > Vehicles, with a name, a description and a price close to the real
    /// car's. A bought vehicle stays parked (see VMEntity.IsParkedVehicle) and takes the household
    /// places (VisitTravel).
    /// </summary>
    public static class Vehicles
    {
        public class Vehicle
        {
            public uint GUID;
            public uint Price;
            public string NameFR, NameEN, DescFR, DescEN;
            public string Name => Lang.T(NameFR, NameEN);
            public string Description => Lang.T(DescFR, DescEN);
        }

        public const byte SUBSORT = 128; //"other" in the catalog, and the vehicles subcategory

        public static readonly List<Vehicle> All = new List<Vehicle>
        {
            V(0x4B71ECDA, 900, "Épave roulante", "Junky Car", "Elle démarre une fois sur deux, mais elle démarre. Rouille d'origine, garantie zéro kilomètre... au compteur cassé.", "It starts every other time, but it starts. Original rust, zero-mile warranty... on a broken odometer."),
            V(0x6FBE7688, 6500, "Mini des clowns", "Clown Mini", "Une citadine minuscule où l'on rentre pourtant à dix. Klaxon qui couine fourni.", "A tiny city car that somehow fits ten. Squeaky horn included."),
            V(0x4F0EE365, 9500, "Roulotte magique", "Magic Wagon", "La roulotte des saltimbanques de Magicland, tirée par la magie et un peu d'huile de coude.", "The Magic Town performers' wagon, pulled by magic and a bit of elbow grease."),
            V(0xDB6DEDB2, 14000, "Berline de covoiturage", "Standard Carpool", "La berline familiale classique, celle qui emmène tout le monde au travail à 9 h.", "The classic family sedan, the one that takes everyone to work at 9."),
            V(0x7AE4654A, 16000, "Taxi jaune", "Taxi", "Un vrai taxi de Centre-ville. Le compteur est débranché : c'est vous le chauffeur.", "A real Downtown cab. The meter is unplugged: you're the driver."),
            V(0xCD0876E1, 18000, "Pick-up", "Pickup Truck", "Une benne pour les meubles, un moteur pour les chemins de terre.", "A bed for the furniture, an engine for dirt roads."),
            V(0xF72AEC44, 21000, "Berline de fonction", "Staff Sedan", "La voiture sobre et fiable des cadres. Sièges en velours, cendrier jamais utilisé.", "The sober, reliable car of middle management. Velvet seats, ashtray never used."),
            V(0xA7888650, 24000, "Break des vacances", "Vacation Wagon", "Le grand break à panneaux bois pour partir en famille sur l'Île des Vacances.", "The big wood-panelled wagon for family trips to Vacation Island."),
            V(0x147876FE, 26000, "Fourgon du cirque", "Circus Van", "Le fourgon de la troupe : on y range les ballons, les échasses et parfois un éléphant.", "The troupe's van: balloons, stilts and sometimes an elephant go in the back."),
            V(0xA6F5ED9A, 32000, "Jeep militaire", "Military Jeep", "Tout-terrain, increvable, réformée de l'armée. Les Sims ne demandent pas d'où elle vient.", "All-terrain, indestructible, ex-army. Sims don't ask where it came from."),
            V(0x76ECEDA7, 35000, "Voiture de police", "Squad Car", "Une voiture de patrouille déclassée. La sirène marche encore, ne le dites à personne.", "A decommissioned patrol car. The siren still works, don't tell anyone."),
            V(0x1D3DEC63, 38000, "4x4", "SUV", "Le grand 4x4 des familles nombreuses : sept places et un coffre pour tous les sacs de courses.", "The big family SUV: seven seats and a boot for all the shopping bags."),
            V(0xB65EF43B, 42000, "Navette des vacances", "Vacation Van", "La navette qui fait la tournée des hôtels de l'Île des Vacances.", "The shuttle doing the rounds of the Vacation Island hotels."),
            V(0xF408F4DB, 48000, "Voiture du studio", "Studio Car", "La voiture qui emmène les stars en herbe aux studios de Studio City.", "The car that takes up-and-coming stars to the Studio Town lots."),
            V(0x5326FC22, 52000, "Navette du studio", "Studio Carpool", "Le covoiturage des figurants et des techniciens de Studio City.", "The carpool for Studio Town's extras and crew."),
            V(0x5DA82330, 55000, "Rétro-trolley", "Visitor Trolley", "Le trolley rouge de la vieille ville, cloche comprise. Ding ding !", "Old Town's red trolley, bell included. Ding ding!"),
            V(0x3EDFF5E6, 60000, "Bus urbain", "Public Transit", "Un bus de ville entier, rien que pour votre famille.", "A whole city bus, just for your household."),
            V(0x50AC15BF, 85000, "Bus scolaire", "School Bus", "Le bus jaune du ramassage scolaire. Les enfants le reconnaîtront de loin.", "The yellow school bus. The kids will spot it from a mile away."),
            V(0xBC3AEC18, 90000, "Voiture de ville", "Town Car", "Une berline de luxe avec chauffeur. Le chauffeur n'est pas fourni.", "A chauffeured luxury sedan. Chauffeur not included."),
            V(0xC8EE6E7D, 120000, "Limousine", "Limo", "La limousine des grandes occasions : bal de promo, mariage ou simple caprice.", "The limo for big nights: prom, a wedding or a simple whim."),
            V(0xD5A8B9A6, 145000, "Limousine noire", "Black Limo", "La limousine des stars de Studio City, vitres teintées contre les paparazzis.", "Studio Town's star limo, tinted windows against the paparazzi."),
            V(0x105BCC90, 150000, "Limousine blanche", "White Limo", "Toute blanche, pour les cérémonies et les célébrités qui aiment qu'on les voie.", "All white, for ceremonies and celebrities who like to be seen."),
            V(0xADADCF4C, 160000, "Limousine rose", "Pink Limo", "La limousine la plus remarquée de Studio City. Personne ne passe inaperçu dedans.", "The most noticed limo in Studio Town. Nobody goes unseen in it."),
            V(0x17ACEC22, 240000, "Bentley", "Bentley", "Cuir pleine fleur, boiseries en ronce de noyer et moteur de douze cylindres. Le summum.", "Full-grain leather, burr walnut trim and a twelve-cylinder engine. The very best."),
        };

        private static Vehicle V(uint guid, uint price, string nfr, string nen, string dfr, string den) =>
            new Vehicle { GUID = guid, Price = price, NameFR = nfr, NameEN = nen, DescFR = dfr, DescEN = den };

        public static Vehicle Get(uint guid) => All.FirstOrDefault(x => x.GUID == guid);
        public static bool Is(VMEntity ent) => ent?.Object != null && Get(ent.MasterDefinition?.GUID ?? ent.Object.OBJ.GUID) != null;

        private static bool Registered;

        /// <summary>Adds the vehicles to the buy catalog (once the game's objects are loaded).</summary>
        public static void Register()
        {
            if (Registered) return;
            var provider = Content.Get().WorldObjects as TS1ObjectProvider;
            if (provider == null) return;
            Registered = true;
            foreach (var v in All)
            {
                if (provider.Get(v.GUID) == null) continue; //expansion pack not installed
                VMEntity.ParkedVehicleGUIDs.Add(v.GUID);
                provider.AddCatalogItem(new ObjectCatalogItem
                {
                    GUID = v.GUID,
                    Category = 6, //miscellaneous
                    Price = v.Price,
                    Name = v.NameEN,
                    CatalogName = v.Name,
                    RoomSort = 1,
                    Subsort = SUBSORT
                });
            }
        }
    }
}
