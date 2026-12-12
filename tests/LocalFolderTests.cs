extern alias setup;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using ContraDevSync;
class LocalFolderTests
{
    static string root, source, game, original;
    static int passed;
    static CancellationToken None = CancellationToken.None;
    static void Check(bool ok) { if (!ok) throw new Exception("Assertion failed"); }
    static void Test(string name, Action test) { test(); Console.WriteLine("PASS " + (++passed) + ": " + name); }
    static void Fail(Action test) { bool failed = false; try { test(); } catch (IOException) { failed = true; } Check(failed); }
    static string Dir(string name) { string p = Path.Combine(root, name); Directory.CreateDirectory(p); return p; }
    static void Put(string name, string value) { string p = Path.Combine(source, name); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, value); }
    static string Hash(string p) { return Hashing.File(p, None); }
    static Settings Config() { return new Settings { UpdateMode = "LocalFolder", SourcePath = source, QuietMilliseconds = 0, RequireDropboxRunning = false, MinimumFreeBytes = 0, MaximumSourceBytes = 50000000, FolderUrl = "NO NETWORK ENDPOINT", CloudManifestUrl = "NO NETWORK ENDPOINT" }; }
    static FullOutcome Run(Settings config = null, Action before = null, Action<int> after = null) { return LocalFolderSync.Run(game, config ?? Config(), _ => { }, None, false, false, before, after); }
    static int Main(string[] args)
    {
        try {
            root = Path.GetFullPath(args[0]); if (Directory.Exists(root)) throw new IOException("Use a fresh test directory."); Directory.CreateDirectory(root);
            original = Path.GetFullPath(args[1]); source = Dir("source"); game = Dir("game");
            foreach (var folder in Paths.Roots) Put(folder + "\\test.dat", folder + "-v1");
            Put("new-folder\\sub\\sample.dat", "extra-v1"); Put("extra.big", "addon-v1"); Put("Changelog.txt", "log-v1");
            Put("__ContraUpdater\\latest.json", "obsolete ignored manifest"); Put("desktop.ini", "metadata");
            string sourceHash = TreeSnapshot.Capture(source, _ => { }, None).Fingerprint;
            File.WriteAllText(Path.Combine(game, "personal.txt"), "keep");
            string archive = Path.Combine(game, "!!!ContraX_Dev.big");
            Test("Local source installs resources, root files and additional nested folders without network URLs", () => { var r = Run(); Check(r.Summary.Changed && r.Summary.FileCount == 7); Check(BigArchive.Read(archive).Entries.Count == 4); Check(File.ReadAllText(Path.Combine(game, @"new-folder\sub\sample.dat")) == "extra-v1"); Check(!Directory.Exists(Path.Combine(game, "__ContraUpdater"))); });
            Test("Unchanged source preserves archive, version and transaction count", () => { string h = Hash(archive); var time = File.GetLastWriteTimeUtc(archive); int n = Directory.GetDirectories(Path.Combine(game, ".ContraDevSync", "backups")).Length; var r = Run(); Check(!r.Summary.Changed && Hash(archive) == h && File.GetLastWriteTimeUtc(archive) == time && Directory.GetDirectories(Path.Combine(game, ".ContraDevSync", "backups")).Length == n); });
            Test("Read-only source files remain unchanged after update", () => { string p = Path.Combine(source, @"Art\test.dat"); File.SetAttributes(p, FileAttributes.ReadOnly); Check(!Run().Summary.Changed); Check(TreeSnapshot.Capture(source, _ => { }, None).Fingerprint == sourceHash); File.SetAttributes(p, FileAttributes.Normal); });
            Test("One changed resource produces a new BIG and version", () => { string before = Hash(archive); Put(@"Data\test.dat", "Data-v2"); Check(Run().Summary.Changed && Hash(archive) != before); });
            Test("A new source folder deploys automatically", () => { Put(@"another\new.dat", "added"); Run(); Check(File.ReadAllText(Path.Combine(game, @"another\new.dat")) == "added"); });
            Test("Disabled add-on remains disabled and is updated", () => { File.Move(Path.Combine(game, "extra.big"), Path.Combine(game, "extra.ctr")); Put("extra.big", "addon-v2"); Run(); Check(!File.Exists(Path.Combine(game, "extra.big")) && File.ReadAllText(Path.Combine(game, "extra.ctr")) == "addon-v2"); });
            Test("Source change during preparation leaves installed version intact", () => { Put(@"Art\test.dat", "Art-v2"); string before = Hash(archive), state = File.ReadAllText(Path.Combine(game, @".ContraDevSync\full-state.json")); Fail(() => Run(null, () => Put(@"Window\test.dat", "Window-v2"))); Check(Hash(archive) == before && File.ReadAllText(Path.Combine(game, @".ContraDevSync\full-state.json")) == state); });
            Test("Retry after interrupted preparation completes", () => Check(Run().Summary.Changed));
            Test("Cancelled update does not modify installed files", () => { Put(@"Art\test.dat", "Art-v3"); string before = Hash(archive); var cancel = new CancellationTokenSource(); cancel.Cancel(); bool stopped = false; try { LocalFolderSync.Run(game, Config(), _ => { }, cancel.Token, false, false); } catch (OperationCanceledException) { stopped = true; } Check(stopped && Hash(archive) == before); });
            Test("Commit failure restores all previous game files", () => { string before = Hash(archive); Fail(() => Run(null, null, i => { if (i == 0) throw new IOException("injected failure"); })); Check(Hash(archive) == before); Run(); });
            Test("Removed managed file is retired to a durable backup", () => { File.Delete(Path.Combine(source, @"another\new.dat")); Run(); Check(!File.Exists(Path.Combine(game, @"another\new.dat")) && Directory.GetFiles(Path.Combine(game, @".ContraDevSync\backups"), "new.dat", SearchOption.AllDirectories).Length != 0); });
            Test("Unmanaged player file is preserved", () => Check(File.ReadAllText(Path.Combine(game, "personal.txt")) == "keep"));
            Test("Corrupted installed archive is repaired even when source is unchanged", () => { string expected = Hash(archive); File.WriteAllText(archive, "damaged"); Check(Run().Summary.Changed && Hash(archive) == expected); });
            Test("Conflicted source copy blocks install", () => { Put(@"Data\test (conflicted copy).dat", "bad"); Fail(() => Run()); File.Delete(Path.Combine(source, @"Data\test (conflicted copy).dat")); });
            Test("Source and destination cannot overlap", () => { Fail(() => LocalFolderSync.ValidateSource(source, source)); Fail(() => LocalFolderSync.ValidateSource(Path.Combine(source, "game"), source)); });
            Test("Local size limit is checked before any deployment", () => { var c = Config(); c.MaximumSourceBytes = 1; Fail(() => Run(c)); });
            Test("Two installations produce identical archive and content version", () => { string first = game; var a = Run(); game = Dir("second-game"); var b = Run(); Check(a.Summary.Revision == b.Summary.Revision && Hash(Path.Combine(first, "!!!ContraX_Dev.big")) == Hash(Path.Combine(game, "!!!ContraX_Dev.big"))); game = first; });
            Test("Source launcher replacement is integrated and deferred atomically", () => { Put("Contra_Launcher.exe", "temporary"); File.Copy(original, Path.Combine(source, "Contra_Launcher.exe"), true); var pending = LocalFolderSync.Run(game, Config(), _ => { }, None, false, true); Check(pending.PendingPlan != null && !File.Exists(Path.Combine(game, "Contra_Launcher.exe"))); var plan = Json.Read<FullPlan>(pending.PendingPlan); FileTransaction.Commit(plan, None); Check(File.Exists(Path.Combine(game, "Contra_Launcher.exe"))); });
            Test("Local setup writes no public link and retains exact source path", () => { string target = Dir("setup-game"); File.Copy(original, Path.Combine(target, "Contra_Launcher.exe")); File.WriteAllText(Path.Combine(target, "generalszh.exe"), "game"); setup::Installation.Install(target, source, false); var c = Settings.Load(target); Check(c.UpdateMode == "LocalFolder" && c.SourcePath == source && string.IsNullOrEmpty(c.FolderUrl) && string.IsNullOrEmpty(c.ManifestUrl) && string.IsNullOrEmpty(c.CloudManifestUrl) && !c.RequireCloud); setup::Installation.Restore(target, false); Check(Hash(Path.Combine(target, "Contra_Launcher.exe")) == Hash(original)); });
            Test("Setup failure rolls back every installed component", () => { string target = Dir("setup-rollback"); File.Copy(original, Path.Combine(target, "Contra_Launcher.exe")); File.WriteAllText(Path.Combine(target, "generalszh.exe"), "game"); Fail(() => setup::Installation.Install(target, source, false, i => { if (i == 4) throw new IOException("injected"); })); Check(Hash(Path.Combine(target, "Contra_Launcher.exe")) == Hash(original) && !File.Exists(Path.Combine(target, "ContraDevSync.json"))); });
            Console.WriteLine("PASS TOTAL: " + passed); return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
