using System;
using System.IO;
using System.Threading;
using ContraDevSync;
class Patcher
{
    static int Main(string[] args)
    {
        try {
            if (args.Length != 3) throw new Exception("Usage: Patcher original.exe ContraDevSync.dll output.exe");
            if (Hashing.File(args[0], CancellationToken.None) != "b41d12cc4812f73184ade37148f9fd28c29eb161b309fe4b456f4e5bf91726c1") throw new Exception("Unsupported installer base launcher.");
            LauncherPatch.Patch(args[0], args[1], args[2]);
            Console.WriteLine("Verified integrated launcher SHA256=" + Hashing.File(args[2], CancellationToken.None));
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}