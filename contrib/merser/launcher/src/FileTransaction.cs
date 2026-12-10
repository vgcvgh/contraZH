using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
namespace ContraDevSync
{
    public sealed class PlannedFile
    {
        public string Target, Staged, Hash, PreviousHash;
        public bool Remove;
    }
    public sealed class FullPlan
    {
        public string Game, Stage, Id, BuildId, Fingerprint;
        public bool RestartRequired;
        public List<PlannedFile> Files = new List<PlannedFile>();
        public int SourceCount;
        public long SourceBytes;
    }
    public static class FileTransaction
    {
        public static string Target(string game, string relative)
        {
            relative = Paths.Asset(relative); string full = Path.GetFullPath(Path.Combine(game, relative));
            if (!full.StartsWith(Path.GetFullPath(game).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) throw new IOException("The path points outside the game folder.");
            Paths.PlainDirectory(Path.GetDirectoryName(full)); Paths.PlainFile(full); return full;
        }
        static string Staged(FullPlan plan, string relative)
        {
            return Target(plan.Stage, relative);
        }
        public static void Validate(FullPlan plan)
        {
            if (plan == null || plan.Id == null || plan.Id.Length != 32 || plan.Id.Any(c => !Uri.IsHexDigit(c))) throw new IOException("The update plan is damaged.");
            string area = Path.Combine(Path.GetFullPath(plan.Game), ".ContraDevSync");
            if (!Path.GetFullPath(plan.Stage).Equals(Path.Combine(area, "client-" + plan.Id), StringComparison.OrdinalIgnoreCase)) throw new IOException("The temporary update folder is not recognized.");
            Paths.PlainDirectory(plan.Game); Paths.PlainDirectory(plan.Stage);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (plan.Files == null || plan.Files.Count > 100000) throw new IOException("The update file list is invalid.");
            foreach (var item in plan.Files)
            {
                if (!paths.Add(item.Target)) throw new IOException("The update contains a duplicate destination path.");
                Target(plan.Game, item.Target); if (!item.Remove) Staged(plan, item.Staged);
                if (item.Target.StartsWith(".ContraDevSync\\", StringComparison.OrdinalIgnoreCase) && item.Target != @".ContraDevSync\full-state.json") throw new IOException("Changes to the reserved updater area are not allowed.");
                if (item.Remove && (item.Hash != null || item.Staged != null || item.PreviousHash == null || item.Target.StartsWith(".ContraDevSync\\", StringComparison.OrdinalIgnoreCase))) throw new IOException("The removal plan is invalid.");
                if ((!item.Remove && (item.Hash == null || item.Hash.Length != 64 || item.Hash.Any(c => !Uri.IsHexDigit(c)))) || (item.PreviousHash != null && (item.PreviousHash.Length != 64 || item.PreviousHash.Any(c => !Uri.IsHexDigit(c))))) throw new IOException("The update plan contains an invalid checksum.");
            }
        }
        static string Backup(FullPlan plan, PlannedFile file) { return Target(plan.Game, @".ContraDevSync\backups\full-" + plan.Id + "\\" + file.Target); }
        static string Journal(string game) { return Path.Combine(game, @".ContraDevSync\active-full-update.json"); }
        public static bool Recover(string game)
        {
            var journal = Journal(game); Paths.PlainFile(journal);
            if (!File.Exists(journal)) return false;
            var plan = Json.Read<FullPlan>(journal); Validate(plan);
            if (!Path.GetFullPath(plan.Game).Equals(Path.GetFullPath(game), StringComparison.OrdinalIgnoreCase)) throw new IOException("The recovery journal belongs to a different game folder.");
            Rollback(plan);
            File.Move(journal, Path.Combine(plan.Stage, "recovered-" + Guid.NewGuid().ToString("N") + ".json"));
            return true;
        }
        public static void Commit(FullPlan plan, CancellationToken token, Action<int> afterFile = null, Action beforeWrite = null)
        {
            Validate(plan); var journal = Journal(plan.Game); Paths.PlainFile(journal);
            if (File.Exists(journal)) throw new IOException("The previous interrupted update must be recovered first.");
            foreach (var item in plan.Files)
            {
                var target = Target(plan.Game, item.Target);
                if ((File.Exists(target) ? Hashing.File(target, token) : null) != item.PreviousHash) throw new IOException("A game file changed during preparation: " + item.Target);
                if (!item.Remove && Hashing.File(Staged(plan, item.Staged), token) != item.Hash) throw new IOException("A prepared update file is damaged: " + item.Target);
                Directory.CreateDirectory(Path.GetDirectoryName(Backup(plan, item)));
            }
            token.ThrowIfCancellationRequested(); if (beforeWrite != null) beforeWrite();
            string preparedJournal = Path.Combine(plan.Stage, "journal-prepared-" + Guid.NewGuid().ToString("N") + ".json");
            Json.Write(preparedJournal, plan); File.Move(preparedJournal, journal);
            try
            {
                for (int i = 0; i < plan.Files.Count; i++)
                {
                    token.ThrowIfCancellationRequested(); var item = plan.Files[i];
                    if (beforeWrite != null) beforeWrite();
                    string target = Target(plan.Game, item.Target), stage = item.Remove ? null : Staged(plan, item.Staged);
                    if ((File.Exists(target) ? Hashing.File(target, token) : null) != item.PreviousHash) throw new IOException("A file changed before replacement: " + item.Target);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (item.Remove) File.Move(target, Backup(plan, item));
                    else if (item.PreviousHash != null) File.Replace(stage, target, Backup(plan, item)); else File.Move(stage, target);
                    if (afterFile != null) afterFile(i);
                }
                // Moving the durable journal marks the whole set committed. A crash before this point causes a full rollback.
                File.Move(journal, Path.Combine(plan.Stage, "completed.json"));
            }
            catch
            {
                Rollback(plan);
                File.Move(journal, Path.Combine(plan.Stage, "rolled-back-" + Guid.NewGuid().ToString("N") + ".json"));
                throw;
            }
        }
        public static void Rollback(FullPlan plan)
        {
            Validate(plan);
            foreach (var item in Enumerable.Reverse(plan.Files))
            {
                string target = Target(plan.Game, item.Target), backup = Backup(plan, item);
                string current = File.Exists(target) ? Hashing.File(target, CancellationToken.None) : null;
                if (current == item.PreviousHash) continue;
                // A still-staged payload means this transaction has not touched the target.
                if (!item.Remove && File.Exists(Staged(plan, item.Staged)) && !File.Exists(backup)) continue;
                if (current != null && current != item.Hash) throw new IOException("Recovery stopped because another program changed a file. Backups have been kept: " + target);
                // Keep recovery paths short even when a game lives deep in a directory tree.
                string rejected = Target(plan.Game, @".ContraDevSync\rejected\" + plan.Id + "\\" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.GetDirectoryName(rejected));
                if (item.PreviousHash == null) { if (File.Exists(target)) File.Move(target, rejected); }
                else
                {
                    if (!File.Exists(backup) || Hashing.File(backup, CancellationToken.None) != item.PreviousHash) throw new IOException("An intact backup could not be found: " + item.Target);
                    if (File.Exists(target)) File.Replace(backup, target, rejected); else File.Move(backup, target);
                }
            }
        }
    }
}
