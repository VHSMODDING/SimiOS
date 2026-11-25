using System.IO;

namespace FSO.SimAntics.NetPlay.Model.Commands
{
    /// <summary>
    /// Causes a sim to begin being deleted. Can be user initiated, but they will be disconnected when their sim is fully gone.
    /// </summary>
    public class VMNetSimLeaveCmd : VMNetCommandBodyAbstract
    {
        public override bool Execute(VM vm, VMAvatar sim)
        {
            //A player sharing the resident household relinquishes the Sim when
            //they disconnect. The resident stays at home; only visiting Sims leave.
            if (sim != null && vm.TS1 && vm.TS1State?.CurrentFamily?.FamilyGUIDs is uint[] family
                && System.Array.IndexOf(family, sim.Object.OBJ.GUID) >= 0)
            {
                vm.Context.ObjectQueries.RemoveAvatarPersist(sim.PersistID);
                sim.PersistID = 0;
                return true;
            }
            if (sim != null && !sim.Dead)
            {
                // the user has left the lot with their sim still on it...
                // force leave lot. generate an action with incredibly high priority and cancel current

                sim.UserLeaveLot();
            }
            return true;
        }

        #region VMSerializable Members
        public override void SerializeInto(BinaryWriter writer)
        {
            base.SerializeInto(writer);
        }

        public override void Deserialize(BinaryReader reader)
        {
            base.Deserialize(reader);
        }
        #endregion
    }
}
