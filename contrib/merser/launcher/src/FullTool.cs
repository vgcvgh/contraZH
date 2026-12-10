using System;
using System.IO;
using System.Threading;
using ContraDevSync;
class FullTool
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 3 && (args[0] == "download" || args[0] == "inspect-local"))
            {
                string destination = Path.GetFullPath(args[2]); if (Directory.Exists(destination)) throw new IOException("Choose a new output folder."); Directory.CreateDirectory(destination);
                TreeSnapshot tree;
                if (args[0] == "download")
                {
                    var config = Settings.Load(Path.GetDirectoryName(Path.GetFullPath(args[1])));
                    tree = FullSync.Download(destination, config, new FolderTransport(), Console.WriteLine, CancellationToken.None);
                }
                else tree = TreeSnapshot.Capture(args[1], Console.WriteLine, CancellationToken.None);
                BigArchive.Build(tree.Resources, null, Path.Combine(destination, "!!!ContraX_Dev.big"), Console.WriteLine, CancellationToken.None);
                string launcher = Path.Combine(tree.Root, "Contra_Launcher.exe");
                if (File.Exists(launcher)) LauncherPatch.Patch(launcher, typeof(FullSync).Assembly.Location, Path.Combine(destination, "Contra_Launcher.integrated.exe"));
                Json.Write(Path.Combine(destination, "result.json"), new { Fingerprint = tree.Fingerprint, BuildId = tree.Fingerprint.Substring(0, 12).ToUpperInvariant(), Files = tree.Files.Count, Bytes = tree.Bytes, BigFiles = tree.Resources.Files.Count, LooseFiles = tree.Files.Count - tree.Resources.Files.Count });
                Console.WriteLine("READY " + tree.Fingerprint); return 0;
            }
            Console.WriteLine("download <ContraDevSync.json> <new output folder>\ninspect-local <source folder> <new output folder>"); return 2;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
