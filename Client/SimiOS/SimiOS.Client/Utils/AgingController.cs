using FSO.Client;
using FSO.Common;
using FSO.Content;
using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics;
using FSO.SimAntics.Engine;
using FSO.SimAntics.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Ages for TS1: children of the played family grow up, adults grow old, elders die of old
    /// age, each after a set number of in-game days. Growing up and growing old ask for the new
    /// head in a small carousel of heads of the Sim's gender (old faces for elders).
    ///
    /// Ages are measured on the lot's own calendar: the first time a Sim is seen at an age we
    /// remember that in-game date. If the player quits without saving, the lot's date goes back
    /// with it, so ages always agree with the save. Death runs the game's own
    /// "kill person for good" routine (global 0x189), the one every TS1 death ends in: the Grim
    /// Reaper comes and the tombstone is left as usual.
    /// </summary>
    public class AgingController
    {
        private const ushort KILL_PERSON_FOR_GOOD = 0x189;
        private const uint ADULT_TEMPLATE = 0x7FD96B54; //plain adult Sim, to preview a grown-up body

        private VM VM;
        private FAMI Family;
        private int LastDay = int.MinValue;
        private HashSet<short> Dying = new HashSet<short>();
        private HashSet<short> Changing = new HashSet<short>();
        private Queue<Action> Pending = new Queue<Action>();
        private bool DialogOpen;
        private Random Rand = new Random();

        /// <summary>Test mode only: every stage lasts this many days, not saved to the settings.</summary>
        public static int? LifespanOverride;

        /// <summary>Re-check ages now instead of at the next in-game day.</summary>
        public void ForceCheck() { LastDay = int.MinValue; }

        public AgingController(VM vm, FAMI family)
        {
            VM = vm;
            Family = family;
        }

        public void Update()
        {
            var settings = GlobalSettings.Default;
            if (!settings.AgingEnabled || Family == null || VM == null || !VM.Ready) return;
            ShowNext();

            var today = Today(VM.Context.Clock);
            if (today == LastDay) return; //check once per in-game day
            LastDay = today;

            var store = AgingStore.Get();
            var childhood = LifespanOverride ?? Math.Max(1, settings.ChildhoodDays);
            var adulthood = LifespanOverride ?? Math.Max(1, settings.AdultLifespanDays);
            var oldAge = LifespanOverride ?? Math.Max(1, settings.ElderDays);
            foreach (var avatar in VM.Context.ObjectQueries.Avatars.OfType<VMAvatar>().ToList())
            {
                //the household's pets: the same look all their life, then they pass away
                if (avatar.IsPet && IsFamilyPet(avatar))
                {
                    var petId = avatar.GetPersonData(VMPersonDataVariable.NeighborId);
                    if (petId > 0 && !Dying.Contains(petId) && today - store.Since(petId, "pet", today) >= adulthood + oldAge)
                    {
                        Dying.Add(petId);
                        PetPassesAway(avatar, petId);
                    }
                    continue;
                }
                if (!IsFamilySim(avatar)) continue;
                var id = avatar.GetPersonData(VMPersonDataVariable.NeighborId);
                if (id <= 0 || Dying.Contains(id) || Changing.Contains(id)) continue;

                if (avatar.IsChild)
                {
                    if (today - store.Since(id, "child", today) >= childhood)
                    {
                        Changing.Add(id);
                        Pending.Enqueue(() => GrowUp(avatar, id));
                    }
                }
                else if (store.Has(id, "elder") || AgeChange.HasElderHead(avatar))
                {
                    var elderSince = store.Since(id, "elder", today);
                    if (today - elderSince >= oldAge + ExtraElderDays(id, elderSince))
                    {
                        Dying.Add(id);
                        Die(avatar);
                    }
                }
                else if (today - store.Since(id, "", today) >= adulthood)
                {
                    Changing.Add(id);
                    Pending.Enqueue(() => GrowOld(avatar, id));
                }
            }
            store.Save();
        }

        /// <summary>
        /// An elder does not die exactly when the old-age days run out: 0 to 15 more days, drawn for each Sim.
        /// Derived from who they are and when they became elder, so the same on every load and on both
        /// players' machines (no random state to save or send).
        /// </summary>
        public static int ExtraElderDays(int id, int elderSince)
        {
            if (LifespanOverride != null) return 0; //(tests use exact lifespans)
            unchecked
            {
                uint h = (uint)id * 2654435761u ^ (uint)elderSince * 40503u;
                h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
                return (int)(h % 16);
            }
        }

        /// <summary>One head choice at a time, with the game paused meanwhile.</summary>
        private void ShowNext()
        {
            if (DialogOpen || Pending.Count == 0) return;
            DialogOpen = true;
            Pending.Dequeue()();
        }

        private void GrowUp(VMAvatar avatar, short id)
        {
            var body = AgeChange.RandomAdultBody(avatar, Rand);
            var heads = AgeChange.Heads(avatar, false);
            if (body == null || heads.Count == 0) { Done(id); return; }
            var female = AgeChange.IsFemale(avatar);
            Ask(id, avatar.Name + Lang.T(" devient adulte : choisissez sa tête", " grows up: choose a head"),
                ADULT_TEMPLATE, female, heads, AgeChange.BodyOutfit(body, female), Lang.T("Au hasard", "Random"), (res) =>
                {
                    var head = heads[res >= 0 ? res % heads.Count : Rand.Next(heads.Count)];
                    AgeChange.GrowUp(avatar, VM.Context, body, head.Item1, head.Item2, Rand);
                    var store = AgingStore.Get();
                    store.Set(id, "", Today(VM.Context.Clock));
                    store.Remove(id, "child");
                    store.Save();
                });
        }

        private void GrowOld(VMAvatar avatar, short id)
        {
            var heads = AgeChange.Heads(avatar, true);
            var female = AgeChange.IsFemale(avatar);
            Ask(id, avatar.Name + Lang.T(" prend de l'âge : choisissez sa tête", " is getting older: choose a head"),
                avatar.Object.OBJ.GUID, female, heads, null, Lang.T("Garder", "Keep"), (res) =>
                {
                    if (res >= 0) AgeChange.SetHead(avatar, heads[res % heads.Count].Item1, heads[res % heads.Count].Item2);
                    var store = AgingStore.Get();
                    store.Set(id, "elder", Today(VM.Context.Clock));
                    store.Save();
                });
        }

        private void Ask(short id, string caption, uint baseGUID, bool female, List<Tuple<string, string>> heads, FSO.Vitaboy.Outfit body, string cancel, Action<short> apply)
        {
            var screen = GameFacade.Screens.CurrentUIScreen as SimiOS.Client.UI.Screens.TS1GameScreen;
            var speed = Math.Max(1, Math.Min(3, VM.SpeedMultiplier));
            screen?.ChangeSpeedTo(0);
            var alert = new SimiOS.Client.UI.Panels.LotControls.UISelectSkinAlert(caption, VM, baseGUID, female ? "fa" : "ma",
                heads.Select(x => x.Item1).ToList(), heads.Select(x => x.Item2).ToList(), body, Lang.T("Choisir", "Choose"), cancel);
            Current = alert;
            alert.OnResult += (res) =>
            {
                try { apply(res); } catch (Exception e) { Console.WriteLine("Age change failed: " + e); }
                alert.NPanel.CleanupLastWorld();
                Current = null;
                Done(id);
                screen?.ChangeSpeedTo(speed);
            };
            FSO.Client.UI.Framework.UIScreen.GlobalShowDialog(alert, true);
        }

        /// <summary>Test mode: the head choice on screen, if any.</summary>
        public static SimiOS.Client.UI.Panels.LotControls.UISelectSkinAlert Current;

        private void Done(short id)
        {
            DialogOpen = false;
            Changing.Remove(id);
        }

        private bool IsFamilySim(VMAvatar avatar)
        {
            if (avatar.IsPet) return false;
            if (avatar.GetPersonData(VMPersonDataVariable.IsGhost) != 0) return false;
            var family = avatar.GetPersonData(VMPersonDataVariable.TS1FamilyNumber);
            return family == Family.ChunkID || family == Family.FamilyNumber;
        }

        private bool IsFamilyPet(VMAvatar avatar)
        {
            var family = avatar.GetPersonData(VMPersonDataVariable.TS1FamilyNumber);
            return family == Family.ChunkID || family == Family.FamilyNumber || Family.FamilyGUIDs.Contains(avatar.Object.OBJ.GUID);
        }

        /// <summary>A pet's life is over: it leaves the household and the lot, with a word for the player.</summary>
        private void PetPassesAway(VMAvatar pet, short id)
        {
            var name = pet.Name;
            var screen = FSO.Client.GameFacade.Screens.CurrentUIScreen as SimiOS.Client.UI.Screens.TS1GameScreen;
            screen?.Notifications?.Add(Lang.T("Adieu, " + name, "Goodbye, " + name),
                Lang.T(name + " s'est éteint paisiblement après une longue vie auprès de sa famille.", name + " passed away peacefully after a long life with the family."));
            var guid = pet.Object.OBJ.GUID;
            Family.FamilyGUIDs = Family.FamilyGUIDs.Where(x => x != guid).ToArray();
            if (Family.RuntimeSubset != null) Family.RuntimeSubset = Family.RuntimeSubset.Where(x => x != guid).ToArray();
            var neighbour = FSO.Content.Content.Get().Neighborhood.GetNeighborByID(id);
            if (neighbour?.PersonData != null) neighbour.PersonData[(int)VMPersonDataVariable.TS1FamilyNumber] = 0;
            try { pet.Delete(true, VM.Context); } catch (Exception) { }
            TestMode.Log("aging: pet " + name + " passed away");
        }

        private void Die(VMAvatar avatar)
        {
            var kill = avatar.GetRoutineWithOwner(KILL_PERSON_FOR_GOOD, VM.Context);
            if (kill?.routine == null) return;
            avatar.Thread.EnqueueAction(new VMQueuedAction
            {
                Callee = avatar,
                StackObject = avatar,
                CodeOwner = kill.owner,
                ActionRoutine = kill.routine,
                Name = "Old Age",
                Args = new short[kill.routine.Arguments],
                Priority = (short)VMQueuePriority.Maximum,
                Flags = FSO.Files.Formats.IFF.Chunks.TTABFlags.FSOSkipPermissions,
                Mode = VMQueueMode.Normal
            });
        }

        /// <summary>
        /// A day number for the in-game date, so dates can be subtracted.
        /// </summary>
        public static int Today(VMClock clock)
        {
            try
            {
                return (int)(new DateTime(Math.Max(1, clock.Year), Math.Max(1, Math.Min(12, clock.Month)), 1)
                    .AddDays(Math.Max(0, clock.DayOfMonth - 1)) - new DateTime(1, 1, 1)).TotalDays;
            }
            catch (ArgumentOutOfRangeException)
            {
                return (clock.Year * 12 + clock.Month) * 31 + clock.DayOfMonth;
            }
        }
    }

    /// <summary>
    /// The in-game date each Sim reached its age (or was first seen at it), per neighbourhood.
    /// Stored next to the settings as "aging.txt", one "neighbourhood|neighborID[|age]=day" per
    /// line: no age for adults, "child" and "elder" otherwise.
    /// </summary>
    public class AgingStore
    {
        private static AgingStore Instance;
        private Dictionary<string, int> Days = new Dictionary<string, int>();
        private bool Dirty;
        private string Neighbourhood;

        private static string FilePath => Path.Combine(FSOEnvironment.UserDir, "aging.txt");

        public static AgingStore Get()
        {
            var store = Instance ?? (Instance = Load());
            store.Neighbourhood = Relative(Content.Get().Neighborhood.UserPath ?? "");
            return store;
        }

        /// <summary>
        /// The neighbourhood's folder relative to the player's data folder ("Saves/save-.../", "UserData/"), so the
        /// ages survive the data folder moving (into the app, another install folder). Older absolute keys convert.
        /// </summary>
        private static string Relative(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            var p = path.Replace('\\', '/');
            var root = FSOEnvironment.UserDir.Replace('\\', '/');
            if (p.StartsWith(root)) return p.Substring(root.Length);
            var saves = p.LastIndexOf("/Saves/");
            if (saves >= 0) return p.Substring(saves + 1);
            var ud = p.LastIndexOf("/UserData");
            if (ud >= 0) return p.Substring(ud + 1);
            return p;
        }

        private static AgingStore Load()
        {
            var store = new AgingStore();
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        var split = line.LastIndexOf('=');
                        if (split > 0 && int.TryParse(line.Substring(split + 1), out var day))
                        {
                            var key = line.Substring(0, split);
                            var bar = key.IndexOf('|');
                            if (bar > 0) key = Relative(key.Substring(0, bar)) + key.Substring(bar);
                            store.Days[key] = day;
                        }
                    }
                }
            }
            catch (Exception) { }
            return store;
        }

        private string Key(short neighborID, string age) =>
            Neighbourhood + "|" + neighborID + (string.IsNullOrEmpty(age) ? "" : "|" + age);

        public bool Has(short neighborID, string age) => Days.ContainsKey(Key(neighborID, age));

        /// <summary>The day the Sim reached this age, if known (does not record anything).</summary>
        public int? Peek(short neighborID, string age) => Days.TryGetValue(Key(neighborID, age), out var day) ? day : (int?)null;

        /// <summary>The day the Sim reached this age: today if it was never seen at it, or if the
        /// save went back before that date.</summary>
        public int Since(short neighborID, string age, int today)
        {
            var key = Key(neighborID, age);
            if (!Days.TryGetValue(key, out var day) || day > today)
            {
                day = today;
                Days[key] = day;
                Dirty = true;
            }
            return day;
        }

        public void Set(short neighborID, string age, int day)
        {
            Days[Key(neighborID, age)] = day;
            Dirty = true;
        }

        public void Remove(short neighborID, string age)
        {
            if (Days.Remove(Key(neighborID, age))) Dirty = true;
        }

        public void Save()
        {
            if (!Dirty) return;
            try
            {
                File.WriteAllLines(FilePath, Days.Select(x => x.Key + "=" + x.Value));
                Dirty = false;
            }
            catch (Exception) { }
        }
    }
}
