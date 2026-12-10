using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using ContraDevSync;
class ApplyHelper
{
    [STAThread] static int Main(string[] args)
    {
        string logGame = null;
        try
        {
            if (args.Length != 4 || args[0] != "--apply") throw new IOException("This helper can only be started by the launcher.");
            var plan = Json.Read<FullPlan>(args[1]); FileTransaction.Validate(plan);
            logGame = plan.Game;
            int pid = int.Parse(args[2]); long ticks = long.Parse(args[3]);
            try { using (var parent = Process.GetProcessById(pid)) if (parent.StartTime.ToUniversalTime().Ticks == ticks && !parent.WaitForExit(60000)) throw new IOException("The launcher did not close. The update was not applied."); }
            catch (ArgumentException) { }
            Engine.EnsureStopped(true);
            string area = Path.Combine(plan.Game, ".ContraDevSync"), lockPath = Path.Combine(area, "update.lock"); Paths.PlainFile(lockPath);
            string ticketToken = Guid.NewGuid().ToString("N");
            using (var held = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                FileTransaction.Recover(plan.Game); FileTransaction.Commit(plan, CancellationToken.None, null, () => Engine.EnsureStopped(true));
                string stateFile = Path.Combine(area, "full-state.json");
                // Persist the resume ticket without loading the new launcher or DLL in this helper process.
                byte[] state = File.ReadAllBytes(stateFile);
                using (var ticket = new FileStream(Path.Combine(area, "resume-" + ticketToken + ".json"), FileMode.CreateNew, FileAccess.Write, FileShare.None)) { ticket.Write(state, 0, state.Length); ticket.Flush(true); }
            }
            Log(logGame, "OK full update committed; build=" + plan.BuildId + "; files=" + plan.Files.Count);
            Process.Start(new ProcessStartInfo(Path.Combine(plan.Game, "Contra_Launcher.exe"), "--contra-resume " + ticketToken) { WorkingDirectory = plan.Game, UseShellExecute = true });
            // The running helper remains in its own stage; later cleanup must not erase an executing image.
            return 0;
        }
        catch (Exception ex)
        {
            Log(logGame, "ERROR " + ex);
            try { MessageBox.Show(ex.Message + "\n\nThe game was not started. Check the update log and backups.", "Contra X — Update", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
            return 1;
        }
    }
    static void Log(string game, string message)
    {
        try { if (game == null) return; string path = Path.Combine(game, @".ContraDevSync\update.log"); Paths.PlainDirectory(Path.GetDirectoryName(path)); Paths.PlainFile(path); File.AppendAllText(path, DateTime.UtcNow.ToString("o") + " " + message + Environment.NewLine); }
        catch { }
    }
}
