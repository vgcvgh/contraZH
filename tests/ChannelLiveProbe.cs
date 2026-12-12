using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using ContraDevSync;
class ChannelLiveProbe {
 static int Main(string[] args) { try {
    string root=Path.GetFullPath(args[0]);if(Directory.Exists(root))throw new IOException("Choose a fresh probe directory.");Directory.CreateDirectory(root);
    var config=new Settings{UpdateMode="LocalFolder",SourcePath=Path.GetFullPath(args[1]),MerserSourcePath=Path.GetFullPath(args[2]),RequireDropboxRunning=false};
    string a=Path.Combine(root,"client-a"),b=Path.Combine(root,"client-b"); var timer=Stopwatch.StartNew();
    Func<string,string,FullOutcome> run=(game,channel)=>{config.Channel=channel;var start=timer.Elapsed.TotalSeconds;var result=LocalFolderSync.Run(game,config,_=>{},CancellationToken.None,false,false);Console.WriteLine(channel+" "+new DirectoryInfo(game).Name+" "+result.Summary.Revision+" changed="+result.Summary.Changed+" seconds="+(timer.Elapsed.TotalSeconds-start).ToString("F2"));ChannelRelease.AssertInstalled(game,channel);return result;};
    var dev=run(a,"Dev");var state=Json.Read<FullState>(Path.Combine(a,@".ContraDevSync\full-state.json"));var merser=run(a,"Merser");var second=run(b,"Merser");
    if(merser.Summary.Revision!=second.Summary.Revision)throw new Exception("Different client builds.");
    if(Hashing.File(Path.Combine(a,"generalszh.exe"),CancellationToken.None)!=Hashing.File(Path.Combine(b,"generalszh.exe"),CancellationToken.None))throw new Exception("Different engines.");
    var warmStart=timer.Elapsed.TotalSeconds; if(run(b,"Merser").Summary.Changed)throw new Exception("Unexpected rebuild.");double warm=timer.Elapsed.TotalSeconds-warmStart;
    var back=run(a,"Dev");if(dev.Summary.Revision!=back.Summary.Revision||!FullSync.VerifyState(a,state,CancellationToken.None)||File.Exists(Path.Combine(a,@"Merser\SmartAttack.big")))throw new Exception("Dev was not restored.");
    run(a,"Merser");
    var resultInfo=new{Dev=dev.Summary.Revision,Merser=merser.Summary.Revision,Files=merser.Summary.FileCount,Bytes=merser.Summary.Bytes,TwoClientsIdentical=true,DevRestored=true,UnchangedRebuilt=false,UnchangedSeconds=warm,TotalSeconds=timer.Elapsed.TotalSeconds};
    Json.Write(Path.Combine(root,"RESULT.json"),resultInfo);Console.WriteLine(File.ReadAllText(Path.Combine(root,"RESULT.json")));return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;} }
}
