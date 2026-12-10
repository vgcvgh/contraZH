using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using ContraDevSync;
class LocalVisualCheck
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int n);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int n, int v);
    static void Resources(Form f, string language) {
        var culture = CultureInfo.GetCultureInfo(language); var r = new ComponentResourceManager(f.GetType()); r.ApplyResources(f, "$this", culture);
        Action<Control> apply = null; apply = c => { if (!string.IsNullOrEmpty(c.Name)) r.ApplyResources(c, c.Name, culture); foreach (Control child in c.Controls) apply(child); };
        foreach (Control c in f.Controls) apply(c); f.PerformLayout(); Application.DoEvents();
    }
    [STAThread] static int Main(string[] args) {
        try {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            var type = Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LauncherVisual.dll")).GetType("Contra.MainForm");
            using (var reference = (Form)Activator.CreateInstance(type))
            using (var form = (Form)Activator.CreateInstance(type)) {
                var h = form.Handle; var h2 = reference.Handle; var panel = new UpdatePanel(); panel.AttachTo(form);
                foreach (var language in new[] { "ru-RU", "en-US", "de-DE", "ru-RU" }) {
                    Resources(reference, language); Resources(form, language);
                    if (form.BackgroundImageLayout != ImageLayout.None || panel.Bottom > form.ClientSize.Height) throw new Exception("Clipped panel or shifted artwork.");
                    foreach (Control c in reference.Controls) {
                        if (c.Name == "versionLabel" || c.Name == "MOTD") continue;
                        var actual = form.Controls[c.Name]; if (actual != null && actual.Bounds != c.Bounds) throw new Exception("Moved control: " + c.Name);
                    }
                    Console.WriteLine("PASS artwork and controls: " + language);
                }
                Resources(form, "en-US"); panel.SetBuild(args[1]); panel.ChannelBox.SelectedItem = "Merser";
                panel.SetState("Ready to play", "Merser is ready.", "Compare the version number with other players before a match.", true); panel.ActionButton.Text = "Check updates";
                // Show only an inert fixture, offscreen and without activating or taking focus.
                form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000);
                SetWindowLong(form.Handle, -20, GetWindowLong(form.Handle, -20) | 0x08000000); form.Show(); Application.DoEvents();
                Action<Control> handles = null; handles = c => { var ch = c.Handle; foreach(Control child in c.Controls) handles(child); }; handles(form);
                foreach (Control c in form.Controls) { var childHandle = c.Handle; }
                using (var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height)) { form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(args[0], System.Drawing.Imaging.ImageFormat.Png); }
            }
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
