using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web;
using System.Web.Script.Serialization;

namespace ContraDevSync
{
    public sealed class DeltaFile { public string Path, Hash; public long Size; }
    public sealed class DeltaManifest
    {
        public int Schema = 1;
        public string HashAlgorithm = "dropbox-content-hash", Version;
        public List<DeltaFile> Files;
        public static string Fingerprint(IEnumerable<DeltaFile> files)
        {
            string canonical = "ContraDelta/v1\n" + string.Join("\n", files.OrderBy(f => f.Path.Replace('\\', '/').ToLowerInvariant(), StringComparer.Ordinal)
                .Select(f => f.Path.Replace('\\', '/').ToLowerInvariant() + "\t" + f.Size.ToString(CultureInfo.InvariantCulture) + "\t" + f.Hash));
            return Hashing.Bytes(Encoding.UTF8.GetBytes(canonical));
        }
        public void Validate(long maximum)
        {
            if (Schema != 1 || HashAlgorithm != "dropbox-content-hash" || Files == null || Files.Count == 0 || Files.Count > 20000) throw new IOException("Invalid update file list.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long bytes = 0;
            foreach (var f in Files) {
                if (f == null || f.Path == null || f.Size < 0 || f.Size > maximum || f.Hash == null || f.Hash.Length != 64 || f.Hash.Any(c => !Uri.IsHexDigit(c)) || f.Hash != f.Hash.ToLowerInvariant()) throw new IOException("Invalid update file metadata.");
                string path = Paths.Asset(f.Path);
                if (!names.Add(path) || TreeSnapshot.ControlPath(path) || path.Split('\\')[0].Equals(".ContraDevSync", StringComparison.OrdinalIgnoreCase) || TreeSnapshot.Ignored(path.Split('\\').Last())) throw new IOException("Invalid or duplicated update path.");
                foreach (var part in path.Split('\\')) {
                    string n = part.Split('.')[0].ToUpperInvariant();
                    if (new[] { "CON", "PRN", "AUX", "NUL" }.Contains(n) || (n.Length == 4 && (n.StartsWith("COM") || n.StartsWith("LPT")) && char.IsDigit(n[3]))) throw new IOException("Reserved update path.");
                }
                bytes = checked(bytes + f.Size); if (bytes > maximum) throw new IOException("Update exceeds the configured size limit.");
            }
            foreach (string root in Paths.Roots) if (!names.Any(n => n.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))) throw new IOException("An update resource folder is missing.");
            if (Version != Fingerprint(Files)) throw new IOException("Update list checksum failed.");
        }
    }
    public static class DropboxContentHash
    {
        public static string File(string path, CancellationToken token)
        { using (var file = System.IO.File.OpenRead(path)) return Stream(file, file.Length, token); }
        public static string Stream(Stream input, long length, CancellationToken token)
        {
            byte[] block = new byte[4 * 1024 * 1024];
            using (var combined = SHA256.Create()) {
                while (length > 0) {
                    int needed = (int)Math.Min(block.Length, length), read = 0;
                    while (read < needed) { token.ThrowIfCancellationRequested(); int n = input.Read(block, read, needed - read); if (n == 0) throw new EndOfStreamException(); read += n; }
                    using (var hash = SHA256.Create()) { byte[] digest = hash.ComputeHash(block, 0, read); combined.TransformBlock(digest, 0, digest.Length, digest, 0); }
                    length -= read;
                }
                combined.TransformFinalBlock(new byte[0], 0, 0); return BitConverter.ToString(combined.Hash).Replace("-", "").ToLowerInvariant();
            }
        }
    }
    public interface IDeltaTransport
    {
        DeltaManifest Read(Settings settings, DeltaManifest cached, CancellationToken token);
        void Download(string url, string destination, long size, Action<string> progress, CancellationToken token);
    }
    public sealed class DeltaTransport : IDeltaTransport
    {
        readonly DropboxHttp dropbox;
        public DeltaTransport() : this(new DropboxHttp()) { }
        public DeltaTransport(DropboxHttp dropbox) { this.dropbox = dropbox; }
        sealed class PublishingException : IOException { public PublishingException() : base("Update service: files are still changing. Wait a moment and retry.") { } }
        public static string Endpoint(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != "https" || uri.Port != 443 || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment)) throw new IOException("An HTTPS update service URL is required.");
            return uri.AbsoluteUri;
        }
        public DeltaManifest Read(Settings settings, DeltaManifest cached, CancellationToken token)
        {
            for (int attempt = 0; ; attempt++) {
                try { return ReadOnce(settings, cached, token); }
                catch (PublishingException) {
                    if (attempt >= 30) throw;
                    ProgressScope.Stage("Waiting for the update to finish uploading...");
                    if (token.WaitHandle.WaitOne(2000)) token.ThrowIfCancellationRequested();
                }
            }
        }
        DeltaManifest ReadOnce(Settings settings, DeltaManifest cached, CancellationToken token)
        {
            var endpoint = new Uri(Endpoint(settings.CloudManifestUrl));
            if (endpoint.DnsSafeHost == "www.dropbox.com" || endpoint.DnsSafeHost == "dropbox.com" || endpoint.DnsSafeHost.EndsWith(".dropboxusercontent.com")) {
                // Public Dropbox files redirect to its download hosts. Never send owner credentials to players.
                var bytes = dropbox.ReadFileList(endpoint.AbsoluteUri, token);
                var manifest = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.Deserialize<DeltaManifest>(Encoding.UTF8.GetString(bytes));
                if (manifest == null) throw new IOException("Empty update file list.");
                manifest.Validate(settings.MaximumSourceBytes); return manifest;
            }
            using (var handler = new HttpClientHandler { AllowAutoRedirect = false, SslProtocols = System.Security.Authentication.SslProtocols.Tls12 })
            using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(45) })
            using (var request = new HttpRequestMessage(HttpMethod.Get, Endpoint(settings.CloudManifestUrl))) {
                request.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
                if (cached != null) request.Headers.TryAddWithoutValidation("If-None-Match", "\"" + cached.Version + "\"");
                using (var response = client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).GetAwaiter().GetResult()) {
                    if ((int)response.StatusCode == 304 && cached != null) return cached;
                    if ((int)response.StatusCode == 425) throw new PublishingException();
                    if (!response.IsSuccessStatusCode) throw new IOException("Update service is unavailable (HTTP " + (int)response.StatusCode + "). Retry shortly.");
                    const int limit = 8 * 1024 * 1024;
                    if (response.Content.Headers.ContentLength > limit) throw new IOException("Update file list is too large.");
                    using (var input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                    using (var output = new MemoryStream()) {
                        timeout.CancelAfter(TimeSpan.FromSeconds(45)); byte[] buffer = new byte[32768];
                        while (true) { int n = input.ReadAsync(buffer, 0, buffer.Length, timeout.Token).GetAwaiter().GetResult(); if (n == 0) break; if (output.Length + n > limit) throw new IOException("Update file list is too large."); output.Write(buffer, 0, n); }
                        var value = new JavaScriptSerializer { MaxJsonLength = limit }.Deserialize<DeltaManifest>(Encoding.UTF8.GetString(output.ToArray()));
                        if (value == null) throw new IOException("Empty update file list."); value.Validate(settings.MaximumSourceBytes); return value;
                    }
                }
            }
        }
        public void Download(string url, string destination, long size, Action<string> progress, CancellationToken token)
        { dropbox.Download(url, destination, size, progress, token); }
    }
    public static class DeltaSync
    {
        static string CacheIndex(string game) { return FileTransaction.Target(game, @".ContraDevSync\delta-manifest.json"); }
        public static DeltaManifest Read(string game, Settings config, IDeltaTransport transport, CancellationToken token)
        {
            DeltaManifest cached = null; string file = CacheIndex(game);
            if (System.IO.File.Exists(file)) try { cached = Json.Read<DeltaManifest>(file); cached.Validate(config.MaximumSourceBytes); } catch { cached = null; }
            ProgressScope.Stage("Checking for updates..."); var manifest = transport.Read(config, cached, token); manifest.Validate(config.MaximumSourceBytes); return manifest;
        }
        public static string FileUrl(Settings config, string path)
        {
            path = Paths.Asset(path);
            var builder = new UriBuilder(FullSync.FolderLink(config)); var query = HttpUtility.ParseQueryString(builder.Query);
            query["preview"] = (string.IsNullOrEmpty(config.FolderPrefix) ? "" : Paths.Asset(config.FolderPrefix).Replace('\\', '/') + "/") + path.Replace('\\', '/');
            builder.Query = query.ToString(); return builder.Uri.AbsoluteUri;
        }
        static string CacheFile(string game, DeltaFile file) { return FileTransaction.Target(game, @".ContraDevSync\source-cache\" + file.Hash + ".cache"); }
        static bool Valid(string path, DeltaFile entry, CancellationToken token)
        { return System.IO.File.Exists(path) && new FileInfo(path).Length == entry.Size && DropboxContentHash.File(path, token) == entry.Hash; }
        static bool Reuse(string game, Settings settings, DeltaFile entry, string destination, Dictionary<string, BigEntry> big, CancellationToken token)
        {
            string temp = Path.Combine(Path.GetDirectoryName(destination), Guid.NewGuid().ToString("N") + ".part");
            try {
                string relative = Paths.Asset(entry.Path); BigEntry item;
                if (Paths.Roots.Contains(relative.Split('\\')[0], StringComparer.OrdinalIgnoreCase)) {
                    if (big == null || !big.TryGetValue(relative, out item) || item.Size != entry.Size) return false;
                    using (var input = System.IO.File.OpenRead(FileTransaction.Target(game, settings.TargetArchive)))
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                        input.Position = item.Offset; byte[] buffer = new byte[131072]; long remaining = item.Size;
                        while (remaining > 0) { token.ThrowIfCancellationRequested(); int n = input.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining)); if (n == 0) throw new EndOfStreamException(); output.Write(buffer, 0, n); remaining -= n; }
                    }
                } else {
                    string local = FileTransaction.Target(game, FullSync.LooseTarget(game, relative));
                    if (!System.IO.File.Exists(local) || new FileInfo(local).Length != entry.Size) return false;
                    System.IO.File.Copy(local, temp);
                }
                if (!Valid(temp, entry, token)) return false;
                ReplaceCache(temp, destination); return true;
            } finally { if (System.IO.File.Exists(temp)) System.IO.File.Delete(temp); }
        }
        static void ReplaceCache(string temp, string target)
        { Paths.PlainFile(target); if (System.IO.File.Exists(target)) System.IO.File.Replace(temp, target, null); else System.IO.File.Move(temp, target); }
        public static TreeSnapshot Fetch(string game, string stage, Settings config, DeltaManifest manifest, IDeltaTransport transport, Action<string> progress, CancellationToken token)
        {
            var cacheDir = Path.Combine(game, @".ContraDevSync\source-cache"); Paths.PlainDirectory(cacheDir); Directory.CreateDirectory(cacheDir);
            Dictionary<string, BigEntry> big = null; string installedBig = FileTransaction.Target(game, config.TargetArchive);
            if (System.IO.File.Exists(installedBig)) try { big = BigArchive.Read(installedBig).Entries.ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase); } catch (IOException) { }
            var needed = new List<DeltaFile>(); int checkedFiles = 0;
            foreach (var entry in manifest.Files) {
                token.ThrowIfCancellationRequested(); var cached = CacheFile(game, entry);
                if (!Valid(cached, entry, token) && !Reuse(game, config, entry, cached, big, token)) needed.Add(entry);
                checkedFiles++; if (checkedFiles % 25 == 0 || checkedFiles == manifest.Files.Count) ProgressScope.Stage("Checking reusable files", checkedFiles, manifest.Files.Count);
            }
            needed = needed.GroupBy(f => f.Hash).Select(g => g.First()).ToList();
            long total = needed.Sum(f => f.Size), completed = 0; int index = 0; var meter = new DownloadMeter(); var watch = Stopwatch.StartNew();
            var outer = ProgressScope.Capture();
            foreach (var entry in needed) {
                token.ThrowIfCancellationRequested(); index++; string cache = CacheFile(game, entry), temp = Path.Combine(cacheDir, Guid.NewGuid().ToString("N") + ".part");
                try {
                    using (new ProgressScope(p => {
                        if (outer == null) return;
                        if (p.IsDownload) { var aggregate = meter.Sample(completed + p.Completed, total, watch.Elapsed.TotalSeconds); aggregate.Stage = "Downloading " + index + " / " + needed.Count + " files"; outer(aggregate); }
                        else outer(p);
                    })) transport.Download(FileUrl(config, entry.Path), temp, entry.Size, progress, token);
                    if (!Valid(temp, entry, token)) throw new ReleaseChangedException("Downloaded content does not match the published checksum: " + entry.Path);
                    ReplaceCache(temp, cache); completed += entry.Size;
                } catch (ReleaseChangedException ex) {
                    throw new ReleaseChangedException("Published update is out of date for " + entry.Path + ". " + ex.Message, ex);
                } finally { if (System.IO.File.Exists(temp)) System.IO.File.Delete(temp); }
            }
            string tree = Path.Combine(stage, "files"); Directory.CreateDirectory(tree);
            foreach (var entry in manifest.Files) { token.ThrowIfCancellationRequested(); string destination = FileTransaction.Target(tree, entry.Path); Directory.CreateDirectory(Path.GetDirectoryName(destination)); System.IO.File.Copy(CacheFile(game, entry), destination); }
            var latest = transport.Read(config, manifest, token); latest.Validate(config.MaximumSourceBytes);
            if (latest.Version != manifest.Version) throw new IOException("Update service: a newer version appeared. Retry before playing.");
            string saved = Path.Combine(stage, "delta-manifest.json"); Json.Write(saved, manifest); ReplaceCache(saved, CacheIndex(game));
            return TreeSnapshot.Capture(tree, progress, token);
        }
    }
}
