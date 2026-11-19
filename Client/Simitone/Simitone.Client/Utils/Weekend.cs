using FSO.SimAntics;
using FSO.SimAntics.Engine;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// SimiOS: weekends. On Saturdays and Sundays (the in-game date's day of the week) there is no
    /// school bus and no carpool, and nobody is warned, fired or given lower grades for missing
    /// work or school. The Sims 1's careers have no days off of their own, so this is the same
    /// for every job. Done by skipping the car portal's routines (Portal - Car, 865A6812).
    /// </summary>
    public static class Weekend
    {
        private const uint CAR_PORTAL = 0x865A6812;

        public static bool IsWeekend(VMClock clock)
        {
            var day = WorldClock.DayOfWeek(clock);
            return day == System.DayOfWeek.Saturday || day == System.DayOfWeek.Sunday;
        }

        public static void Register()
        {
            VMThread.RoutineOverride = (entity, owner, routine) =>
            {
                if (owner?.OBJ == null || owner.OBJ.GUID != CAR_PORTAL) return null;
                var clock = entity?.Thread?.Context?.Clock;
                if (clock == null || !IsWeekend(clock)) return null;
                switch (routine)
                {
                    case 4115: return false; //check for school bus schedule: no bus today
                    case 4106: //Create Car (the morning carpool; the way home, 4121, still runs)
                    case 4119: return false; //Create School Bus
                    case 4125: //process warnings car pools ("arrives in about an hour")
                    case 4126: //warn/fire people who miss work
                    case 4117: return true; //lower all kids grades (missed school)
                    default: return null;
                }
            };
        }
    }
}
