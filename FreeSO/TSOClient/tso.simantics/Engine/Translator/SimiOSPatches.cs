using FSO.Files.Formats.IFF.Chunks;

namespace FSO.SimAntics.Engine
{
    /// <summary>
    /// SimiOS: small changes to the game's own scripts (BHAVs), made as they are assembled.
    ///
    /// Beds: the "Sleep" interaction is only offered when the Sim's energy is under 50 (the bed's "Sleep test" starts
    /// with "my energy &lt; 50"). SimiOS lets the player send a Sim to bed whenever their energy isn't full: the
    /// threshold becomes 100, and the Sim wakes as usual once their energy is back to the maximum, so a Sim who isn't
    /// tired only sleeps a short while.
    /// </summary>
    public static class SimiOSPatches
    {
        private const ushort OP_EXPRESSION = 2;
        private const byte SCOPE_MY_MOTIVES = 14, SCOPE_LITERAL = 7, OP_LESS_THAN = 1;
        private const ushort MOTIVE_ENERGY = 5;

        public static void Apply(BHAV bhav)
        {
            if (bhav?.Instructions == null) return;
            var label = bhav.ChunkLabel?.ToLowerInvariant() ?? "";
            if (label.Contains("sleep") && label.Contains("test")) SleepWhenNotTired(bhav);
        }

        /// <summary>"my energy &lt; N" (N under 100) becomes "my energy &lt; 100".</summary>
        private static void SleepWhenNotTired(BHAV bhav)
        {
            foreach (var inst in bhav.Instructions)
            {
                var o = inst.Operand;
                if (inst.Opcode != OP_EXPRESSION || o == null || o.Length < 8) continue;
                var lhsData = (ushort)(o[0] | (o[1] << 8));
                var rhsData = (short)(o[2] | (o[3] << 8));
                if (o[6] == SCOPE_MY_MOTIVES && lhsData == MOTIVE_ENERGY && o[5] == OP_LESS_THAN && o[7] == SCOPE_LITERAL
                    && rhsData > 0 && rhsData < 100)
                {
                    o[2] = 100;
                    o[3] = 0;
                }
            }
        }
    }
}
