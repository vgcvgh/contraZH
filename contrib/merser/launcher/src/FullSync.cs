using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web;
namespace ContraDevSync
{
    public sealed class InstalledItem {
        public string Path, Hash;
        public bool OriginKnown;
        public string OriginalHash, OriginalBackup;
    }
    public sealed class FullState
    {
        public string Fingerprint, BuildId, UpdatedUtc;
        public string Channel = "Dev";
        public string DeltaVersion, DeltaEndpoint;
        public int SourceCount;
        public long SourceBytes;
        public List<InstalledItem> Items = new List<InstalledItem>();
    }
    public sealed class FullOutcome { public SyncResult Summary; public string PendingPlan; }
    public sealed class TreeSnapshot
    {
        public const string PublisherDirectory = "__ContraUpdater";
        public static bool ControlPath(string path) { return path.Replace('/', '\\').Split('\\')[0].Equals(PublisherDirectory, StringComparison.OrdinalIgnoreCase); }
        public string Root, Fingerprint;
        public List<AssetFile> Files;
        public Snapshot Resources;
        public long Bytes { get { return Files.Sum(f => f.Size); } }
        public static bool Ignored(string name) { return new[] { "desktop.ini", "thumbs.db", ".ds_store" }.Contains(name, StringComparer.OrdinalIgnoreCase); }
        public static List<AssetFile> Inventory(string root)
        {
            var result = new List<AssetFile>(); Walk(root, root, result);
            result.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
            if (result.Count > 100000 || result.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != result.Count) throw new IOException("The source file count is invalid, or the source contains duplicate paths.");
            return result;
        }
        static void Walk(string root, string directory, List<AssetFile> output)
        {
            Paths.SafeCloudPath(directory);
            foreach (var p in Directory.GetFiles(directory))
            {
                if (Ignored(Path.GetFileName(p))) continue;
                Paths.SafeCloudPath(p); var f = new FileInfo(p);
                string name = Paths.Asset(p.Substring(root.Length + 1));
                if (name.Split('\\')[0].Equals(".ContraDevSync", StringComparison.OrdinalIgnoreCase)) throw new IOException("The source contains the reserved updater folder.");
                output.Add(new AssetFile { Name = name, FullPath = p, Size = f.Length, Ticks = f.LastWriteTimeUtc.Ticks });
            }
            foreach (var dir in Directory.GetDirectories(directory)) {
                if (directory == root && ControlPath(Path.GetFileName(dir))) continue;
                Walk(root, dir, output);
            }
        }
        public static TreeSnapshot Capture(string root, Action<string> progress, CancellationToken token)
        {
            root = Path.GetFullPath(root).TrimEnd('\\'); var files = Inventory(root);
            foreach (var directory in Paths.Roots) if (!files.Any(f => f.Name.StartsWith(directory + "\\", StringComparison.OrdinalIgnoreCase))) throw new IOException("The source is missing resources from folder " + directory + ".");
            var resources = Snapshot.Capture(root, 0, progress, token); var resourceHashes = resources.Files.ToDictionary(f => f.Name, f => f.Hash, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Count; i++)
            {
                var f = files[i]; string hash;
                if (resourceHashes.TryGetValue(f.Name, out hash)) f.Hash = hash; else f.Hash = Hashing.File(f.FullPath, token);
                Snapshot.AssertFile(f);
            }
            var now = Inventory(root);
            if (now.Count != files.Count || files.Where((f, i) => f.Name != now[i].Name || f.Size != now[i].Size || f.Ticks != now[i].Ticks).Any()) throw new IOException("The source file list changed during verification.");
            string canonical = "ContraFull/v1\n" + string.Join("\n", files.Select(f => f.Name.ToLowerInvariant() + "\t" + f.Size + "\t" + f.Hash));
            return new TreeSnapshot { Root = root, Files = files, Resources = resources, Fingerprint = Hashing.Bytes(Encoding.UTF8.GetBytes(canonical)) };
        }
    }
    public static class FullSync
    {
        public static readonly string[] LoadedFiles = { "Contra_Launcher.exe", "ContraDevSync.dll", "Mono.Cecil.dll", "ContraDevSync.Apply.exe" };
        public static string FolderLink(Settings config)
        {
            var builder = new UriBuilder(DropboxHttp.Normalize(config.FolderUrl));
            if (!builder.Path.StartsWith("/scl/fo/", StringComparison.OrdinalIgnoreCase) && !builder.Path.StartsWith("/sh/", StringComparison.OrdinalIgnoreCase)) throw new IOException("A shared Dropbox folder link is required.");
            var query = HttpUtility.ParseQueryString(builder.Query); query.Remove("st");
            if (string.IsNullOrWhiteSpace(config.FolderPrefix)) query.Remove("preview"); else query["preview"] = Paths.Asset(config.FolderPrefix).Replace('\\', '/');
            query["dl"] = "1"; builder.Query = query.ToString(); return builder.Uri.AbsoluteUri;
        }
        public static TreeSnapshot Download(string stage, Settings config, IFolderTransport transport, Action<string> progress, CancellationToken token)
        {
            string zip = Path.Combine(stage, "source.zip"), tree = Path.Combine(stage, "files"); Directory.CreateDirectory(tree);
            progress("Downloading folder " + config.FolderPrefix + "..."); ProgressScope.Stage("Connecting to Dropbox...");
            transport.GetArchive(FolderLink(config), zip, config.MaximumSourceBytes, s => progress("Dropbox: " + s), token);
            if (new FileInfo(zip).Length > config.MaximumSourceBytes) throw new IOException("The update folder exceeds the allowed size.");
            progress("Extracting update files..."); ProgressScope.Stage("Extracting update files..."); ZipSource.ExtractTree(zip, tree, config.MaximumSourceBytes, token); File.Delete(zip);
            return TreeSnapshot.Capture(tree, progress, token);
        }
        public static string LooseTarget(string game, string name)
        {
            Paths.Asset(name);
            if (name.EndsWith(".big", StringComparison.OrdinalIgnoreCase))
            {
                string active = FileTransaction.Target(game, name), disabledName = Path.ChangeExtension(name, ".ctr"), disabled = FileTransaction.Target(game, disabledName);
                if (File.Exists(active) && File.Exists(disabled)) throw new IOException("Both .big and .ctr versions were found: " + name + ". Check this add-on before updating.");
                if (!File.Exists(active) && File.Exists(disabled)) return disabledName;
            }
            return name;
        }
        public static bool VerifyState(string game, FullState state, CancellationToken token)
        {
            if (state == null || state.Items == null || state.Items.Count == 0) return false;
            var onlineVersion = state.Items.Select(i => OnlinePackage.VersionOf(i.Path)).Max();
            if (OnlinePackage.OlderInstalled(game, onlineVersion).Any()) return false;
            foreach (var item in state.Items)
            {
                string path = FileTransaction.Target(game, item.Path);
                if (!item.Path.StartsWith("!!!ContraX_Dev", StringComparison.OrdinalIgnoreCase) && (item.Path.EndsWith(".big", StringComparison.OrdinalIgnoreCase) || item.Path.EndsWith(".ctr", StringComparison.OrdinalIgnoreCase)))
                {
                    string other = FileTransaction.Target(game, Path.ChangeExtension(item.Path, item.Path.EndsWith(".big", StringComparison.OrdinalIgnoreCase) ? ".ctr" : ".big"));
                    if (File.Exists(path) && File.Exists(other)) return false;
                    if (!File.Exists(path)) path = other;
                }
                if (!File.Exists(path) || Hashing.File(path, token) != item.Hash) return false;
            }
            return true;
        }
        public static FullPlan Prepare(string game, string stage, string id, TreeSnapshot snapshot, Settings config, Action<string> progress, CancellationToken token, Action<string, string, string> patch = null, string deltaVersion = null)
        {
            if (snapshot.Files.Any(f => f.Name.Equals(config.TargetArchive, StringComparison.OrdinalIgnoreCase))) throw new IOException("The source contains both resource files and a prebuilt Dev BIG with the same target name.");
            if (File.Exists(Path.ChangeExtension(Path.Combine(game, config.TargetArchive), ".ctr"))) throw new IOException("A disabled .ctr version of the Dev archive was found.");
            var plan = new FullPlan { Game = Path.GetFullPath(game), Stage = Path.GetFullPath(stage), Id = id, Fingerprint = snapshot.Fingerprint, BuildId = snapshot.Fingerprint.Substring(0, 12).ToUpperInvariant(), SourceCount = snapshot.Files.Count, SourceBytes = snapshot.Bytes };
            var state = new FullState { Channel = config.Channel, Fingerprint = plan.Fingerprint, BuildId = plan.BuildId, SourceCount = plan.SourceCount, SourceBytes = plan.SourceBytes, UpdatedUtc = DateTime.UtcNow.ToString("o"), DeltaVersion = deltaVersion, DeltaEndpoint = config.CloudManifestUrl };
            string priorPath = FileTransaction.Target(game, @".ContraDevSync\full-state.json");
            var prior = File.Exists(priorPath) ? Json.Read<FullState>(priorPath) : null;
            string generated = Path.Combine(stage, "generated"); Directory.CreateDirectory(generated);
            string archive = Path.Combine(generated, "dev.big"); BigArchive.Build(snapshot.Resources, null, archive, progress, token);
            Add(plan, state, config.TargetArchive, @"generated\dev.big", Hashing.File(archive, token), token, prior);
            string module = snapshot.Files.Any(f => f.Name.Equals("ContraDevSync.dll", StringComparison.OrdinalIgnoreCase)) ? Path.Combine(snapshot.Root, "ContraDevSync.dll") : typeof(FullSync).Assembly.Location;
            var online = OnlinePackage.Latest(snapshot.Files);
            foreach (var f in snapshot.Files.Where(f => !Paths.Roots.Contains(f.Name.Split('\\')[0], StringComparer.OrdinalIgnoreCase) && !OnlinePackage.Supersedes(online, f.Name)))
            {
                token.ThrowIfCancellationRequested(); Snapshot.AssertFile(f);
                string target = LooseTarget(game, f.Name), staged = @"files\" + f.Name, hash = f.Hash;
                if (f.Name.Equals("Contra_Launcher.exe", StringComparison.OrdinalIgnoreCase))
                {
                    if (Hashing.File(f.FullPath, token) != f.Hash) throw new IOException("The new launcher changed during preparation.");
                    progress("Preparing launcher update..."); ProgressScope.Stage("Preparing launcher update...");
                    staged = @"generated\Contra_Launcher.exe";
                    (patch ?? LauncherPatch.Patch)(f.FullPath, module, Path.Combine(stage, staged)); hash = Hashing.File(Path.Combine(stage, staged), token);
                }
                Add(plan, state, target, staged, hash, token, prior);
            }
            RetireRemoved(plan, state, prior, config, online, token);
            if (online != null) {
                foreach (string name in OnlinePackage.OlderInstalled(game, OnlinePackage.VersionOf(online.Name))) {
                    string installed = FileTransaction.Target(game, name);
                    plan.Files.Add(new PlannedFile { Target = name, PreviousHash = Hashing.File(installed, token), Remove = true });
                }
            }
            var statePath = Path.Combine(generated, "full-state.json"); Json.Write(statePath, state);
            Add(plan, null, @".ContraDevSync\full-state.json", @"generated\full-state.json", Hashing.File(statePath, token), token);
            FileTransaction.Validate(plan); Json.Write(Path.Combine(stage, "plan.json"), plan); return plan;
        }
        static string Canonical(string name) { return name.EndsWith(".ctr", StringComparison.OrdinalIgnoreCase) ? Path.ChangeExtension(name, ".big") : name; }
        static void Add(FullPlan plan, FullState state, string targetName, string staged, string hash, CancellationToken token, FullState prior = null)
        {
            string target = FileTransaction.Target(plan.Game, targetName), previous = File.Exists(target) ? Hashing.File(target, token) : null;
            if (state != null) {
                var old = prior == null || prior.Items == null ? null : prior.Items.FirstOrDefault(i => Canonical(i.Path).Equals(Canonical(targetName), StringComparison.OrdinalIgnoreCase));
                var item = new InstalledItem { Path = targetName, Hash = hash, OriginKnown = old == null || old.OriginKnown,
                    OriginalHash = old == null ? previous : old.OriginalHash, OriginalBackup = old == null ? null : old.OriginalBackup };
                // The first replacement retains the pre-update file in the transaction backup.
                if (item.OriginKnown && item.OriginalHash != null && item.OriginalBackup == null && previous == item.OriginalHash && previous != hash)
                    item.OriginalBackup = @".ContraDevSync\backups\full-" + plan.Id + "\\" + targetName;
                state.Items.Add(item);
            }
            if (previous == hash) return;
            plan.Files.Add(new PlannedFile { Target = targetName, Staged = staged, Hash = hash, PreviousHash = previous });
            if (LoadedFiles.Contains(targetName, StringComparer.OrdinalIgnoreCase)) plan.RestartRequired = true;
        }
        static void RetireRemoved(FullPlan plan, FullState state, FullState prior, Settings config, AssetFile online, CancellationToken token)
        {
            if (prior == null || prior.Items == null) return;
            var retained = new HashSet<string>(state.Items.Select(i => Canonical(i.Path)), StringComparer.OrdinalIgnoreCase);
            foreach (var old in prior.Items.Where(i => !retained.Contains(Canonical(i.Path)))) {
                if (old.Path.Equals(config.TargetArchive, StringComparison.OrdinalIgnoreCase)) continue;
                string name = old.Path;
                if (OnlinePackage.Supersedes(online, name)) continue;
                // These shared launcher components also serve a Dev folder containing only game data.
                if (config.Channel == "Dev" && new[] { "ContraDevSync.dll", "ContraDevSync.Apply.exe", "Mono.Cecil.dll" }.Contains(name, StringComparer.OrdinalIgnoreCase))
                    continue;
                if (name.EndsWith(".big", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".ctr", StringComparison.OrdinalIgnoreCase)) name = LooseTarget(plan.Game, Canonical(name));
                string target = FileTransaction.Target(plan.Game, name);
                if (!File.Exists(target)) continue;
                string current = Hashing.File(target, token);
                if (current != old.Hash) throw new IOException("A retired update file has local changes: " + name + ". It was kept.");
                if (!old.OriginKnown) throw new IOException("An older update file needs review before removal: " + name + ". It was kept.");
                if (old.OriginalHash != null) {
                    if (current == old.OriginalHash) continue;
                    if (old.OriginalBackup == null || !old.OriginalBackup.StartsWith(@".ContraDevSync\backups\", StringComparison.OrdinalIgnoreCase)) throw new IOException("The original backup is missing for " + name);
                    string original = FileTransaction.Target(plan.Game, old.OriginalBackup);
                    if (!File.Exists(original) || Hashing.File(original, token) != old.OriginalHash) throw new IOException("The original backup is damaged for " + name);
                    string staged = @"generated\restore-" + Guid.NewGuid().ToString("N"); File.Copy(original, FileTransaction.Target(plan.Stage, staged));
                    plan.Files.Add(new PlannedFile { Target = name, Staged = staged, Hash = old.OriginalHash, PreviousHash = current });
                } else {
                    // Keep every retired file in the durable transaction backup, never delete it.
                    if (LoadedFiles.Contains(name, StringComparer.OrdinalIgnoreCase) || new[] { "generals.exe", "generalszh.exe", "game.dat" }.Contains(name, StringComparer.OrdinalIgnoreCase))
                        throw new IOException("The update removes a required program: " + name + ". It was kept.");
                    plan.Files.Add(new PlannedFile { Target = name, PreviousHash = current, Remove = true });
                }
                if (LoadedFiles.Contains(name, StringComparer.OrdinalIgnoreCase)) plan.RestartRequired = true;
            }
        }
        public static FullOutcome Run(string game, Settings config, Action<string> progress, CancellationToken token, IFolderTransport transport = null, bool checkProcesses = true, bool deferLoadedFiles = true, Action<int> afterFile = null, IDeltaTransport deltaTransport = null)
        {
            game = Path.GetFullPath(game); Paths.PlainDirectory(game); FolderLink(config); Paths.CheckArchiveName(config.TargetArchive);
            if (config.RequireCloud && string.IsNullOrWhiteSpace(config.CloudManifestUrl)) throw new IOException("Update service is not configured. Ask the developer for the configured installer.");
            if (checkProcesses) Engine.EnsureStopped(true);
            string area = Path.Combine(game, ".ContraDevSync"); Paths.PlainDirectory(area); Directory.CreateDirectory(area);
            string lockPath = Path.Combine(area, "update.lock"); Paths.PlainFile(lockPath);
            using (var held = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                FileTransaction.Recover(game);
                CleanupCompleted(game);
                DeltaManifest manifest = null;
                string statePath = Path.Combine(area, "full-state.json"); Paths.PlainFile(statePath);
                var old = File.Exists(statePath) ? Json.Read<FullState>(statePath) : null;
                if (!string.IsNullOrWhiteSpace(config.CloudManifestUrl)) {
                    DeltaTransport.Endpoint(config.CloudManifestUrl); deltaTransport = deltaTransport ?? new DeltaTransport();
                    manifest = DeltaSync.Read(game, config, deltaTransport, token);
                    ProgressScope.Stage("Verifying installed files...");
                    if (old != null && old.DeltaVersion == manifest.Version && old.DeltaEndpoint == config.CloudManifestUrl && VerifyState(game, old, token))
                        return new FullOutcome { Summary = new SyncResult { Changed = false, Revision = old.BuildId, FileCount = old.SourceCount, Bytes = old.SourceBytes } };
                }
                long required = config.MaximumSourceBytes * 3 + config.MinimumFreeBytes;
                if (new DriveInfo(Path.GetPathRoot(game)).AvailableFreeSpace < required) throw new IOException("At least " + Math.Ceiling(required / 1073741824.0) + " GB of free space is required.");
                string id = Guid.NewGuid().ToString("N"), stage = Path.Combine(area, "client-" + id);
                if (Directory.Exists(stage)) throw new IOException("The temporary folder already exists."); Directory.CreateDirectory(stage);
                bool keep = false;
                try
                {
                    var snapshot = manifest == null ? Download(stage, config, transport ?? new FolderTransport(), progress, token) : DeltaSync.Fetch(game, stage, config, manifest, deltaTransport, progress, token);
                    ProgressScope.Stage("Verifying installed files...");
                    if (manifest == null && old != null && old.Fingerprint == snapshot.Fingerprint && VerifyState(game, old, token))
                        return new FullOutcome { Summary = new SyncResult { Changed = false, Revision = old.BuildId, FileCount = old.SourceCount, Bytes = old.SourceBytes } };
                    var plan = Prepare(game, stage, id, snapshot, config, progress, token, null, manifest == null ? null : manifest.Version);
                    if (checkProcesses) Engine.EnsureStopped(true); token.ThrowIfCancellationRequested();
                    var result = new FullOutcome { Summary = new SyncResult { Changed = plan.Files.Count > 0, Revision = plan.BuildId, FileCount = plan.SourceCount, Bytes = plan.SourceBytes, Backup = Path.Combine(area, "backups", "full-" + id) } };
                    if (deferLoadedFiles && plan.RestartRequired)
                    {
                        keep = true; result.PendingPlan = Path.Combine(stage, "plan.json"); progress("Files are ready. The launcher will restart to apply the update."); return result;
                    }
                    progress("Installing verified files..."); ProgressScope.Stage("Installing verified files...");
                    FileTransaction.Commit(plan, token, afterFile, () => { if (checkProcesses) Engine.EnsureStopped(true); }); return result;
                }
                finally
                {
                    if (!keep && !File.Exists(Path.Combine(area, "active-full-update.json"))) ClientSourceSync.Cleanup(stage, area);
                }
            }
        }
        public static void Handoff(string game, string planPath)
        {
            var plan = Json.Read<FullPlan>(planPath); FileTransaction.Validate(plan);
            string installed = Path.Combine(game, "ContraDevSync.Apply.exe"), helper = Path.Combine(plan.Stage, "apply-helper.exe");
            if (!File.Exists(installed)) throw new IOException("The launcher replacement helper is missing. Reinstall the automatic update package.");
            File.Copy(installed, helper);
            using (var parent = Process.GetCurrentProcess())
            {
                string args = "--apply \"" + Path.GetFullPath(planPath) + "\" " + parent.Id + " " + parent.StartTime.ToUniversalTime().Ticks;
                Process.Start(new ProcessStartInfo(helper, args) { WorkingDirectory = game, UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
            }
        }
        public static string TryResume(string game)
        {
            var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "--contra-resume");
            if (index < 0 || index + 1 >= args.Length) return null;
            string token = args[index + 1]; if (token.Length != 32 || token.Any(c => !Uri.IsHexDigit(c))) return null;
            string ticket = Path.Combine(game, ".ContraDevSync", "resume-" + token + ".json"); Paths.PlainFile(ticket);
            if (!File.Exists(ticket)) return null;
            var state = Json.Read<FullState>(ticket);
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(ticket) > TimeSpan.FromMinutes(5) || !VerifyState(game, state, CancellationToken.None)) return null;
            File.Delete(ticket); CleanupCompleted(game); return state.BuildId;
        }
        public static void CleanupCompleted(string game)
        {
            string area = Path.Combine(game, ".ContraDevSync"); Paths.PlainDirectory(area);
            foreach (var folder in Directory.GetDirectories(area, "client-*"))
            {
                try
                {
                    if (!File.Exists(Path.Combine(folder, "completed.json")) || !File.Exists(Path.Combine(folder, "plan.json"))) continue;
                    var plan = Json.Read<FullPlan>(Path.Combine(folder, "plan.json")); FileTransaction.Validate(plan);
                    if (!Path.GetFullPath(plan.Game).Equals(Path.GetFullPath(game), StringComparison.OrdinalIgnoreCase) || !Path.GetFullPath(plan.Stage).Equals(Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase)) continue;
                    string helper = Path.Combine(folder, "apply-helper.exe");
                    if (File.Exists(helper)) using (var available = new FileStream(helper, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                    ClientSourceSync.Cleanup(folder, area);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
