using System;
using System.IO;
using System.Threading;
using ContraDevSync;
class Tool
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 4 && args[0] == "prepare")
            {
                var result = Engine.Prepare(args[1], args[2] == "-" ? null : args[2], args[3], Console.WriteLine, CancellationToken.None);
                Console.WriteLine(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(result));
                return 0;
            }
            if (args.Length == 4 && args[0] == "release-marker")
            {
                var snapshot = Snapshot.Capture(args[1], 2000, Console.WriteLine, CancellationToken.None, false);
                Json.Write(args[3], new ReleaseInfo { Release = args[2], SourceFingerprint = snapshot.Fingerprint });
                Console.WriteLine("Release marker written: " + args[3]); return 0;
            }
            if (args.Length == 5 && args[0] == "manifest")
            {
                BigArchive.Read(args[1]);
                var manifest = new ReleaseManifest { Schema = 1, Version = args[2], ArchiveUrl = DropboxHttp.Normalize(args[3]), Size = new FileInfo(args[1]).Length, Sha256 = Hashing.File(args[1], CancellationToken.None) };
                manifest.Validate(); Json.Write(args[4], manifest); Console.WriteLine("Manifest written: " + args[4]); return 0;
            }
            if (args.Length == 2 && args[0] == "inspect")
            {
                var big = BigArchive.Read(args[1]);
                Console.WriteLine("Files: " + big.Entries.Count + "; SHA256: " + Hashing.File(args[1], CancellationToken.None)); return 0;
            }
            if (args.Length == 2 && args[0] == "probe")
            {
                var bytes = new DropboxHttp().ReadManifest(args[1], CancellationToken.None);
                Console.WriteLine("Received " + bytes.Length + " bytes over HTTPS.");
                var manifest = RemoteEngine.ReadManifest(bytes); Console.WriteLine(manifest.Version); return 0;
            }
            Console.WriteLine("prepare <source> <existing BIG or -> <new output BIG>\nmanifest <BIG> <version> <Dropbox BIG URL> <new manifest output>\nrelease-marker <source> <release name> <new marker output>\ninspect <BIG>");
            return 2;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
