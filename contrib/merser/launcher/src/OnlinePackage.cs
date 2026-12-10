using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ContraDevSync
{
    internal static class OnlinePackage
    {
        const string Prefix = "genonline_zerohour@";
        const string Extension = ".gpk";

        internal static Version VersionOf(string name)
        {
            if (!name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ||
                !name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) return null;
            string number = name.Substring(Prefix.Length, name.Length - Prefix.Length - Extension.Length);
            Version version;
            if (!Version.TryParse(number, out version) || version.Build < 0 ||
                number.Any(c => c != '.' && (c < '0' || c > '9'))) return null;
            return version;
        }

        internal static AssetFile Latest(IEnumerable<AssetFile> files)
        {
            return files.Select(f => new { File = f, Version = VersionOf(f.Name) })
                .Where(x => x.Version != null).OrderByDescending(x => x.Version)
                .ThenBy(x => x.File.Name, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.File).FirstOrDefault();
        }

        // A standalone Merser installation uses the copy in its release folder.
        internal static AssetFile FromDev(Settings config, string currentSource)
        {
            if (config.Channel != "Merser" || config.PreparedBase) return null;
            string root;
            try {
                root = new Settings { SourcePath = config.SourcePath, DropboxRelativePath = config.DropboxRelativePath }.ResolveSource();
            } catch (IOException) { return null; }
            if (!Directory.Exists(root) || string.Equals(root, currentSource, StringComparison.OrdinalIgnoreCase)) return null;
            for (var dir = new DirectoryInfo(root); dir != null; dir = dir.Parent) Paths.SafeCloudPath(dir.FullName);
            var files = new List<AssetFile>();
            foreach (string path in Directory.EnumerateFiles(root, Prefix + "*" + Extension)) {
                var file = new FileInfo(path);
                if (VersionOf(file.Name) == null) continue;
                Paths.SafeCloudPath(file.FullName);
                files.Add(new AssetFile { Name = file.Name, FullPath = file.FullName, Size = file.Length, Ticks = file.LastWriteTimeUtc.Ticks });
            }
            return Latest(files);
        }

        internal static bool Supersedes(AssetFile latest, string listed)
        {
            var version = VersionOf(listed);
            return latest != null && version != null && VersionOf(latest.Name) > version;
        }

        internal static IEnumerable<string> OlderInstalled(string game, Version current)
        {
            if (current == null) yield break;
            foreach (string path in Directory.EnumerateFiles(game, Prefix + "*" + Extension)) {
                string name = Path.GetFileName(path);
                Version version = VersionOf(name);
                if (version != null && version < current) yield return name;
            }
        }
    }
}
