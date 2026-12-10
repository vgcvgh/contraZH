using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using ContraDevSync;
class LocalLiveProbe
{
    static int Main(string[] args)
    {
        try {
            string root = Path.GetFullPath(args[0]), source = Path.GetFullPath(args[1]);
            if (Directory.Exists(root)) throw new IOException("Choose a fresh probe directory."); Directory.CreateDirectory(root);
            var config = new Settings { UpdateMode = "LocalFolder", SourcePath = source };
            var clock = Stopwatch.StartNew(); string stage = null; double next = 0;
            using (var progress = new ProgressScope(p => { if (p.Stage != stage || clock.Elapsed.TotalSeconds >= next) { Console.WriteLine(p.Stage + " " + p.Percent); stage = p.Stage; next = clock.Elapsed.TotalSeconds + 10; } })) {
                var firstTime = clock.Elapsed.TotalSeconds;
                string a = Path.Combine(root, "client-a"), b = Path.Combine(root, "client-b");
                var first = LocalFolderSync.Run(a, config, _ => { }, CancellationToken.None, false, false);
                firstTime = clock.Elapsed.TotalSeconds - firstTime;
                var second = LocalFolderSync.Run(b, config, _ => { }, CancellationToken.None, false, false);
                string hashA = Hashing.File(Path.Combine(a, config.TargetArchive), CancellationToken.None), hashB = Hashing.File(Path.Combine(b, config.TargetArchive), CancellationToken.None);
                if (hashA != hashB || first.Summary.Revision != second.Summary.Revision) throw new Exception("Clients differ.");
                var warmTime = clock.Elapsed.TotalSeconds;
                DateTime stamp = File.GetLastWriteTimeUtc(Path.Combine(a, config.TargetArchive));
                var repeat = LocalFolderSync.Run(a, config, _ => { }, CancellationToken.None, false, false);
                warmTime = clock.Elapsed.TotalSeconds - warmTime;
                if (repeat.Summary.Changed || File.GetLastWriteTimeUtc(Path.Combine(a, config.TargetArchive)) != stamp) throw new Exception("Unchanged update rewrote the archive.");
                var result = new { Build = first.Summary.Revision, Files = first.Summary.FileCount, Bytes = first.Summary.Bytes, BigEntries = BigArchive.Read(Path.Combine(a, config.TargetArchive)).Entries.Count, ArchiveSHA256 = hashA, InitialSeconds = firstTime, UnchangedSeconds = warmTime, TwoClientsIdentical = true, UnchangedRebuilt = false };
                Json.Write(Path.Combine(root, "RESULT.json"), result);
                Console.WriteLine(File.ReadAllText(Path.Combine(root, "RESULT.json")));
            }
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
