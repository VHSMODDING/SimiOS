namespace FSO.SimAntics.Utils
{
    /// <summary>
    /// SimiOS: Superstar's fame. A Sim's fame score (person data 80, kept between 1 and 1000 by the game's scripts)
    /// gives their star power (person data 81): 0 to 10 half stars. TS1's engine did this itself (generic calls 34
    /// "promote fame if needed" and 36 "demote fame if needed"); the thresholds are not in the game's data.
    /// </summary>
    public static class VMTS1Fame
    {
        /// <summary>
        /// The fame score each star power starts at (index = half stars). The daily decay per level in
        /// ControllerStudioLot's tuning (2, 2, 2, 8, 9, 10, 30, 40, 55, 35) matches the same table.
        /// </summary>
        public static readonly short[] Thresholds = { 0, 2, 9, 21, 40, 75, 125, 200, 325, 550, 900 };

        public static short StarsFor(short score)
        {
            short stars = 0;
            while (stars < Thresholds.Length - 1 && score >= Thresholds[stars + 1]) stars++;
            return stars;
        }

        /// <summary>The star power after a promotion check (only up) or a demotion check (only down).</summary>
        public static short StarsAfter(short stars, short score, bool promote)
        {
            var target = StarsFor(score);
            if (promote) return target > stars ? target : stars;
            return target < stars ? target : stars;
        }
    }
}
