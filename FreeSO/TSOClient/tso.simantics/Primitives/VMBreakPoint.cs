using FSO.SimAntics.Engine;
using FSO.Files.Utils;
using FSO.SimAntics.Engine.Scopes;
using System.IO;

namespace FSO.SimAntics.Primitives
{
    // Generally something bad has happened when this is called.

    public class VMBreakPoint : VMPrimitiveHandler
    {
        public override VMPrimitiveExitCode Execute(VMStackFrame context, VMPrimitiveOperand args)
        {
            // The TS1 rabbit's move setup has error breakpoints which point back to
            // themselves when a reserved tile cannot be reached. With no debugger
            // attached, taking that branch freezes its thread. Fail this move so
            // the main routine can release control and try again later.
            var instruction = context.GetCurrentInstruction();
            if (context.VM.TS1 && context.Routine.ID == 4100 &&
                instruction.TruePointer == context.InstructionPointer &&
                string.Equals(Path.GetFileNameWithoutExtension(context.CodeOwner?.Resource?.Name),
                    "BunnyRabbit", System.StringComparison.OrdinalIgnoreCase))
                return VMPrimitiveExitCode.GOTO_FALSE;

            //todo: check condition
            return VMPrimitiveExitCode.GOTO_TRUE;
        }
    }

    public class VMBreakPointOperand : VMPrimitiveOperand
    {
        public short Data { get; set; }
        public VMVariableScope Scope { get; set; }

        #region VMPrimitiveOperand Members
        public void Read(byte[] bytes)
        {
            using (var io = IoBuffer.FromBytes(bytes, ByteOrder.LITTLE_ENDIAN))
            {
                Data = io.ReadInt16();
                Scope = (VMVariableScope)io.ReadUInt16();
            }
        }

        public void Write(byte[] bytes)
        {
            using (var io = new BinaryWriter(new MemoryStream(bytes)))
            {
                io.Write(Data);
                io.Write((ushort)Scope);
            }
        }
        #endregion
    }
}
