using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 1 || !File.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: MonoGameHiDpiPatcher <MonoGame.Framework.dll>");
    return 2;
}

const int AllowHighDpi = 0x00002000;
var path = Path.GetFullPath(args[0]);
var temp = path + ".hidpi";
var assembly = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { ReadWrite = false });
var window = assembly.MainModule.Types.First(x => x.FullName == "Microsoft.Xna.Framework.SdlGameWindow");
var createWindow = window.Methods.First(x => x.Name == "CreateWindow" && !x.HasParameters);
var il = createWindow.Body.GetILProcessor();
var call = createWindow.Body.Instructions.First(x =>
    (x.OpCode == OpCodes.Call || x.OpCode == OpCodes.Callvirt) &&
    x.Operand is MethodReference method &&
    method.Name == "Create" && method.DeclaringType.FullName.EndsWith("Sdl/Window"));

// Idempotency: do not inject the OR operation twice.
if (call.Previous?.OpCode != OpCodes.Or || call.Previous.Previous?.GetLdcI4Value() != AllowHighDpi)
{
    il.InsertBefore(call, il.Create(OpCodes.Ldc_I4, AllowHighDpi));
    il.InsertBefore(call, il.Create(OpCodes.Or));
    assembly.Write(temp);
    File.Move(temp, path, true);
    Console.WriteLine("Enabled SDL_WINDOW_ALLOW_HIGHDPI in " + path);
}
else
{
    Console.WriteLine("MonoGame HiDPI patch already present.");
}

return 0;

internal static class CecilExtensions
{
    public static int? GetLdcI4Value(this Instruction instruction) => instruction.OpCode.Code switch
    {
        Code.Ldc_I4 => (int)instruction.Operand,
        Code.Ldc_I4_S => (sbyte)instruction.Operand,
        Code.Ldc_I4_0 => 0,
        Code.Ldc_I4_1 => 1,
        Code.Ldc_I4_2 => 2,
        Code.Ldc_I4_3 => 3,
        Code.Ldc_I4_4 => 4,
        Code.Ldc_I4_5 => 5,
        Code.Ldc_I4_6 => 6,
        Code.Ldc_I4_7 => 7,
        Code.Ldc_I4_8 => 8,
        Code.Ldc_I4_M1 => -1,
        _ => null
    };
}
