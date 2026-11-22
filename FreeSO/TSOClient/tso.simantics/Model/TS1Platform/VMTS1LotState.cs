using FSO.SimAntics.Model.Platform;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics.Primitives;
using FSO.SimAntics.Utils;

namespace FSO.SimAntics.Model.TS1Platform
{
    public class VMTS1LotState : VMAbstractLotState
    {
        public SIMI SimulationInfo;
        public FAMI CurrentFamily;
        /// <summary>SimiOS casino: chips held by each Sim on this lot (object id), for the visit.</summary>
        public Dictionary<short, int> CasinoChips = new Dictionary<short, int>();
        /// <summary>
        /// SimiOS multiplayer: a visiting player's household keeps its own money on this lot. The visitor's Sims
        /// (by GUID) point to their household's key, and the key to its budget for the visit.
        /// </summary>
        public Dictionary<uint, short> VisitorOf = new Dictionary<uint, short>();
        public Dictionary<short, int> VisitorBudgets = new Dictionary<short, int>();
        /// <summary>
        /// SimiOS free will, kept with the lot so every player's game decides the same: whether the household's Sims
        /// choose actions on their own (the host's setting, see VMNetFreeWillCmd), and the actions they chose on their
        /// own lately, not chosen again before a while ((sim id &lt;&lt; 32) | (object id &lt;&lt; 16) | interaction -> tick).
        /// </summary>
        public bool FreeWillOff;
        /// <summary>SimiOS: the needs drop at 2/3 of the speed (the host's setting, sent with VMNetFreeWillCmd).</summary>
        public bool SlowNeeds;
        public Dictionary<long, uint> AutoLockout = new Dictionary<long, uint>();

        /// <summary>The visiting household this entity spends for, or null for the lot's own household.</summary>
        public short? VisitorKey(VMEntity ent)
        {
            if (!(ent is VMAvatar) || VisitorOf == null) return null;
            if (VisitorOf.TryGetValue(ent.Object.OBJ.GUID, out var key) && VisitorBudgets != null && VisitorBudgets.ContainsKey(key)) return key;
            return null;
        }

        /// <summary>The money this entity spends from: its visiting household's, or the lot household's.</summary>
        public int GetBudget(VMEntity ent)
        {
            var key = VisitorKey(ent);
            if (key != null) return VisitorBudgets[key.Value];
            return CurrentFamily?.Budget ?? 0;
        }

        /// <summary>A multiplayer visitor's Sim: they don't build, buy, sell or move things on this lot.</summary>
        public bool IsVisitor(VMEntity ent) => VisitorKey(ent) != null;

        public bool HasBudget(VMEntity ent) => VisitorKey(ent) != null || CurrentFamily != null;

        public void SetBudget(VMEntity ent, int value)
        {
            var key = VisitorKey(ent);
            if (key != null) VisitorBudgets[key.Value] = value;
            else if (CurrentFamily != null) CurrentFamily.Budget = value;
        }

        public VMTS1LotState() : base() { }
        public VMTS1LotState(int version) : base(version) { }

        public void ActivateFamily(VM vm, FAMI family)
        {
            if (family == null) return;
            vm.SetGlobalValue(9, (short)family.ChunkID);
            CurrentFamily = family;
        }

        /// <summary>
        /// Ensure all members of the family are present on the lot.
        /// Spawns missing family members at the mailbox.
        /// </summary>
        public void VerifyFamily(VM vm)
        {
            if (CurrentFamily == null)
            {
                vm.SetGlobalValue(32, 1);
                return;
            }
            vm.SetGlobalValue(32, 0);
            vm.SetGlobalValue(9, (short)CurrentFamily.ChunkID);
            //(SimiOS: only Sims still in the family: one who died or moved out is never brought back)
            var missingMembers = new HashSet<uint>(CurrentFamily.RuntimeSubset.Where(x => CurrentFamily.FamilyGUIDs.Contains(x)));
            foreach (var avatar in vm.Context.ObjectQueries.Avatars)
            {
                missingMembers.Remove(avatar.Object.OBJ.GUID);
            }

            foreach (var member in missingMembers)
            {
                var sim = vm.Context.CreateObjectInstance(member, LotView.Model.LotTilePos.OUT_OF_WORLD, LotView.Model.Direction.NORTH).Objects[0];
                ((VMAvatar)sim).SetPersonData(VMPersonDataVariable.TS1FamilyNumber, (short)CurrentFamily.ChunkID);
                var mailbox = vm.Entities.FirstOrDefault(x => (x.Object.OBJ.GUID == 0xEF121974 || x.Object.OBJ.GUID == 0x1D95C9B0));
                if (mailbox != null) VMFindLocationFor.FindLocationFor(sim, mailbox, vm.Context, VMPlaceRequestFlags.Default);
                ((VMAvatar)sim).AvatarState.Permissions = Model.TSOPlatform.VMTSOAvatarPermissions.Owner;

                vm.Scheduler.RescheduleInterrupt(sim);
            }

        }


        public override void Deserialize(BinaryReader reader)
        {
            if (reader.ReadBoolean())
            {
                SimulationInfo = new SIMI() { ChunkID = 1, ChunkLabel = "", ChunkType = "SIMI" };
                SimulationInfo.Read(null, reader.BaseStream);
            }

            //this is really only here for future networking. families should be activated (see abover) when joining lots for the first time
            var famID = reader.ReadUInt16(); 
            if (famID < 65535)
            {
                CurrentFamily = new FAMI() { ChunkID = famID, ChunkLabel = "", ChunkType = "FAMI" };
                CurrentFamily.Read(null, reader.BaseStream);
            }
            CasinoChips = new Dictionary<short, int>();
            if (Version >= 39)
            {
                var n = reader.ReadInt32();
                for (int i = 0; i < n; i++) CasinoChips[reader.ReadInt16()] = reader.ReadInt32();
            }
            VisitorOf = new Dictionary<uint, short>();
            VisitorBudgets = new Dictionary<short, int>();
            if (Version >= 40)
            {
                var n = reader.ReadInt32();
                for (int i = 0; i < n; i++) VisitorOf[reader.ReadUInt32()] = reader.ReadInt16();
                n = reader.ReadInt32();
                for (int i = 0; i < n; i++) VisitorBudgets[reader.ReadInt16()] = reader.ReadInt32();
            }
            FreeWillOff = false;
            AutoLockout = new Dictionary<long, uint>();
            if (Version >= 41)
            {
                FreeWillOff = reader.ReadBoolean();
                var n = reader.ReadInt32();
                for (int i = 0; i < n; i++) AutoLockout[reader.ReadInt64()] = reader.ReadUInt32();
            }
            SlowNeeds = Version >= 42 && reader.ReadBoolean();
        }

        public override void SerializeInto(BinaryWriter writer)
        {
            writer.Write(SimulationInfo != null);
            SimulationInfo?.Write(null, writer.BaseStream);
            writer.Write(CurrentFamily?.ChunkID ?? 65535);
            if (CurrentFamily != null) CurrentFamily.Write(null, writer.BaseStream);
            var chips = CasinoChips ?? new Dictionary<short, int>();
            writer.Write(chips.Count);
            foreach (var c in chips.OrderBy(x => x.Key)) { writer.Write(c.Key); writer.Write(c.Value); }
            var of = VisitorOf ?? new Dictionary<uint, short>();
            writer.Write(of.Count);
            foreach (var v in of.OrderBy(x => x.Key)) { writer.Write(v.Key); writer.Write(v.Value); }
            var budgets = VisitorBudgets ?? new Dictionary<short, int>();
            writer.Write(budgets.Count);
            foreach (var b in budgets.OrderBy(x => x.Key)) { writer.Write(b.Key); writer.Write(b.Value); }
            writer.Write(FreeWillOff);
            var lockout = AutoLockout ?? new Dictionary<long, uint>();
            writer.Write(lockout.Count);
            foreach (var l in lockout.OrderBy(x => x.Key)) { writer.Write(l.Key); writer.Write(l.Value); }
            writer.Write(SlowNeeds);
        }

        public override void Tick(VM vm, object owner)
        {
        }

        public void UpdateSIMI(VM vm)
        {
            if (SimulationInfo == null) return;

            var objValue = VMArchitectureStats.GetObjectValue(vm);
            SimulationInfo.ArchitectureValue = VMArchitectureStats.GetArchValue(vm.Context.Architecture) + objValue.Item2;
            SimulationInfo.ObjectsValue = objValue.Item1;
            SimulationInfo.Version = 0x3E;
            SimulationInfo.GlobalData = vm.GlobalState;
        }

        public override void ActivateValidator(VM vm)
        {
            Validator = new VMDefaultValidator(vm);
        }
    }
}
