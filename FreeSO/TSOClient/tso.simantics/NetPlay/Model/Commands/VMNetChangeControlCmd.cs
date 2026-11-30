using System.IO;
using System.Linq;

namespace FSO.SimAntics.NetPlay.Model.Commands
{
    public class VMNetChangeControlCmd : VMNetCommandBodyAbstract
    {
        public short TargetID;

        public override bool Execute(VM vm, VMAvatar caller)
        {
            //switch this client's controlled sim to another
            //only used for TS1.

            //not suitable for networking right now. If you want to do anything weird with ts1 multiplayer, needs these additions:
            // - block stealing sims controlled by others
            // - block assuming control of npcs (this is enforced by simios ui)
            // - multiplayer handling of "selected sim" global

            var target = vm.GetObjectById(TargetID);
            if (target == null || target is VMGameObject) return false;

            //SimiOS multiplayer: never take a Sim someone else controls, and a visitor only
            //controls the Sims of their own household
            //(player ids start at 65537: the local player, 70001+ visitors; lower ones are leftovers)
            if (target.PersistID >= 65537 && target.PersistID != ActorUID) return false;
            var current = vm.TS1State?.CurrentFamily;
            //(only a player joining over the network, 70001+: the local player arriving on a visit may still hold the
            //resident who was selected when the house was saved, and must get their own household back)
            if (ActorUID > 65537 && caller != null && current != null && target is VMAvatar
                && !current.FamilyGUIDs.Contains(caller.Object.OBJ.GUID) && current.FamilyGUIDs.Contains(target.Object.OBJ.GUID))
                return false; //a visitor never takes the residents of the lot

            if (caller != null && caller.PersistID == ActorUID)
            {
                //relinquish previous control
                vm.Context.ObjectQueries.RemoveAvatarPersist(caller.PersistID);
                caller.PersistID = 0;
            }

            target.PersistID = ActorUID;
            vm.Context.ObjectQueries.RegisterAvatarPersist((VMAvatar)target, target.PersistID);
            vm.SetGlobalValue(3, target.ObjectID);

            // The command is replayed on every client. Only the player who changed
            // Sim should have their camera moved.
            if (VM.UseWorld && ActorUID == vm.MyUID)
            {
                vm.Context.World.CenterTo(target.WorldUI);
            }

            return true;
        }

        public override bool Verify(VM vm, VMAvatar caller)
        {
            return vm.TS1;
        }

        #region VMSerializable Members

        public override void SerializeInto(BinaryWriter writer)
        {
            base.SerializeInto(writer);
            writer.Write(TargetID);
        }

        public override void Deserialize(BinaryReader reader)
        {
            base.Deserialize(reader);
            TargetID = reader.ReadInt16();
        }

        #endregion
    }
}
