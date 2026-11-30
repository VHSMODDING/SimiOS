using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics.Engine;
using FSO.SimAntics.Primitives;

namespace FSO.SimAntics
{
    public class VMRoutine
    {
        public VMRoutine(){
        }

        public byte Type;
        public VMInstruction[] Instructions;
        public ushort Locals;
        public ushort Arguments;
        public ushort ID;

        /** Run time info **/
        public VMFunctionRTI Rti;

        public BHAV Chunk;
        public uint RuntimeVer;
        /// <summary>SimiOS: written for TSO, so its primitives come from VMContext.TSOPrimitives.</summary>
        public bool TSOCode;

        public virtual VMPrimitiveExitCode Execute(VMStackFrame frame, out VMInstruction instruction)
        {
            instruction = frame.GetCurrentInstruction();
            var opcode = instruction.Opcode;

            if ((opcode == 4178 || opcode == 4181 || opcode == 4103) && frame.VM.TS1)
            {
                //SimiOS: the Seasons Controller's seasons follow SimiOS's calendar (VMSeasons)
                var hooked = FSO.SimAntics.Utils.VMSeasons.RoutineHook(frame, opcode, instruction.Operand as Primitives.VMSubRoutineOperand);
                if (hooked != null) return hooked.Value;
            }

            if (opcode >= 4096 && opcode < 8192 && VMThread.RoutineOverride != null)
            {
                //SimiOS: some private routines can be skipped (weekends: no carpool)
                var skip = VMThread.RoutineOverride(frame.Caller, frame.CodeOwner, opcode);
                if (skip != null) return skip.Value ? VMPrimitiveExitCode.GOTO_TRUE : VMPrimitiveExitCode.GOTO_FALSE;
            }

            if (opcode >= 256)
            {
                frame.Thread.ExecuteSubRoutine(frame, opcode, (VMSubRoutineOperand)instruction.Operand);
                return VMPrimitiveExitCode.CONTINUE;
            }


            var primitive = (TSOCode ? VMContext.TSOPrimitives : VMContext.Primitives)[opcode];
            if (primitive == null)
            {
                return VMPrimitiveExitCode.GOTO_TRUE;
            }

            VMPrimitiveHandler handler = primitive.GetHandler();
            return handler.Execute(frame, instruction.Operand);
        }
    }


    public class VMFunctionRTI
    {
        public string Name;
    }
}
