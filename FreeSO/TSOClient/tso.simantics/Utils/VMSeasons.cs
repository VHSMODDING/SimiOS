using System;

namespace FSO.SimAntics.Utils
{
    /// <summary>
    /// The engine side of "The Sims: Seasons" (fan expansion, github.com/SimReMods/Seasons), after its Windows mod
    /// (github.com/SimReMods/SimsModLoader, mods/seasons/Seasons.h): the objects and the Seasons Controller talk to the
    /// engine through simulator globals 38..49, and the engine keeps the ground (snow, autumn leaves) and the clothes
    /// weather.
    ///
    /// Everything here runs inside the VM tick from lot state only (integer globals), so multiplayer lots stay in step.
    /// </summary>
    public static class VMSeasons
    {
        public const uint ControllerGUID = 0x80AD9D75;
        private static bool? _Installed;
        /// <summary>True when the Seasons objects are installed (the content has the Seasons Controller).</summary>
        public static bool Installed
        {
            get
            {
                if (_Installed == null)
                {
                    var entries = Content.Content.Get()?.WorldObjects?.Entries;
                    if (entries == null) return false; //content not scanned yet: ask again later
                    lock (entries) _Installed = entries.ContainsKey(ControllerGUID);
                }
                return _Installed.Value;
            }
            set { _Installed = value; }
        }

        public const int GlobalCount = 64;      // TS1 keeps 64 simulator globals per lot (SIMI version 0x40+)
        public const ushort DaysRunning = 28;
        public const ushort GameEdition = 20;
        public const short SeasonsEditionBit = 0x100; // after Makin' Magic's 0x80; objects test it ("seasons_ok")

        public const ushort Season = 38, Weather = 39, WeatherIntensity = 40, SnowCover = 41, LeafCover = 42,
            Heartbeat = 43, Winterwear = 44, LotLoaded = 45, SnowCoverSeed = 46, LeafCoverSeed = 47,
            Rainwear = 48, RainwearArt = 49;
        // SimiOS: the ground amounts in finer steps (0..Full), so they can move every sim minute in integers
        public const ushort SnowAmount = 50, LeafAmount = 51;
        // SimiOS: 1 while the player's seasons setting is off (set by VMNetFreeWillCmd, so it is the host's on a shared lot)
        public const ushort SeasonsOffFlag = 52;
        private const int Full = 30000;

        public const int SeasonSummer = 0, SeasonAutumn = 1, SeasonWinter = 2, SeasonSpring = 3;
        public const int WeatherClear = 0, WeatherRain = 1, WeatherSnow = 2, WeatherStorm = 3;
        /// <summary>
        /// SimiOS: the seasons follow the game's months (12 of 30 days, from 1 June 1997): summer June-August, autumn
        /// September-November, winter December-February, spring March-May. 90 days each, for the controller too.
        /// </summary>
        public const int SeasonLength = 90;
        public const int DefaultSeasonLength = SeasonLength;
        /// <summary>The season holidays: days 24 and 25 of each season (24-25 December: Winter Lights at Christmas).</summary>
        public const int HolidayFirst = 24, HolidayLast = 25;
        // SimiOS: the controller weather mode SimiOS last set + 1 (0: none), so a thermostat choice is left alone
        public const ushort WeatherDriven = 53;
        private const int HeartbeatMinutes = 10;

        /// <summary>The first day of the game clock (TS1 starts its neighbourhoods on 1 June 1997).</summary>
        private const int EpochDay = 1997 * 360 + 5 * 30;

        /// <summary>Which raincoats are installed (bit 0 men, 1 women, 2 boys, 3 girls); set by the content side.</summary>
        public static short RainwearArtInstalled = -1;

        public static bool IsSeasonalHouse(int house)
        {
            if ((house >= 28 && house <= 29) || (house >= 40 && house <= 48)) return false; // beach, vacation island
            if (house >= 90) return false;                                                 // Magic Town
            return true;
        }

        public static bool IsSnowIsland(int house) => house >= 40 && house <= 42;

        /// <summary>Days since the game started, from 1 (TS1's DaysRunning): the clock has 12 months of 30 days.</summary>
        public static short Days(VMClock clock)
        {
            var day = clock.Year * 360 + (clock.Month - 1) * 30 + (clock.DayOfMonth - 1) - EpochDay + 1;
            return (short)Math.Clamp(day, 1, short.MaxValue);
        }

        /// <summary>
        /// Called once a lot's globals are in place (new lot or loaded save): every lot gets the 64 TS1 globals, and
        /// the Seasons objects see their edition bit.
        /// </summary>
        public static short[] Prepare(short[] globals)
        {
            if (globals == null) globals = new short[GlobalCount];
            if (globals.Length < GlobalCount)
            {
                var grown = new short[GlobalCount];
                Array.Copy(globals, grown, globals.Length);
                globals = grown;
            }
            if (Installed)
            {
                if (globals[SeasonsOffFlag] == 0) globals[GameEdition] |= SeasonsEditionBit;
                else globals[GameEdition] &= ~SeasonsEditionBit;
                globals[LotLoaded] = 1; // the controller looks for the arriving Sims' season
                // a lot saved by TS1 with the mod has only the rounded amounts
                if (globals[SnowAmount] == 0 && globals[SnowCover] > 0) globals[SnowAmount] = (short)(Math.Clamp((int)globals[SnowCover], 0, 100) * (Full / 100));
                if (globals[LeafAmount] == 0 && globals[LeafCover] > 0) globals[LeafAmount] = (short)(Math.Clamp((int)globals[LeafCover], 0, 100) * (Full / 100));
            }
            return globals;
        }

        /// <summary>
        /// The seasons setting: off, the Seasons objects lose their edition bit (the controller removes itself, trees
        /// stay in summer, snow and leaves go); on again, a controller comes back.
        /// </summary>
        public static void SetOff(VM vm, bool off)
        {
            var g = vm.GlobalState;
            if (g == null || g.Length < GlobalCount || !Installed) return;
            g[SeasonsOffFlag] = (short)(off ? 1 : 0);
            if (off)
            {
                g[GameEdition] &= ~SeasonsEditionBit;
                g[Heartbeat] = 0;
                return;
            }
            g[GameEdition] |= SeasonsEditionBit;
            var hasController = false;
            foreach (var ent in vm.Entities) if (ent.Object.OBJ.GUID == ControllerGUID) { hasController = true; break; }
            if (!hasController) vm.Context.CreateObjectInstance(ControllerGUID, LotView.Model.LotTilePos.OUT_OF_WORLD, LotView.Model.Direction.NORTH);
        }

        public static bool IsOff(VM vm) => vm.GlobalState != null && vm.GlobalState.Length > SeasonsOffFlag && vm.GlobalState[SeasonsOffFlag] != 0;

        public static bool ControllerActive(VM vm)
        {
            if (IsOff(vm)) return false;
            int beat = vm.GlobalState[Heartbeat];
            if (beat <= 0 || beat > 1440) return false;
            var clock = vm.Context.Clock;
            int now = clock.Hours * 60 + clock.Minutes + 1;
            return (now - beat + 1440) % 1440 <= HeartbeatMinutes;
        }

        public static int CurrentSeason(VM vm)
        {
            if (ControllerActive(vm))
            {
                int season = vm.GlobalState[Season];
                return season >= 0 && season < 4 ? season : SeasonSummer;
            }
            return ((Days(vm.Context.Clock) - 1) / DefaultSeasonLength) % 4;
        }

        /// <summary>
        /// Once per tick: DaysRunning, then on every new sim minute the ground (snow settles while it snows and melts
        /// outside winter, leaves fall in autumn and rot away afterwards) and the clothes weather.
        /// </summary>
        public static void Tick(VM vm)
        {
            var g = vm.GlobalState;
            if (g == null || g.Length < GlobalCount) return;
            var clock = vm.Context.Clock;
            g[DaysRunning] = Days(clock);
            if (!Installed) return;
            if (g[SeasonsOffFlag] == 0 && IsSeasonalHouse(g[10])) DoorDressing(vm);
            //a new or loaded controller counts in months right away (with its 8-day default it would believe it winter
            //on 21 June for a minute, and lay snow)
            var controllers = vm.Context.ObjectQueries.GetObjectsByGUID(ControllerGUID);
            if (controllers != null)
                foreach (var c in controllers)
                    if (c.GetAttribute(3) != SeasonLength) { c.SetAttribute(3, SeasonLength); c.SetAttribute(40, 1); c.SetAttribute(41, 0); }
            if (clock.MinuteFractions != 0) return;

            int house = g[10];
            bool seasonal = house > 0 && IsSeasonalHouse(house) && g[SeasonsOffFlag] == 0;
            bool controller = ControllerActive(vm);
            int season = seasonal ? CurrentSeason(vm) : SeasonSummer;
            int kind = controller ? g[Weather] : WeatherClear;
            if (kind < WeatherClear || kind > WeatherStorm) kind = WeatherClear;
            int percent = kind == WeatherClear ? 0 : Math.Clamp((int)g[WeatherIntensity], 0, 100);

            int snow = Math.Clamp((int)g[SnowAmount], 0, Full);
            int leaf = Math.Clamp((int)g[LeafAmount], 0, Full);
            bool winterwear = g[Winterwear] == 1;
            if (!seasonal)
            {
                snow = leaf = 0;
                winterwear = false;
            }
            else
            {
                // a start value from the controller (a public lot takes the ground of the visitors' home)
                if (g[SnowCoverSeed] > 0)
                {
                    snow = Math.Clamp(g[SnowCoverSeed] - 1, 0, 100) * (Full / 100);
                    winterwear = snow >= Full / 4;
                    g[SnowCoverSeed] = 0;
                }
                if (g[LeafCoverSeed] > 0)
                {
                    leaf = Math.Clamp(g[LeafCoverSeed] - 1, 0, 100) * (Full / 100);
                    g[LeafCoverSeed] = 0;
                }
                // leaves: fall over ~5 sim hours in autumn, stay under the snow, rot over ~8 hours once it is clear
                if (season == SeasonAutumn) leaf = Math.Min(Full, leaf + Full / 300);
                else if (season != SeasonWinter && snow < Full / 20) leaf = Math.Max(0, leaf - Full / 480);
                // snow: settles only while it snows (~3 sim hours to full cover in a heavy fall), melts outside winter
                if (kind == WeatherSnow && percent > 0) snow = Math.Min(Full, snow + Full * percent / (180 * 100));
                else if (season != SeasonWinter) snow = Math.Max(0, snow - Full / (season == SeasonSummer ? 720 : 1440));
                // coats: on once the snow has settled for a while, off only when it has nearly melted
                if (snow >= Full / 4) winterwear = true;
                else if (snow <= Full / 20) winterwear = false;
            }

            g[SnowAmount] = (short)snow;
            g[LeafAmount] = (short)leaf;
            g[SnowCover] = (short)(IsSnowIsland(house) ? 100 : (snow * 100 + Full / 2) / Full);
            g[LeafCover] = (short)((leaf * 100 + Full / 2) / Full);
            g[Winterwear] = (short)(winterwear ? 1 : 0);
            g[Rainwear] = (short)(!winterwear && seasonal && (kind == WeatherRain || kind == WeatherStorm) && percent > 0 ? 1 : 0);
            if (RainwearArtInstalled < 0) RainwearArtInstalled = ComputeRainwearArt();
            g[RainwearArt] = RainwearArtInstalled;
            if (seasonal) DriveControllers(vm);
            if (!controller)
            {
                g[Season] = (short)(seasonal ? CurrentSeason(vm) : SeasonSummer);
                g[Weather] = WeatherClear;
                g[WeatherIntensity] = 0;
            }
        }

        // ---- raincoats (outfit 61), after the engine mod's RainwearResolve ----
        public const ushort OutfitRainwear = 61, PersonDataRainCoat = 240, PersonDataUmbrella = 241;
        private static System.Collections.Generic.HashSet<string> SkinNames;

        /// <summary>The skin and texture names the game has (lower case, no extension).</summary>
        private static System.Collections.Generic.HashSet<string> Skins()
        {
            if (SkinNames != null) return SkinNames;
            var names = new System.Collections.Generic.HashSet<string>();
            var content = Content.Content.Get();
            try
            {
                foreach (var n in content.BCFGlobal?.BCFProvider?.GetAllNames() ?? new string[0])
                    names.Add(n.ToLowerInvariant().Replace(".cmx.bcf", "").Replace(".cmx", "").Replace(".bcf", ""));
                if (content.AvatarTextures is Content.Framework.TS1SubProvider<Content.Model.ITextureRef> tex)
                    foreach (var n in tex.GetAllNames())
                        names.Add(System.IO.Path.GetFileNameWithoutExtension(n.ToLowerInvariant()));
            }
            catch { }
            SkinNames = names;
            return names;
        }

        private static uint Hash32(uint x)
        {
            x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16;
            return x;
        }

        private static bool CoatFits(int coat, bool child) => child ? (coat == 2 || coat == 4) : (coat >= 1 && coat <= 3);

        /// <summary>
        /// The raincoat a Sim wears (coats: 1 trench, 2 anorak, 3 cape for adults; 2 anorak, 4 slicker for children; six
        /// colours each): the one it bought (person data 240 = 10 * coat + colour), else one picked from its GUID. A coat
        /// that is not installed falls back to the anorak, then any coat of the age; a colour to (colour - 1) % 3 + 1,
        /// then 1. Null when no raincoat fits the Sim.
        /// </summary>
        public static Model.VMOutfitReference RainwearSuit(uint guid, short bought, bool male, bool child, string code, string tone, short tryOn = 0)
        {
            var skins = Skins();
            var h = Hash32(guid);
            int coat = child ? ((h & 1) != 0 ? 4 : 2) : 1 + (int)(h % 3);
            int colour = 1 + (int)((h >> 8) % 6);
            //the coat bought, then a try-on at a rain gear rack (costume trunk offset 100 + code) over it
            foreach (var c in new[] { (int)bought, tryOn - 100 })
            {
                if (c >= 10 && c <= 49 && CoatFits(c / 10, child))
                {
                    coat = c / 10;
                    if (c % 10 >= 1 && c % 10 <= 6) colour = c % 10;
                }
            }
            var g = male ? "m" : "f";
            var a = child ? "c" : "a";
            var body = child ? "chd" : code.Substring(1); //fit / fat / skn
            var coats = new System.Collections.Generic.List<int> { coat, 2, 1, 3, 4 };
            foreach (var c in coats)
            {
                if (!CoatFits(c, child)) continue;
                string suit = null;
                foreach (var gender in new[] { g, "u" })
                    foreach (var b in new[] { body, child ? "chd" : "fit" })
                    {
                        var name = "seasons-rain" + c + "-" + gender + a + b;
                        if (suit == null && skins.Contains(name)) suit = name;
                    }
                if (suit == null) continue;
                var stem = suit.Substring(0, ("seasons-rain" + c + "-").Length + 2); //"seasons-rain2-ma"
                foreach (var col in new[] { colour, (colour - 1) % 3 + 1, 1 })
                    foreach (var st in new[] { suit, stem })
                        foreach (var t in new[] { tone, "" })
                        {
                            var tex = st + t + "_" + col;
                            if (skins.Contains(tex)) return new Model.VMOutfitReference(suit + ",BODY=" + tex, false);
                        }
            }
            return null;
        }

        /// <summary>
        /// Every raincoat a Sim can choose at a rain gear rack (the clothing dialog, type 6): its code (10 * coat +
        /// colour, what the dialog answers) and its suit and texture.
        /// </summary>
        public static System.Collections.Generic.List<(short code, string body, string tex)> RainwearChoices(bool male, bool child, string code, string tone)
        {
            var result = new System.Collections.Generic.List<(short, string, string)>();
            var skins = Skins();
            var a = child ? "c" : "a";
            var body = child ? "chd" : code.Substring(1);
            for (int c = 1; c <= 4; c++)
            {
                if (!CoatFits(c, child)) continue;
                string suit = null;
                foreach (var gender in new[] { male ? "m" : "f", "u" })
                    foreach (var b in new[] { body, child ? "chd" : "fit" })
                    {
                        var name = "seasons-rain" + c + "-" + gender + a + b;
                        if (suit == null && skins.Contains(name)) suit = name;
                    }
                if (suit == null) continue;
                var stem = suit.Substring(0, ("seasons-rain" + c + "-").Length + 2);
                for (int col = 1; col <= 6; col++)
                {
                    string tex = null;
                    foreach (var st in new[] { suit, stem })
                        foreach (var t in new[] { tone, "" })
                            if (tex == null && skins.Contains(st + t + "_" + col)) tex = st + t + "_" + col;
                    if (tex != null) result.Add(((short)(c * 10 + col), suit, tex));
                }
            }
            return result;
        }

        /// <summary>The umbrella designs (person data 241, the umbrella objects' STR# 304 order) and their accessory.</summary>
        public static readonly string[] UmbrellaSuits = { null, "suit-seasons-umbrella-yellow", "suit-seasons-umbrella-striped", "suit-seasons-umbrella",
            "suit-seasons-umbrella-navy", "suit-seasons-umbrella-red", "suit-seasons-umbrella-green", "suit-seasons-umbrella-white",
            "suit-seasons-umbrella-polka", "suit-seasons-umbrella-tartan", "suit-seasons-umbrella-floral", "suit-seasons-umbrella-rainbow",
            "suit-seasons-umbrella-bubble", "suit-seasons-umbrella-duck" };

        /// <summary>The installed umbrellas (the clothing dialog, type 7): design code and accessory (appearance) name.</summary>
        public static System.Collections.Generic.List<(short code, string accessory)> UmbrellaChoices()
        {
            var result = new System.Collections.Generic.List<(short, string)>();
            var skins = Skins();
            for (short i = 1; i < UmbrellaSuits.Length; i++)
                if (skins.Contains("accessory-" + UmbrellaSuits[i].Substring("suit-".Length))) result.Add((i, UmbrellaSuits[i]));
            return result;
        }

        /// <summary>Which raincoats are installed: bit 0 men, 1 women, 2 boys, 3 girls (global RainwearArt).</summary>
        private static short ComputeRainwearArt()
        {
            short art = 0;
            foreach (var n in Skins())
            {
                if (!n.StartsWith("seasons-rain") || n.Length < 16) continue;
                var i = n.LastIndexOf('-'); //("seasons-rain2-ma...": the last dash comes before gender and age)
                if (i < 0 || n.Length < i + 3) continue;
                char gender = n[i + 1], age = n[i + 2];
                if (age == 'a') { if (gender == 'm' || gender == 'u') art |= 1; if (gender == 'f' || gender == 'u') art |= 2; }
                else if (age == 'c') { if (gender == 'm' || gender == 'u') art |= 4; if (gender == 'f' || gender == 'u') art |= 8; }
            }
            return art;
        }

        // ---- dressing at the door, after the engine mod's Seasons_PersonRoomChanged ----
        // In winter (snow on the ground) a Sim stepping out changes into Vacation's winterwear (outfit 17), and in the
        // rain into its raincoat (61); stepping in, back into what it wore before. Residents and visitors only (no NPCs,
        // pets or ghosts), from everyday clothes, swimsuit (winter only), formal wear or PJs. SimiOS keeps the state in
        // person data, so it is saved with the lot and the same on every machine of a shared lot:
        //   242: outfit before the coat + 1 (0 none), 243: last side of the door (0 unknown, 1 inside, 2 outside).
        public const ushort OutfitWinter = 17, PersonDataOutfitBefore = 242, PersonDataDoorSide = 243;

        //245: outfit to change into at the end of the door's portal + 1 (0 none), 246: tick it was asked (low 15 bits)
        public const ushort PersonDataDoorOutfit = 245, PersonDataDoorOutfitTick = 246;
        private const int DoorOutfitTicks = 90; //a change no portal took (no door: an arch, a teleport) happens anyway after this

        /// <summary>
        /// Every tick: a Sim crossing to the other side of a door is given the outfit to change into (the routing frame
        /// plays it, with TS1's spin, once the door's portal tree is done: TakeDoorOutfit); one no portal took changes
        /// without the spin.
        /// </summary>
        private static void DoorDressing(VM vm)
        {
            var g = vm.GlobalState;
            var winterwear = g[Winterwear] == 1;
            var rainwear = g[Rainwear] == 1;
            var arch = vm.Context.Architecture;
            var tick = (short)(vm.Scheduler.CurrentTickID & 0x7FFF);
            foreach (var ent in vm.Context.ObjectQueries.Avatars)
            {
                if (!(ent is VMAvatar sim) || sim.Dead) continue;
                var pending = sim.GetPersonData((Model.VMPersonDataVariable)PersonDataDoorOutfit);
                if (pending > 0 && ((tick - sim.GetPersonData((Model.VMPersonDataVariable)PersonDataDoorOutfitTick)) & 0x7FFF) > DoorOutfitTicks)
                {
                    sim.SetPersonData((Model.VMPersonDataVariable)PersonDataDoorOutfit, 0);
                    sim.SetPersonData(Model.VMPersonDataVariable.CurrentOutfit, (short)(pending - 1));
                }
                var pos = sim.Position;
                if (pos == LotView.Model.LotTilePos.OUT_OF_WORLD) continue;
                if (sim.GetPersonData(Model.VMPersonDataVariable.Gender) >= 2 || (sim.GetPersonData(Model.VMPersonDataVariable.IsGhost) & 1) != 0
                    || sim.GetPersonData(Model.VMPersonDataVariable.PersonType) > 1) continue;
                var room = vm.Context.GetObjectRoom(sim);
                var outside = room < arch.RoomData.Count && arch.RoomData[room].IsOutside;
                var side = (short)(outside ? 2 : 1);
                var last = sim.GetPersonData((Model.VMPersonDataVariable)PersonDataDoorSide);
                if (last == side) continue;
                sim.SetPersonData((Model.VMPersonDataVariable)PersonDataDoorSide, side);
                sim.SetPersonData((Model.VMPersonDataVariable)PersonDataDoorOutfit, 0); //back through before the last change ran: start over
                if (last == 0) continue; //first sight of this Sim: no door was crossed
                var outfit = sim.GetPersonData(Model.VMPersonDataVariable.CurrentOutfit);
                short change = -1;
                if (outside)
                {
                    if (winterwear && (outfit == 0 || outfit == 2 || outfit == 4 || outfit == 5)) change = (short)OutfitWinter;
                    else if (rainwear && (outfit == 0 || outfit == 4 || outfit == 5) && HasRaincoat(sim)) change = (short)OutfitRainwear;
                    if (change >= 0) sim.SetPersonData((Model.VMPersonDataVariable)PersonDataOutfitBefore, (short)(outfit + 1));
                }
                else
                {
                    var before = sim.GetPersonData((Model.VMPersonDataVariable)PersonDataOutfitBefore);
                    sim.SetPersonData((Model.VMPersonDataVariable)PersonDataOutfitBefore, 0);
                    if (outfit == OutfitWinter || outfit == OutfitRainwear) change = (short)(before > 0 ? before - 1 : 0);
                }
                if (change < 0) continue;
                sim.SetPersonData((Model.VMPersonDataVariable)PersonDataDoorOutfit, (short)(change + 1));
                sim.SetPersonData((Model.VMPersonDataVariable)PersonDataDoorOutfitTick, tick);
            }
        }

        /// <summary>The routing frame, once a door's portal tree returned: the outfit to change into there, if any.</summary>
        /// <summary>How many door changes the routing played (tests).</summary>
        public static int DoorSpins;

        public static bool TakeDoorOutfit(VMAvatar sim, out short outfit)
        {
            outfit = 0;
            if (sim.GetPersonData(Model.VMPersonDataVariable.Gender) >= 2) return false;
            var pending = sim.GetPersonData((Model.VMPersonDataVariable)PersonDataDoorOutfit);
            if (pending <= 0) return false;
            sim.SetPersonData((Model.VMPersonDataVariable)PersonDataDoorOutfit, 0);
            outfit = (short)(pending - 1);
            DoorSpins++;
            return true;
        }

        private static bool HasRaincoat(VMAvatar sim)
        {
            var art = RainwearArtInstalled < 0 ? (RainwearArtInstalled = ComputeRainwearArt()) : RainwearArtInstalled;
            var male = sim.GetPersonData(Model.VMPersonDataVariable.Gender) == 0;
            var age = sim.GetPersonData(Model.VMPersonDataVariable.PersonsAge);
            var child = age < 18 && age != 0;
            var bit = child ? (male ? 4 : 8) : (male ? 1 : 2);
            return (art & bit) != 0;
        }

        // ---- seasons on the game's months, and SimiOS's weather ----

        /// <summary>
        /// Every minute: the Seasons Controller counts 90-day seasons from the game's first day (attributes 3 season
        /// length, 41 day offset, 40 "length migrated"), and its weather mode (attribute 1: 0 clear, 1 rain, 2 snow, 3 its
        /// own plan, 4 storm; 2 intensity) follows SimiOS's daily fronts - its own plan rains once or twice a season,
        /// fine for 8-day seasons but almost never in 90 days. A mode the player set on the thermostat stays.
        /// </summary>
        private static void DriveControllers(VM vm)
        {
            var g = vm.GlobalState;
            foreach (var ent in vm.Entities)
            {
                if (ent.Object.OBJ.GUID != ControllerGUID) continue;
                if (ent.GetAttribute(3) != SeasonLength) ent.SetAttribute(3, SeasonLength);
                if (ent.GetAttribute(40) < 1) ent.SetAttribute(40, 1);
                if (ent.GetAttribute(41) != 0) ent.SetAttribute(41, 0);
                int mode = ent.GetAttribute(1);
                bool ours = g[WeatherDriven] != 0 && mode == g[WeatherDriven] - 1;
                if (mode != 3 && !ours) continue; //(the thermostat's)
                var front = WeatherNow(vm);
                short newMode = front.kind == WeatherClear ? (short)3 : front.kind == WeatherSnow ? (short)2 : front.kind == WeatherStorm ? (short)4 : (short)1;
                ent.SetAttribute(1, newMode);
                if (newMode != 3) ent.SetAttribute(2, (short)front.percent);
                g[WeatherDriven] = (short)(newMode == 3 ? 0 : newMode + 1);
            }
        }

        private static double Smooth(double value)
        {
            value = Math.Clamp(value, 0, 1);
            return value * value * (3 - 2 * value);
        }

        /// <summary>
        /// The day's front (SimiOS's weather): a chance of one each day by season (summer 18%, autumn 48%, winter 43%,
        /// spring 38%), starting at a random hour for 4 to 12 hours; winter's are mostly snow, the others sometimes
        /// storms. Seeded by the day, so every lot and every player sees the same sky.
        /// </summary>
        private static (double start, double duration, double intensity, bool snow, bool storm) Front(int day)
        {
            var random = new Random(unchecked(day * 31));
            var season = ((Math.Max(1, day) - 1) / SeasonLength) % 4;
            var chance = new[] { 0.18, 0.48, 0.43, 0.38 }[season];
            if (random.NextDouble() >= chance) return (0, 0, 0, false, false);
            var start = 1 + random.NextDouble() * 19;
            var duration = 4 + random.NextDouble() * 8;
            var intensity = 0.35 + random.NextDouble() * 0.55;
            var snow = season == SeasonWinter && random.NextDouble() < 0.78;
            var stormChance = season == SeasonSummer ? 0.42 : season == SeasonAutumn ? 0.18 : season == SeasonSpring ? 0.22 : 0.04;
            var storm = !snow && random.NextDouble() < stormChance;
            return (start, duration, intensity, snow, storm);
        }

        private static double Strength(double time, int day)
        {
            var front = Front(day);
            if (front.duration == 0) return 0;
            var elapsed = time - (day * 24.0 + front.start);
            return front.intensity * Math.Min(Smooth(elapsed / 1.5), Smooth((front.duration - elapsed) / 1.5));
        }

        /// <summary>The weather now, from today's and yesterday's fronts (a front can run past midnight).</summary>
        public static (int kind, int percent) WeatherNow(VM vm)
        {
            var clock = vm.Context.Clock;
            int day = Days(clock);
            var time = day * 24.0 + clock.Hours + clock.Minutes / 60.0;
            var today = Strength(time, day);
            var previous = Strength(time, day - 1);
            var front = Front(previous > today ? day - 1 : day);
            var percent = (int)Math.Round(Math.Max(today, previous) * 100);
            if (percent <= 5) return (WeatherClear, 0);
            return (front.snow ? WeatherSnow : front.storm ? WeatherStorm : WeatherRain, percent);
        }

        public struct Calendar
        {
            public int DayInSeason, Length, Season, DaysToHoliday, DaysToNextSeason;
            public bool Holiday, Forced, Controller;
        }

        private static bool IsHoliday(int day, int length, int forceDay)
        {
            int d = (day - 1) % length + 1;
            return (d >= HolidayFirst && d <= HolidayLast) || (forceDay > 0 && day == forceDay);
        }

        /// <summary>
        /// The calendar shown by the season icon, from the oldest Seasons Controller on the lot (its attributes: 0 season
        /// mode, 3 season length, 6..9 the visitors' calendar, 31 the visitors' season, 41 day offset, 43 forced holiday).
        /// </summary>
        public static Calendar GetCalendar(VM vm)
        {
            var cal = new Calendar();
            VMEntity ctl = null;
            foreach (var ent in vm.Entities)
            {
                if (ent.Object?.OBJ?.GUID != ControllerGUID) continue;
                if (ctl == null || ent.ObjectID < ctl.ObjectID) ctl = ent;
            }
            int days = Days(vm.Context.Clock), day = days, length = DefaultSeasonLength, forced = -1, forceDay = 0;
            if (ctl != null)
            {
                Func<int, short> a = ctl.GetAttribute;
                day += a(41);
                length = a(3);
                forceDay = a(43);
                if (a(0) >= 0 && a(0) < 4) forced = a(0);
                else if (a(31) >= 0) // a public lot keeps the visitors' calendar
                {
                    if (a(8) > 0)
                    {
                        int extra = days - a(7);
                        day = a(6) + Math.Max(0, extra);
                        length = a(8);
                        forced = a(9);
                    }
                    else forced = a(31);
                }
                cal.Controller = true;
            }
            length = Math.Max(1, length);
            day = Math.Max(1, day);
            cal.Length = length;
            cal.DayInSeason = (day - 1) % length + 1;
            cal.Forced = forced >= 0;
            cal.Season = forced >= 0 ? forced : ((day - 1) / length) % 4;
            cal.Holiday = ctl != null && IsHoliday(day, length, forceDay);
            cal.DaysToHoliday = -1;
            if (ctl != null)
            {
                for (int i = 0; day + i <= day - cal.DayInSeason + length; i++)
                {
                    if (IsHoliday(day + i, length, forceDay)) { cal.DaysToHoliday = i; break; }
                }
            }
            cal.DaysToNextSeason = length - cal.DayInSeason + 1;
            return cal;
        }
    }
}
