using System;
using System.IO;
using System.Threading;
using ContraDevSync;
class ClientTool
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 3 && args[0] == "prepare")
            {
                var config = Settings.Load(Path.GetDirectoryName(Path.GetFullPath(args[1])));
                string output = Path.GetFullPath(args[2]);
                if (Directory.Exists(output)) throw new IOException("Choose a new output directory.");
                Directory.CreateDirectory(output);
                // Test copy only: deliberately no game deployment or launcher start.
                var snapshot = ClientSourceSync.Fetch(output, config, new FolderTransport(), Console.WriteLine, CancellationToken.None);
                string target = Path.Combine(output, "!!!ContraX_Dev.big");
                BigArchive.Build(snapshot, null, target, Console.WriteLine, CancellationToken.None);
                Json.Write(Path.Combine(output, "result.json"), new ClientBuildState { Fingerprint = snapshot.Fingerprint, BuildId = snapshot.Fingerprint.Substring(0, 12).ToUpperInvariant(), ArchiveHash = Hashing.File(target, CancellationToken.None), FileCount = snapshot.Files.Count, SourceBytes = snapshot.Bytes, CheckedUtc = DateTime.UtcNow.ToString("o") });
                Console.WriteLine("READY " + snapshot.Fingerprint + " files=" + snapshot.Files.Count); return 0;
            }
            if (args.Length == 3 && args[0] == "extract-test") { Console.WriteLine(ZipSource.Extract(args[1], "Window", args[2], 2147483648, CancellationToken.None)); return 0; }
            Console.WriteLine("prepare <ContraDevSync.json> <new output directory>\nextract-test <Window.zip> <new output directory>"); return 2;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
