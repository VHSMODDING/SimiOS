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

namespace Simitone.Client.Utils
{
    /// <summary>
    /// Old age for TS1: an adult of the played family dies after a set number of in-game days.
    ///
    /// Age is measured on the lot's own calendar: the first time a Sim is seen as an adult we
    /// remember that in-game date. If the player quits without saving, the lot's date goes back
    /// with it, so ages always agree with the save. Death runs the game's own
    /// "kill person for good" routine (global 0x189), the one every TS1 death ends in: the Grim
    /// Reaper comes and the tombstone is left as usual.
    /// </summary>
    public class AgingController
    {
        private const ushort KILL_PERSON_FOR_GOOD = 0x189;

        private VM VM;
        private FAMI Family;
        private int LastDay = int.MinValue;
        private HashSet<short> Dying = new HashSet<short>();

        /// <summary>Test mode only: lifespan in days, not saved to the settings.</summary>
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

            var today = Today(VM.Context.Clock);
            if (today == LastDay) return; //check once per in-game day
            LastDay = today;

            var store = AgingStore.Get();
            var lifespan = LifespanOverride ?? Math.Max(1, settings.AdultLifespanDays);
            foreach (var avatar in VM.Context.ObjectQueries.Avatars.OfType<VMAvatar>().ToList())
            {
                if (!IsFamilyAdult(avatar)) continue;
                var id = avatar.GetPersonData(VMPersonDataVariable.NeighborId);
                if (id <= 0) continue;

                var since = store.AdultSince(id, today);
                var days = today - since;
                if (days >= lifespan && !Dying.Contains(id))
                {
                    Dying.Add(id);
                    Die(avatar);
                }
            }
            store.Save();
        }

        private bool IsFamilyAdult(VMAvatar avatar)
        {
            if (avatar.IsPet || avatar.IsChild) return false;
            if (avatar.GetPersonData(VMPersonDataVariable.IsGhost) != 0) return false;
            var family = avatar.GetPersonData(VMPersonDataVariable.TS1FamilyNumber);
            return family == Family.ChunkID || family == Family.FamilyNumber;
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
    /// The in-game date each Sim became an adult (or was first seen as one), per neighbourhood.
    /// Stored next to the settings as "aging.txt": one "neighbourhood|neighborID=day" per line.
    /// </summary>
    public class AgingStore
    {
        private static AgingStore Instance;
        private Dictionary<string, int> Since = new Dictionary<string, int>();
        private bool Dirty;
        private string Neighbourhood;

        private static string FilePath => Path.Combine(FSOEnvironment.UserDir, "aging.txt");

        public static AgingStore Get()
        {
            var store = Instance ?? (Instance = Load());
            store.Neighbourhood = Content.Get().Neighborhood.UserPath ?? "";
            return store;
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
                            store.Since[line.Substring(0, split)] = day;
                    }
                }
            }
            catch (Exception) { }
            return store;
        }

        public int AdultSince(short neighborID, int today)
        {
            var key = Neighbourhood + "|" + neighborID;
            if (!Since.TryGetValue(key, out var day) || day > today)
            {
                //first time seen as an adult, or the save went back before that date
                day = today;
                Since[key] = day;
                Dirty = true;
            }
            return day;
        }

        public void Save()
        {
            if (!Dirty) return;
            try
            {
                File.WriteAllLines(FilePath, Since.Select(x => x.Key + "=" + x.Value));
                Dirty = false;
            }
            catch (Exception) { }
        }
    }
}
