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

        // ---- SimiOS's calendar, as in The Sims 3: Seasons: no months, only the days of the week and four seasons of
        // 3 to 28 days each (or off), summer, autumn, winter, spring, round and round from the game's first day ----

        /// <summary>Globals 54..57: the length of summer, autumn, winter, spring (0: the default 7 days, -1: off).</summary>
        public const ushort SeasonLengthBase = 54;
        /// <summary>Global 58: the weathers turned off (bits WeatherRainOff...).</summary>
        public const ushort WeatherOff = 58;
        /// <summary>Globals 59, 60: SimiOS's weather on the lot now: hail (1) and fog (percent).</summary>
        public const ushort HailNow = 59, FogNow = 60;
        /// <summary>
        /// Global 61: where day 1 falls in the year (days), so that changing the season lengths keeps the season of the
        /// day it was changed, as in The Sims 3: Seasons (see ShiftKeeping).
        /// </summary>
        public const ushort CalendarShift = 61;
        public const int WeatherRainOff = 1, WeatherSnowOff = 2, WeatherHailOff = 4, WeatherFogOff = 8;
        public const int DefaultDays = 7, MinDays = 3, MaxDays = 28;

        /// <summary>
        /// The Seasons Controller counts one season length for all (its attribute 3) and keeps its holidays on days 24
        /// and 25 of a season. It is given 90-day seasons and a calendar day (attribute 41 = offset from DaysRunning)
        /// where each real day lands: the days up to the holiday end on 24/25, the days after it end on 90, so the
        /// holiday falls in the middle of the real season and the last real day is the controller's last too.
        /// </summary>
        public const int SeasonLength = 90;
        public const int DefaultSeasonLength = SeasonLength;
        public const int HolidayFirst = 24, HolidayLast = 25;
        // SimiOS: the controller weather mode SimiOS last set + 1 (0: none), so a thermostat choice is left alone
        public const ushort WeatherDriven = 53;
        private const int HeartbeatMinutes = 10;

        /// <summary>The length of a season in days on this lot (0: off), from the host's settings (globals 54..57).</summary>
        public static int LengthOf(short[] g, int season)
        {
            int v = g != null && g.Length > SeasonLengthBase + 3 ? g[SeasonLengthBase + season] : 0;
            if (v == 0) return DefaultDays;
            if (v < 0) return 0;
            return Math.Clamp(v, MinDays, MaxDays);
        }

        /// <summary>
        /// The four lengths (summer, autumn, winter, spring; with every season off, an endless summer), and in [4] the
        /// calendar shift (global 61).
        /// </summary>
        public static int[] Lengths(short[] g)
        {
            var len = new int[5];
            int sum = 0;
            for (int s = 0; s < 4; s++) sum += len[s] = LengthOf(g, s);
            if (sum == 0) len[SeasonSummer] = sum = DefaultDays;
            var shift = g != null && g.Length > CalendarShift ? g[CalendarShift] : 0;
            len[4] = ((shift % sum) + sum) % sum;
            return len;
        }

        /// <summary>
        /// The new calendar shift when the season lengths change on day "days": today stays in the same season, as far
        /// into it as before (in proportion); a season turned off moves on to the start of the next one.
        /// "oldLen" holds the old lengths and shift (as Lengths gives them), "newLen" the four new lengths.
        /// </summary>
        public static int ShiftKeeping(int days, int[] oldLen, int[] newLen)
        {
            var len = new int[5];
            int year = 0;
            for (int i = 0; i < 4; i++) year += len[i] = Math.Max(0, newLen[i]);
            if (year == 0) len[SeasonSummer] = year = DefaultDays;
            var today = DayOf(days, oldLen);
            int s = today.Season, index;
            if (len[s] == 0) { s = NextSeason(s, len); index = 0; }
            else index = Math.Min(len[s] - 1, today.Index * len[s] / Math.Max(1, today.Length));
            int pos = index;
            for (int i = 0; i < s; i++) pos += len[i];
            return (((pos - (Math.Max(1, days) - 1)) % year) + year) % year;
        }

        public struct SeasonDay
        {
            /// <summary>Season, day in it (0-based), its length, and the year (from 0).</summary>
            public int Season, Index, Length, Year;
        }

        /// <summary>Where a game day (from 1, DaysRunning) falls in the seasons.</summary>
        public static SeasonDay DayOf(int days, int[] len)
        {
            int year = len[0] + len[1] + len[2] + len[3];
            int d = Math.Max(1, days) - 1 + (len.Length > 4 ? len[4] : 0);
            int p = d % year;
            for (int s = 0; s < 4; s++)
            {
                if (p < len[s]) return new SeasonDay { Season = s, Index = p, Length = len[s], Year = d / year };
                p -= len[s];
            }
            return new SeasonDay { Season = SeasonSummer, Index = 0, Length = Math.Max(1, len[0]), Year = d / year };
        }

        /// <summary>The next season that is on after "season" (itself when it is the only one).</summary>
        public static int NextSeason(int season, int[] len)
        {
            for (int i = 1; i <= 4; i++) if (len[(season + i) % 4] > 0) return (season + i) % 4;
            return season;
        }

        /// <summary>The season's holiday (0-based days): in the middle, two days from 5-day seasons on, else one.</summary>
        public static (int first, int last) HolidayDays(int length)
        {
            int first = (length - 1) / 2;
            return (first, length >= 5 ? first + 1 : first);
        }

        /// <summary>The Seasons Controller's calendar day for a real day (see SeasonLength).</summary>
        public static int ControllerDay(SeasonDay d)
        {
            var (h, hl) = HolidayDays(d.Length);
            //(v counts from 0, the controller's day in the season from 1: its days 24/25 are v 23/24)
            int v = d.Index <= hl ? HolidayFirst - 1 - h + d.Index : SeasonLength - 1 - (d.Length - 1 - d.Index);
            //(years wrap after 90, to stay in a short)
            return ((d.Year % 90) * 4 + d.Season) * SeasonLength + v + 1;
        }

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

        /// <summary>
        /// Days since the game started, from 1 (TS1's DaysRunning). The game clock still counts TS1's 30-day months
        /// inside (lots and saves keep them), but SimiOS shows no months: only this day count is used.
        /// </summary>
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

        /// <summary>The host's calendar settings into the lot: days of each season (0: off) and the weathers turned off.</summary>
        public static void SetCalendar(VM vm, short[] days, short weatherOff, short shift)
        {
            var g = vm.GlobalState;
            if (g == null || g.Length < GlobalCount || days == null || days.Length < 4) return;
            for (int s = 0; s < 4; s++)
                g[SeasonLengthBase + s] = (short)(days[s] <= 0 ? -1 : Math.Clamp((int)days[s], MinDays, MaxDays));
            g[WeatherOff] = weatherOff;
            g[CalendarShift] = shift;
        }

        /// <summary>The apple tree of "The Sims: Seasons" (its five tiles).</summary>
        private static readonly uint[] AppleTreeGUIDs = { 0x1AAD9D5E, 0x09AD9D65, 0xD1AD9DF1, 0xE1AD9D80, 0x48AD9D4A };

        /// <summary>
        /// Calls of "The Sims: Seasons" routines that need SimiOS's real calendar rather than the controller's 90-day
        /// one. Null: the routine runs as usual.
        /// - the controller's "season_of" (4178): its seasons go round all four, so a season turned off gives way to the
        ///   next one that is on (forecasts for tomorrow, frost warnings, seasonal jobs);
        /// - its "calendar" (4181) from "fallen_leaves" (4204): the leaf piles grow through the real autumn;
        /// - the apple tree's "season_length" (4103): blossom, fruit and ripe apples in the real season.
        /// </summary>
        /// <summary>How many calls RoutineHook answered: season_of, leaves calendar, apple tree (tests).</summary>
        public static int[] HookHits = new int[3];

        public static Engine.VMPrimitiveExitCode? RoutineHook(Engine.VMStackFrame frame, ushort opcode, Primitives.VMSubRoutineOperand args)
        {
            var guid = frame.CodeOwner?.OBJ?.GUID ?? 0;
            var vm = frame.VM;
            var temps = frame.Thread.TempRegisters;
            if (guid == ControllerGUID && opcode == 4178 && args?.Arguments != null)
            {
                Func<int, int> arg = (i) => args.Arguments[i] == -1 && args.UseTemp0 ? temps[i] : args.Arguments[i];
                int day = arg(0), length = arg(1), forced = arg(2);
                int season;
                if (forced >= 0) season = forced;
                else
                {
                    season = ((Math.Max(1, day) - 1) / Math.Max(1, length)) % 4;
                    var len = Lengths(vm.GlobalState);
                    if (len[season] == 0) season = NextSeason(season, len);
                }
                temps[0] = (short)season;
                HookHits[0]++;
                return Engine.VMPrimitiveExitCode.GOTO_TRUE;
            }
            if (guid == ControllerGUID && opcode == 4181 && frame.Routine?.ID == 4204)
            {
                var today = Today(vm);
                var mode = frame.Callee?.GetAttribute(0) ?? 4;
                temps[0] = (short)(((today.Year % 90) * 4 + today.Season) * today.Length + today.Index + 1);
                temps[1] = (short)today.Length;
                temps[2] = (short)(mode >= 0 && mode < 4 ? mode : -1);
                HookHits[1]++;
                return Engine.VMPrimitiveExitCode.GOTO_TRUE;
            }
            if (opcode == 4103 && Array.IndexOf(AppleTreeGUIDs, guid) >= 0)
            {
                temps[0] = (short)Today(vm).Length;
                HookHits[2]++;
                return Engine.VMPrimitiveExitCode.GOTO_TRUE;
            }
            return null;
        }

        /// <summary>Days until the holiday of "season" (0: today), from today on this lot's calendar; -1 if never.</summary>
        public static int DaysToHolidayOf(VM vm, int season)
        {
            var len = Lengths(vm.GlobalState);
            if (len[season] == 0) return -1;
            int days = Days(vm.Context.Clock);
            for (int i = 0; i <= 4 * MaxDays + 1; i++)
            {
                var d = DayOf(days + i, len);
                if (d.Season != season) continue;
                var (h, hl) = HolidayDays(d.Length);
                if (d.Index >= h && d.Index <= hl) return i;
            }
            return -1;
        }

        /// <summary>
        /// SimiOS's own wording for the controller's status messages (they show its inner calendar): set by the client,
        /// given the routine (4115 status, 4256 Winter Lights status) and its locals; null keeps the message.
        /// </summary>
        public static Func<VM, ushort, short[], string> DialogText;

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
            return Today(vm).Season;
        }

        /// <summary>Today in the seasons on this lot.</summary>
        public static SeasonDay Today(VM vm) => DayOf(Days(vm.Context.Clock), Lengths(vm.GlobalState));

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
            //a new or loaded controller follows SimiOS's calendar right away (with its 8-day default it would believe
            //it winter for a minute, and lay snow)
            var controllers = vm.Context.ObjectQueries.GetObjectsByGUID(ControllerGUID);
            if (controllers != null)
            {
                var offset = (short)Math.Clamp(ControllerDay(Today(vm)) - g[DaysRunning], short.MinValue, short.MaxValue);
                foreach (var c in controllers) SetControllerCalendar(c, offset);
            }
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
            //SimiOS's own weathers the controller has no word for: hail (a storm of SimiOS's) and fog
            g[HailNow] = (short)(seasonal && controller && kind == WeatherStorm && g[WeatherDriven] == 5 && WeatherNow(vm).hail ? 1 : 0);
            g[FogNow] = (short)(seasonal ? FogNowPercent(vm) : 0);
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
        /// <summary>
        /// The controller's calendar: 90-day seasons (3), length migrated (40), the day offset (41), and no visitors'
        /// calendar (8, 31): every lot of the city shares one calendar, so a public lot keeps its own.
        /// </summary>
        private static void SetControllerCalendar(VMEntity c, short offset)
        {
            if (c.GetAttribute(3) != SeasonLength) c.SetAttribute(3, SeasonLength);
            if (c.GetAttribute(40) < 1) c.SetAttribute(40, 1);
            if (c.GetAttribute(41) != offset) c.SetAttribute(41, offset);
            if (c.GetAttribute(8) != 0) c.SetAttribute(8, 0);
            if (c.GetAttribute(31) != -1) c.SetAttribute(31, -1);
        }

        private static void DriveControllers(VM vm)
        {
            var g = vm.GlobalState;
            foreach (var ent in vm.Entities)
            {
                if (ent.Object.OBJ.GUID != ControllerGUID) continue;
                int mode = ent.GetAttribute(1);
                bool ours = g[WeatherDriven] != 0 && mode == g[WeatherDriven] - 1;
                if (mode != 3 && !ours) continue; //(the thermostat's)
                //SimiOS's weather: rain, snow or a storm (hail falls as a storm for the objects), clear otherwise - not
                //the controller's own plan (mode 3), which knows nothing of the weathers turned off
                var front = WeatherNow(vm);
                short newMode = front.kind == WeatherClear ? (short)0 : front.kind == WeatherSnow ? (short)2 : front.kind == WeatherStorm ? (short)4 : (short)1;
                ent.SetAttribute(1, newMode);
                ent.SetAttribute(2, (short)front.percent);
                g[WeatherDriven] = (short)(newMode + 1);
            }
        }

        private static double Smooth(double value)
        {
            value = Math.Clamp(value, 0, 1);
            return value * value * (3 - 2 * value);
        }

        public struct Front
        {
            public double Start, Duration, Intensity;
            public bool Snow, Storm, Hail;
        }

        /// <summary>
        /// The day's front (SimiOS's weather): a chance of one each day by season (summer 18%, autumn 48%, winter 43%,
        /// spring 38%), starting at a random hour for 4 to 12 hours; winter's are mostly snow, the others sometimes
        /// storms, and some spring and summer storms bring hail. A weather turned off in the settings gives way: snow
        /// to rain (or nothing), rain to nothing, hail to a plain storm. Seeded by the day, so every lot and every
        /// player sees the same sky.
        /// </summary>
        public static Front FrontOf(int day, int[] len, int off)
        {
            var random = new Random(unchecked(day * 31));
            var season = DayOf(day, len).Season;
            var chance = new[] { 0.18, 0.48, 0.43, 0.38 }[season];
            if (random.NextDouble() >= chance) return new Front();
            var f = new Front
            {
                Start = 1 + random.NextDouble() * 19,
                Duration = 4 + random.NextDouble() * 8,
                Intensity = 0.35 + random.NextDouble() * 0.55,
            };
            f.Snow = season == SeasonWinter && random.NextDouble() < 0.78;
            var stormChance = season == SeasonSummer ? 0.42 : season == SeasonAutumn ? 0.18 : season == SeasonSpring ? 0.22 : 0.04;
            f.Storm = !f.Snow && random.NextDouble() < stormChance;
            f.Hail = f.Storm && (season == SeasonSpring || season == SeasonSummer) && random.NextDouble() < 0.3;
            if (f.Hail && (off & WeatherHailOff) != 0) f.Hail = false;
            if (f.Snow && (off & WeatherSnowOff) != 0) f.Snow = false;
            else if (!f.Snow && (off & WeatherRainOff) != 0) return new Front();
            if (f.Hail) f.Duration = 1 + f.Duration / 6; //(a hail shower is short)
            return f;
        }

        private static double Strength(double time, int day, int[] len, int off)
        {
            var front = FrontOf(day, len, off);
            if (front.Duration == 0) return 0;
            var elapsed = time - (day * 24.0 + front.Start);
            return front.Intensity * Math.Min(Smooth(elapsed / 1.5), Smooth((front.Duration - elapsed) / 1.5));
        }

        public static int WeatherOffFlags(short[] g) => g != null && g.Length > WeatherOff ? g[WeatherOff] : 0;

        /// <summary>The weather now, from today's and yesterday's fronts (a front can run past midnight).</summary>
        public static (int kind, int percent, bool hail) WeatherNow(VM vm)
        {
            var clock = vm.Context.Clock;
            var len = Lengths(vm.GlobalState);
            var off = WeatherOffFlags(vm.GlobalState);
            int day = Days(clock);
            var time = day * 24.0 + clock.Hours + clock.Minutes / 60.0;
            var today = Strength(time, day, len, off);
            var previous = Strength(time, day - 1, len, off);
            var front = FrontOf(previous > today ? day - 1 : day, len, off);
            var percent = (int)Math.Round(Math.Max(today, previous) * 100);
            if (percent <= 5) return (WeatherClear, 0, false);
            return (front.Snow ? WeatherSnow : front.Storm ? WeatherStorm : WeatherRain, percent, front.Hail);
        }

        /// <summary>
        /// Morning fog: some days of spring, autumn and winter (rarely summer) it lies from before dawn and lifts in
        /// the morning. Percent, 0 when there is none (or fog is turned off).
        /// </summary>
        public static int FogPercent(int day, double hour, int[] len, int off)
        {
            if ((off & WeatherFogOff) != 0) return 0;
            var random = new Random(unchecked(day * 7919 + 17));
            var season = DayOf(day, len).Season;
            var chance = new[] { 0.06, 0.32, 0.2, 0.26 }[season];
            if (random.NextDouble() >= chance) return 0;
            var start = 2 + random.NextDouble() * 3;   //(sets in between 2 and 5 am)
            var end = 8 + random.NextDouble() * 4;     //(lifts between 8 am and noon)
            var thick = 0.45 + random.NextDouble() * 0.55;
            var f = thick * Math.Min(Smooth((hour - start) / 1.5), Smooth((end - hour) / 2.0));
            return (int)Math.Round(Math.Clamp(f, 0, 1) * 100);
        }

        public static int FogNowPercent(VM vm)
        {
            var clock = vm.Context.Clock;
            return FogPercent(Days(clock), clock.Hours + clock.Minutes / 60.0, Lengths(vm.GlobalState), WeatherOffFlags(vm.GlobalState));
        }

        /// <summary>
        /// The temperature (°C) on a day and hour: a mean by season (summer 26, autumn 13, winter -2, spring 14) with a
        /// day's own variation, cooler at night and in rain, colder in snow. For the calendar and the clock.
        /// </summary>
        public static int Temperature(int day, double hour, int[] len, int off)
        {
            var sd = DayOf(day, len);
            var mean = new[] { 26.0, 13.0, -2.0, 14.0 }[sd.Season];
            //the seasons blend over their first and last days
            var next = NextSeason(sd.Season, len);
            var prev = sd.Season;
            for (int i = 1; i <= 4; i++) if (len[(sd.Season + 4 - i) % 4] > 0) { prev = (sd.Season + 4 - i) % 4; break; }
            var t = (sd.Index + 0.5) / sd.Length;
            var means = new[] { 26.0, 13.0, -2.0, 14.0 };
            if (t < 0.25) mean = means[prev] + (mean - means[prev]) * (0.5 + 2 * t);
            else if (t > 0.75) mean = mean + (means[next] - mean) * (2 * t - 1.5);
            var random = new Random(unchecked(day * 104729 + 3));
            mean += random.NextDouble() * 6 - 3;
            mean += 4.5 * Math.Sin((hour - 9) / 24.0 * Math.PI * 2); //(warmest mid-afternoon, coldest before dawn)
            var front = FrontOf(day, len, off);
            if (front.Duration > 0 && hour >= front.Start && hour <= front.Start + front.Duration) mean -= front.Snow ? 2 : 3;
            return (int)Math.Round(mean);
        }

        public static int TemperatureNow(VM vm)
        {
            var clock = vm.Context.Clock;
            return Temperature(Days(clock), clock.Hours + clock.Minutes / 60.0, Lengths(vm.GlobalState), WeatherOffFlags(vm.GlobalState));
        }

        public struct Calendar
        {
            /// <summary>Day in the season (from 1), its length, the season, days to its holiday (-1: past), days to the
            /// next season, and that season.</summary>
            public int DayInSeason, Length, Season, DaysToHoliday, DaysToNextSeason, NextSeason;
            public bool Holiday, Forced, Controller;
            /// <summary>The lengths of summer, autumn, winter and spring (0: off).</summary>
            public int[] Lengths;
        }

        /// <summary>
        /// The calendar shown by the clock and the season icon: SimiOS's (globals 54..57). A season chosen on the
        /// Seasons Controller's thermostat (its attribute 0) shows instead, and its forced holiday (attribute 43, a
        /// controller calendar day) counts.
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
            var len = Lengths(vm.GlobalState);
            int days = Days(vm.Context.Clock);
            var today = DayOf(days, len);
            cal.Lengths = len;
            cal.Length = today.Length;
            cal.DayInSeason = today.Index + 1;
            cal.Season = today.Season;
            cal.NextSeason = NextSeason(today.Season, len);
            cal.DaysToNextSeason = today.Length - today.Index;
            var (h, hl) = HolidayDays(today.Length);
            cal.DaysToHoliday = today.Index <= hl ? Math.Max(0, h - today.Index) : -1;
            if (ctl != null)
            {
                cal.Controller = true;
                int mode = ctl.GetAttribute(0);
                if (mode >= 0 && mode < 4) { cal.Forced = true; cal.Season = mode; }
                int forceDay = ctl.GetAttribute(43);
                cal.Holiday = (today.Index >= h && today.Index <= hl) || (forceDay > 0 && forceDay == ControllerDay(today));
                if (cal.Holiday) cal.DaysToHoliday = 0;
            }
            return cal;
        }
    }
}
