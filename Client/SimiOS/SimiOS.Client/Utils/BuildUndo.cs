using FSO.SimAntics;
using FSO.SimAntics.Marshals;
using FSO.SimAntics.NetPlay;
using FSO.SimAntics.NetPlay.Drivers;
using FSO.SimAntics.NetPlay.Model;
using FSO.SimAntics.NetPlay.Model.Commands;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Build and buy mode undo: the last 5 changes (building, painting, buying, moving, selling, bulldozing) can be
    /// taken back. Before each one, the lot is saved whole (as the game does to resync a lot) with the household's
    /// money; undoing loads it back through a state sync command, so a host's visitors get it too.
    /// Only where this machine runs the lot (not when visiting someone else's).
    /// </summary>
    public static class BuildUndo
    {
        public const int MAX = 5;
        private const double GROUP_SECONDS = 0.5; //(a drag sending several commands is one change)

        private class Snapshot
        {
            //(as bytes: the marshal itself shares arrays with the live lot, so it would change with it)
            public byte[] State;
            public int? Budget;
        }

        private static byte[] Freeze(VMMarshal state)
        {
            using (var mem = new System.IO.MemoryStream())
            {
                using (var writer = new System.IO.BinaryWriter(mem)) state.SerializeInto(writer);
                return mem.ToArray();
            }
        }

        private static VMMarshal Thaw(byte[] data)
        {
            var state = new VMMarshal();
            using (var reader = new System.IO.BinaryReader(new System.IO.MemoryStream(data))) state.Deserialize(reader);
            return state;
        }

        private static List<Snapshot> History = new List<Snapshot>();
        private static VM Current;
        private static VMNetDriver Driver; //(this machine runs the lot when it is a server driver)
        private static DateTime LastSave;

        public static event Action Changed;
        public static bool CanUndo => History.Count > 0 && Current != null;

        /// <summary>A new lot: an empty history, watching this lot's commands.</summary>
        public static void Attach(VM vm, VMNetDriver driver)
        {
            Current = vm;
            Driver = driver;
            History.Clear();
            VM.OnSendCommand = OnSend;
            Changed?.Invoke();
        }

        private static bool IsChange(VMNetCommandBodyAbstract cmd) =>
            cmd is VMNetArchitectureCmd || cmd is VMNetBuyObjectCmd || cmd is VMNetDeleteObjectCmd || cmd is VMNetMoveObjectCmd
            || cmd is VMNetPlaceInventoryCmd || cmd is VMNetSendToInventoryCmd;

        private static void OnSend(VM vm, VMNetCommandBodyAbstract cmd)
        {
            if (vm != Current || !IsChange(cmd) || !(Driver is VMServerDriver)) return;
            var now = DateTime.Now;
            var grouped = (now - LastSave).TotalSeconds < GROUP_SECONDS && History.Count > 0;
            LastSave = now;
            if (grouped) return;
            try
            {
                History.Add(new Snapshot { State = Freeze(vm.Save()), Budget = vm.TS1State?.CurrentFamily?.Budget });
                if (History.Count > MAX) History.RemoveAt(0);
                TestMode.Log("undo: saved before " + cmd.GetType().Name + " (" + History.Count + " in history)");
            }
            catch (Exception e)
            {
                TestMode.Log("undo: could not save the lot: " + e.Message);
            }
            Changed?.Invoke();
        }

        /// <summary>Takes back the last change.</summary>
        public static void Undo()
        {
            var vm = Current;
            if (vm == null || History.Count == 0 || !(Driver is VMServerDriver)) return;
            var snap = History[History.Count - 1];
            History.RemoveAt(History.Count - 1);
            vm.SendCommand(new VMStateSyncCmd { State = Thaw(snap.State), Run = true });
            if (snap.Budget != null && vm.TS1State?.CurrentFamily != null) vm.TS1State.CurrentFamily.Budget = snap.Budget.Value;
            LastSave = DateTime.MinValue;
            TestMode.Log("undo: lot restored (" + History.Count + " left)");
            Changed?.Invoke();
        }
    }
}
