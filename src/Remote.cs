using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Web;
using System.Web.Script.Serialization;

namespace ContraDevSync
{
    public sealed class ReleaseChangedException : IOException
    {
        public ReleaseChangedException(string message) : base(message) { }
        public ReleaseChangedException(string message, Exception inner) : base(message, inner) { }
    }
    public sealed class ReleaseManifest
    {
        public int Schema = 1;
        public string Version;
        public string ArchiveUrl;
        public string Sha256;
        public long Size;
        public string LauncherBaseVersion = "2.0.0.8";
        public void Validate()
        {
            if (Schema != 1 || string.IsNullOrWhiteSpace(Version) || Version.Length > 120 || Version.Any(char.IsControl) || LauncherBaseVersion != "2.0.0.8")
                throw new IOException("This release is not supported by the current launcher version.");
            if (Size < 16 || Size > uint.MaxValue || Sha256 == null || Sha256.Length != 64 || Sha256.Any(c => !Uri.IsHexDigit(c)))
                throw new IOException("The update description contains an invalid size or checksum.");
            ArchiveUrl = DropboxHttp.Normalize(ArchiveUrl); Sha256 = Sha256.ToLowerInvariant();
        }
    }
    public interface ITransport
    {
        byte[] ReadManifest(string url, CancellationToken token);
        void Download(string url, string destination, long size, Action<string> progress, CancellationToken token);
    }
    public sealed class DropboxHttp : ITransport
    {
        readonly Func<HttpMessageHandler> handlers;
        public DropboxHttp() : this(() => new HttpClientHandler { AllowAutoRedirect = false, SslProtocols = System.Security.Authentication.SslProtocols.Tls12 }) { }
        public DropboxHttp(Func<HttpMessageHandler> handlers) { this.handlers = handlers; }
        public static string Normalize(string value)
        {
            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri) || uri.Scheme != "https" || uri.Port != 443 || !string.IsNullOrEmpty(uri.UserInfo))
                throw new IOException("An HTTPS link to a Dropbox file is required.");
            string host = uri.DnsSafeHost.ToLowerInvariant();
            if (host != "dropbox.com" && host != "www.dropbox.com" && host != "dl.dropboxusercontent.com" && !host.EndsWith(".dropboxusercontent.com"))
                throw new IOException("The update link must point to Dropbox.");
            if (host.EndsWith("dropbox.com"))
            {
                var b = new UriBuilder(uri); var query = HttpUtility.ParseQueryString(b.Query);
                query.Remove("raw"); query["dl"] = "1"; b.Query = query.ToString(); b.Fragment = ""; return b.Uri.AbsoluteUri;
            }
            return uri.AbsoluteUri;
        }
        public byte[] ReadManifest(string url, CancellationToken token)
        {
            using (var output = new MemoryStream()) { Fetch(url, output, 262144, null, s => { }, token); return output.ToArray(); }
        }
        public byte[] ReadFileList(string url, CancellationToken token)
        {
            using (var output = new MemoryStream()) { Fetch(url, output, 8 * 1024 * 1024, null, s => { }, token); return output.ToArray(); }
        }
        public void Download(string url, string destination, long size, Action<string> progress, CancellationToken token)
        {
            using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                Fetch(url, output, size, size, progress, token); output.Flush(true);
            }
        }
        public void DownloadFolder(string url, string destination, long maximum, Action<string> progress, CancellationToken token)
        {
            using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                Fetch(url, output, maximum, null, progress, token); output.Flush(true);
            }
        }
        void Fetch(string url, Stream output, long maximum, long? expected, Action<string> progress, CancellationToken token)
        {
            // Require TLS 1.2 without changing global settings in the original launcher.
            using (var handler = handlers())
            using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) })
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("ContraDevSync/1.0");
                client.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
                url = Normalize(url);
                for (int redirects = 0; redirects <= 8; redirects++)
                {
                    using (var response = client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).GetAwaiter().GetResult())
                    {
                        int code = (int)response.StatusCode;
                        if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                        {
                            if (response.Headers.Location == null) throw new IOException("Dropbox returned a redirect without a destination.");
                            url = Normalize(new Uri(new Uri(url), response.Headers.Location).AbsoluteUri); continue;
                        }
                        if (!response.IsSuccessStatusCode) throw new IOException("Dropbox returned HTTP " + code + ". Check the shared link and retry.");
                        var media = response.Content.Headers.ContentType;
                        if (media != null && media.MediaType.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) >= 0)
                            throw new IOException("Dropbox returned a web page instead of a file. Use a public file link that works without signing in.");
                        var length = response.Content.Headers.ContentLength;
                        if (length.HasValue && expected.HasValue && length.Value != expected.Value)
                            throw new ReleaseChangedException("Published size " + expected.Value + " bytes; downloaded size " + length.Value + " bytes.");
                        if (length.HasValue && length.Value > maximum) throw new IOException("The download exceeds the configured size limit.");
                        using (var input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                        {
                            byte[] buffer = new byte[131072]; long total = 0; double last = -1;
                            var watch = Stopwatch.StartNew(); var meter = new DownloadMeter(); long? amount = expected ?? length;
                            Action report = () => {
                                var value = meter.Sample(total, amount, watch.Elapsed.TotalSeconds);
                                ProgressScope.Report(value);
                                progress(DownloadMeter.Size(total) + (amount.HasValue ? " / " + DownloadMeter.Size(amount.Value) : " downloaded"));
                                last = watch.Elapsed.TotalSeconds;
                            };
                            report();
                            while (true)
                            {
                                timeout.CancelAfter(TimeSpan.FromSeconds(60));
                                var read = input.ReadAsync(buffer, 0, buffer.Length, timeout.Token);
                                while (!read.IsCompleted) {
                                    Task.WhenAny(read, Task.Delay(500, timeout.Token)).GetAwaiter().GetResult();
                                    timeout.Token.ThrowIfCancellationRequested();
                                    if (!read.IsCompleted) report();
                                }
                                int count = read.GetAwaiter().GetResult();
                                if (count == 0) break;
                                total += count; if (total > maximum) {
                                    if (expected.HasValue) throw new ReleaseChangedException("The download exceeds the published size of " + expected.Value + " bytes.");
                                    throw new IOException("The download exceeds the configured size limit.");
                                }
                                output.Write(buffer, 0, count);
                                if (watch.Elapsed.TotalSeconds - last >= 0.15) report();
                            }
                            token.ThrowIfCancellationRequested();
                            if (amount.HasValue && total != amount.Value) throw new IOException("The download is incomplete. Retry the update.");
                            amount = total; report();
                        }
                        return;
                    }
                }
                throw new IOException("Dropbox returned too many redirects.");
            }
        }
    }
    public static class RemoteEngine
    {
        public static ReleaseManifest ReadManifest(byte[] bytes)
        {
            if (bytes.Length > 262144) throw new IOException("The release description exceeds the size limit.");
            ReleaseManifest manifest;
            try { manifest = new JavaScriptSerializer { MaxJsonLength = 262144 }.Deserialize<ReleaseManifest>(System.Text.Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF')); }
            catch (Exception ex) { throw new IOException("Could not read the update description. Check the Dropbox link.", ex); }
            if (manifest == null) throw new IOException("The update description is empty.");
            manifest.Validate(); return manifest;
        }
        public static SyncResult Apply(string game, Settings config, Action<string> progress, CancellationToken token, ITransport transport = null, bool checkProcesses = true, Action beforeCommit = null, Action afterCommit = null)
        {
            if (string.IsNullOrWhiteSpace(config.ManifestUrl)) throw new IOException("The developer has not configured the update link. ManifestUrl is required.");
            string manifestUrl = DropboxHttp.Normalize(config.ManifestUrl);
            game = Path.GetFullPath(game); Paths.PlainDirectory(game); Paths.CheckArchiveName(config.TargetArchive);
            if (checkProcesses) Engine.EnsureStopped(true);
            transport = transport ?? new DropboxHttp();
            var area = Path.Combine(game, ".ContraDevSync"); Paths.PlainDirectory(area); Directory.CreateDirectory(area);
            var lockPath = Path.Combine(area, "update.lock"); Paths.PlainFile(lockPath);
            using (var held = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                progress("Checking the available version...");
                var manifest = ReadManifest(transport.ReadManifest(manifestUrl, token));
                var target = Path.Combine(game, config.TargetArchive); Paths.PlainFile(target);
                if (File.Exists(Path.ChangeExtension(target, ".ctr"))) throw new IOException("A disabled .ctr version of the Dev archive was found. Automatic replacement was cancelled.");
                progress("Checking the installed version...");
                string original = File.Exists(target) ? Hashing.File(target, token) : null;
                if (original == manifest.Sha256) return new SyncResult { Changed = false, Revision = manifest.Version, ArchiveHash = original, Output = target };
                if (new DriveInfo(Path.GetPathRoot(game)).AvailableFreeSpace < manifest.Size + config.MinimumFreeBytes) throw new IOException("There is not enough free disk space for the update and backup.");
                var backups = Path.Combine(area, "backups"); Paths.PlainDirectory(backups); Directory.CreateDirectory(backups);
                string id = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N");
                var stage = Path.Combine(area, id + ".download"); var backup = Path.Combine(backups, id + ".big.bak");
                bool swapped = false;
                try
                {
                    transport.Download(manifest.ArchiveUrl, stage, manifest.Size, progress, token);
                    progress("Verifying the update...");
                    if (new FileInfo(stage).Length != manifest.Size || Hashing.File(stage, token) != manifest.Sha256) throw new IOException("The update checksum did not match. The installed archive has been kept.");
                    var index = BigArchive.Read(stage);
                    if (index.Entries.Count == 0 || index.Entries.Any(e => !Paths.Roots.Contains(e.Name.Split('\\')[0], StringComparer.OrdinalIgnoreCase)))
                        throw new IOException("The update contains files outside Art, Data, Maps and Window.");
                    var latest = ReadManifest(transport.ReadManifest(manifestUrl, token));
                    if (latest.Sha256 != manifest.Sha256 || latest.Size != manifest.Size || latest.Version != manifest.Version) throw new IOException("The developer published a new version during the download. Click Retry update.");
                    if (beforeCommit != null) beforeCommit();
                    token.ThrowIfCancellationRequested(); if (checkProcesses) Engine.EnsureStopped(true);
                    if ((File.Exists(target) ? Hashing.File(target, token) : null) != original) throw new IOException("The installed archive changed during the download. The update was cancelled.");
                    progress("Applying the update...");
                    if (original != null) File.Replace(stage, target, backup); else File.Move(stage, target);
                    swapped = true;
                    if (afterCommit != null) afterCommit();
                    swapped = false;
                    return new SyncResult { Changed = true, Revision = manifest.Version, ArchiveHash = manifest.Sha256, Output = target, Backup = original == null ? null : backup, FileCount = index.Entries.Count, Bytes = manifest.Size };
                }
                catch
                {
                    if (swapped)
                    {
                        var rejected = Path.Combine(backups, id + ".rejected.big.bak");
                        if (original != null) File.Replace(backup, target, rejected); else File.Move(target, rejected);
                    }
                    throw;
                }
                finally { if (File.Exists(stage)) File.Delete(stage); }
            }
        }
    }
}
