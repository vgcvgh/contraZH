extern alias setup;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using ContraDevSync;
class ChannelTests
{
    static string root, game, dev, merser; static int count;
    static void Check(bool value) { if (!value) throw new Exception("Assertion failed"); }
    static void Test(string name, Action action) { action(); Console.WriteLine("PASS " + (++count) + ": " + name); }
    static void Fails(Action action) { try { action(); } catch (IOException) { return; } throw new Exception("Expected failure"); }
    static string Hash(string p) { return Hashing.File(p, CancellationToken.None); }
    static void Put(string folder, string name, string data) { string p = Path.Combine(folder, name); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, data); }
    static void Publish() {
        var tree = TreeSnapshot.Capture(merser, _ => {}, CancellationToken.None);
        string p = Path.Combine(merser, ChannelRelease.Manifest); Directory.CreateDirectory(Path.GetDirectoryName(p)); if (File.Exists(p)) File.Delete(p);
        Json.Write(p, new MerserRelease { Version = "v40", Files = tree.Files.Select(f => new ChannelFile { Path = f.Name, Hash = f.Hash, Size = f.Size }).ToList() });
    }
    static Settings Config(string channel) { return new Settings { UpdateMode = "LocalFolder", Channel = channel, SourcePath = dev, MerserSourcePath = merser, QuietMilliseconds = 0, RequireDropboxRunning = false, MinimumFreeBytes = 0 }; }
    static FullOutcome Run(string channel, Action<int> after = null) { return LocalFolderSync.Run(game, Config(channel), _ => {}, CancellationToken.None, false, false, afterFile: after); }
    [STAThread] static int Main(string[] args) {
        try {
            root = Path.GetFullPath(args[0]); if (Directory.Exists(root)) throw new IOException("Use a fresh directory.");
            game = Path.Combine(root,"game"); dev = Path.Combine(root,"dev"); merser = Path.Combine(root,"merser"); Directory.CreateDirectory(game);
            foreach (var dir in new[] {dev,merser}) { foreach (var r in Paths.Roots) Put(dir,r+"\\test.dat", r+" baseline"); Put(dir,"generalszh.exe", dir==dev ? "dev engine" : "merser engine"); }
            Put(merser,@"Merser\SmartAttack.big","custom mod"); Put(merser,@"Merser\Data\Cursors\SCCForceAttackLocal29.ani","custom cursor"); Put(merser,"vcruntime140.dll","new runtime");
            Put(game,"vcruntime140.dll","old runtime"); Put(game,"personal.txt","untouched"); Publish();
            Test("Dev uses its own source and records the active channel", () => { Run("Dev"); Check(ChannelRelease.InstalledChannel(game)=="Dev"); Check(File.ReadAllText(Path.Combine(game,"generalszh.exe"))=="dev engine"); });
            string devArchive=Hash(Path.Combine(game,"!!!ContraX_Dev.big"));
            Test("Merser installs engine, mod, cursor and dependencies as one transaction", () => { Run("Merser"); ChannelRelease.AssertInstalled(game,"Merser"); Check(File.ReadAllText(Path.Combine(game,"generalszh.exe"))=="merser engine"); Check(File.ReadAllText(Path.Combine(game,"vcruntime140.dll"))=="new runtime"); });
            Test("Unchanged Merser skips rebuilding", () => Check(!Run("Merser").Summary.Changed));
            Test("Switching back restores Dev and original runtime; removes Merser-only files", () => { Run("Dev"); ChannelRelease.AssertInstalled(game,"Dev"); Check(Hash(Path.Combine(game,"!!!ContraX_Dev.big"))==devArchive); Check(File.ReadAllText(Path.Combine(game,"generalszh.exe"))=="dev engine"); Check(File.ReadAllText(Path.Combine(game,"vcruntime140.dll"))=="old runtime"); Check(!File.Exists(Path.Combine(game,@"Merser\SmartAttack.big"))); Check(File.ReadAllText(Path.Combine(game,"personal.txt"))=="untouched"); });
            Test("Interrupted channel switch rolls back files and committed channel", () => { Fails(()=>Run("Merser",i=>{if(i==1)throw new IOException("injected");})); Check(ChannelRelease.InstalledChannel(game)=="Dev"); Check(File.ReadAllText(Path.Combine(game,"generalszh.exe"))=="dev engine"); });
            Test("Incomplete Dropbox contents never replace the installed version", () => { Put(merser,@"Data\test.dat","pending release"); Fails(()=>Run("Merser")); Check(ChannelRelease.InstalledChannel(game)=="Dev"); Publish(); Run("Merser"); });
            Test("A manifest arriving before its payload is rejected", () => { string p=Path.Combine(merser,@"Merser\SmartAttack.big"); string old=File.ReadAllText(p); Put(merser,@"Merser\SmartAttack.big","next mod"); Publish(); File.WriteAllText(p,old); Fails(()=>Run("Merser")); File.WriteAllText(p,"next mod"); Run("Merser"); });
            Test("Unlisted notes do not block a sealed release or reach the game", () => { Put(merser,"tester-notes.txt","personal note"); Check(!Run("Merser").Summary.Changed); Check(!File.Exists(Path.Combine(game,"tester-notes.txt"))); File.Delete(Path.Combine(merser,"tester-notes.txt")); });
            Test("Missing files name the exact path and preserve the installed version", () => { string p=Path.Combine(merser,@"Data\test.dat"); string text=File.ReadAllText(p); File.Delete(p); try { Run("Merser"); throw new Exception("Expected rejection"); } catch(LocalUpdateException ex) { Check(ex.Message.Contains(@"Data\test.dat") && ex.Message.Contains("Missing release file")); } finally { File.WriteAllText(p,text); } ChannelRelease.AssertInstalled(game,"Merser"); });
            Test("Changed files identify the mismatch instead of claiming sync is active", () => { string p=Path.Combine(merser,@"Data\test.dat"); string text=File.ReadAllText(p); File.WriteAllText(p,"wrong data"); try { Run("Merser"); throw new Exception("Expected rejection"); } catch(LocalUpdateException ex) { Check(ex.Message.Contains(@"Data\test.dat") && ex.Message.Contains("differs from release")); } finally { File.WriteAllText(p,text); } });
            Test("Missing source can be changed back to Dev", () => { string temp=merser+"-offline"; Directory.Move(merser,temp); try { Fails(()=>Run("Merser")); Run("Dev"); } finally { Directory.Move(temp,merser); } });
            Test("A selected channel cannot launch another installed version", () => Fails(()=>ChannelRelease.AssertInstalled(game,"Merser")));
            Test("A Merser folder cannot be accidentally used as Dev", () => { var c=Config("Dev"); c.SourcePath=merser; Fails(()=>LocalFolderSync.Run(game,c,_=>{},CancellationToken.None,false,false)); });
            Test("Changed local retired files are retained, and the switch is blocked", () => { Run("Merser"); string path=Path.Combine(game,@"Merser\SmartAttack.big"); var data=File.ReadAllBytes(path); File.WriteAllText(path,"local edit"); Fails(()=>Run("Dev")); Check(File.ReadAllText(path)=="local edit" && ChannelRelease.InstalledChannel(game)=="Merser"); File.WriteAllBytes(path,data); Run("Dev"); });
            Test("Setup supports Merser-only testers and portable local paths", () => { string target=Path.Combine(root,"setup"); Directory.CreateDirectory(target); File.Copy(args[1],Path.Combine(target,"Contra_Launcher.exe")); Put(target,"generalszh.exe","base"); setup::Installation.Install(target,"",false,merserSource:merser); var c=Settings.Load(target); Check(c.Channel=="Merser" && c.MerserSourcePath==merser && c.SourcePath==""); });
            Test("New launch and argument hooks compile in the real CLR", () => { var asm=Assembly.LoadFrom(Path.GetFullPath(args[2])); var main=asm.GetType("Contra.MainForm"); foreach(string name in new[]{"LaunchBtn_Click","BuildGeneralsArguments"}) RuntimeHelpers.PrepareMethod(main.GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).MethodHandle); });
            Test("Channel selector disables native play immediately after switching", () => {
                string target=Path.Combine(root,"ui"); Directory.CreateDirectory(target); Config("Dev").Save(target);
                using(var f=new Form()) { var play=new Button{Name="LaunchBtn"};f.Controls.Add(play);var h=f.Handle;
                    var c=new LauncherUpdater(f,target,(p,t)=>{if(Settings.Load(target).Channel=="Merser")throw new LocalUpdateException("Source offline");return new FullOutcome{Summary=new SyncResult{Revision="123456789ABC"}};});
                    var initial=c.StartInitial(); Pump(()=>initial.IsCompleted); c.InitializationFinished(); Check(play.Enabled);
                    var panel=(UpdatePanel)f.Controls["ContraUpdatePanel"];panel.ChannelBox.SelectedItem="Merser";Check(!play.Enabled&&!Bootstrap.LaunchReady);Pump(()=>panel.StageLabel.Text=="Update failed");Check(!play.Enabled&&panel.ChannelBox.Enabled);panel.ChannelBox.SelectedItem="Dev";Pump(()=>panel.StageLabel.Text=="Ready to play");Check(play.Enabled);
                }
            });
            string package1 = "genonline_zerohour@2026.12.1.gpk";
            string package2 = "genonline_zerohour@2026.12.2.gpk";
            string package10 = "genonline_zerohour@2026.12.10.gpk";
            string archive = Path.Combine(game, "!!!ContraX_Dev.big");
            string packages = Path.Combine(root, "packages");
            Directory.CreateDirectory(packages);
            File.Copy(archive, Path.Combine(packages, package1));
            Action<string,string> publishPackage = (dir, name) => File.Copy(Path.Combine(packages, package1), Path.Combine(dir, name), true);
            Test("A sealed Merser installation works with only its own online package", () => {
                publishPackage(merser, package1); Publish();
                var config = Config("Merser"); config.SourcePath = Path.Combine(root, "absent-dev");
                LocalFolderSync.Run(game, config, _ => {}, CancellationToken.None, false, false);
                Check(Hash(Path.Combine(game, package1)) == Hash(Path.Combine(packages, package1)));
            });
            Test("Merser follows the numerically latest Dev package without importing other Dev files", () => {
                publishPackage(dev, package2); publishPackage(dev, package10);
                Put(dev, "unrelated.dat", "belongs to Dev"); Put(game, "my_package.gpk", "personal");
                Run("Merser"); Check(!File.Exists(Path.Combine(game, package1)) && !File.Exists(Path.Combine(game, package2)));
                Check(File.Exists(Path.Combine(game, package10)) && !File.Exists(Path.Combine(game, "unrelated.dat")));
                Check(!Run("Merser").Summary.Changed);
            });
            Test("Dev installs the same package and retires a manually copied older version", () => {
                Run("Dev"); publishPackage(game, package1); Run("Dev");
                Check(!File.Exists(Path.Combine(game, package1)) && !File.Exists(Path.Combine(game, package2)));
                Check(File.Exists(Path.Combine(game, package10)) && File.Exists(Path.Combine(game, "my_package.gpk")));
                Check(!Run("Dev").Summary.Changed);
            });
            Test("An incomplete new package keeps the working version, and a missing installed package is repaired", () => {
                string broken = Path.Combine(dev, "genonline_zerohour@2026.12.11.gpk");
                File.WriteAllText(broken, "partial"); Fails(() => Run("Dev"));
                Check(File.Exists(Path.Combine(game, package10))); File.Delete(broken);
                File.Delete(Path.Combine(game, package10)); Fails(() => ChannelRelease.AssertInstalled(game, "Dev"));
                Run("Dev"); ChannelRelease.AssertInstalled(game, "Dev");
            });
            Test("Merser-only users can replace the baseline with a newer version in the shared Merser folder", () => {
                File.Delete(Path.Combine(merser, package1)); publishPackage(merser, package10);
                var config = Config("Merser"); config.SourcePath = Path.Combine(root, "absent-dev");
                LocalFolderSync.Run(game, config, _ => {}, CancellationToken.None, false, false);
                ChannelRelease.AssertInstalled(game, "Merser");
                Check(File.Exists(Path.Combine(game, package10)));
                Check(!File.Exists(Path.Combine(game, "unrelated.dat")));
            });
            Console.WriteLine("PASS TOTAL: "+count);return 0;
        } catch(Exception ex) { Console.Error.WriteLine(ex);return 1; }
    }
    static void Pump(Func<bool> ready) { var end=DateTime.UtcNow.AddSeconds(10);while(!ready()){Application.DoEvents();Thread.Sleep(10);if(DateTime.UtcNow>end)throw new Exception("UI timed out");}Application.DoEvents(); }
}
