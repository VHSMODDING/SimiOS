using FSO.SimAntics.Engine;
using FSO.SimAntics.Model;
using FSO.SimAntics.Primitives;
using System.Collections.Generic;

namespace FSO.SimAntics.Utils
{
    /// <summary>
    /// Recognises TS1's "you are about to leave the lot" questions (taxi, trolley, vacation...)
    /// without relying on their text or on a list of objects: the "yes" answer of the dialog leads,
    /// a few steps further in the script, to the "change to lot" call.
    /// </summary>
    public static class VMTravelDetect
    {
        private const int MAX_STEPS = 200, MAX_DEPTH = 2;

        //the leaving question of TS1's vehicles (trolley, taxi, vacation wagon, studio car, magic
        //wagon): asked by the vehicle object itself, in its routine 0x1007, second instruction.
        //(Its "yes" only lets the vehicle go on; the map and the lot change come from another object.)
        private const ushort VEHICLE_LEAVE_ROUTINE = 0x1007;

        public static bool IsTravelQuestion(VMStackFrame frame)
        {
            var owner = frame.CodeOwner;
            var label = owner?.OBJ?.ChunkLabel ?? "";
            if (label.StartsWith("Car -") && frame.Routine?.ID == VEHICLE_LEAVE_ROUTINE && frame.InstructionPointer == 1
                && frame.Caller is VMAvatar)
                return true;
            return YesLeadsToLotChange(frame);
        }

        public static bool YesLeadsToLotChange(VMStackFrame frame)
        {
            var routine = frame.Routine;
            if (routine?.Instructions == null || frame.InstructionPointer >= routine.Instructions.Length) return false;
            var dialog = routine.Instructions[frame.InstructionPointer];
            var seen = new HashSet<(VMRoutine, int)>();
            var steps = new int[] { 0 };

            //the question is often asked by a sub-routine that just returns the answer: follow the
            //"yes" path, then where its returns lead in the calling routines
            var starts = new List<int> { dialog.TruePointer };
            var stack = frame.Thread?.Stack;
            var level = stack?.IndexOf(frame) ?? -1;
            for (int up = 0; up <= MAX_DEPTH; up++)
            {
                bool retTrue = false, retFalse = false;
                foreach (var start in starts)
                {
                    if (Search(frame, routine, start, 0, seen, steps, ref retTrue, ref retFalse)) return true;
                }
                level--;
                if (stack == null || level < 0 || (!retTrue && !retFalse)) return false;
                var parent = stack[level];
                routine = parent.Routine;
                if (routine?.Instructions == null || parent.InstructionPointer >= routine.Instructions.Length) return false;
                var call = routine.Instructions[parent.InstructionPointer];
                starts = new List<int>();
                if (retTrue) starts.Add(call.TruePointer);
                if (retFalse) starts.Add(call.FalsePointer);
                frame = parent;
            }
            return false;
        }

        private static bool IsLotChoice(VMInstruction inst)
        {
            if (inst.Operand is VMGenericTS1CallOperand call && call.Call == VMGenericTS1CallMode.ChangeToLotInTemp0) return true;
            //the map to pick downtown, vacation, studio or magic town lots
            if (inst.Operand is VMDialogOperand dialog)
            {
                switch (dialog.Type)
                {
                    case VMDialogType.TS1Neighborhood:
                    case VMDialogType.TS1Vacation:
                    case VMDialogType.TS1StudioTown:
                    case VMDialogType.TS1Magictown:
                        return true;
                }
            }
            return false;
        }

        private static bool Search(VMStackFrame frame, VMRoutine routine, int start, int depth, HashSet<(VMRoutine, int)> seen, int[] steps,
            ref bool retTrue, ref bool retFalse)
        {
            var todo = new Stack<int>();
            todo.Push(start);
            while (todo.Count > 0)
            {
                var ptr = todo.Pop();
                if (ptr == 254) { if (depth == 0) retTrue = true; continue; }
                if (ptr == 255) { if (depth == 0) retFalse = true; continue; }
                if (ptr >= 253 || ptr >= routine.Instructions.Length) continue;
                if (!seen.Add((routine, ptr))) continue;
                if (++steps[0] > MAX_STEPS) return false;
                var inst = routine.Instructions[ptr];

                if (IsLotChoice(inst)) return true;

                if (inst.Opcode >= 256 && depth < MAX_DEPTH)
                {
                    var sub = Resolve(frame, inst.Opcode);
                    bool t = false, f = false;
                    if (sub != null && Search(frame, sub, 0, depth + 1, seen, steps, ref t, ref f)) return true;
                }

                todo.Push(inst.FalsePointer);
                todo.Push(inst.TruePointer);
            }
            return false;
        }

        private static VMRoutine Resolve(VMStackFrame frame, ushort opcode)
        {
            try
            {
                if (opcode >= 8192) return frame.ScopeResource?.SemiGlobal?.GetRoutine(opcode) as VMRoutine;
                if (opcode >= 4096) return frame.ScopeResource?.GetRoutine(opcode) as VMRoutine;
                return frame.Global?.Resource?.GetRoutine(opcode) as VMRoutine;
            }
            catch
            {
                return null;
            }
        }
    }
}
