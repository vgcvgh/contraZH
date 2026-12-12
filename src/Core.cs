using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace ContraDevSync
{
    public sealed class Settings
    {
        public bool Enabled = true;
        internal bool PreparedBase;
        public string UpdateMode = "Manifest";
        public string FolderUrl = "";
        public string CloudManifestUrl = "";
        public bool RequireCloud = false;
        public string FolderPrefix = "!010";
        public long MaximumSourceBytes = 2147483648L;
        public string ManifestUrl = "";
        public string SourcePath = "";
        public string Channel = "Dev";
        public string MerserSourcePath = "";
        public string MerserDropboxRelativePath = @"Merser Sharing Folder\Merser";
        public string DropboxRelativePath = @"inserted files\!010";
        public string TargetArchive = "!!!ContraX_Dev.big";
        public bool RequireDropboxRunning = true;
        public int QuietMilliseconds = 2000;
        public long MinimumFreeBytes = 1073741824;
        public static Settings Load(string game)
        {
            string path = Path.Combine(game, "ContraDevSync.json");
            if (!File.Exists(path)) throw new IOException("The settings file ContraDevSync.json was not found.");
            var value = Json.Read<Settings>(path);
            if (value == null || value.QuietMilliseconds < 0 || value.QuietMilliseconds > 30000 || value.MinimumFreeBytes < 0)
                throw new IOException("The update settings are invalid.");
            // Import previous installations before validating the selected channel.
            var legacy = Json.Read<Dictionary<string, object>>(path);
            if (value.Channel == "Mercer") value.Channel = "Merser";
            if (string.IsNullOrWhiteSpace(value.MerserSourcePath) && legacy.ContainsKey("MercerSourcePath"))
                value.MerserSourcePath = legacy["MercerSourcePath"] as string ?? "";
            if (!legacy.ContainsKey("MerserDropboxRelativePath") && legacy.ContainsKey("MercerDropboxRelativePath"))
                value.MerserDropboxRelativePath = legacy["MercerDropboxRelativePath"] as string ?? value.MerserDropboxRelativePath;
            value.MerserSourcePath = RenamedSource(value.MerserSourcePath);
            if (value.MerserDropboxRelativePath.EndsWith(@"\Mercer", StringComparison.OrdinalIgnoreCase))
                value.MerserDropboxRelativePath = value.MerserDropboxRelativePath.Substring(0, value.MerserDropboxRelativePath.Length - 6) + "Merser";
            Paths.CheckArchiveName(value.TargetArchive);
            if (value.Channel != "Dev" && value.Channel != "Merser") throw new IOException("Unknown version. Choose Dev or Merser.");
            if (value.UpdateMode != "Manifest" && value.UpdateMode != "Folder" && value.UpdateMode != "FullFolder" && value.UpdateMode != "LocalFolder") throw new IOException("The update mode is not supported.");
            if (value.UpdateMode != "Manifest" && (value.MaximumSourceBytes < 1 || value.MaximumSourceBytes > uint.MaxValue - 16777216L)) throw new IOException("The resource size limit is invalid.");
            return value;
        }
        public void Save(string game)
        {
            string path = Path.Combine(game, "ContraDevSync.json"), temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            Paths.PlainFile(path); Json.Write(temp, this);
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }
        static string RenamedSource(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) return "";
            string full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(source)).TrimEnd('\\');
            if (Path.GetFileName(full).Equals("Mercer", StringComparison.OrdinalIgnoreCase)) {
                string renamed = Path.Combine(Path.GetDirectoryName(full), "Merser");
                if (Directory.Exists(renamed)) return renamed;
            }
            return source;
        }
        public string ResolveSource()
        {
            if (Channel == "Merser" || Channel == "Mercer") {
                try { return new Settings { SourcePath = RenamedSource(MerserSourcePath), DropboxRelativePath = MerserDropboxRelativePath }.ResolveSource(); }
                catch (IOException) {
                    if (!string.IsNullOrWhiteSpace(MerserSourcePath)) throw;
                    return new Settings { DropboxRelativePath = @"Merser Sharing Folder\Mercer" }.ResolveSource();
                }
            }
            if (!string.IsNullOrWhiteSpace(SourcePath)) return Path.GetFullPath(Environment.ExpandEnvironmentVariables(SourcePath));
            var candidates = new List<string>();
            foreach (var parent in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData })
            {
                var info = Path.Combine(Environment.GetFolderPath(parent), @"Dropbox\info.json");
                if (!File.Exists(info)) continue;
                var accounts = Json.Read<Dictionary<string, object>>(info);
                foreach (var account in accounts.Values)
                {
                    var fields = account as Dictionary<string, object>;
                    if (fields != null && fields.ContainsKey("path")) candidates.Add(Path.Combine((string)fields["path"], DropboxRelativePath));
                }
            }
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Dropbox", DropboxRelativePath));
            var found = candidates.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists).ToList();
            if (found.Count != 1) throw new IOException("Could not identify a unique local Dropbox folder. Set SourcePath in ContraDevSync.json.");
            return found[0];
        }
    }

    public static class Json
    {
        public static T Read<T>(string path) { return new JavaScriptSerializer { MaxJsonLength = 16777216 }.Deserialize<T>(File.ReadAllText(path)); }
        public static void Write(string path, object value)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(new JavaScriptSerializer { MaxJsonLength = 16777216 }.Serialize(value));
            using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); }
        }
    }

    public static class Paths
    {
        public static readonly string[] Roots = { "Art", "Data", "Maps", "Window" };
        public static string Asset(string path)
        {
            string value = path.Replace('/', '\\');
            if (value.Length == 0 || value.Length > 259 || value[0] == '\\' || value.Any(c => c < 32 || c > 126)) throw new IOException("Invalid name inside the BIG archive: " + path);
            foreach (string part in value.Split('\\'))
                if (part.Length == 0 || part == "." || part == ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || part.EndsWith(".") || part.EndsWith(" "))
                    throw new IOException("Invalid path inside the BIG archive: " + path);
            return value;
        }
        public static void CheckArchiveName(string name)
        {
            if (string.IsNullOrEmpty(name) || name != Path.GetFileName(name) || !name.EndsWith(".big", StringComparison.OrdinalIgnoreCase) || !name.StartsWith("!!!ContraX_Dev", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Only !!!ContraX_Dev*.big archives in the game folder can be updated.");
            Asset(name);
        }
        public static void PlainDirectory(string path)
        {
            for (var dir = new DirectoryInfo(Path.GetFullPath(path)); dir != null; dir = dir.Parent)
                if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("The destination folder must not be a symbolic link or junction: " + dir.FullName);
        }
        public static void PlainFile(string path)
        {
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("The destination file is a symbolic link: " + path);
        }
        public static void SafeCloudPath(string path)
        {
            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReparsePoint) == 0) return;
            using (var h = CreateFile(path, 0, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero))
            {
                if (h.IsInvalid) throw new IOException("Could not verify the Dropbox file placeholder: " + path);
                byte[] data = new byte[16384]; int returned;
                if (!DeviceIoControl(h, 0x900A8, IntPtr.Zero, 0, data, data.Length, out returned, IntPtr.Zero)) throw new IOException("Could not read the file link type: " + path);
                uint tag = BitConverter.ToUInt32(data, 0);
                if ((tag & 0xFFFF0FFFu) != 0x9000001Au) throw new IOException("Symbolic links and junctions are not allowed in the source: " + path);
            }
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr input, int inputSize, byte[] output, int outputSize, out int returned, IntPtr overlapped);
    }

    public sealed class AssetFile
    {
        public string Name, FullPath, Hash;
        public long Size, Ticks;
        internal byte[] VerifiedArt { get; set; }
    }
    public sealed class Snapshot
    {
        public string Root, Fingerprint, Release;
        public List<AssetFile> Files;
        public byte[] ReleaseMarker;
        public long Bytes { get { return Files.Sum(f => f.Size); } }
        public static Snapshot Capture(string source, int quietMilliseconds, Action<string> progress, CancellationToken cancel, bool validateRelease = true)
        {
            source = Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar);
            for (var d = new DirectoryInfo(source); d != null; d = d.Parent) Paths.SafeCloudPath(d.FullName);
            var initial = Inventory(source);
            if (initial.Count == 0) throw new IOException("The update folders contain no files.");
            if (cancel.WaitHandle.WaitOne(quietMilliseconds)) cancel.ThrowIfCancellationRequested();
            AssertSame(initial, Inventory(source));
            byte[] marker = Marker(source);
            for (int i = 0; i < initial.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();
                if (i % 25 == 0 || i == initial.Count - 1) { progress("Verifying files: " + (i + 1) + " / " + initial.Count); ProgressScope.Stage("Verifying update files", i + 1, initial.Count); }
                AssetFile f = initial[i];
                using (var stream = new FileStream(f.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    f.Hash = Hashing.Stream(stream, stream.Length, cancel);
                AssertFile(f);
            }
            AssertSame(initial, Inventory(source));
            if (!MarkerEqual(marker, Marker(source))) throw new IOException("Dropbox changed the release description during verification. Retry after synchronization finishes.");
            string canonical = string.Join("\n", initial.Select(f => f.Name.ToLowerInvariant() + "\t" + f.Size + "\t" + f.Hash));
            string fingerprint = Hashing.Bytes(Encoding.UTF8.GetBytes(canonical));
            string release = "local-" + fingerprint.Substring(0, 12);
            if (marker != null && validateRelease)
            {
                var declared = new JavaScriptSerializer().Deserialize<ReleaseInfo>(Encoding.UTF8.GetString(marker));
                if (declared == null || !string.Equals(declared.SourceFingerprint, fingerprint, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Dropbox has not finished synchronizing the published release. The installed archive has been kept. Wait for synchronization to finish.");
                release = declared.Release;
            }
            return new Snapshot { Root = source, Files = initial, Fingerprint = fingerprint, Release = release, ReleaseMarker = marker };
        }
        public static List<AssetFile> Inventory(string source)
        {
            var result = new List<AssetFile>();
            foreach (string root in Paths.Roots)
            {
                string directory = Path.Combine(source, root);
                if (!Directory.Exists(directory)) throw new IOException("A required Dropbox folder is missing: " + root);
                Walk(directory, source, result);
            }
            result.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in result) if (!names.Add(f.Name)) throw new IOException("Duplicate name: " + f.Name);
            if (result.Count > 100000 || result.Sum(f => f.Size) >= uint.MaxValue - 16777216L) throw new IOException("The release exceeds the BIG format limits.");
            return result;
        }
        static void Walk(string folder, string root, List<AssetFile> output)
        {
            Paths.SafeCloudPath(folder);
            foreach (string file in Directory.GetFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || name.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase) || name.Equals(".ds_store", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.IndexOf("conflicted copy", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("конфликт", StringComparison.OrdinalIgnoreCase) >= 0) throw new IOException("Dropbox contains a conflicted copy: " + name);
                Paths.SafeCloudPath(file);
                var info = new FileInfo(file);
                output.Add(new AssetFile { Name = Paths.Asset(file.Substring(root.Length + 1)), FullPath = file, Size = info.Length, Ticks = info.LastWriteTimeUtc.Ticks });
            }
            foreach (string child in Directory.GetDirectories(folder)) Walk(child, root, output);
        }
        static byte[] Marker(string source) { var p = Path.Combine(source, ".contra-release.json"); if (!File.Exists(p)) return null; Paths.SafeCloudPath(p); if (new FileInfo(p).Length > 65536) throw new IOException("The release description exceeds the size limit."); return File.ReadAllBytes(p); }
        static bool MarkerEqual(byte[] a, byte[] b) { return a == null ? b == null : b != null && a.SequenceEqual(b); }
        public void AssertStable() { AssertSame(Files, Inventory(Root)); if (!MarkerEqual(ReleaseMarker, Marker(Root))) throw new IOException("The Dropbox release changed while the archive was being built."); }
        public static void AssertFile(AssetFile f) { var i = new FileInfo(f.FullPath); if (!i.Exists || i.Length != f.Size || i.LastWriteTimeUtc.Ticks != f.Ticks) throw new IOException("A file changed while the archive was being built: " + f.Name); }
        static void AssertSame(List<AssetFile> a, List<AssetFile> b)
        {
            if (a.Count != b.Count) throw new IOException("Dropbox is still changing the file list. Please retry later.");
            for (int i = 0; i < a.Count; i++) if (!string.Equals(a[i].Name, b[i].Name, StringComparison.Ordinal) || a[i].Size != b[i].Size || a[i].Ticks != b[i].Ticks) throw new IOException("Dropbox is still updating files. Retry after synchronization finishes.");
        }
    }
    public sealed class ReleaseInfo { public string Release; public string SourceFingerprint; }
    public static class Hashing
    {
        public static string Bytes(byte[] bytes) { using (var h = SHA256.Create()) return Hex(h.ComputeHash(bytes)); }
        public static string File(string path, CancellationToken token) { using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) return Stream(f, f.Length, token); }
        public static string Stream(Stream stream, long count, CancellationToken token)
        {
            using (var h = SHA256.Create()) { Copy(stream, null, count, h, token); return Hex(h.Hash); }
        }
        public static string Copy(Stream input, Stream output, long count, HashAlgorithm hash, CancellationToken cancel)
        {
            byte[] buffer = new byte[1048576];
            while (count > 0) { cancel.ThrowIfCancellationRequested(); int n = input.Read(buffer, 0, (int)Math.Min(buffer.Length, count)); if (n == 0) throw new EndOfStreamException("Unexpected end of file."); if (output != null) output.Write(buffer, 0, n); hash.TransformBlock(buffer, 0, n, buffer, 0); count -= n; }
            hash.TransformFinalBlock(new byte[0], 0, 0); return Hex(hash.Hash);
        }
        static string Hex(byte[] bytes) { return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant(); }
    }

    public sealed class BigEntry { public string Name, Hash; public uint Offset, Size; }
    public sealed class BigArchive
    {
        public string PathName;
        public List<BigEntry> Entries = new List<BigEntry>();
        public static BigArchive Read(string path)
        {
            var result = new BigArchive { PathName = path };
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var r = new BinaryReader(f, Encoding.ASCII))
            {
                if (f.Length < 16 || f.Length > uint.MaxValue) throw new IOException("The BIG archive size is invalid.");
                string magic = Encoding.ASCII.GetString(r.ReadBytes(4));
                if (magic != "BIGF" && magic != "BIG4") throw new IOException("The file is not a BIGF or BIG4 archive.");
                uint size = r.ReadUInt32(), count = BE(r), end = BE(r);
                if (size != f.Length || count > 100000 || end < 16 || end > f.Length) throw new IOException("The BIG archive header is damaged.");
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (uint i = 0; i < count; i++)
                {
                    if (f.Position + 9 > end) throw new IOException("The BIG archive index is damaged.");
                    uint offset = BE(r), length = BE(r); var bytes = new List<byte>(); bool terminated = false;
                    while (f.Position < end && bytes.Count <= 259) { byte b = r.ReadByte(); if (b == 0) { terminated = true; break; } if (b > 126 || b < 32) throw new IOException("The BIG archive contains an invalid name."); bytes.Add(b); }
                    if (!terminated) throw new IOException("The BIG archive contains an incomplete name.");
                    string name = Paths.Asset(Encoding.ASCII.GetString(bytes.ToArray()));
                    if (!names.Add(name) || offset < end || (long)offset + length > f.Length) throw new IOException("Overlapping or duplicate BIG entry: " + name);
                    result.Entries.Add(new BigEntry { Name = name, Offset = offset, Size = length });
                }
                long previousEnd = end;
                foreach (var e in result.Entries.OrderBy(e => e.Offset)) { if (e.Offset < previousEnd) throw new IOException("The BIG archive contains overlapping data."); previousEnd = (long)e.Offset + e.Size; }
            }
            return result;
        }
        static uint BE(BinaryReader r) { byte[] b = r.ReadBytes(4); if (b.Length != 4) throw new EndOfStreamException(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        static void BE(BinaryWriter w, uint v) { w.Write(new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v }); }
        public static int Build(Snapshot source, string existing, string output, Action<string> progress, CancellationToken cancel)
        {
            if (File.Exists(output)) throw new IOException("The output file already exists.");
            var fresh = source.Files.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
            var old = File.Exists(existing) ? Read(existing) : new BigArchive();
            var preserved = old.Entries.Where(e => !fresh.ContainsKey(e.Name)).ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
            var entries = source.Files.Select(f => new BigEntry { Name = f.Name, Size = checked((uint)f.Size), Hash = f.Hash }).Concat(preserved.Values).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
            long header = 16 + entries.Sum(e => 9L + Encoding.ASCII.GetByteCount(e.Name));
            long total = header + entries.Sum(e => (long)e.Size);
            if (total > uint.MaxValue) throw new IOException("The archive exceeds 4 GB.");
            using (var original = File.Exists(existing) ? new FileStream(existing, FileMode.Open, FileAccess.Read, FileShare.Read) : null)
            using (var f = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var w = new BinaryWriter(f, Encoding.ASCII, true))
            {
                w.Write(Encoding.ASCII.GetBytes("BIGF")); w.Write((uint)total); BE(w, (uint)entries.Count); BE(w, (uint)header);
                uint position = (uint)header;
                foreach (var e in entries) { BE(w, position); BE(w, e.Size); w.Write(Encoding.ASCII.GetBytes(e.Name)); w.Write((byte)0); position = checked(position + e.Size); }
                for (int i = 0; i < entries.Count; i++)
                {
                    cancel.ThrowIfCancellationRequested(); var e = entries[i];
                    using (var hash = SHA256.Create())
                    {
                        AssetFile asset;
                        if (fresh.TryGetValue(e.Name, out asset))
                        {
                            Snapshot.AssertFile(asset);
                            using (var data = new FileStream(asset.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                                if (Hashing.Copy(data, f, asset.Size, hash, cancel) != asset.Hash) throw new IOException("File contents changed: " + asset.Name);
                            Snapshot.AssertFile(asset);
                        }
                        else { original.Position = preserved[e.Name].Offset; e.Hash = Hashing.Copy(original, f, e.Size, hash, cancel); }
                    }
                    if (i % 25 == 0 || i == entries.Count - 1) { progress("Building update: " + (i + 1) + " / " + entries.Count); ProgressScope.Stage("Building Dev archive", i + 1, entries.Count); }
                }
                w.Flush(); f.Flush(true);
            }
            progress("Verifying Dev archive..."); ProgressScope.Stage("Verifying Dev archive...");
            Verify(output, entries, cancel);
            source.AssertStable();
            return preserved.Count;
        }
        public static void Verify(string path, List<BigEntry> expected, CancellationToken cancel)
        {
            var index = Read(path);
            if (index.Entries.Count != expected.Count) throw new IOException("The built BIG archive contains an unexpected file list.");
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            for (int i = 0; i < expected.Count; i++)
            {
                var a = index.Entries[i]; var b = expected[i];
                f.Position = a.Offset;
                if (a.Name != b.Name || a.Size != b.Size || Hashing.Stream(f, a.Size, cancel) != b.Hash) throw new IOException("BIG archive verification failed: " + b.Name);
            }
        }
    }

    public sealed class SyncState { public string SourceFingerprint, ArchiveHash, Release, UpdatedUtc; public int FileCount; }
    public sealed class SyncResult { public bool Changed; public string Revision, ArchiveHash, Output, Backup; public int FileCount, PreservedEntries; public long Bytes; }
    public static class Engine
    {
        public static void EnsureStopped(bool includeLauncher)
        {
            var names = new HashSet<string>(new[] { "generals", "generalszh", "game", "worldbuilder", "worldbuilderqt", "WorldBuilderZH_Qt_D3D9" }, StringComparer.OrdinalIgnoreCase);
            if (includeLauncher) names.Add("Contra_Launcher");
            int own = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses()) using (p) { if (p.Id != own && (names.Contains(p.ProcessName) || p.ProcessName.StartsWith("generalszh_SmartAttack", StringComparison.OrdinalIgnoreCase))) throw new IOException("Close the game, WorldBuilder and other launchers before updating."); }
        }
        public static SyncResult Prepare(string source, string existing, string output, Action<string> progress, CancellationToken cancel)
        {
            var snapshot = Snapshot.Capture(source, 2000, progress, cancel);
            int preserved = BigArchive.Build(snapshot, existing, output, progress, cancel);
            return new SyncResult { Changed = true, Revision = snapshot.Release, FileCount = snapshot.Files.Count, Bytes = snapshot.Bytes, PreservedEntries = preserved, Output = output, ArchiveHash = Hashing.File(output, cancel) };
        }
        public static SyncResult Apply(string game, Settings config, Action<string> progress, CancellationToken cancel, Action beforeCommit = null, Action beforeStateCommit = null, bool checkProcesses = true)
        {
            Paths.CheckArchiveName(config.TargetArchive); game = Path.GetFullPath(game); Paths.PlainDirectory(game);
            if (checkProcesses) EnsureStopped(true);
            if (config.RequireDropboxRunning && Process.GetProcessesByName("Dropbox").Length == 0) throw new IOException("Start Dropbox and wait for file synchronization to finish.");
            string area = Path.Combine(game, ".ContraDevSync"); Paths.PlainDirectory(area); Directory.CreateDirectory(area);
            string lockPath = Path.Combine(area, "update.lock"); Paths.PlainFile(lockPath);
            using (var held = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                string target = Path.Combine(game, config.TargetArchive), statePath = Path.Combine(area, "state.json");
                Paths.PlainFile(target); Paths.PlainFile(statePath);
                string disabled = Path.ChangeExtension(target, ".ctr");
                if (File.Exists(disabled)) throw new IOException("A disabled .ctr version of the Dev archive was found. Check the configuration; automatic replacement was cancelled.");
                var source = Snapshot.Capture(config.ResolveSource(), config.QuietMilliseconds, progress, cancel);
                SyncState previous = null;
                if (File.Exists(statePath)) previous = Json.Read<SyncState>(statePath);
                string originalHash = File.Exists(target) ? Hashing.File(target, cancel) : null;
                if (previous != null && originalHash != null && previous.SourceFingerprint == source.Fingerprint && previous.ArchiveHash == originalHash)
                    return new SyncResult { Changed = false, Revision = source.Release, FileCount = source.Files.Count, Bytes = source.Bytes, Output = target, ArchiveHash = originalHash };
                long growth = source.Bytes + (File.Exists(target) ? new FileInfo(target).Length : 0) + 16777216L;
                if (new DriveInfo(Path.GetPathRoot(game)).AvailableFreeSpace < growth + config.MinimumFreeBytes) throw new IOException("There is not enough free disk space to safely install the update.");
                string id = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string staging = Path.Combine(area, "stage-" + id + ".tmp"), stateTemp = Path.Combine(area, "state-" + id + ".tmp");
                string backups = Path.Combine(area, "backups"); Paths.PlainDirectory(backups); Directory.CreateDirectory(backups);
                string backup = Path.Combine(backups, id + ".big.bak");
                bool swapped = false;
                try
                {
                    int preserved = BigArchive.Build(source, target, staging, progress, cancel);
                    string resultHash = Hashing.File(staging, cancel);
                    Json.Write(stateTemp, new SyncState { SourceFingerprint = source.Fingerprint, ArchiveHash = resultHash, FileCount = source.Files.Count, Release = source.Release, UpdatedUtc = DateTime.UtcNow.ToString("o") });
                    if (beforeCommit != null) beforeCommit();
                    source.AssertStable(); cancel.ThrowIfCancellationRequested();
                    if (checkProcesses) EnsureStopped(true);
                    if ((File.Exists(target) ? Hashing.File(target, cancel) : null) != originalHash) throw new IOException("The installed archive changed during preparation. Replacement was cancelled.");
                    progress("Applying the verified update...");
                    if (originalHash != null) File.Replace(staging, target, backup); else File.Move(staging, target);
                    swapped = true;
                    if (beforeStateCommit != null) beforeStateCommit();
                    if (File.Exists(statePath)) File.Replace(stateTemp, statePath, Path.Combine(backups, id + ".state.bak")); else File.Move(stateTemp, statePath);
                    swapped = false;
                    return new SyncResult { Changed = true, Revision = source.Release, FileCount = source.Files.Count, Bytes = source.Bytes, Output = target, ArchiveHash = resultHash, Backup = originalHash == null ? null : backup, PreservedEntries = preserved };
                }
                catch
                {
                    if (swapped)
                    {
                        string rejected = Path.Combine(backups, id + ".rejected.big.bak");
                        if (originalHash != null) File.Replace(backup, target, rejected); else File.Move(target, rejected);
                    }
                    throw;
                }
                finally { if (File.Exists(staging)) File.Delete(staging); if (File.Exists(stateTemp)) File.Delete(stateTemp); }
            }
        }
    }
}
