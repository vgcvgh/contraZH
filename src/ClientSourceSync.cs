using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web;

namespace ContraDevSync
{
    public interface IFolderTransport
    {
        void GetArchive(string url, string destination, long maximum, Action<string> progress, CancellationToken token);
    }
    public sealed class FolderTransport : IFolderTransport
    {
        public void GetArchive(string url, string destination, long maximum, Action<string> progress, CancellationToken token)
        { new DropboxHttp().DownloadFolder(url, destination, maximum, progress, token); }
    }
    public sealed class ClientBuildState
    {
        public string Fingerprint, ArchiveHash, BuildId, CheckedUtc;
        public int FileCount;
        public long SourceBytes;
    }
    public sealed class ZipRecord
    {
        public string Name;
        public uint Crc, Size, PackedSize;
        public ushort Method;
        public bool Directory;
    }
    public static class ZipSource
    {
        public static List<ZipRecord> ReadDirectory(string path)
        {
            using (var stream = File.OpenRead(path)) using (var reader = new BinaryReader(stream))
            {
                if (stream.Length < 22) throw new IOException("The ZIP file is incomplete.");
                stream.Position = Math.Max(0, stream.Length - 65557); long start = stream.Position;
                byte[] tail = reader.ReadBytes((int)(stream.Length - start)); int end = -1;
                for (int i = tail.Length - 22; i >= 0; i--)
                    if (BitConverter.ToUInt32(tail, i) == 0x06054b50 && i + 22 + BitConverter.ToUInt16(tail, i + 20) == tail.Length) { end = i; break; }
                if (end < 0 || BitConverter.ToUInt16(tail, end + 4) != 0 || BitConverter.ToUInt16(tail, end + 6) != 0) throw new IOException("The ZIP file is incomplete or uses multiple volumes.");
                ushort count = BitConverter.ToUInt16(tail, end + 10);
                uint size = BitConverter.ToUInt32(tail, end + 12), offset = BitConverter.ToUInt32(tail, end + 16);
                if (count == ushort.MaxValue || count != BitConverter.ToUInt16(tail, end + 8) || (long)offset + size > start + end) throw new IOException("ZIP64 is not supported, or the ZIP index is invalid.");
                stream.Position = offset; var records = new List<ZipRecord>();
                for (int i = 0; i < count; i++)
                {
                    long item = stream.Position;
                    if (item + 46 > (long)offset + size || reader.ReadUInt32() != 0x02014b50) throw new IOException("The ZIP index is damaged.");
                    reader.ReadUInt16(); reader.ReadUInt16(); ushort flags = reader.ReadUInt16(), method = reader.ReadUInt16(); reader.ReadUInt32();
                    uint crc = reader.ReadUInt32(), packed = reader.ReadUInt32(), unpacked = reader.ReadUInt32();
                    ushort nameLength = reader.ReadUInt16(), extraLength = reader.ReadUInt16(), commentLength = reader.ReadUInt16(), disk = reader.ReadUInt16();
                    reader.ReadUInt16(); uint attributes = reader.ReadUInt32(), local = reader.ReadUInt32();
                    if ((flags & 1) != 0 || (method != 0 && method != 8) || disk != 0 || local >= offset || unpacked == uint.MaxValue || packed == uint.MaxValue)
                        throw new IOException("The ZIP file contains an unsupported entry.");
                    if (((attributes >> 16) & 0xF000) == 0xA000) throw new IOException("Symbolic links inside ZIP files are not allowed.");
                    if (item + 46L + nameLength + extraLength + commentLength > (long)offset + size) throw new IOException("The ZIP index is incomplete.");
                    byte[] nameBytes = reader.ReadBytes(nameLength);
                    if (nameBytes.Any(b => b > 127)) throw new IOException("Generals resource filenames must use ASCII characters.");
                    string name = Encoding.ASCII.GetString(nameBytes);
                    reader.BaseStream.Position += extraLength + commentLength;
                    records.Add(new ZipRecord { Name = name, Crc = crc, Size = unpacked, PackedSize = packed, Method = method, Directory = name.EndsWith("/") });
                }
                if (stream.Position != (long)offset + size) throw new IOException("The ZIP index size does not match.");
                return records;
            }
        }
        public static long Extract(string zipPath, string rootName, string source, long maximum, CancellationToken token)
        {
            if (!Paths.Roots.Contains(rootName)) throw new IOException("The resource folder is invalid.");
            return ExtractTree(zipPath, Path.Combine(source, rootName), maximum, token);
        }
        public static long ExtractTree(string zipPath, string source, long maximum, CancellationToken token)
        {
            var records = ReadDirectory(zipPath);
            if (!records.Any(r => !r.Directory)) throw new IOException("The update folder is empty. The update was stopped to avoid installing an incomplete release.");
            long total = records.Sum(r => (long)r.Size);
            if (total > maximum) throw new IOException("The extracted files exceed the allowed size.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int extracted = 0, fileCount = records.Count(r => !r.Directory);
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                if (archive.Entries.Count != records.Count) throw new IOException("The ZIP file list does not match.");
                for (int i = 0; i < records.Count; i++)
                {
                    token.ThrowIfCancellationRequested(); var record = records[i]; var entry = archive.Entries[i];
                    if (entry.FullName != record.Name || entry.Length != record.Size || entry.CompressedLength != record.PackedSize) throw new IOException("The ZIP headers do not match.");
                    // Dropbox represents the root folder by exactly "/". No other rooted paths are accepted.
                    if (record.Name == "/" && record.Directory && record.Size == 0) continue;
                    var relative = Paths.Asset(record.Name.TrimEnd('/'));
                    foreach (var part in relative.Split('\\'))
                    {
                        string name = part.Split('.')[0].ToUpperInvariant();
                        if (new[] { "CON", "PRN", "AUX", "NUL" }.Contains(name) || (name.Length == 4 && (name.StartsWith("COM") || name.StartsWith("LPT")) && name[3] >= '0' && name[3] <= '9')) throw new IOException("The ZIP file contains a reserved Windows filename.");
                    }
                    if (!names.Add(relative)) throw new IOException("Duplicate path in the ZIP file: " + relative);
                    string destination = Path.GetFullPath(Path.Combine(source, relative));
                    string boundary = Path.GetFullPath(source).TrimEnd('\\') + "\\";
                    if (!destination.StartsWith(boundary, StringComparison.OrdinalIgnoreCase)) throw new IOException("A ZIP path points outside the resource folder.");
                    if (record.Directory)
                    {
                        if (record.Size != 0) throw new IOException("The ZIP file contains an invalid directory entry.");
                        Paths.PlainDirectory(destination); Directory.CreateDirectory(destination); continue;
                    }
                    Paths.PlainDirectory(Path.GetDirectoryName(destination)); Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    using (var input = entry.Open()) using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        byte[] buffer = new byte[131072]; uint crc = 0xFFFFFFFF; long length = 0;
                        while (true)
                        {
                            token.ThrowIfCancellationRequested(); int n = input.Read(buffer, 0, buffer.Length); if (n == 0) break;
                            length += n; if (length > record.Size) throw new IOException("An extracted ZIP entry exceeds its declared size.");
                            crc = Crc32.Update(crc, buffer, n); output.Write(buffer, 0, n);
                        }
                        if (length != record.Size || (crc ^ 0xFFFFFFFF) != record.Crc) throw new IOException("ZIP integrity check failed: " + relative);
                    }
                    extracted++; if (extracted % 25 == 0 || extracted == fileCount) ProgressScope.Stage("Extracting update files", extracted, fileCount);
                }
            }
            return total;
        }
    }
    public static class Crc32
    {
        static readonly uint[] Table = MakeTable();
        static uint[] MakeTable() { var result = new uint[256]; for (uint n = 0; n < 256; n++) { uint value = n; for (int bit = 0; bit < 8; bit++) value = (value & 1) == 1 ? 0xEDB88320 ^ (value >> 1) : value >> 1; result[n] = value; } return result; }
        public static uint Update(uint crc, byte[] bytes, int count) { for (int i = 0; i < count; i++) crc = Table[(crc ^ bytes[i]) & 255] ^ (crc >> 8); return crc; }
    }
    public static class ClientSourceSync
    {
        public static string FolderLink(Settings config, string root)
        {
            string url = DropboxHttp.Normalize(config.FolderUrl);
            var builder = new UriBuilder(url);
            if (!builder.Path.StartsWith("/scl/fo/", StringComparison.OrdinalIgnoreCase) && !builder.Path.StartsWith("/sh/", StringComparison.OrdinalIgnoreCase)) throw new IOException("A public Dropbox folder link is required.");
            string prefix = string.IsNullOrEmpty(config.FolderPrefix) ? "" : Paths.Asset(config.FolderPrefix).Replace('\\', '/') + "/";
            if (!Paths.Roots.Contains(root)) throw new IOException("The update folder is invalid.");
            var query = HttpUtility.ParseQueryString(builder.Query); query.Remove("st"); query["preview"] = prefix + root; query["dl"] = "1"; builder.Query = query.ToString(); return builder.Uri.AbsoluteUri;
        }
        public static Snapshot Fetch(string stage, Settings config, IFolderTransport transport, Action<string> progress, CancellationToken token)
        {
            if (config.MaximumSourceBytes < 1 || config.MaximumSourceBytes > uint.MaxValue - 16777216L) throw new IOException("The resource size limit is invalid.");
            string source = Path.Combine(stage, "files"); Directory.CreateDirectory(source);
            long total = 0, downloaded = 0;
            foreach (var root in Paths.Roots)
            {
                token.ThrowIfCancellationRequested(); Directory.CreateDirectory(Path.Combine(source, root));
                string zip = Path.Combine(stage, root + ".zip"); progress("Downloading " + root + " from Dropbox...");
                transport.GetArchive(FolderLink(config, root), zip, config.MaximumSourceBytes - downloaded, s => progress(root + ": " + s), token);
                downloaded += new FileInfo(zip).Length;
                if (downloaded > config.MaximumSourceBytes) throw new IOException("The total download exceeds the allowed size.");
                progress("Verifying and extracting " + root + "…");
                total += ZipSource.Extract(zip, root, source, config.MaximumSourceBytes - total, token);
                File.Delete(zip); // Only this session's downloaded temporary file.
            }
            return Snapshot.Capture(source, 0, progress, token);
        }
        public static SyncResult Apply(string game, Settings config, Action<string> progress, CancellationToken token, IFolderTransport transport = null, bool checkProcesses = true, Action beforeCommit = null, Action afterCommit = null)
        {
            FolderLink(config, "Art"); Paths.CheckArchiveName(config.TargetArchive); game = Path.GetFullPath(game); Paths.PlainDirectory(game);
            if (checkProcesses) Engine.EnsureStopped(true);
            string area = Path.Combine(game, ".ContraDevSync"); Paths.PlainDirectory(area); Directory.CreateDirectory(area);
            string lockPath = Path.Combine(area, "update.lock"); Paths.PlainFile(lockPath);
            using (var held = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                string target = Path.Combine(game, config.TargetArchive), statePath = Path.Combine(area, "client-state.json"); Paths.PlainFile(target); Paths.PlainFile(statePath);
                if (File.Exists(Path.ChangeExtension(target, ".ctr"))) throw new IOException("A disabled .ctr version of the Dev archive was found. Automatic replacement was cancelled.");
                string original = File.Exists(target) ? Hashing.File(target, token) : null;
                var old = File.Exists(statePath) ? Json.Read<ClientBuildState>(statePath) : null;
                // Reserve space for downloaded resources, a rebuilt archive and a retained installed archive.
                long requiredSpace = config.MaximumSourceBytes * 2 + config.MinimumFreeBytes;
                if (new DriveInfo(Path.GetPathRoot(game)).AvailableFreeSpace < requiredSpace) throw new IOException("At least " + Math.Ceiling(requiredSpace / 1073741824.0) + " GB of free disk space is required to prepare the update.");
                string id = Guid.NewGuid().ToString("N"), stage = Path.Combine(area, "client-" + id);
                if (Directory.Exists(stage) || File.Exists(stage)) throw new IOException("The temporary folder already exists.");
                Directory.CreateDirectory(stage);
                string backupDir = Path.Combine(area, "backups"); Paths.PlainDirectory(backupDir); Directory.CreateDirectory(backupDir);
                string backup = Path.Combine(backupDir, "client-" + id + ".big.bak"), oldState = Path.Combine(backupDir, "client-" + id + ".state.bak");
                bool swapped = false;
                try
                {
                    var snapshot = Fetch(stage, config, transport ?? new FolderTransport(), progress, token);
                    string buildId = snapshot.Fingerprint.Substring(0, 12).ToUpperInvariant();
                    if (old != null && old.Fingerprint == snapshot.Fingerprint && original != null && old.ArchiveHash == original)
                        return new SyncResult { Changed = false, Revision = buildId, ArchiveHash = original, FileCount = snapshot.Files.Count, Bytes = snapshot.Bytes, Output = target };
                    string archive = Path.Combine(stage, "new.big");
                    // Full mirror: removed source files must not survive from a previous Dev archive.
                    BigArchive.Build(snapshot, null, archive, progress, token);
                    string hash = Hashing.File(archive, token), state = Path.Combine(stage, "state.json");
                    Json.Write(state, new ClientBuildState { Fingerprint = snapshot.Fingerprint, BuildId = buildId, ArchiveHash = hash, FileCount = snapshot.Files.Count, SourceBytes = snapshot.Bytes, CheckedUtc = DateTime.UtcNow.ToString("o") });
                    if (beforeCommit != null) beforeCommit(); token.ThrowIfCancellationRequested();
                    if (checkProcesses) Engine.EnsureStopped(true);
                    if ((File.Exists(target) ? Hashing.File(target, token) : null) != original) throw new IOException("The installed archive changed during preparation. The update was cancelled.");
                    progress("Applying Dev " + buildId + "…");
                    if (original != null) File.Replace(archive, target, backup); else File.Move(archive, target);
                    swapped = true;
                    if (afterCommit != null) afterCommit();
                    if (File.Exists(statePath)) File.Replace(state, statePath, oldState); else File.Move(state, statePath);
                    swapped = false;
                    return new SyncResult { Changed = true, Revision = buildId, ArchiveHash = hash, FileCount = snapshot.Files.Count, Bytes = snapshot.Bytes, Output = target, Backup = original == null ? null : backup };
                }
                catch
                {
                    if (swapped)
                    {
                        string rejected = Path.Combine(backupDir, "client-" + id + ".rejected.big.bak");
                        if (original != null) File.Replace(backup, target, rejected); else File.Move(target, rejected);
                    }
                    throw;
                }
                finally { Cleanup(stage, area); }
            }
        }
        public static void Cleanup(string stage, string parent)
        {
            // Delete only the newly generated session tree under its explicitly verified parent.
            string full = Path.GetFullPath(stage), boundary = Path.GetFullPath(parent).TrimEnd('\\') + "\\";
            if (!full.StartsWith(boundary, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(full).StartsWith("client-")) throw new IOException("Refusing to clean an unknown folder.");
            if (!Directory.Exists(full)) return;
            DeleteOwnedTree(full);
        }
        static void DeleteOwnedTree(string folder)
        {
            Paths.PlainDirectory(folder);
            foreach (var child in Directory.GetDirectories(folder)) DeleteOwnedTree(child);
            foreach (var file in Directory.GetFiles(folder)) { Paths.PlainFile(file); File.Delete(file); }
            Directory.Delete(folder);
        }
    }
}
