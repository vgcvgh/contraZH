using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ContraDevSync
{
    public static class Bootstrap
    {
        static readonly ConditionalWeakTable<Form, LauncherUpdater> controllers = new ConditionalWeakTable<Form, LauncherUpdater>();
        public static string LastBuildId;
        public static bool Updating, NativeInitialized;
        public static string CurrentChannel = "Dev";
        public static bool LaunchReady;
        public static bool BeforeLaunch(Form form)
        {
            try {
                if (!LaunchReady || Updating) throw new LocalUpdateException("Wait until the selected version is ready.");
                string game = AppDomain.CurrentDomain.BaseDirectory;
                var config = Settings.Load(game);
                ChannelRelease.AssertInstalled(game, config.Channel);
                if (config.Channel == "Merser") {
                    var go = form.Controls.Find("GOCheckBox", true).OfType<CheckBox>().FirstOrDefault();
                    if (go == null) throw new IOException("The game engine selector was not found.");
                    go.Checked = true;
                }
                return true;
            } catch (Exception ex) { MessageBox.Show(form, ex.Message, "Contra X", MessageBoxButtons.OK, MessageBoxIcon.Information); return false; }
        }
        public static string GameArguments(string original)
        {
            if (!IsEnabled()) return original;
            string game = AppDomain.CurrentDomain.BaseDirectory;
            var config = Settings.Load(game); ChannelRelease.AssertInstalled(game, config.Channel);
            if (config.Channel != "Merser") return original;
            // The native GO launcher adds its own -mod. Merser must use only its verified overlay.
            string clean = Regex.Replace(original, "(?:^|\\s)-mod\\s+(?:\"[^\"]*\"|\\S+)", "", RegexOptions.IgnoreCase).Trim();
            return clean + " -mod \"" + Path.Combine(game, Directory.Exists(Path.Combine(game, "Merser")) ? "Merser" : "Mercer") + "\"";
        }
        public static void RunOrExit() { } // Compatibility hook; work now starts inside MainForm.
        public static bool IsEnabled() { try { return Settings.Load(AppDomain.CurrentDomain.BaseDirectory).Enabled; } catch { return true; } }
        public static Task CompletedTask() { return Task.FromResult(0); }
        public static bool SkipLauncherCleanup() {
            if (!IsEnabled()) return false;
            if (Updating || !NativeInitialized) return true;
            try { Engine.EnsureStopped(false); return false; } catch { return true; }
        }
        public static void DecorateMainForm(Form form)
        {
            if (!string.IsNullOrEmpty(LastBuildId)) DecorateVersion(form);
            if (IsEnabled()) controllers.GetValue(form, f => new LauncherUpdater(f, AppDomain.CurrentDomain.BaseDirectory));
        }
        public static Task AwaitInitialUpdate(Form form)
        { return controllers.GetValue(form, f => new LauncherUpdater(f, AppDomain.CurrentDomain.BaseDirectory)).StartInitial(); }
        public static void NativeStartupFinished(Form form)
        {
            NativeInitialized = true; LauncherUpdater updater;
            if (controllers.TryGetValue(form, out updater)) updater.InitializationFinished();
        }
        public static void DecorateVersion(Form form)
        {
            var version = form.Controls.Find("versionLabel", true).FirstOrDefault();
            if (version == null) return;
            if (!(version.Tag is VersionMarker)) {
                version.Tag = new VersionMarker(); version.TextChanged += (s, e) => ApplyVersion(version);
                version.Cursor = Cursors.Hand; version.Click += (s, e) => CopyBuild();
            }
            ApplyVersion(version);
        }
        sealed class VersionMarker { }
        static void ApplyVersion(Control version)
        {
            string clean = Regex.Replace(version.Text, @" \| (?:Dev|Merser) [A-Za-z0-9]+$", "");
            string next = clean + (string.IsNullOrEmpty(LastBuildId) ? "" : " | " + CurrentChannel + " " + LastBuildId);
            if (next != version.Text) version.Text = next;
        }
        internal static void CopyBuild() { if (!string.IsNullOrEmpty(LastBuildId)) try { Clipboard.SetText(CurrentChannel + " " + LastBuildId); } catch { } }
    }
    public sealed class UpdatePanel : Panel
    {
        public readonly Label StageLabel, DetailsLabel, BuildLabel, HintLabel;
        public readonly Button ActionButton, FolderButton;
        public readonly ComboBox ChannelBox;
        readonly Panel track;
        readonly ToolTip detailsTip = new ToolTip { AutoPopDelay = 30000, InitialDelay = 300, ReshowDelay = 100 };
        readonly System.Windows.Forms.Timer animation;
        int? percent;
        int phase;
        public UpdatePanel()
        {
            Name = "ContraUpdatePanel"; Size = new Size(756, 148);
            BackColor = Color.FromArgb(24, 19, 11); ForeColor = Color.FromArgb(255, 210, 100); Font = new Font("Segoe UI", 9F);
            StageLabel = LabelAt("Checking for updates...", 16, 10, 510, 24, 12F, FontStyle.Bold);
            BuildLabel = LabelAt("Version: —", 532, 13, 207, 20, 9F, FontStyle.Regular);
            BuildLabel.TextAlign = ContentAlignment.MiddleRight; BuildLabel.Cursor = Cursors.Hand; BuildLabel.Click += (s, e) => Bootstrap.CopyBuild();
            DetailsLabel = LabelAt("Connecting...", 16, 40, 566, 21, 9F, FontStyle.Regular); DetailsLabel.ForeColor = Color.FromArgb(236, 229, 210);
            DetailsLabel.AutoEllipsis = true;
            DetailsLabel.TextChanged += (s, e) => detailsTip.SetToolTip(DetailsLabel, DetailsLabel.Text);
            Disposed += (s, e) => detailsTip.Dispose();
            HintLabel = LabelAt("", 16, 87, 721, 18, 8F, FontStyle.Regular); HintLabel.ForeColor = Color.FromArgb(174, 160, 126);
            track = new Panel { Location = new Point(16, 70), Size = new Size(566, 8), BackColor = Color.FromArgb(64, 51, 27) };
            track.Paint += (s, e) => { using (var brush = new SolidBrush(Color.FromArgb(235, 180, 52))) {
                if (percent.HasValue) e.Graphics.FillRectangle(brush, 0, 0, track.Width * percent.Value / 100, track.Height);
                else e.Graphics.FillRectangle(brush, phase % (track.Width + 100) - 100, 0, 100, track.Height);
            } };
            ActionButton = new Button { Text = "Cancel", Location = new Point(604, 41), Size = new Size(134, 37), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(47, 35, 14), ForeColor = ForeColor, Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
            ActionButton.FlatAppearance.BorderColor = Color.FromArgb(181, 134, 37); Controls.Add(track); Controls.Add(ActionButton);
            foreach (Control control in Controls) control.Top += 38;
            LabelAt("Version", 16, 10, 62, 22, 9F, FontStyle.Regular);
            ChannelBox = new ComboBox { Name = "VersionSelector", DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(82, 8), Size = new Size(170, 26), BackColor = Color.FromArgb(47, 35, 14), ForeColor = ForeColor, FlatStyle = FlatStyle.Flat };
            ChannelBox.Items.AddRange(new object[] { "Dev", "Merser" }); ChannelBox.SelectedIndex = 0;
            FolderButton = new Button { Text = "Source folder...", Location = new Point(604, 6), Size = new Size(134, 28), FlatStyle = FlatStyle.Flat, ForeColor = ForeColor, BackColor = Color.FromArgb(47, 35, 14) };
            FolderButton.FlatAppearance.BorderColor = Color.FromArgb(181, 134, 37);
            Controls.Add(ChannelBox); Controls.Add(FolderButton);
            animation = new System.Windows.Forms.Timer { Interval = 80 }; animation.Tick += (s, e) => { if (!percent.HasValue) { phase += 14; track.Invalidate(); } }; animation.Start();
            Paint += (s, e) => { using (var pen = new Pen(Color.FromArgb(141, 105, 36))) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); };
        }
        Label LabelAt(string text, int x, int y, int w, int h, float size, FontStyle style)
        { var label = new Label { Text = text, Location = new Point(x, y), Size = new Size(w, h), Font = new Font("Segoe UI", size, style) }; Controls.Add(label); return label; }
        public void SetProgress(UpdateProgress p)
        {
            percent = p.Percent; StageLabel.Text = p.Stage + (percent.HasValue ? "  |  " + percent.Value + "%" : "");
            if (p.IsDownload) {
                string amount = DownloadMeter.Size(p.Completed) + (p.Total.HasValue ? " / " + DownloadMeter.Size(p.Total.Value) : " downloaded");
                string speed = p.BytesPerSecond.HasValue ? (p.BytesPerSecond.Value / 1048576.0).ToString("0.00", CultureInfo.InvariantCulture) + " MB/s" : "Measuring speed...";
                DetailsLabel.Text = amount + "   |   " + speed + "   |   Left: " + (p.Total.HasValue ? DownloadMeter.Eta(p.SecondsRemaining) : "Unknown size");
                HintLabel.Text = "";
            } else {
                DetailsLabel.Text = p.Total.HasValue ? p.Completed + " / " + p.Total.Value + " files" : "Please wait...";
                HintLabel.Text = "";
            }
            if (!string.IsNullOrEmpty(p.Detail)) HintLabel.Text = p.Detail;
            track.Invalidate();
        }
        public void SetState(string title, string details, string hint, bool ready)
        { percent = ready ? (int?)100 : 0; StageLabel.Text = title; DetailsLabel.Text = details; HintLabel.Text = hint; track.Invalidate(); }
        public void SetBuild(string build) { BuildLabel.Text = string.IsNullOrEmpty(build) ? "Version: —" : "Version: " + build.Substring(0, Math.Min(12, build.Length)).ToUpperInvariant(); }
        public void AttachTo(Form form)
        {
            form.Controls.Add(this); form.BackColor = Color.FromArgb(20, 15, 8); form.BackgroundImageLayout = ImageLayout.None;
            bool arranging = false;
            Action arrange = () => {
                if (arranging || form.IsDisposed) return; arranging = true;
                try {
                    // Native language resources restore Center after our initial attachment.
                    // Keep the 800 x 600 artwork at its original origin as the footer grows.
                    if (form.BackgroundImageLayout != ImageLayout.None) form.BackgroundImageLayout = ImageLayout.None;
                    if (form.MaximumSize.Height != 0 && form.MaximumSize.Height < 752) form.MaximumSize = new Size(Math.Max(800, form.MaximumSize.Width), 752);
                    if (form.MinimumSize.Height < 752) form.MinimumSize = new Size(Math.Max(800, form.MinimumSize.Width), 752);
                    if (form.ClientSize.Height < 752) form.ClientSize = new Size(form.ClientSize.Width, 752);
                    Location = new Point(22, 548); Width = Math.Max(756, form.ClientSize.Width - 44);
                    var version = form.Controls.Find("versionLabel", true).FirstOrDefault(); if (version != null) version.Top = 706;
                    var motd = form.Controls.Find("MOTD", true).FirstOrDefault(); if (motd != null) motd.Top = 728;
                    BringToFront();
                } finally { arranging = false; }
            };
            bool queued = false;
            form.SizeChanged += (s, e) => {
                if (queued || !form.IsHandleCreated || form.IsDisposed) return;
                queued = true; form.BeginInvoke(new Action(() => { queued = false; arrange(); }));
            };
            form.BackgroundImageLayoutChanged += (s, e) => arrange();
            form.Layout += (s, e) => arrange(); form.Shown += (s, e) => arrange(); arrange();
        }
        protected override void Dispose(bool disposing) { if (disposing) animation.Dispose(); base.Dispose(disposing); }
    }
    public sealed class LauncherUpdater
    {
        readonly Form form;
        readonly string game;
        readonly UpdatePanel panel;
        readonly Func<Action<UpdateProgress>, CancellationToken, FullOutcome> update;
        readonly Dictionary<Control, bool> enabled = new Dictionary<Control, bool>();
        readonly TaskCompletionSource<bool> initial = new TaskCompletionSource<bool>();
        CancellationTokenSource cancellation;
        bool started, busy, closeRequested, allowClose, initialized, successful;
        string build;
        UpdateProgress pendingProgress;
        readonly System.Windows.Forms.Timer displayTimer;
        public LauncherUpdater(Form host, string directory, Func<Action<UpdateProgress>, CancellationToken, FullOutcome> update = null)
        {
            form = host; game = directory; this.update = update; panel = new UpdatePanel(); panel.AttachTo(form);
            try { panel.ChannelBox.SelectedItem = Settings.Load(game).Channel; } catch { }
            panel.ChannelBox.SelectedIndexChanged += async (s, e) => {
                if (busy) return;
                LockControls(); successful = false; Bootstrap.LaunchReady = false;
                try { var config = Settings.Load(game); config.Channel = (string)panel.ChannelBox.SelectedItem; config.Save(game); await Run(); }
                catch (Exception ex) { panel.SetState("Version unavailable", ex.Message, "", false); }
            };
            panel.FolderButton.Click += async (s, e) => {
                if (busy) return;
                using (var dialog = new FolderBrowserDialog { Description = "Choose the synced folder for " + panel.ChannelBox.SelectedItem, ShowNewFolderButton = false }) {
                    if (dialog.ShowDialog(form) != DialogResult.OK) return;
                    try {
                        var config = Settings.Load(game); string path = LocalFolderSync.ValidateSource(game, dialog.SelectedPath);
                        if (config.Channel == "Merser") config.MerserSourcePath = path; else config.SourcePath = path;
                        config.Save(game); await Run();
                    } catch (Exception ex) { MessageBox.Show(form, ex.Message, "Contra X", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
            };
            panel.ActionButton.Click += async (s, e) => { if (busy) { cancellation.Cancel(); panel.ActionButton.Enabled = false; panel.ActionButton.Text = "Cancelling..."; } else await Run(); };
            displayTimer = new System.Windows.Forms.Timer { Interval = 150 };
            displayTimer.Tick += (s, e) => { var p = Interlocked.Exchange(ref pendingProgress, null); if (p != null && busy) panel.SetProgress(p); }; displayTimer.Start();
            form.Load += (s, e) => LockControls();
            form.FormClosing += (s, e) => { if (busy && !allowClose) { e.Cancel = true; closeRequested = true; cancellation.Cancel(); panel.ActionButton.Enabled = false; panel.ActionButton.Text = "Cancelling..."; } };
            form.Disposed += (s, e) => { displayTimer.Dispose(); if (cancellation != null) cancellation.Cancel(); }; LockControls();
        }
        void LockControls()
        {
            foreach (Control control in form.Controls) {
                if (control == panel || new[] { "ExitBtnSm", "MinBtnSm", "ExitBtn", "versionLabel", "MOTD" }.Contains(control.Name)) continue;
                if (!enabled.ContainsKey(control)) enabled.Add(control, control.Enabled); control.Enabled = false;
            }
        }
        void UnlockControls() { foreach (var pair in enabled) if (!pair.Key.IsDisposed) pair.Key.Enabled = pair.Value; }
        public Task StartInitial()
        { if (!started) { started = true; form.BeginInvoke(new Action(async () => await Run())); } return initial.Task; }
        public void InitializationFinished() { initialized = true; if (successful && !busy) Ready(); }
        void Ready()
        {
            Bootstrap.Updating = false; Bootstrap.LaunchReady = true; panel.SetBuild(build); Bootstrap.DecorateVersion(form);
            bool local = false; try { local = Settings.Load(game).UpdateMode == "LocalFolder"; } catch { }
            panel.SetState("Ready to play", Bootstrap.CurrentChannel + " is ready.", local ? "Compare the version number with other players before a match." : "", true);
            panel.ActionButton.Text = "Check updates"; panel.ActionButton.Enabled = true; UnlockControls();
            var go = form.Controls.Find("GOCheckBox", true).OfType<CheckBox>().FirstOrDefault();
            if (go != null && Bootstrap.CurrentChannel == "Merser") { go.Checked = true; go.Enabled = false; }
        }
        void Report(string message) { if (message == "Preparing launcher update...") ProgressScope.Stage(message); }
        async Task Run()
        {
            if (busy || form.IsDisposed) return;
            busy = true; successful = false; Bootstrap.Updating = true; Bootstrap.LaunchReady = false; LockControls();
            panel.ChannelBox.Enabled = panel.FolderButton.Enabled = false;
            Bootstrap.CurrentChannel = (string)panel.ChannelBox.SelectedItem;
            cancellation = new CancellationTokenSource(); panel.ActionButton.Text = "Cancel"; panel.ActionButton.Enabled = true;
            panel.SetProgress(new UpdateProgress { Stage = "Checking for updates..." });
            try {
                var result = await Task.Run(() => {
                    if (update != null) return update(p => Interlocked.Exchange(ref pendingProgress, p), cancellation.Token);
                    using (new ProgressScope(p => Interlocked.Exchange(ref pendingProgress, p))) {
                        var config = Settings.Load(game);
                        if (!config.Enabled) throw new IOException("Updates are disabled in ContraDevSync.json.");
                        if (!initialized && (config.UpdateMode == "FullFolder" || config.UpdateMode == "LocalFolder")) {
                            ProgressScope.Stage("Verifying installed files..."); var resumed = FullSync.TryResume(game);
                            if (resumed != null && ChannelRelease.InstalledChannel(game) == config.Channel) return new FullOutcome { Summary = new SyncResult { Revision = resumed } };
                        }
                        if (config.UpdateMode == "LocalFolder") return LocalFolderSync.Run(game, config, Report, cancellation.Token);
                        if (config.UpdateMode == "FullFolder") return FullSync.Run(game, config, Report, cancellation.Token);
                        return new FullOutcome { Summary = config.UpdateMode == "Folder" ? ClientSourceSync.Apply(game, config, Report, cancellation.Token) : RemoteEngine.Apply(game, config, Report, cancellation.Token) };
                    }
                });
                pendingProgress = null; build = result.Summary.Revision; Bootstrap.LastBuildId = build; Log("OK build=" + build + "; changed=" + result.Summary.Changed);
                if (result.PendingPlan != null) {
                    panel.SetState("Restarting launcher...", "Installing update...", "", true); panel.ActionButton.Enabled = false;
                    FullSync.Handoff(game, result.PendingPlan); allowClose = true; form.Close(); return;
                }
                successful = true; busy = false; panel.SetBuild(build); Bootstrap.DecorateVersion(form);
                if (!initialized) {
                    panel.SetState("Starting launcher...", "Please wait...", "", true); panel.ActionButton.Enabled = false;
                    initial.TrySetResult(true);
                } else Ready();
            }
            catch (Exception ex) {
                pendingProgress = null; Log(ex.ToString());
                panel.SetBuild(null);
                panel.SetState(ex is OperationCanceledException && cancellation.IsCancellationRequested ? "Update cancelled" : ex is ReleaseChangedException ? "Update not ready" : "Update failed", FriendlyError(ex), "", false);
                panel.ActionButton.Text = "Retry update"; panel.ActionButton.Enabled = true;
            }
            finally {
                busy = false; cancellation.Dispose(); cancellation = null;
                panel.ChannelBox.Enabled = panel.FolderButton.Enabled = true;
                if (closeRequested && !form.IsDisposed) { allowClose = true; form.Close(); }
            }
        }
        static string FriendlyError(Exception ex)
        {
            if (ex is LocalUpdateException) return ex.Message;
            if (ex.Message.StartsWith("Could not identify")) return "Source folder not found. Click Source folder to select it.";
            if (ex is ReleaseChangedException) return "Update files are changing. Please try again shortly.";
            if (ex is OperationCanceledException) return "The transfer stopped. Check your connection and retry.";
            if (ex is UnauthorizedAccessException) return "Cannot access update or game files. Check folder permissions and retry.";
            if (ex is System.Net.Http.HttpRequestException) return "Connection failed. Check your internet connection and retry.";
            if (ex.Message.StartsWith("Close the game") || ex.Message.StartsWith("At least")) return ex.Message;
            if (ex.Message.StartsWith("Dropbox") || ex.Message.StartsWith("Update service")) return "The update is unavailable. Please try again shortly.";
            return "Unable to complete the update. Please retry.";
        }
        void Log(string text) { try { string area = Path.Combine(game, ".ContraDevSync"); Paths.PlainDirectory(area); Directory.CreateDirectory(area); var path = Path.Combine(area, "update.log"); Paths.PlainFile(path); File.AppendAllText(path, DateTime.UtcNow.ToString("o") + " " + text + Environment.NewLine); } catch { } }
    }
}
