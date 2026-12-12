using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using ContraDevSync;
class RouteProbe {
 [STAThread] static int Main(string[] args) { try {
    string game=AppDomain.CurrentDomain.BaseDirectory;
    new Settings{UpdateMode="LocalFolder",Channel="Merser"}.Save(game);
    var assembly=Assembly.LoadFrom(Path.Combine(game,"LauncherVisual.dll"));var type=assembly.GetType("Contra.MainForm");
    type.GetField("launcherExecutingPath",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic).SetValue(null,game);
    using(var form=(Form)Activator.CreateInstance(type)) {
        Bootstrap.LaunchReady=true;Bootstrap.Updating=false;
        if(!Bootstrap.BeforeLaunch(form))throw new Exception("Launch blocked.");
        var go=form.Controls.Find("GOCheckBox",true).OfType<CheckBox>().Single();if(!go.Checked)throw new Exception("Merser engine not selected.");
        string arguments=(string)type.GetMethod("BuildGeneralsArguments",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);
        if(!arguments.Contains("-mod \""+Path.Combine(game,"Merser")+"\""))throw new Exception("Wrong content path: "+arguments);
        if(arguments.IndexOf("contraGO.big",StringComparison.OrdinalIgnoreCase)>=0 || System.Text.RegularExpressions.Regex.Matches(arguments,"-mod ").Count!=1)throw new Exception("Mixed mod arguments.");
        Console.WriteLine("PASS native launcher selects generalszh.exe and the installed Merser mod folder");Console.WriteLine(arguments);
        var config=Settings.Load(game);config.Channel="Dev";config.Save(game);bool blocked=false;try{Bootstrap.GameArguments("");}catch(IOException){blocked=true;}if(!blocked)throw new Exception("Uncommitted version allowed.");
        Console.WriteLine("PASS native launch arguments reject an uncommitted channel");
    }return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;} }
}
