using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;

namespace FSO.SimAntics.NetPlay.Model.Commands
{
    /// <summary>
    /// SimiOS casino: buying chips at the casino counter and playing a chip at the roulette or a slot machine.
    /// It runs as a VM command, so every player's game draws the same results from the VM's own random numbers.
    /// Chips last for the visit, as a real casino's: they are kept in the lot's state (VMTS1LotState), not in the save.
    /// </summary>
    public class VMNetCasinoCmd : VMNetCommandBodyAbstract
    {
        public enum CasinoAction : byte { BuyChips = 0, Roulette = 1, Slots = 2 }

        public CasinoAction Action;
        public short Count = 1;

        public const int CHIP_PRICE = 10;

        /// <summary>Chips held by each Sim on a lot (by object id): kept in the lot's state, so a visitor
        /// joining later has the same counts and both games draw the same results.</summary>
        private static Dictionary<short, int> Chips(VM vm)
        {
            var state = vm.TS1State;
            if (state == null) return new Dictionary<short, int>();
            return state.CasinoChips ?? (state.CasinoChips = new Dictionary<short, int>());
        }

        /// <summary>What happened, for the interface: the Sim, the action, chips left, simoleons won (or spent, negative).</summary>
        public static event Action<VM, VMAvatar, CasinoAction, int, int> OnResult;

        public static int ChipsOf(VM vm, VMAvatar sim)
        {
            if (sim == null) return 0;
            return Chips(vm).TryGetValue(sim.ObjectID, out var n) ? n : 0;
        }

        public override bool Execute(VM vm, VMAvatar caller)
        {
            if (caller == null || !vm.TS1) return false;
            var state = vm.TS1State; //(the Sim's household pays: the lot's, or a multiplayer visitor's own)
            var chips = Chips(vm);
            chips.TryGetValue(caller.ObjectID, out var held);
            int money = 0;
            switch (Action)
            {
                case CasinoAction.BuyChips:
                    var cost = Math.Max(1, (int)Count) * CHIP_PRICE;
                    if (!state.HasBudget(caller) || state.GetBudget(caller) < cost) { OnResult?.Invoke(vm, caller, Action, held, 0); return true; }
                    state.SetBudget(caller, state.GetBudget(caller) - cost);
                    held += Math.Max(1, (int)Count);
                    money = -cost;
                    break;
                case CasinoAction.Roulette:
                    if (held <= 0) { OnResult?.Invoke(vm, caller, Action, 0, 0); return true; }
                    held--;
                    //a chip on red or on a number: 1 in 37 the number (x36), 18 in 37 the colour (x2)
                    var ball = vm.Context.NextRandom(37);
                    if (ball == 0) money = CHIP_PRICE * 36;
                    else if (ball <= 18) money = CHIP_PRICE * 2;
                    break;
                case CasinoAction.Slots:
                    if (held <= 0) { OnResult?.Invoke(vm, caller, Action, 0, 0); return true; }
                    held--;
                    var spin = vm.Context.NextRandom(1000);
                    if (spin < 5) money = 500;        //jackpot, 1 in 200
                    else if (spin < 55) money = 50;   //1 in 20
                    else if (spin < 220) money = 20;  //1 in 6
                    else if (spin < 345) money = 10;  //chip back, 1 in 8
                    break;
            }
            if (money > 0 && state.HasBudget(caller)) state.SetBudget(caller, state.GetBudget(caller) + money);
            chips[caller.ObjectID] = held;
            OnResult?.Invoke(vm, caller, Action, held, money);
            return true;
        }

        #region VMSerializable Members
        public override void SerializeInto(BinaryWriter writer)
        {
            base.SerializeInto(writer);
            writer.Write((byte)Action);
            writer.Write(Count);
        }

        public override void Deserialize(BinaryReader reader)
        {
            base.Deserialize(reader);
            Action = (CasinoAction)reader.ReadByte();
            Count = reader.ReadInt16();
        }
        #endregion
    }
}
