using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace ContraDevSync
{
    public sealed class ChannelFile { public string Path, Hash; public long Size; }
    public sealed class MerserRelease
    {
        public int Format = 1;
        public bool FollowDev;
        public string Channel = "Merser", Version;
        public List<ChannelFile> Files = new List<ChannelFile>();
    }
    public static class ChannelRelease
    {
        public const string Manifest = @"__ContraUpdater\merser-release.json";
        internal static MerserRelease ReadRelease(string source, string channel)
        {
            string path = Path.Combine(source, Manifest);
            if (!File.Exists(path)) path = Path.Combine(source, @"__ContraUpdater\mercer-release.json");
            if (channel == "Dev") {
                if (File.Exists(path)) throw new LocalUpdateException("This is a Merser folder. Select the Dev !010 folder for Dev.");
                return null;
            }
            if (channel != "Merser") throw new LocalUpdateException("Unknown version.");
            if (!File.Exists(path)) throw new LocalUpdateException("Release list missing. Select the Merser folder containing __ContraUpdater.");
            Paths.SafeCloudPath(path);
            MerserRelease release;
            try { release = Json.Read<MerserRelease>(path); }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is InvalidOperationException) {
                throw new LocalUpdateException("Cannot read __ContraUpdater/merser-release.json. Re-sync this file or ask the publisher to repair it.");
            }
            if (release == null || release.Format != 1 || (release.Channel != "Merser" && release.Channel != "Mercer") || release.Files == null)
                throw new LocalUpdateException("Invalid Merser release list. Ask the publisher to repair __ContraUpdater/merser-release.json.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in release.Files) {
                if (item == null || item.Size < 0 || item.Hash == null || item.Hash.Length != 64 || item.Hash.Any(c => !Uri.IsHexDigit(c)))
                    throw new LocalUpdateException("Invalid file entry in the Merser release list.");
                item.Path = Paths.Asset(item.Path);
                if (!names.Add(item.Path)) throw new LocalUpdateException("The Merser release contains duplicate files: " + item.Path);
            }
            return release;
        }
        // Only the versioned online package may advance independently of a sealed release.
        public static List<AssetFile> SelectFiles(string source, string channel, List<AssetFile> files)
        {
            return SelectFiles(source, channel, files, null);
        }

        internal static List<AssetFile> SelectFiles(string source, string channel, List<AssetFile> files, AssetFile devPackage)
        {
            var release = ReadRelease(source, channel);
            var latest = OnlinePackage.Latest(files);
            if (devPackage != null && (latest == null || OnlinePackage.Supersedes(devPackage, latest.Name))) latest = devPackage;
            var selected = files.Where(f => OnlinePackage.VersionOf(f.Name) == null).ToList();
            if (release != null) {
                var names = new HashSet<string>(release.Files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
                selected.RemoveAll(f => !names.Contains(f.Name));
                var available = new HashSet<string>(selected.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
                if (latest != null) available.Add(latest.Name);
                foreach (var item in release.Files) {
                    if (!available.Contains(item.Path) && !OnlinePackage.Supersedes(latest, item.Path))
                        throw new LocalUpdateException("Missing release file: " + item.Path + ". Check Dropbox selective sync and make the Merser folder available offline.");
                }
            }
            if (latest != null) selected.Add(latest);
            return selected.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        public static void Verify(string source, string channel, List<AssetFile> files, CancellationToken token)
        {
            var release = ReadRelease(source, channel);
            if (release == null) return;
            var actual = files.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
            var latest = OnlinePackage.Latest(files);
            foreach (var item in release.Files) {
                token.ThrowIfCancellationRequested();
                if (OnlinePackage.Supersedes(latest, item.Path)) continue;
                AssetFile file;
                if (!actual.TryGetValue(item.Path, out file))
                    throw new LocalUpdateException("Missing release file: " + item.Path + ". Make the whole Merser folder available offline.");
                if (file.Size != item.Size || !string.Equals(file.Hash, item.Hash, StringComparison.OrdinalIgnoreCase))
                    throw new LocalUpdateException("File differs from release " + release.Version + ": " + item.Path + ". If Dropbox is up to date, ask the publisher to verify this file and its release list.");
            }
            string content = release.Files.Any(f => f.Path.Equals(@"Merser\SmartAttack.big", StringComparison.OrdinalIgnoreCase)) ? "Merser" : "Mercer";
            foreach (string required in new[] { "generalszh.exe", content + @"\SmartAttack.big", content + @"\Data\Cursors\SCCForceAttackLocal29.ani" })
                if (!release.Files.Any(f => f.Path.Equals(required, StringComparison.OrdinalIgnoreCase)))
                    throw new LocalUpdateException("The Merser release is missing a required game file: " + required);
        }
        public static string InstalledChannel(string game)
        {
            string path = FileTransaction.Target(game, @".ContraDevSync\full-state.json");
            return File.Exists(path) ? Json.Read<FullState>(path).Channel.Replace("Mercer", "Merser") : null;
        }
        public static void AssertInstalled(string game, string channel)
        {
            string path = FileTransaction.Target(game, @".ContraDevSync\full-state.json");
            if (!File.Exists(path)) throw new LocalUpdateException("Update the selected version before playing.");
            var state = Json.Read<FullState>(path);
            if (state.Channel.Replace("Mercer", "Merser") != channel) throw new LocalUpdateException("The selected version has not finished installing.");
            foreach (var package in state.Items.Where(i => OnlinePackage.VersionOf(i.Path) != null)) {
                string pathOnDisk = FileTransaction.Target(game, package.Path);
                if (!File.Exists(pathOnDisk) || Hashing.File(pathOnDisk, CancellationToken.None) != package.Hash)
                    throw new LocalUpdateException("The Generals Online package needs repair. Click Check updates before playing.");
            }
            if (channel == "Merser") {
                string content = state.Items.Any(i => i.Path.Equals(@"Merser\SmartAttack.big", StringComparison.OrdinalIgnoreCase)) ? "Merser" : "Mercer";
                foreach (string required in new[] { "generalszh.exe", content + @"\SmartAttack.big", content + @"\Data\Cursors\SCCForceAttackLocal29.ani" }) {
                    var item = state.Items.SingleOrDefault(i => i.Path.Equals(required, StringComparison.OrdinalIgnoreCase));
                    string installed = FileTransaction.Target(game, required);
                    if (item == null || !File.Exists(installed) || Hashing.File(installed, CancellationToken.None) != item.Hash)
                        throw new LocalUpdateException("Merser needs repair. Click Check updates before playing.");
                }
            }
        }
    }
}
