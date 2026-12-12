using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace ContraDevSync
{
    public sealed class DevHunk { public string Before, After; }
    public sealed class DevTextPatch { public string Path, BaseHash; public List<DevHunk> Hunks; }
    public sealed class DevArchivePatch { public string Path, BaseArchive; public List<DevTextPatch> Patches; public List<string> ExtraEntries; }
    public sealed class DevOverlayPolicy
    {
        public int Format = 1;
        public string DevEngineHash;
        public List<string> Overrides;
        public List<DevArchivePatch> Archives;
    }

    public static class MerserBaseSync
    {
        public const string PolicyPath = @"Merser\DevOverlay.json";
        static readonly Encoding Bytes = Encoding.GetEncoding(28591);

        public static string ValidatePrepared(string game, string source)
        {
            string parent = Path.GetFullPath(Path.Combine(game, ".ContraDevSync")).TrimEnd('\\') + "\\";
            source = Path.GetFullPath(source);
            string directory = Path.GetDirectoryName(source);
            if (!source.StartsWith(parent, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(source) != "files" ||
                !string.Equals(Path.GetDirectoryName(directory) + "\\", parent, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(directory).StartsWith("client-base-"))
                throw new IOException("Invalid prepared update path.");
            Paths.PlainDirectory(source);
            return source;
        }

        static TreeSnapshot Capture(string root, string channel, Settings config, CancellationToken token,
            string game = null, Action<Action> registerCheck = null)
        {
            var files = ChannelRelease.SelectFiles(root, channel, TreeSnapshot.Inventory(root));
            LocalFolderSync.CheckFiles(files, config);
            LocalFolderSync.RequestOffline(files, token);
            if (token.WaitHandle.WaitOne(config.QuietMilliseconds)) token.ThrowIfCancellationRequested();
            var reader = new LocalFolderSync.Reader(files.Sum(f => f.Size), game, root, config, channel);
            foreach (var file in files) file.Hash = reader.Read(file, null, token);
            if (registerCheck != null) registerCheck(reader.CheckRecovery);
            LocalFolderSync.Same(files, root, channel);
            ChannelRelease.Verify(root, channel, files, token);
            return LocalFolderSync.Tree(root, files);
        }

        public static FullOutcome Run(string game, Settings config, Action<string> progress, CancellationToken token,
            bool checkProcesses, bool deferLoadedFiles, Action beforeCommit, Action<int> afterFile)
        {
            string merser = LocalFolderSync.ValidateSource(game, config.ResolveSource());
            string dev;
            try { dev = LocalFolderSync.ValidateSource(game, new Settings { SourcePath = config.SourcePath, DropboxRelativePath = config.DropboxRelativePath }.ResolveSource()); }
            catch (IOException) { throw new LocalUpdateException("Merser needs the Dev !010 folder as its base. Select the Dev source folder in Launcher Setup and let Dropbox sync it."); }
            if (dev.Equals(merser, StringComparison.OrdinalIgnoreCase)) throw new LocalUpdateException("Dev and Merser must use different folders.");
            string area = Path.Combine(game, ".ContraDevSync"); Paths.PlainDirectory(area); Directory.CreateDirectory(area);
            string lockFile = FileTransaction.Target(game, @".ContraDevSync\base-update.lock"); Paths.PlainFile(lockFile);
            using (var held = new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            using (var dw = new LocalFolderSync.SourceWatch(dev))
            using (var mw = new LocalFolderSync.SourceWatch(merser))
            {
                progress("Checking Dev base and Merser changes...");
                string manifest = Path.Combine(merser, ChannelRelease.Manifest);
                string manifestHash = Hashing.File(manifest, token);
                Action checkRecovery = null;
                var ds = Capture(dev, "Dev", config, token, game, check => checkRecovery = check);
                var ms = Capture(merser, "Merser", config, token);
                int dv = dw.Changes, mv = mw.Changes;
                Action assertSources = () => {
                    dw.Assert(dv); mw.Assert(mv);
                    checkRecovery();
                    LocalFolderSync.Same(ds.Files, dev, "Dev"); LocalFolderSync.Same(ms.Files, merser, "Merser");
                    if (Hashing.File(manifest, token) != manifestHash) throw new LocalUpdateException("The Merser release changed. Retry after syncing.");
                };
                assertSources();
                string key = Hashing.Bytes(Encoding.UTF8.GetBytes("MerserBase/v2\n" + ds.Fingerprint + ms.Fingerprint + manifestHash));
                string cache = Path.Combine(area, "client-base-" + key.Substring(0, 24)), effective = Path.Combine(cache, "files");
                string seal = Path.Combine(effective, ChannelRelease.Manifest);
                bool valid = false;
                string keyFile = Path.Combine(cache, "input-key.txt");
                if (File.Exists(seal) && File.Exists(keyFile) && File.ReadAllText(keyFile) == key) {
                    try { var snapshot = Capture(effective, "Merser", config, token); valid = snapshot.Files.Count > 0; }
                    catch (IOException) { }
                }
                if (!valid) {
                    if (Directory.Exists(cache)) ClientSourceSync.Cleanup(cache, area);
                    if (new DriveInfo(Path.GetPathRoot(game)).AvailableFreeSpace < (ds.Bytes + ms.Bytes) * 3 + config.MinimumFreeBytes)
                        throw new LocalUpdateException("Not enough free space to prepare the Dev and Merser update.");
                    Directory.CreateDirectory(effective);
                    try {
                        Compose(effective, ds, ms, progress, token);
                        assertSources();
                        var tree = TreeSnapshot.Capture(effective, progress, token);
                        File.WriteAllText(keyFile, key);
                        Directory.CreateDirectory(Path.GetDirectoryName(seal));
                        Json.Write(seal, new MerserRelease { Version = "Dev " + ds.Fingerprint.Substring(0, 12) + " + Merser", Files = tree.Files.Select(f => new ChannelFile { Path = f.Name, Hash = f.Hash, Size = f.Size }).ToList() });
                    } catch { ClientSourceSync.Cleanup(cache, area); throw; }
                }
                var serializer = new JavaScriptSerializer { MaxJsonLength = 16777216 };
                var prepared = serializer.Deserialize<Settings>(serializer.Serialize(config));
                prepared.PreparedBase = true; prepared.MerserSourcePath = effective; prepared.RequireDropboxRunning = false;
                var result = LocalFolderSync.Run(game, prepared, progress, token, checkProcesses, deferLoadedFiles,
                    () => { if (beforeCommit != null) beforeCommit(); assertSources(); }, afterFile);
                progress("Dev base " + ds.Fingerprint.Substring(0, 12).ToUpperInvariant() + " with Merser changes is ready.");
                foreach (string previous in Directory.GetDirectories(area, "client-base-*")) {
                    if (previous.Equals(cache, StringComparison.OrdinalIgnoreCase)) continue;
                    try { ClientSourceSync.Cleanup(previous, area); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                return result;
            }
        }

        static void Compose(string output, TreeSnapshot dev, TreeSnapshot merser, Action<string> progress, CancellationToken token)
        {
            var mf = merser.Files.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
            AssetFile policyFile;
            if (!mf.TryGetValue(PolicyPath, out policyFile)) throw new LocalUpdateException("Merser is missing its Dev overlay policy.");
            var policy = Json.Read<DevOverlayPolicy>(policyFile.FullPath);
            if (policy == null || policy.Format != 1 || policy.Overrides == null || policy.Archives == null) throw new LocalUpdateException("Invalid Merser Dev overlay policy.");
            var engine = dev.Files.FirstOrDefault(f => f.Name.Equals("generalszh.exe", StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(policy.DevEngineHash) || engine == null || !engine.Hash.Equals(policy.DevEngineHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new LocalUpdateException("Dev updated its game engine. A compatible Merser build is required. The installed version was kept.");
            }
            var overrides = new HashSet<string>(policy.Overrides.Select(Paths.Asset), StringComparer.OrdinalIgnoreCase);
            if (!overrides.Contains(PolicyPath)) throw new LocalUpdateException("The overlay policy must be part of the Merser release.");
            var files = dev.Files.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
            foreach (string name in overrides) {
                AssetFile file;
                if (!mf.TryGetValue(name, out file)) throw new LocalUpdateException("Merser override missing: " + name);
                files[name] = file;
            }
            progress("Combining current Dev files with Merser...");
            var online = OnlinePackage.Latest(merser.Files.Concat(dev.Files));
            if (online != null) {
                foreach (string older in files.Keys.Where(name => OnlinePackage.Supersedes(online, name)).ToList()) files.Remove(older);
                files[online.Name] = online;
            }
            foreach (var file in files.Values) {
                token.ThrowIfCancellationRequested(); Snapshot.AssertFile(file);
                string target = FileTransaction.Target(output, file.Name); Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (file.VerifiedArt == null) File.Copy(file.FullPath, target);
                else using (var stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    stream.Write(file.VerifiedArt, 0, file.VerifiedArt.Length);
                if (Hashing.File(target, token) != file.Hash) throw new LocalUpdateException("A source file changed: " + file.Name);
                Snapshot.AssertFile(file);
            }
            var patched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var archive in policy.Archives) {
                string path = Paths.Asset(archive.Path);
                if (!overrides.Contains(path) || !patched.Add(path) || archive.Patches == null) throw new LocalUpdateException("Invalid archive overlay: " + path);
                var ours = ReadArchive(FileTransaction.Target(output, path));
                Dictionary<string, byte[]> incoming = null;
                if (!string.IsNullOrEmpty(archive.BaseArchive)) incoming = ReadArchive(FileTransaction.Target(dev.Root, Paths.Asset(archive.BaseArchive)));
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var patch in archive.Patches) {
                    string entry = Paths.Asset(patch.Path);
                    if (!ours.ContainsKey(entry) || !names.Add(entry) || patch.Hunks == null) throw new LocalUpdateException("Invalid text overlay: " + entry);
                    byte[] data = null;
                    if (incoming != null) incoming.TryGetValue(entry, out data);
                    else {
                        var asset = dev.Files.FirstOrDefault(f => f.Name.Equals(entry, StringComparison.OrdinalIgnoreCase));
                        if (asset != null) { data = File.ReadAllBytes(asset.FullPath); if (Hashing.Bytes(data) != asset.Hash) throw new LocalUpdateException("Dev changed during merge: " + entry); }
                    }
                    if (data == null) throw new LocalUpdateException("Dev removed a file used by Merser: " + entry + ". A compatible Merser update is required.");
                    if (Hashing.Bytes(data).Equals(patch.BaseHash, StringComparison.OrdinalIgnoreCase)) continue;
                    ours[entry] = ApplyPatch(entry, data, patch.Hunks);
                }
                if (incoming != null) {
                    var extra = new HashSet<string>((archive.ExtraEntries ?? new List<string>()).Select(Paths.Asset), StringComparer.OrdinalIgnoreCase);
                    foreach (var file in incoming) {
                        if (extra.Contains(file.Key) && (!ours.ContainsKey(file.Key) || Hashing.Bytes(ours[file.Key]) != Hashing.Bytes(file.Value)))
                            throw new LocalUpdateException("Dev added an archive entry used by Merser: " + file.Key + ". A compatible Merser update is required.");
                        if (!names.Contains(file.Key)) ours[file.Key] = file.Value;
                    }
                    foreach (string name in ours.Keys.ToList()) if (!names.Contains(name) && !extra.Contains(name) && !incoming.ContainsKey(name)) ours.Remove(name);
                } else {
                    foreach (var file in dev.Files) {
                        byte[] data;
                        if (!names.Contains(file.Name) && ours.TryGetValue(file.Name, out data) && Hashing.Bytes(data) != file.Hash)
                            throw new LocalUpdateException("Dev added a file already used by Merser: " + file.Name + ". A compatible Merser update is required.");
                    }
                }
                WriteArchive(FileTransaction.Target(output, path), ours, token);
            }
            ValidateCommandSets(output);
        }

        static void ValidateCommandSets(string output)
        {
            var overlay = ReadArchive(FileTransaction.Target(output, @"Merser\SmartAttack.big"));
            Func<string, byte[]> read = name => {
                name = Paths.Asset(name);
                byte[] data;
                if (overlay.TryGetValue(name, out data)) return data;
                string path = FileTransaction.Target(output, name);
                return File.Exists(path) ? File.ReadAllBytes(path) : null;
            };
            byte[] buttons = read(@"Data\INI\CommandButton.ini"), sets = read(@"Data\INI\CommandSet.ini");
            if (buttons == null || sets == null) return;
            Func<string, HashSet<string>, string> expand = null;
            expand = (name, stack) => {
                name = Paths.Asset(name);
                if (!stack.Add(name)) throw new LocalUpdateException("Circular INI include: " + name);
                byte[] data = read(name);
                if (data == null) throw new LocalUpdateException("Missing INI include: " + name);
                var result = new StringBuilder();
                foreach (string raw in Bytes.GetString(data).Split('\n')) {
                    string line = raw.Split(';')[0].Trim();
                    var include = Regex.Match(line, "^#include\\s+[\\\"<]([^\\\">]+)[\\\">]", RegexOptions.IgnoreCase);
                    if (include.Success) {
                        string child = include.Groups[1].Value.Replace('/', '\\');
                        if (!child.StartsWith(@"Data\", StringComparison.OrdinalIgnoreCase)) child = Path.Combine(Path.GetDirectoryName(name), child);
                        result.AppendLine(expand(child, stack));
                    } else result.AppendLine(line);
                }
                stack.Remove(name);
                return result.ToString();
            };
            var names = new HashSet<string>(Regex.Matches(expand(@"Data\INI\CommandButton.ini", new HashSet<string>(StringComparer.OrdinalIgnoreCase)), @"(?m)^CommandButton\s+(\S+)")
                .Cast<Match>().Select(m => m.Groups[1].Value), StringComparer.Ordinal);
            string current = null;
            foreach (string line in expand(@"Data\INI\CommandSet.ini", new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Split('\n')) {
                var heading = Regex.Match(line, @"^CommandSet\s+(\S+)");
                if (heading.Success) current = heading.Groups[1].Value;
                else if (line.Trim() == "End") current = null;
                else if (current != null) {
                    var slot = Regex.Match(line, @"^\d+\s*=\s*(\S+)");
                    if (slot.Success && !slot.Groups[1].Value.Equals("None", StringComparison.OrdinalIgnoreCase) && !names.Contains(slot.Groups[1].Value))
                        throw new LocalUpdateException("Invalid update: " + current + " references missing button " + slot.Groups[1].Value + ". The installed version was kept.");
                }
            }
        }

        public static byte[] ApplyPatch(string name, byte[] data, List<DevHunk> hunks)
        {
            string text = Bytes.GetString(data), newline = text.Contains("\r\n") ? "\r\n" : "\n";
            text = text.Replace("\r\n", "\n");
            foreach (var h in hunks) {
                if (h == null || string.IsNullOrEmpty(h.Before) || h.After == null) throw new LocalUpdateException("Invalid merge rule: " + name);
                int at = text.IndexOf(h.Before, StringComparison.Ordinal);
                if (at >= 0 && text.IndexOf(h.Before, at + 1, StringComparison.Ordinal) < 0) {
                    text = text.Substring(0, at) + h.After + text.Substring(at + h.Before.Length); continue;
                }
                int done = string.IsNullOrEmpty(h.After) ? -1 : text.IndexOf(h.After, StringComparison.Ordinal);
                if (at < 0 && done >= 0 && text.IndexOf(h.After, done + 1, StringComparison.Ordinal) < 0) continue;
                throw new LocalUpdateException("Dev and Merser both changed " + name + ". The installed version was kept. A compatible Merser update is required.");
            }
            return Bytes.GetBytes(text.Replace("\n", newline));
        }

        internal static Dictionary<string, byte[]> ReadArchive(string path)
        {
            var result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var archive = BigArchive.Read(path);
            using (var stream = File.OpenRead(path)) using (var reader = new BinaryReader(stream))
                foreach (var entry in archive.Entries) { stream.Position = entry.Offset; var data = reader.ReadBytes(checked((int)entry.Size)); if (data.Length != entry.Size) throw new EndOfStreamException(); result.Add(entry.Name, data); }
            return result;
        }
        internal static void WriteArchive(string path, Dictionary<string, byte[]> entries, CancellationToken token)
        {
            var files = entries.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase).ToList();
            long header = 16 + files.Sum(e => 9L + Encoding.ASCII.GetByteCount(e.Key)), total = header + files.Sum(e => (long)e.Value.Length);
            if (total > uint.MaxValue) throw new IOException("Archive exceeds 4 GB.");
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None)) using (var writer = new BinaryWriter(stream)) {
                Action<uint> be = n => writer.Write(new[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n });
                writer.Write(Encoding.ASCII.GetBytes("BIGF")); writer.Write((uint)total); be((uint)files.Count); be((uint)header);
                uint offset = (uint)header;
                foreach (var e in files) { be(offset); be((uint)e.Value.Length); writer.Write(Encoding.ASCII.GetBytes(e.Key)); writer.Write((byte)0); offset += (uint)e.Value.Length; }
                foreach (var e in files) { token.ThrowIfCancellationRequested(); writer.Write(e.Value); }
                writer.Flush(); stream.Flush(true);
            }
            BigArchive.Read(path);
        }
    }
}
