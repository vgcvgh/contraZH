using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using ContraDevSync;
class LocalTool
{
    static int Main(string[] args)
    {
        try {
            if (args.Length != 2) { Console.Error.WriteLine("LocalTool <game folder> <local update folder>"); return 2; }
            var watch = Stopwatch.StartNew();
            var config = new Settings { UpdateMode = "LocalFolder", SourcePath = Path.GetFullPath(args[1]) };
            string last = null; double next = 0;
            using (var p = new ProgressScope(value => { if (value.Stage != last || watch.Elapsed.TotalSeconds >= next) { Console.WriteLine(value.Stage + " " + (value.Percent.HasValue ? value.Percent.Value + "%" : "")); last = value.Stage; next = watch.Elapsed.TotalSeconds + 5; } })) {
                var outcome = LocalFolderSync.Run(args[0], config, Console.WriteLine, CancellationToken.None, true, false);
                Console.WriteLine("RESULT changed=" + outcome.Summary.Changed + " build=" + outcome.Summary.Revision + " files=" + outcome.Summary.FileCount + " seconds=" + watch.Elapsed.TotalSeconds.ToString("F2"));
            }
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
