using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using ContraDevSync;
using Mono.Cecil;
class FullTests
{
    static string root, original; static int count;
    static readonly CancellationToken None = CancellationToken.None;
    static readonly Action<string> Quiet = s => { };
    static void Check(bool ok, string message = "Assertion failed") { if (!ok) throw new Exception(message); }
    static void Fails(Action action) { bool failed = false; try { action(); } catch { failed = true; } Check(failed, "Expected failure"); }
    static void Test(string name, Action action) { action(); count++; Console.WriteLine("PASS " + name); }
    static string Dir(string name) { string path = Path.Combine(root, name); Directory.CreateDirectory(path); return path; }
    static string Source(string name)
    {
        var path = Dir(name);
        foreach (var folder in Paths.Roots) { Directory.CreateDirectory(Path.Combine(path, folder)); File.WriteAllText(Path.Combine(path, folder, "test.txt"), folder); }
        File.WriteAllText(Path.Combine(path, "generalszh.exe"), "new-engine-fixture");
        File.WriteAllText(Path.Combine(path, "extra.big"), "new-addon-fixture");
        Directory.CreateDirectory(Path.Combine(path, "worldbuilderQT", "plugins")); File.WriteAllText(Path.Combine(path, @"worldbuilderQT\plugins\test.dll"), "editor-file");
        File.WriteAllText(Path.Combine(path, "Changelog.txt"), "changes");
        File.WriteAllText(Path.Combine(path, "desktop.ini"), "ignored-windows-metadata"); return path;
    }
    static Settings Config() { return new Settings { UpdateMode = "FullFolder", FolderUrl = "https://www.dropbox.com/scl/fo/test/folder?rlkey=abc&dl=0", FolderPrefix = "!010", MinimumFreeBytes = 0, MaximumSourceBytes = 50000000 }; }
    sealed class Fake : IFolderTransport
    {
        public string Zip; public bool Fail;
        public void GetArchive(string url, string destination, long max, Action<string> p, CancellationToken t) { File.Copy(Zip, destination); if (Fail) throw new IOException("network interrupted"); }
    }
    static string Pack(string source, string name) { var zip = Path.Combine(root, name + ".zip"); ZipFile.CreateFromDirectory(source, zip, CompressionLevel.NoCompression, false); return zip; }
    static FullPlan SmallPlan(string name)
    {
        string game = Dir(name), id = Guid.NewGuid().ToString("N"), stage = Path.Combine(game, ".ContraDevSync", "client-" + id); Directory.CreateDirectory(stage);
        var plan = new FullPlan { Game = game, Stage = stage, Id = id, BuildId = "TEST", Fingerprint = "fixture" };
        foreach (var file in new[] { "a.txt", "b.txt" })
        {
            File.WriteAllText(Path.Combine(game, file), "old-" + file); File.WriteAllText(Path.Combine(stage, file), "new-" + file);
            plan.Files.Add(new PlannedFile { Target = file, Staged = file, Hash = Hashing.File(Path.Combine(stage, file), None), PreviousHash = Hashing.File(Path.Combine(game, file), None) });
        }
        return plan;
    }
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--crash") { var p = Json.Read<FullPlan>(args[1]); FileTransaction.Commit(p, None, i => { if (i == 0) Environment.Exit(71); }); return 72; }
        try
        {
            root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root); original = Path.GetFullPath(args[1]);
            var config = Config(); string source = Source("source"); var fake = new Fake { Zip = Pack(source, "first") };
            Test("Whole-folder URL selects !010 once", () => { Check(System.Web.HttpUtility.ParseQueryString(new Uri(FullSync.FolderLink(config)).Query)["preview"] == "!010"); });
            Test("Snapshot includes all nested extras and excludes only Windows metadata", () => { var tree = TreeSnapshot.Capture(source, Quiet, None); Check(tree.Files.Count == 8 && tree.Resources.Files.Count == 4); Check(tree.Files.Any(f => f.Name == @"worldbuilderQT\plugins\test.dll")); Check(!tree.Files.Any(f => f.Name == "desktop.ini")); });
            Test("Engine-only change affects full build ID", () => { var before = TreeSnapshot.Capture(source, Quiet, None).Fingerprint; File.WriteAllText(Path.Combine(source, "generalszh.exe"), "engine-v2"); Check(before != TreeSnapshot.Capture(source, Quiet, None).Fingerprint); File.WriteAllText(Path.Combine(source, "generalszh.exe"), "new-engine-fixture"); });
            string game = Dir("game"), target = Path.Combine(game, "!!!ContraX_Dev.big"); File.WriteAllText(target, "old-big"); File.WriteAllText(Path.Combine(game, "generalszh.exe"), "old-engine");
            FullOutcome first = null;
            Test("Full download builds BIG and installs root and nested files", () => {
                first = FullSync.Run(game, config, Quiet, None, fake, false, false); Check(first.Summary.Changed && first.Summary.FileCount == 8);
                Check(File.ReadAllText(Path.Combine(game, "generalszh.exe")) == "new-engine-fixture"); Check(File.ReadAllText(Path.Combine(game, @"worldbuilderQT\plugins\test.dll")) == "editor-file");
                Check(BigArchive.Read(target).Entries.Count == 4); Check(!File.Exists(Path.Combine(game, "desktop.ini")));
            });
            Test("Unchanged complete update skips replacement", () => { DateTime time = File.GetLastWriteTimeUtc(target); var r = FullSync.Run(game, config, Quiet, None, fake, false, false); Check(!r.Summary.Changed && r.Summary.Revision == first.Summary.Revision && File.GetLastWriteTimeUtc(target) == time); });
            Test("A newly added folder is automatically deployed", () => { Directory.CreateDirectory(Path.Combine(source, "new-folder")); File.WriteAllText(Path.Combine(source, @"new-folder\new.dat"), "new"); fake.Zip = Pack(source, "new-folder"); FullSync.Run(game, config, Quiet, None, fake, false, false); Check(File.ReadAllText(Path.Combine(game, @"new-folder\new.dat")) == "new"); });
            Test("Disabled BIG updates retain disabled CTR state", () => {
                string disabled = Dir("disabled"); File.WriteAllText(Path.Combine(disabled, "extra.ctr"), "old"); var result = FullSync.Run(disabled, config, Quiet, None, fake, false, false);
                Check(!File.Exists(Path.Combine(disabled, "extra.big")) && File.ReadAllText(Path.Combine(disabled, "extra.ctr")) == "new-addon-fixture");
                File.Move(Path.Combine(disabled, "extra.ctr"), Path.Combine(disabled, "extra.big")); Check(!FullSync.Run(disabled, config, Quiet, None, fake, false, false).Summary.Changed);
            });
            Test("Ambiguous BIG and CTR blocks all changes", () => { string ambiguous = Dir("ambiguous"); File.WriteAllText(Path.Combine(ambiguous, "extra.big"), "a"); File.WriteAllText(Path.Combine(ambiguous, "extra.ctr"), "b"); Fails(() => FullSync.Run(ambiguous, config, Quiet, None, fake, false, false)); Check(!File.Exists(Path.Combine(ambiguous, config.TargetArchive))); });
            Test("Interrupted download leaves every deployed file intact", () => { var state = File.ReadAllBytes(Path.Combine(game, @".ContraDevSync\full-state.json")); string hash = Hashing.File(target, None); fake.Fail = true; Fails(() => FullSync.Run(game, config, Quiet, None, fake, false, false)); fake.Fail = false; Check(Hashing.File(target, None) == hash && File.ReadAllBytes(Path.Combine(game, @".ContraDevSync\full-state.json")).SequenceEqual(state)); });
            Test("Failure halfway rolls back every earlier file", () => {
                var p = SmallPlan("rollback"); Fails(() => FileTransaction.Commit(p, None, i => { if (i == 1) throw new IOException("injected"); }));
                Check(File.ReadAllText(Path.Combine(p.Game, "a.txt")) == "old-a.txt" && File.ReadAllText(Path.Combine(p.Game, "b.txt")) == "old-b.txt");
            });
            Test("Actual interrupted process is recovered using durable journal", () => {
                var p = SmallPlan("crash"); string planFile = Path.Combine(p.Stage, "plan.json"); Json.Write(planFile, p);
                using (var child = Process.Start(new ProcessStartInfo(typeof(FullTests).Assembly.Location, "--crash \"" + planFile + "\"") { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden })) { Check(child.WaitForExit(10000) && child.ExitCode == 71); }
                Check(File.ReadAllText(Path.Combine(p.Game, "a.txt")) == "new-a.txt"); Check(FileTransaction.Recover(p.Game));
                Check(File.ReadAllText(Path.Combine(p.Game, "a.txt")) == "old-a.txt" && File.ReadAllText(Path.Combine(p.Game, "b.txt")) == "old-b.txt");
            });
            Test("Crash after retiring a managed file recovers it from the durable backup", () => {
                var p = SmallPlan("retirement-crash"); p.Files[0].Remove = true; p.Files[0].Staged = p.Files[0].Hash = null;
                string planFile = Path.Combine(p.Stage, "plan.json"); Json.Write(planFile, p);
                using (var child = Process.Start(new ProcessStartInfo(typeof(FullTests).Assembly.Location, "--crash \"" + planFile + "\"") { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden })) { Check(child.WaitForExit(10000) && child.ExitCode == 71); }
                Check(!File.Exists(Path.Combine(p.Game, "a.txt"))); Check(FileTransaction.Recover(p.Game));
                Check(File.ReadAllText(Path.Combine(p.Game, "a.txt")) == "old-a.txt" && File.ReadAllText(Path.Combine(p.Game, "b.txt")) == "old-b.txt");
            });
            Test("Precommit detects modified staged payload", () => { var p = SmallPlan("bad-payload"); File.AppendAllText(Path.Combine(p.Stage, "a.txt"), "tampered"); Fails(() => FileTransaction.Commit(p, None)); Check(File.ReadAllText(Path.Combine(p.Game, "a.txt")) == "old-a.txt"); });
            Test("Concurrent external changes are not overwritten", () => { var p = SmallPlan("external"); File.WriteAllText(Path.Combine(p.Game, "b.txt"), "external"); Fails(() => FileTransaction.Commit(p, None)); Check(File.ReadAllText(Path.Combine(p.Game, "b.txt")) == "external" && File.ReadAllText(Path.Combine(p.Game, "a.txt")) == "old-a.txt"); });
            Test("Transaction rejects path escapes and internal control-file overwrite", () => { var p = SmallPlan("paths"); p.Files[0].Target = @"..\escape"; Fails(() => FileTransaction.Validate(p)); p.Files[0].Target = @".ContraDevSync\active-full-update.json"; Fails(() => FileTransaction.Validate(p)); });
            Test("Source cannot overwrite transaction control directory", () => { var bad = Source("reserved"); Directory.CreateDirectory(Path.Combine(bad, ".ContraDevSync")); File.WriteAllText(Path.Combine(bad, @".ContraDevSync\fake.json"), "x"); Fails(() => TreeSnapshot.Capture(bad, Quiet, None)); });
            string patched = Path.Combine(root, "patched.exe");
            Test("Original launcher receives verified integration", () => { LauncherPatch.Patch(original, typeof(FullSync).Assembly.Location, patched); Check(File.Exists(patched)); using (var asm = AssemblyDefinition.ReadAssembly(patched)) Check(asm.MainModule.Resources.Any(r => r.Name == "ContraDevSync.Patched.v1")); });
            Test("A compatible new launcher version is automatically integrated", () => {
                string newer = Path.Combine(root, "newer.exe"), newerPatched = Path.Combine(root, "newer-patched.exe");
                using (var asm = AssemblyDefinition.ReadAssembly(original)) { asm.Name.Version = new Version(2, 0, 0, 9); asm.Write(newer); }
                LauncherPatch.Patch(newer, typeof(FullSync).Assembly.Location, newerPatched); using (var asm = AssemblyDefinition.ReadAssembly(newerPatched)) Check(asm.Name.Version == new Version(2, 0, 0, 9));
            });
            Test("Already integrated compatible launcher is not patched twice", () => { string again = Path.Combine(root, "patched-again.exe"); LauncherPatch.Patch(patched, typeof(FullSync).Assembly.Location, again); Check(Hashing.File(again, None) == Hashing.File(patched, None)); });
            if (args.Length > 2) Test("Broken previously integrated launcher is rejected before creating a replacement", () => {
                string invalidOutput = Path.Combine(root, "invalid-source-output.exe");
                Fails(() => LauncherPatch.Patch(Path.GetFullPath(args[2]), typeof(FullSync).Assembly.Location, invalidOutput));
                Check(!File.Exists(invalidOutput));
            });
            Test("Unsupported replacement launcher is rejected without deployment", () => { string wrong = Path.Combine(root, "wrong.exe"); File.WriteAllText(wrong, "not a launcher"); Fails(() => LauncherPatch.Patch(wrong, typeof(FullSync).Assembly.Location, Path.Combine(root, "wrong-out.exe"))); });
            Test("Launcher change is deferred without partially installing other files", () => {
                var selfSource = Source("self-source"); File.Copy(original, Path.Combine(selfSource, "Contra_Launcher.exe")); var transport = new Fake { Zip = Pack(selfSource, "self") };
                var selfGame = Dir("self-game"); File.Copy(original, Path.Combine(selfGame, "Contra_Launcher.exe")); File.WriteAllText(Path.Combine(selfGame, "generalszh.exe"), "keep-until-restart");
                var outcome = FullSync.Run(selfGame, config, Quiet, None, transport, false, true); Check(outcome.PendingPlan != null);
                Check(Hashing.File(Path.Combine(selfGame, "Contra_Launcher.exe"), None) == Hashing.File(original, None)); Check(File.ReadAllText(Path.Combine(selfGame, "generalszh.exe")) == "keep-until-restart");
                var plan = Json.Read<FullPlan>(outcome.PendingPlan); FileTransaction.Commit(plan, None);
                Check(Hashing.File(Path.Combine(selfGame, "Contra_Launcher.exe"), None) == Hashing.File(patched, None)); Check(File.ReadAllText(Path.Combine(selfGame, "generalszh.exe")) == "new-engine-fixture");
                Check(FullSync.VerifyState(selfGame, Json.Read<FullState>(Path.Combine(selfGame, @".ContraDevSync\full-state.json")), None));
            });
            Console.WriteLine("PASS TOTAL: " + count); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
