using System.IO;

namespace FSO.SimAntics.NetPlay.Model.Commands
{
    /// <summary>
    /// SimiOS: the household Sims' free will on or off, for the whole lot. Sent by the machine running the lot (the
    /// host, or a solo player) when the lot loads and when the setting changes; it goes into the lot's state, so a
    /// visitor's game decides exactly as the host's (two settings would make the games drift apart).
    /// It also carries the needs' speed (slow needs), for the same reason.
    /// </summary>
    public class VMNetFreeWillCmd : VMNetCommandBodyAbstract
    {
        public bool Enabled = true;
        public bool SlowNeeds;
        /// <summary>SimiOS's seasons setting turned off: "The Sims: Seasons" objects see no seasons (see VMSeasons).</summary>
        public bool SeasonsOff;
        /// <summary>The length of summer, autumn, winter and spring in days (0: off), and the weathers turned off.</summary>
        public short[] SeasonDays;
        public short WeatherOff;
        /// <summary>The calendar shift that keeps today's season (VMSeasons.ShiftKeeping).</summary>
        public short CalendarShift;

        public override bool Execute(VM vm, VMAvatar caller)
        {
            var state = vm.TS1State;
            if (state != null) { state.FreeWillOff = !Enabled; state.SlowNeeds = SlowNeeds; }
            if (vm.TS1)
            {
                if (SeasonDays != null) Utils.VMSeasons.SetCalendar(vm, SeasonDays, WeatherOff, CalendarShift);
                Utils.VMSeasons.SetOff(vm, SeasonsOff);
            }
            return true;
        }

        //(only the machine running the lot: a visitor can't change the host's setting)
        public override bool Verify(VM vm, VMAvatar caller) => !FromNet;

        public override void SerializeInto(BinaryWriter writer)
        {
            base.SerializeInto(writer);
            writer.Write(Enabled);
            writer.Write(SlowNeeds);
            writer.Write(SeasonsOff);
            writer.Write(SeasonDays != null);
            if (SeasonDays != null)
            {
                for (int i = 0; i < 4; i++) writer.Write(SeasonDays[i]);
                writer.Write(WeatherOff);
                writer.Write(CalendarShift);
            }
        }

        public override void Deserialize(BinaryReader reader)
        {
            base.Deserialize(reader);
            Enabled = reader.ReadBoolean();
            SlowNeeds = reader.ReadBoolean();
            if (reader.BaseStream.Position < reader.BaseStream.Length) SeasonsOff = reader.ReadBoolean();
            if (reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean())
            {
                SeasonDays = new short[4];
                for (int i = 0; i < 4; i++) SeasonDays[i] = reader.ReadInt16();
                WeatherOff = reader.ReadInt16();
                CalendarShift = reader.ReadInt16();
            }
        }
    }
}
