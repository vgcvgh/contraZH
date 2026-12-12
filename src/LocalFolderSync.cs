using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace ContraDevSync
{
    public sealed class LocalUpdateException : IOException { public LocalUpdateException(string message) : base(message) { } }

    // The Dropbox client owns network transfers and its persistent download cache.
    // Only verified copies in the game's private staging directory are installed.
    public static class LocalFolderSync
    {
        public static string ValidateSource(string game, string source)
        {
            if (string.IsNullOrWhiteSpace(source)) throw new LocalUpdateException("Choose the update folder in Launcher Setup.");
            source = Path.GetFullPath(Environment.ExpandEnvironmentVariables(source.Trim().Trim('"'))).TrimEnd('\\');
            game = Path.GetFullPath(game).TrimEnd('\\');
            if (source.Equals(game, StringComparison.OrdinalIgnoreCase) || source.StartsWith(game + "\\", StringComparison.OrdinalIgnoreCase) || game.StartsWith(source + "\\", StringComparison.OrdinalIgnoreCase))
                throw new LocalUpdateException("The game and update folders must be separate.");
            if (!Directory.Exists(source)) throw new LocalUpdateException("Update folder not found. Select it in Launcher Setup.");
            for (var d = new DirectoryInfo(source); d != null; d = d.Parent) Paths.SafeCloudPath(d.FullName);
            foreach (var name in Paths.Roots) if (!Directory.Exists(Path.Combine(source, name)))
                throw new LocalUpdateException("Select the update folder containing Art, Data, Maps and Window.");
            return source;
        }
        internal static void CheckFiles(List<AssetFile> files, Settings config)
        {
            if (files.Sum(f => f.Size) > config.MaximumSourceBytes) throw new LocalUpdateException("The update folder exceeds the configured size limit.");
            foreach (var name in Paths.Roots) if (!files.Any(f => f.Name.StartsWith(name + "\\", StringComparison.OrdinalIgnoreCase)))
                throw new LocalUpdateException("Update files are missing. Wait for Dropbox to finish syncing and retry.");
            foreach (var f in files) {
                if (f.Name.IndexOf("conflicted copy", StringComparison.OrdinalIgnoreCase) >= 0 || f.Name.IndexOf("конфликт", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new LocalUpdateException("The update folder contains a conflicted copy. Ask the developer to resolve it.");
                if (f.Name.Equals("ContraDevSync.json", StringComparison.OrdinalIgnoreCase))
                    throw new LocalUpdateException("Remove machine-specific ContraDevSync.json from the shared update folder.");
            }
        }
        internal static void Same(List<AssetFile> files, string source, string channel, AssetFile devPackage = null)
        {
            var current = ChannelRelease.SelectFiles(source, channel, TreeSnapshot.Inventory(source), devPackage);
            if (files.Count != current.Count || files.Where((f, i) => !f.Name.Equals(current[i].Name, StringComparison.Ordinal) || !f.FullPath.Equals(current[i].FullPath, StringComparison.OrdinalIgnoreCase) || f.Size != current[i].Size || f.Ticks != current[i].Ticks).Any())
                throw new LocalUpdateException("Update files are changing. Wait for Dropbox to finish syncing and retry.");
        }
        internal static TreeSnapshot Tree(string root, List<AssetFile> files)
        {
            var resources = files.Where(f => Paths.Roots.Contains(f.Name.Split('\\')[0], StringComparer.OrdinalIgnoreCase)).ToList();
            Func<IEnumerable<AssetFile>, string> canonical = list => string.Join("\n", list.Select(f => f.Name.ToLowerInvariant() + "\t" + f.Size + "\t" + f.Hash));
            string resourceHash = Hashing.Bytes(Encoding.UTF8.GetBytes(canonical(resources)));
            string marker = Path.Combine(root, ".contra-release.json");
            return new TreeSnapshot { Root = root, Files = files, Fingerprint = Hashing.Bytes(Encoding.UTF8.GetBytes("ContraFull/v1\n" + canonical(files))),
                Resources = new Snapshot { Root = root, Files = resources, Fingerprint = resourceHash, Release = "local-" + resourceHash.Substring(0, 12), ReleaseMarker = File.Exists(marker) ? File.ReadAllBytes(marker) : null } };
        }
        internal sealed class SourceWatch : IDisposable
        {
            readonly FileSystemWatcher watcher;
            int changes;
            public int Changes { get { return Volatile.Read(ref changes); } }
            public SourceWatch(string source)
            {
                watcher = new FileSystemWatcher(source) { IncludeSubdirectories = true, InternalBufferSize = 65536,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite };
                FileSystemEventHandler changed = (s, e) => { if (!TreeSnapshot.ControlPath(e.Name) && !TreeSnapshot.Ignored(Path.GetFileName(e.Name))) Interlocked.Increment(ref changes); };
                watcher.Changed += changed; watcher.Created += changed; watcher.Deleted += changed;
                watcher.Renamed += (s, e) => { changed(s, e); if (!TreeSnapshot.ControlPath(e.OldName)) Interlocked.Increment(ref changes); };
                watcher.Error += (s, e) => Interlocked.Increment(ref changes); watcher.EnableRaisingEvents = true;
            }
            public void Assert(int before) { if (Changes != before) throw new LocalUpdateException("Update files changed during preparation. Retry after Dropbox finishes syncing."); }
            public void Dispose() { watcher.Dispose(); }
        }
        internal sealed class Reader
        {
            readonly Stopwatch clock = Stopwatch.StartNew();
            readonly DownloadMeter meter = new DownloadMeter();
            readonly long total;
            long bytes; double lastReport;
            readonly string source, archive;
            readonly long maximum;
            long recoveryBudget = 16 * 1024 * 1024;
            string manifestVersion;
            public Reader(long totalBytes) { total = totalBytes; }
            public Reader(long totalBytes, string game, string root, Settings config, string channel) : this(totalBytes)
            {
                if (game == null || channel != "Dev" || config.PreparedBase) return;
                Paths.CheckArchiveName(config.TargetArchive);
                archive = FileTransaction.Target(game, config.TargetArchive);
                maximum = config.MaximumSourceBytes;
                source = root;
            }
            DeltaManifest ReadIndex()
            {
                var folder = Path.Combine(source, "__ContraUpdater");
                var path = Path.Combine(folder, "latest.json");
                Paths.SafeCloudPath(folder); Paths.SafeCloudPath(path);
                if (new FileInfo(path).Length > 8 * 1024 * 1024) throw new LocalUpdateException("Oversized Dropbox index.");
                var index = Json.Read<DeltaManifest>(path);
                if (index == null) throw new LocalUpdateException("Empty Dropbox index.");
                index.Validate(maximum);
                if (manifestVersion != null && manifestVersion != index.Version)
                    throw new LocalUpdateException("The Dropbox index changed during recovery. Retry after syncing.");
                return index;
            }
            public void CheckRecovery()
            {
                if (manifestVersion != null) ReadIndex();
            }
            // Only reuse a local model when Windows reported ERROR_CRC and the
            // Dropbox content hash independently confirms the installed bytes.
            bool RecoverModel(AssetFile file, CancellationToken token)
            {
                if (archive == null || file.Size <= 0 || file.Size > recoveryBudget ||
                    !file.Name.StartsWith(@"Art\", StringComparison.OrdinalIgnoreCase) ||
                    !file.Name.EndsWith(".w3d", StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(archive)) return false;
                var path = Path.Combine(source, "__ContraUpdater", "latest.json");
                if (!File.Exists(path) || File.GetLastWriteTimeUtc(path).Ticks < file.Ticks) return false;
                token.ThrowIfCancellationRequested();
                var index = ReadIndex();
                var expected = index.Files.SingleOrDefault(f => Paths.Asset(f.Path).Equals(file.Name, StringComparison.OrdinalIgnoreCase));
                if (expected == null || expected.Size != file.Size) return false;
                Paths.PlainFile(archive);
                var entry = BigArchive.Read(archive).Entries.SingleOrDefault(e => e.Name.Equals(file.Name, StringComparison.OrdinalIgnoreCase));
                if (entry == null || entry.Size != file.Size) return false;
                byte[] data;
                using (var reader = new BinaryReader(File.OpenRead(archive))) {
                    reader.BaseStream.Position = entry.Offset;
                    data = reader.ReadBytes(checked((int)entry.Size));
                }
                if (data.Length != file.Size || DropboxContentHash.Stream(new MemoryStream(data), data.Length, token) != expected.Hash) return false;
                Snapshot.AssertFile(file);
                manifestVersion = index.Version;
                recoveryBudget -= data.Length;
                file.VerifiedArt = data;
                ProgressScope.Stage("Verified installed model against the Dropbox index: " + file.Name);
                return true;
            }
            public string Read(AssetFile file, Stream output, CancellationToken token)
            {
                Snapshot.AssertFile(file);
                token.ThrowIfCancellationRequested();
                if (file.VerifiedArt != null && output != null) {
                    output.Write(file.VerifiedArt, 0, file.VerifiedArt.Length);
                    bytes += file.Size;
                    return Hashing.Bytes(file.VerifiedArt);
                }
                long previous = bytes;
                try { return ReadSource(file, output, token); }
                catch (IOException ex) when (output == null && ex.HResult == unchecked((int)0x80070017)) {
                    if (!RecoverModel(file, token)) throw;
                    bytes = previous + file.Size;
                    return Hashing.Bytes(file.VerifiedArt);
                }
            }
            string ReadSource(AssetFile file, Stream output, CancellationToken token)
            {
                // Overlapped reads of a damaged, hydrated placeholder can complete
                // with invalid data. Keep timed reads for remote and online-only files.
                bool timed = file.FullPath.StartsWith(@"\\", StringComparison.Ordinal) ||
                    ((uint)File.GetAttributes(file.FullPath) & (0x1000u | 0x40000u | 0x400000u)) != 0;
                var options = timed ? FileOptions.Asynchronous | FileOptions.SequentialScan : FileOptions.None;
                using (var input = new FileStream(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, options))
                using (var hash = SHA256.Create()) {
                    byte[] buffer = new byte[262144]; long count = 0;
                    while (true) {
                        token.ThrowIfCancellationRequested(); int n;
                        if (!timed) n = input.Read(buffer, 0, buffer.Length);
                        else using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                            timeout.CancelAfter(TimeSpan.FromSeconds(90));
                            try { n = input.ReadAsync(buffer, 0, buffer.Length, timeout.Token).GetAwaiter().GetResult(); }
                            catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); throw new LocalUpdateException("Dropbox is not responding. Resume its sync, then retry the update."); }
                        }
                        if (n == 0) break;
                        if (output != null) output.Write(buffer, 0, n);
                        hash.TransformBlock(buffer, 0, n, buffer, 0); count += n; bytes += n;
                        if (clock.Elapsed.TotalSeconds - lastReport >= 0.15 || bytes == total) {
                            var p = meter.Sample(bytes, total, clock.Elapsed.TotalSeconds); p.Stage = output == null ? "Checking local update" : "Preparing update";
                            p.Detail = output == null ? "Reading the synced update folder." : "Preparing verified game files."; ProgressScope.Report(p); lastReport = clock.Elapsed.TotalSeconds;
                        }
                    }
                    if (count != file.Size) throw new LocalUpdateException("An update file changed while being read. Please retry.");
                    hash.TransformFinalBlock(new byte[0], 0, 0); Snapshot.AssertFile(file);
                    return BitConverter.ToString(hash.Hash).Replace("-", "").ToLowerInvariant();
                }
            }
        }
        // Pin online-only files so Dropbox keeps them available for subsequent launches.
        // Unsupported providers simply hydrate on the normal read; no shared content is written.
        internal static void RequestOffline(List<AssetFile> files, CancellationToken token)
        {
            foreach (var file in files) {
                token.ThrowIfCancellationRequested(); uint attributes = (uint)File.GetAttributes(file.FullPath);
                if ((attributes & (0x1000u | 0x40000u | 0x400000u)) == 0) continue;
                try {
                    using (var handle = CreateFile(file.FullPath, 0, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero))
                        if (!handle.IsInvalid) CfSetPinState(handle, 1, 0, IntPtr.Zero);
                } catch (DllNotFoundException) { return; } catch (EntryPointNotFoundException) { return; }
            }
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("cldapi.dll")] static extern int CfSetPinState(SafeFileHandle handle, int state, int flags, IntPtr overlapped);

        static bool DropboxRunning()
        {
            var clients = Process.GetProcessesByName("Dropbox"); bool running = clients.Length != 0;
            foreach (var client in clients) client.Dispose(); return running;
        }
        static void EnsureDropbox(CancellationToken token)
        {
            if (DropboxRunning()) return;
            var installed = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData }
                .Select(p => Path.Combine(Environment.GetFolderPath(p), @"Dropbox\Client\Dropbox.exe")).FirstOrDefault(File.Exists);
            if (installed != null) {
                ProgressScope.Stage("Starting Dropbox...");
                using (var process = Process.Start(new ProcessStartInfo(installed) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden })) { }
                for (int i = 0; i < 30; i++) { if (token.WaitHandle.WaitOne(500)) token.ThrowIfCancellationRequested(); if (DropboxRunning()) return; }
            }
            throw new LocalUpdateException("Start Dropbox, wait for sync to finish, then click Retry update.");
        }

        public static FullOutcome Run(string game, Settings config, Action<string> progress, CancellationToken token,
            bool checkProcesses = true, bool deferLoadedFiles = true, Action beforeCommit = null, Action<int> afterFile = null)
        {
            game = Path.GetFullPath(game); Paths.PlainDirectory(game); Paths.CheckArchiveName(config.TargetArchive);
            string source;
            try { source = config.PreparedBase ? MerserBaseSync.ValidatePrepared(game, config.ResolveSource()) : ValidateSource(game, config.ResolveSource()); }
            catch (LocalUpdateException) { throw; } catch (IOException) { throw new LocalUpdateException("Update folder not found. Select it in Launcher Setup."); }
            if (checkProcesses) Engine.EnsureStopped(true);
            if (config.RequireDropboxRunning) EnsureDropbox(token);
            if (!config.PreparedBase && config.Channel == "Merser" && ChannelRelease.ReadRelease(source, "Merser").FollowDev)
                return MerserBaseSync.Run(game, config, progress, token, checkProcesses, deferLoadedFiles, beforeCommit, afterFile);
            string area = Path.Combine(game, ".ContraDevSync"); Paths.PlainDirectory(area); Directory.CreateDirectory(area);
            string lockPath = Path.Combine(area, "update.lock"); Paths.PlainFile(lockPath);
            using (var held = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            using (var watch = new SourceWatch(source)) {
                FileTransaction.Recover(game); FullSync.CleanupCompleted(game);
                progress("Checking local update folder..."); ProgressScope.Stage("Checking local update folder...");
                var files = ChannelRelease.SelectFiles(source, config.Channel, TreeSnapshot.Inventory(source), OnlinePackage.FromDev(config, source));
                CheckFiles(files, config); RequestOffline(files, token);
                var verifier = new Reader(files.Sum(f => f.Size), game, source, config, config.Channel);
                Action checkSource = () => { Same(files, source, config.Channel, OnlinePackage.FromDev(config, source)); verifier.CheckRecovery(); };
                int version = watch.Changes;
                if (token.WaitHandle.WaitOne(config.QuietMilliseconds)) token.ThrowIfCancellationRequested();
                watch.Assert(version); checkSource();
                foreach (var file in files) { token.ThrowIfCancellationRequested(); file.Hash = verifier.Read(file, null, token); }
                watch.Assert(version); checkSource();
                var snapshot = Tree(source, files);
                ChannelRelease.Verify(source, config.Channel, files, token);
                string statePath = Path.Combine(area, "full-state.json"); Paths.PlainFile(statePath);
                var old = File.Exists(statePath) ? Json.Read<FullState>(statePath) : null;
                ProgressScope.Stage("Verifying installed files...");
                if (old != null && old.Channel == config.Channel && old.Fingerprint == snapshot.Fingerprint && FullSync.VerifyState(game, old, token)) {
                    watch.Assert(version); checkSource();
                    return new FullOutcome { Summary = new SyncResult { Revision = old.BuildId, FileCount = old.SourceCount, Bytes = old.SourceBytes } };
                }
                long required = snapshot.Bytes * 3 + config.MinimumFreeBytes;
                if (new DriveInfo(Path.GetPathRoot(game)).AvailableFreeSpace < required) throw new IOException("At least " + Math.Ceiling(required / 1073741824.0) + " GB of free space is required.");
                string id = Guid.NewGuid().ToString("N"), stage = Path.Combine(area, "client-" + id); Directory.CreateDirectory(stage);
                bool keep = false;
                try {
                    string treeRoot = Path.Combine(stage, "files"); Directory.CreateDirectory(treeRoot);
                    var stagedFiles = new List<AssetFile>(); var reader = new Reader(snapshot.Bytes);
                    foreach (var file in files) {
                        token.ThrowIfCancellationRequested(); string destination = FileTransaction.Target(treeRoot, file.Name); Directory.CreateDirectory(Path.GetDirectoryName(destination));
                        using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                            if (reader.Read(file, output, token) != file.Hash) throw new LocalUpdateException("Update contents changed during preparation. Please retry."); output.Flush(true);
                        }
                        stagedFiles.Add(new AssetFile { Name = file.Name, FullPath = destination, Size = file.Size, Hash = file.Hash, Ticks = File.GetLastWriteTimeUtc(destination).Ticks });
                    }
                    var package = OnlinePackage.Latest(stagedFiles);
                    if (package != null && BigArchive.Read(package.FullPath).Entries.Count == 0)
                        throw new LocalUpdateException("The Generals Online package is empty. Wait for Dropbox to finish syncing and retry.");
                    watch.Assert(version); checkSource();
                    var plan = FullSync.Prepare(game, stage, id, Tree(treeRoot, stagedFiles), config, progress, token);
                    if (beforeCommit != null) beforeCommit(); watch.Assert(version); checkSource();
                    ChannelRelease.Verify(source, config.Channel, files, token); token.ThrowIfCancellationRequested();
                    if (checkProcesses) Engine.EnsureStopped(true);
                    var result = new FullOutcome { Summary = new SyncResult { Changed = plan.Files.Count > 0, Revision = plan.BuildId, FileCount = plan.SourceCount, Bytes = plan.SourceBytes, Backup = Path.Combine(area, "backups", "full-" + id) } };
                    if (deferLoadedFiles && plan.RestartRequired) { keep = true; result.PendingPlan = Path.Combine(stage, "plan.json"); return result; }
                    progress("Installing verified files..."); ProgressScope.Stage("Installing verified files...");
                    FileTransaction.Commit(plan, token, afterFile, () => { if (checkProcesses) Engine.EnsureStopped(true); }); return result;
                } finally { if (!keep && !File.Exists(Path.Combine(area, "active-full-update.json"))) ClientSourceSync.Cleanup(stage, area); }
            }
        }
    }
}
