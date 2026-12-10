using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ContraDevSync;
class UiTests
{
    static int count;
    static void Check(bool value) { if (!value) throw new Exception("Assertion failed"); }
    static void Test(string name, Action run) { run(); Console.WriteLine("PASS " + name); count++; }
    static void Pump(Func<bool> ready) { var end = DateTime.UtcNow.AddSeconds(8); while (!ready()) { Application.DoEvents(); Thread.Sleep(10); if (DateTime.UtcNow > end) throw new Exception("UI timeout"); } Application.DoEvents(); }
    [STAThread] static int Main(string[] args)
    {
        try {
            Application.EnableVisualStyles();
            Test("Known download size produces percent, measured speed and ETA", () => {
                var p = new DownloadMeter().Sample(25 * 1048576L, 100 * 1048576L, 5);
                Check(p.Percent == 25 && p.BytesPerSecond == 5 * 1048576 && p.SecondsRemaining == 15);
            });
            Test("Unknown size never invents a percentage or remaining time", () => {
                var p = new DownloadMeter().Sample(1048576, null, 2); Check(p.Percent == null && p.SecondsRemaining == null && p.BytesPerSecond == 524288);
            });
            Test("Stalled transfer drops to zero speed and clears ETA", () => {
                var meter = new DownloadMeter(); UpdateProgress p = null;
                meter.Sample(1000, 2000, 1); for (int i = 2; i <= 9; i++) p = meter.Sample(1000, 2000, i);
                Check(p.BytesPerSecond == 0 && p.SecondsRemaining == null && p.Percent == 50);
            });
            Test("Short and completed transfers avoid invalid estimates", () => {
                var p = new DownloadMeter().Sample(100, 100, 0.01); Check(p.Percent == 100 && p.BytesPerSecond == null && p.SecondsRemaining == null);
                Check(DownloadMeter.Eta(61) == "~1m 01s" && DownloadMeter.Eta(null) == "Calculating...");
            });
            Test("Typed progress follows worker tasks and restores its scope", () => {
                int calls = 0; using (new ProgressScope(p => Interlocked.Increment(ref calls))) Task.Run(() => ProgressScope.Stage("test", 1, 2)).Wait();
                ProgressScope.Stage("outside"); Check(calls == 1);
            });
            Test("Integrated panel is English and reports phase-specific percent", () => {
                using (var panel = new UpdatePanel()) { panel.SetProgress(new DownloadMeter().Sample(25 * 1048576L, 100 * 1048576L, 5));
                    Check(panel.StageLabel.Text.Contains("25%") && panel.DetailsLabel.Text.Contains("5.00 MB/s") && panel.DetailsLabel.Text.Contains("~15s"));
                    panel.SetProgress(new UpdateProgress { Stage = "Building Dev archive", Completed = 5, Total = 10 }); Check(panel.StageLabel.Text.Contains("50%") && !panel.DetailsLabel.Text.Contains("MB/s"));
                }
            });
            Test("Original fixed window size and language reset cannot clip the update panel", () => {
                using (var form = new Form { ClientSize = new System.Drawing.Size(800, 600), MinimumSize = new System.Drawing.Size(800, 600), MaximumSize = new System.Drawing.Size(800, 600) }) {
                    var handle = form.Handle; var panel = new UpdatePanel(); panel.AttachTo(form);
                    Check(form.ClientSize.Height >= panel.Bottom);
                    form.MaximumSize = new System.Drawing.Size(800, 600); form.ClientSize = new System.Drawing.Size(800, 600);
                    Pump(() => form.ClientSize.Height >= panel.Bottom); Check(form.ClientSize.Height >= panel.Bottom);
                }
            });
            Test("Language resources cannot recenter artwork beneath fixed buttons", () => {
                using (var form = new Form { ClientSize = new System.Drawing.Size(800, 600) }) {
                    var launch = new Button { Location = new System.Drawing.Point(302, 136), Size = new System.Drawing.Size(200, 60) }; form.Controls.Add(launch);
                    var handle = form.Handle; var panel = new UpdatePanel(); panel.AttachTo(form);
                    form.BackgroundImageLayout = ImageLayout.Center;
                    form.MaximumSize = new System.Drawing.Size(800, 600); form.ClientSize = new System.Drawing.Size(800, 600);
                    Pump(() => form.ClientSize.Height >= panel.Bottom);
                    Check(form.BackgroundImageLayout == ImageLayout.None && launch.Top == 136 && launch.Left == 302);
                }
            });
            Test("Stale publication is identified and cannot unlock game", () => {
                using (var form = new Form()) {
                    var launch = new Button { Name = "LaunchBtn" }; form.Controls.Add(launch); var handle = form.Handle;
                    var controller = new LauncherUpdater(form, args[0], (p, token) => { throw new ReleaseChangedException("fixture stale manifest"); });
                    var panel = (UpdatePanel)form.Controls["ContraUpdatePanel"]; var gate = controller.StartInitial();
                    Pump(() => panel.StageLabel.Text == "Update not ready");
                    Check(!gate.IsCompleted && !launch.Enabled && !panel.DetailsLabel.Text.Contains("Dropbox") && !panel.DetailsLabel.Text.Contains(".log"));
                }
            });
            Test("Failure locks game; retry unlocks only after native startup completes", () => {
                using (var form = new Form()) {
                    var launch = new Button { Name = "LaunchBtn" }; form.Controls.Add(launch); var handle = form.Handle; int attempts = 0;
                    var controller = new LauncherUpdater(form, args[0], (p, token) => { if (Interlocked.Increment(ref attempts) == 1) throw new IOException("injected network failure"); return new FullOutcome { Summary = new SyncResult { Revision = "ABCDEF123456" } }; });
                    var panel = (UpdatePanel)form.Controls["ContraUpdatePanel"]; var gate = controller.StartInitial();
                    Pump(() => panel.StageLabel.Text == "Update failed"); Check(!gate.IsCompleted && !launch.Enabled);
                    typeof(Button).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(panel.ActionButton, new object[] { EventArgs.Empty }); Pump(() => gate.IsCompleted); Check(!launch.Enabled);
                    controller.InitializationFinished(); Check(launch.Enabled && panel.StageLabel.Text == "Ready to play" && panel.ActionButton.Text == "Check updates");
                }
            });
            Test("Cancel stops worker, keeps game locked and offers retry", () => {
                using (var form = new Form()) {
                    var launch = new Button { Name = "LaunchBtn" }; form.Controls.Add(launch); var handle = form.Handle;
                    var controller = new LauncherUpdater(form, args[0], (p, token) => { token.WaitHandle.WaitOne(5000); token.ThrowIfCancellationRequested(); throw new Exception("Cancel not received"); });
                    var panel = (UpdatePanel)form.Controls["ContraUpdatePanel"]; controller.StartInitial(); Pump(() => panel.ActionButton.Text == "Cancel" && Bootstrap.Updating);
                    Application.DoEvents(); typeof(Button).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(panel.ActionButton, new object[] { EventArgs.Empty }); Pump(() => panel.StageLabel.Text == "Update cancelled"); Check(!launch.Enabled && panel.ActionButton.Text == "Retry update");
                }
            });
            Test("Patched startup, cleanup and async completion methods are valid JIT code", () => {
                var asm = Assembly.LoadFile(Path.GetFullPath(args[1])); var main = asm.GetType("Contra.MainForm");
                foreach (var name in new[] { "UpdateLogic", "OnApplicationExit" }) RuntimeHelpers.PrepareMethod(main.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).MethodHandle);
                var state = main.GetMethod("Form1_Shown", BindingFlags.Instance | BindingFlags.NonPublic).GetCustomAttribute<AsyncStateMachineAttribute>().StateMachineType;
                RuntimeHelpers.PrepareMethod(state.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).MethodHandle);
            });
            Console.WriteLine("PASS TOTAL: " + count); return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
