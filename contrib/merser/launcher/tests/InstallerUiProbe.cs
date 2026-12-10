using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
class InstallerUiProbe
{
    [STAThread] static int Main(string[] args) {
        try {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            var assembly = Assembly.LoadFile(Path.GetFullPath(args[0]));
            using (var form = (Form)Activator.CreateInstance(assembly.GetType("InstallerForm"), true)) {
                var handle = form.Handle; form.PerformLayout();
                foreach (Control control in form.Controls) { var childHandle = control.Handle; }
                var end = DateTime.UtcNow.AddMilliseconds(650); while (DateTime.UtcNow < end) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                if (form.Text != "Contra X Launcher Setup") throw new Exception("Incorrect installer title.");
                foreach (Control control in form.Controls) {
                    if (control.Right > form.ClientSize.Width || control.Bottom > form.ClientSize.Height) throw new Exception("Clipped installer control: " + control.Text);
                    if (!(control is TextBox) && control.Text.Any(c => c >= '\u0400' && c <= '\u04ff')) throw new Exception("Non-English UI: " + control.Text);
                    if (control.Visible && (control.Text.IndexOf("Dropbox", StringComparison.OrdinalIgnoreCase) >= 0 || control.Text.Contains("https://") || control.Text.IndexOf("tester", StringComparison.OrdinalIgnoreCase) >= 0)) throw new Exception("Player setup exposes implementation details.");
                }
                if (form.Controls.OfType<TextBox>().Count() != 3) throw new Exception("Setup should ask for game, Dev and Merser folders.");
                var folder = form.Controls.OfType<TextBox>().Single(c => c.Name == "GameFolder");
                if (!string.IsNullOrEmpty(folder.Text)) throw new Exception("Test installer unexpectedly prefills a personal game path.");
                if (!form.Controls.OfType<TextBox>().Any(c => c.Name == "UpdateFolder")) throw new Exception("Missing update folder picker.");
                using (var bitmap = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(args[1], System.Drawing.Imaging.ImageFormat.Png); }
                Console.WriteLine("PASS English installer renders with visible controls and no hardcoded personal game path");
            }
            return 0;
        } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
