using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

class LauncherJitProbe
{
    // Compile the real methods with the Framework CLR, without executing game,
    // network, settings or file operations. Each invocation is a fresh process.
    static int Main(string[] args)
    {
        bool expectInvalid = args.Length > 1 && args[1] == "--expect-invalid";
        try
        {
            var assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            RuntimeHelpers.PrepareMethod(assembly.EntryPoint.MethodHandle);
            if (expectInvalid) throw new Exception("The broken launcher unexpectedly passed JIT validation.");
            Console.WriteLine("PASS actual launcher Main compiles in the .NET Framework CLR");
            var form = assembly.GetType("Contra.MainForm", true);
            foreach (string name in new[] { "UpdateLogic", "OnApplicationExit", "GetLauncherUpdate" })
            {
                var method = form.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Single(m => m.Name == name);
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
                Console.WriteLine("PASS CLR compiles " + name);
            }
            var shown = form.GetMethod("Form1_Shown", BindingFlags.NonPublic | BindingFlags.Instance);
            var state = shown.GetCustomAttribute<AsyncStateMachineAttribute>().StateMachineType;
            RuntimeHelpers.PrepareMethod(state.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).MethodHandle);
            Console.WriteLine("PASS CLR compiles modified Form1_Shown state machine");
            return 0;
        }
        catch (InvalidProgramException)
        {
            if (expectInvalid) { Console.WriteLine("PASS reproduced InvalidProgramException in the old launcher without running it"); return 0; }
            Console.Error.WriteLine("FAIL InvalidProgramException"); return 1;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
