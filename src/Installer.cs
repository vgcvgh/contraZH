using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using ContraDevSync;

public static class Installation
{
    static Installation()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, args) => new AssemblyName(args.Name).Name == "Mono.Cecil" ? Assembly.Load(Payload("Mono.Cecil.dll")) : null;
    }
    public const string OriginalHash = "b41d12cc4812f73184ade37148f9fd28c29eb161b309fe4b456f4e5bf91726c1";
    public static byte[] Payload(string name)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        {
            if (stream == null) throw new IOException("The installer package is damaged: " + name);
            using (var memory = new MemoryStream()) { stream.CopyTo(memory); return memory.ToArray(); }
        }
    }
    public static string ValidateGameFolder(string game)
    {
        if (string.IsNullOrWhiteSpace(game)) throw new IOException("Choose your Zero Hour game folder using Browse. It must contain Contra_Launcher.exe and generals.exe or generalszh.exe.");
        game = game.Trim();
        if (game.Length >= 2 && game[0] == '"' && game[game.Length - 1] == '"') game = game.Substring(1, game.Length - 2);
        if (!Path.IsPathRooted(game)) throw new IOException("Enter the full path to your Zero Hour game folder, or select it using Browse.");
        game = Path.GetFullPath(game); Paths.PlainDirectory(game);
        if (!Directory.Exists(game)) throw new IOException("Game folder not found:\n" + game + "\n\nClick Browse and choose the Zero Hour folder on this PC.");
        if (!File.Exists(Path.Combine(game, "generals.exe")) && !File.Exists(Path.Combine(game, "generalszh.exe"))) throw new IOException("This folder does not contain Zero Hour (generals.exe or generalszh.exe). Select the installed game's folder using Browse.");
        string launcher = Path.Combine(game, "Contra_Launcher.exe");
        if (!File.Exists(launcher)) throw new IOException("Contra_Launcher.exe was not found in this folder. Select your Contra X game folder using Browse.");
        Paths.PlainFile(launcher);
        return game;
    }
    public static string FindGameFolder(params string[] candidates)
    {
        foreach (string candidate in candidates)
            try { return ValidateGameFolder(candidate); } catch (IOException) { } catch (ArgumentException) { } catch (UnauthorizedAccessException) { } catch (NotSupportedException) { }
        return "";
    }
    static string Area(string game)
    {
        string area = Path.Combine(game, ".ContraDevSync"); Paths.PlainDirectory(area); Directory.CreateDirectory(area); return area;
    }
    public static void Install(string game, string manifestUrl, bool checkProcesses = true, Action<int> afterFile = null, ITransport transport = null, string merserSource = null)
    {
        if (checkProcesses) Engine.EnsureStopped(true);
        var config = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Settings>(System.Text.Encoding.UTF8.GetString(Payload("ContraDevSync.json")));
        game = ValidateGameFolder(game);
        bool local = config.UpdateMode == "LocalFolder";
        if (local) {
            config.SourcePath = string.IsNullOrWhiteSpace(manifestUrl) ? "" : LocalFolderSync.ValidateSource(game, manifestUrl);
            if (!string.IsNullOrWhiteSpace(merserSource)) config.MerserSourcePath = LocalFolderSync.ValidateSource(game, merserSource);
            else if (File.Exists(Path.Combine(game, "ContraDevSync.json"))) { try { config.MerserSourcePath = Settings.Load(game).MerserSourcePath; } catch { } }
            if (config.SourcePath.Length == 0) {
                if (config.MerserSourcePath.Length == 0) throw new IOException("Select at least one update folder.");
                config.Channel = "Merser";
            }
            if (config.SourcePath.Length > 0 && config.SourcePath.Equals(config.MerserSourcePath, StringComparison.OrdinalIgnoreCase)) throw new IOException("Dev and Merser must use different source folders.");
            config.FolderUrl = config.ManifestUrl = config.CloudManifestUrl = ""; config.RequireCloud = false;
        } else {
            if (string.IsNullOrWhiteSpace(manifestUrl)) throw new IOException("The Dropbox update link is missing.");
            manifestUrl = DropboxHttp.Normalize(manifestUrl);
        }
        if (config.RequireCloud && string.IsNullOrWhiteSpace(config.CloudManifestUrl)) throw new IOException("Update service is not configured. This is the developer template, not the player installer.");
        if (!string.IsNullOrWhiteSpace(config.CloudManifestUrl)) DeltaTransport.Endpoint(config.CloudManifestUrl);
        if (config.RequireCloud && DropboxHttp.Normalize(config.FolderUrl) != manifestUrl) throw new IOException("The update source is already configured. Use the installer's original Dropbox link.");
        // Do not install a launcher whose update channel is missing or misconfigured.
        if (local) { }
        else if (config.UpdateMode != "Manifest") { config.FolderUrl = manifestUrl; if (config.UpdateMode == "FullFolder") FullSync.FolderLink(config); else ClientSourceSync.FolderLink(config, "Art"); }
        else RemoteEngine.ReadManifest((transport ?? new DropboxHttp()).ReadManifest(manifestUrl, CancellationToken.None));
        string launcher = Path.Combine(game, "Contra_Launcher.exe"); Paths.PlainFile(launcher);
        byte[] patched = Payload("Contra_Launcher.exe");
        var current = Hashing.File(launcher, CancellationToken.None);
        var compatible = new[] { "012fea00b2019d8c6646baf9e9088e72eae45a1bb303d23c3e5d1caecf006f3d", "875856b96c6aae030e77ad1fbb6b9524b48b1ad556c23eb129fa5839c9aa41e6", OriginalHash, Hashing.Bytes(patched), "1df1f85d80726788f5a679bfd151a0cd7ac054220c9f650374bd8f462e86f6ff", "48a0065485371922097e4e84401abad3d407caaac5b0e57850b03bed0d5e318f", "e5b0932c75ab81c73e004ac3d4da38d4f74518c2582e05503d7af8a87f73f1d6", "1ede850cb31cfa8118151701703ea47855f0375f10b794c0c0f4a3217c576a49" };
        if (!compatible.Contains(current)) throw new IOException("This launcher version is not supported by this installer. No launcher files were replaced. Ask the developer for a compatible installer.");
        string area = Area(game), lockPath = Path.Combine(area, "update.lock"); Paths.PlainFile(lockPath);
        using (var held = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            string backupFolder = Path.Combine(area, "launcher-original"); Paths.PlainDirectory(backupFolder); Directory.CreateDirectory(backupFolder);
            string original = Path.Combine(backupFolder, "Contra_Launcher.exe"); Paths.PlainFile(original);
            if (!File.Exists(original))
            {
                if (current != OriginalHash) throw new IOException("The original backup of the previously modified launcher was not found.");
                File.Copy(launcher, original);
            }
            if (Hashing.File(original, CancellationToken.None) != OriginalHash) throw new IOException("The original launcher backup failed its integrity check.");
            config.ManifestUrl = manifestUrl;
            if (config.UpdateMode != "Manifest") config.ManifestUrl = "";
            var settings = System.Text.Encoding.UTF8.GetBytes(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(config));
            var files = new[] { "ContraDevSync.dll", "ContraDevSync.json", "Mono.Cecil.dll", "ContraDevSync.Apply.exe", "Contra_Launcher.exe" };
            var data = new[] { Payload("ContraDevSync.dll"), settings, Payload("Mono.Cecil.dll"), Payload("ContraDevSync.Apply.exe"), patched };
            var changed = new List<Tuple<string, string>>();
            string transaction = Path.Combine(area, "install-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(transaction);
            try
            {
                for (int i = 0; i < files.Length; i++)
                {
                    if (checkProcesses) Engine.EnsureStopped(true);
                    string destination = Path.Combine(game, files[i]), stage = Path.Combine(transaction, files[i] + ".new"), backup = Path.Combine(transaction, files[i] + ".previous");
                    Paths.PlainFile(destination); File.WriteAllBytes(stage, data[i]);
                    if (Hashing.File(stage, CancellationToken.None) != Hashing.Bytes(data[i])) throw new IOException("A written file failed its integrity check.");
                    if (i == files.Length - 1 && Hashing.File(launcher, CancellationToken.None) != current) throw new IOException("The launcher changed during installation. Please close other programs modifying it and retry.");
                    bool existed = File.Exists(destination);
                    if (existed) File.Replace(stage, destination, backup); else File.Move(stage, destination);
                    changed.Add(Tuple.Create(destination, existed ? backup : null));
                    if (afterFile != null) afterFile(i);
                }
            }
            catch
            {
                foreach (var item in Enumerable.Reverse(changed))
                {
                    string rejected = Path.Combine(transaction, Path.GetFileName(item.Item1) + ".rejected");
                    if (item.Item2 != null) File.Replace(item.Item2, item.Item1, rejected); else File.Move(item.Item1, rejected);
                }
                throw;
            }
        }
    }
    public static void Restore(string game, bool checkProcesses = true)
    {
        game = ValidateGameFolder(game);
        if (checkProcesses) Engine.EnsureStopped(true);
        string area = Area(game); string launcher = Path.Combine(game, "Contra_Launcher.exe"); Paths.PlainFile(launcher);
        if (Hashing.File(launcher, CancellationToken.None) != Hashing.Bytes(Payload("Contra_Launcher.exe"))) throw new IOException("The launcher in this folder has changed. Automatic restoration was cancelled.");
        string source = Path.Combine(area, "launcher-original", "Contra_Launcher.exe"); Paths.PlainDirectory(Path.GetDirectoryName(source)); Paths.PlainFile(source);
        if (!File.Exists(source) || Hashing.File(source, CancellationToken.None) != OriginalHash) throw new IOException("An intact original launcher backup could not be found.");
        string id = Guid.NewGuid().ToString("N"), temp = Path.Combine(area, id + ".restore");
        File.Copy(source, temp); File.Replace(temp, launcher, Path.Combine(area, id + ".patched-launcher.bak"));
    }
}
class InstallerForm : Form
{
    readonly TextBox folder, sourceFolder, merserFolder;
    readonly string sourceLink;
    readonly Button install, restore;
    public InstallerForm()
    {
        var settings = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Settings>(System.Text.Encoding.UTF8.GetString(Installation.Payload("ContraDevSync.json")));
        bool local = settings.UpdateMode == "LocalFolder";
        Text = "Contra X Launcher Setup"; ClientSize = new Size(620, local ? 442 : 290);
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen; Font = new Font("Segoe UI", 10F);
        BackColor = Color.FromArgb(24, 19, 11); ForeColor = Color.FromArgb(241, 214, 150);
        Controls.Add(new Label { Text = "CONTRA X", Font = new Font("Segoe UI", 23F, FontStyle.Bold), Location = new Point(22, 18), AutoSize = true });
        Controls.Add(new Label { Text = "Launcher Setup", Font = new Font("Segoe UI", 12F), Location = new Point(24, 66), AutoSize = true });
        Controls.Add(new Label { Text = "Game folder", Location = new Point(24, 112), AutoSize = true });
        folder = new TextBox { Name = "GameFolder", Location = new Point(24, 139), Size = new Size(468, 26), Text = Installation.FindGameFolder(AppDomain.CurrentDomain.BaseDirectory) };
        var browse = new Button { Text = "Browse...", Location = new Point(504, 136), Size = new Size(92, 32) };
        browse.Click += (s, e) => { using (var d = new FolderBrowserDialog { Description = "Choose the Zero Hour folder containing Contra_Launcher.exe", ShowNewFolderButton = false }) { if (Directory.Exists(folder.Text)) d.SelectedPath = folder.Text; if (d.ShowDialog(this) == DialogResult.OK) folder.Text = d.SelectedPath; } };
        Controls.Add(new Label { Text = "Select your Zero Hour installation.", Location = new Point(24, 178), AutoSize = true });
        sourceLink = settings.UpdateMode != "Manifest" ? settings.FolderUrl : settings.ManifestUrl;
        var buttons = new List<Button> { browse };
        if (local) {
            string detected = ""; try { detected = settings.ResolveSource(); } catch { }
            Controls.Add(new Label { Text = "Dev folder", Location = new Point(24, 211), AutoSize = true });
            sourceFolder = new TextBox { Name = "UpdateFolder", Location = new Point(24, 238), Size = new Size(468, 26), Text = detected };
            var sourceBrowse = new Button { Text = "Browse...", Location = new Point(504, 235), Size = new Size(92, 32) };
            sourceBrowse.Click += (s, e) => { using (var d = new FolderBrowserDialog { Description = "Choose the synced !010 folder containing Art, Data, Maps and Window", ShowNewFolderButton = false }) { if (Directory.Exists(sourceFolder.Text)) d.SelectedPath = sourceFolder.Text; if (d.ShowDialog(this) == DialogResult.OK) sourceFolder.Text = d.SelectedPath; } };
            Controls.AddRange(new Control[] { sourceFolder, sourceBrowse }); buttons.Add(sourceBrowse);
            Controls.Add(new Label { Text = "Select the synced !010 folder, or leave empty for Merser only.", Location = new Point(24, 275), AutoSize = true });
        }
        if (local) {
            string detected = ""; try { settings.Channel = "Merser"; detected = settings.ResolveSource(); } catch { }
            Controls.Add(new Label { Text = "Merser folder", Location = new Point(24, 305), AutoSize = true });
            merserFolder = new TextBox { Name = "MerserFolder", Location = new Point(24, 330), Size = new Size(468, 26), Text = detected };
            var merserBrowse = new Button { Text = "Browse...", Location = new Point(504, 327), Size = new Size(92, 32) };
            merserBrowse.Click += (s, e) => { using (var d = new FolderBrowserDialog { Description = "Choose the synced Merser folder", ShowNewFolderButton = false }) { if (Directory.Exists(merserFolder.Text)) d.SelectedPath = merserFolder.Text; if (d.ShowDialog(this) == DialogResult.OK) merserFolder.Text = d.SelectedPath; } };
            Controls.AddRange(new Control[] { merserFolder, merserBrowse }); buttons.Add(merserBrowse);
        }
        install = new Button { Text = "Install launcher", Location = new Point(424, local ? 384 : 228), Size = new Size(172, 38) };
        restore = new Button { Text = "Restore launcher", Location = new Point(24, local ? 384 : 228), Size = new Size(172, 38) };
        buttons.Add(install); buttons.Add(restore);
        foreach (var button in buttons) {
            button.FlatStyle = FlatStyle.Flat; button.BackColor = Color.FromArgb(47, 35, 14); button.ForeColor = ForeColor;
            button.FlatAppearance.BorderColor = Color.FromArgb(181, 134, 37); button.UseVisualStyleBackColor = false;
        }
        install.Click += (s, e) => Act(false); restore.Click += (s, e) => Act(true);
        Controls.AddRange(new Control[] { folder, browse, install, restore });
    }
    void Act(bool undo)
    {
        install.Enabled = restore.Enabled = false;
        try
        {
            if (undo) Installation.Restore(folder.Text); else Installation.Install(folder.Text, sourceFolder == null ? sourceLink : sourceFolder.Text, merserSource: merserFolder == null ? null : merserFolder.Text);
            MessageBox.Show(undo ? "Launcher restored." : "Installation complete. Open Contra Launcher to play.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally { install.Enabled = restore.Enabled = true; }
    }
    [STAThread] static void Main() { Thread.CurrentThread.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new InstallerForm()); }
}
