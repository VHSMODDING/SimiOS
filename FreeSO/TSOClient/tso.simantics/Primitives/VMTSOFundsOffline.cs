using FSO.SimAntics.Engine;
using FSO.SimAntics.Engine.Utils;
using FSO.SimAntics.Model.TSOPlatform;

namespace FSO.SimAntics.Primitives
{
    /// <summary>
    /// SimiOS: TSO's "transfer funds" for objects imported from The Sims Online, in a TS1 game with no
    /// money server. Money paid by the Sim comes out of the household budget, money paid to the Sim
    /// goes into it; TSO's other accounts (Maxis, object owners, roommates) are not tracked.
    /// The result is immediate (TSO waited for the server's answer).
    /// </summary>
    public class VMTSOFundsOffline : VMPrimitiveHandler
    {
        public override VMPrimitiveExitCode Execute(VMStackFrame context, VMPrimitiveOperand args)
        {
            var operand = (VMTransferFundsOperand)args;
            var amount = VMMemory.GetBigVariable(context, operand.GetAmountOwner(), (short)operand.AmountData);
            var state = context.VM.TS1State;
            var budget = state.GetBudget(context.Caller); //(a multiplayer visitor pays from their own household)

            int change = 0; //to the household budget
            switch (operand.TransferType)
            {
                case VMTransferFundsType.MeToMaxis:
                case VMTransferFundsType.DEPRICATED_ADD:
                case VMTransferFundsType.FromMeToStackObject:
                case VMTransferFundsType.MeToLotRoommates:
                    change = -amount; break;
                case VMTransferFundsType.MaxisToMe:
                case VMTransferFundsType.FromStackObjectToMe:
                    change = amount; break;
                case VMTransferFundsType.PutStackObjectCashIntoTempXL0:
                    context.Thread.TempXL[0] = 0;
                    return VMPrimitiveExitCode.GOTO_TRUE;
                case VMTransferFundsType.FromLotOwnerToMaxis:
                    change = -amount; break;
                case VMTransferFundsType.FromMaxisToLotOwner:
                    change = amount; break;
                default:
                    break; //between TSO accounts: nothing to do here
            }
            //only the household's own Sims touch its money
            if (change != 0 && !(context.Caller is VMAvatar)) change = 0;

            context.Thread.TempXL[0] = amount;
            if (budget + change < 0) return VMPrimitiveExitCode.GOTO_FALSE; //can't afford it
            if (!operand.JustTest && state.HasBudget(context.Caller) && change != 0 && !context.Thread.IsCheck) state.SetBudget(context.Caller, budget + change);
            return VMPrimitiveExitCode.GOTO_TRUE;
        }
    }
}
