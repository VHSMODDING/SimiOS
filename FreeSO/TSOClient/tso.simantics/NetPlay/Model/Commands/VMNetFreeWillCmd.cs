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

        public override bool Execute(VM vm, VMAvatar caller)
        {
            var state = vm.TS1State;
            if (state != null) { state.FreeWillOff = !Enabled; state.SlowNeeds = SlowNeeds; }
            return true;
        }

        //(only the machine running the lot: a visitor can't change the host's setting)
        public override bool Verify(VM vm, VMAvatar caller) => !FromNet;

        public override void SerializeInto(BinaryWriter writer)
        {
            base.SerializeInto(writer);
            writer.Write(Enabled);
            writer.Write(SlowNeeds);
        }

        public override void Deserialize(BinaryReader reader)
        {
            base.Deserialize(reader);
            Enabled = reader.ReadBoolean();
            SlowNeeds = reader.ReadBoolean();
        }
    }
}
