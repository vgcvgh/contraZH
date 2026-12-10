using System;
using System.IO;
using System.Linq;
using System.Threading;
using ContraDevSync;
class ReleaseTool {
    static int Main(string[] args) {
        try {
            string root=Path.GetFullPath(args[0]);
            var tree=TreeSnapshot.Capture(root,_=>{},CancellationToken.None);
            var manifest=new MerserRelease{Version=args[1],FollowDev=File.Exists(Path.Combine(root,MerserBaseSync.PolicyPath)),Files=tree.Files.Select(f=>new ChannelFile{Path=f.Name,Size=f.Size,Hash=f.Hash}).ToList()};
            string p=Path.Combine(root,ChannelRelease.Manifest);Directory.CreateDirectory(Path.GetDirectoryName(p));
            string temp=p+".tmp-"+Guid.NewGuid().ToString("N");Json.Write(temp,manifest);
            var check=TreeSnapshot.Capture(root,_=>{},CancellationToken.None);if(check.Fingerprint!=tree.Fingerprint)throw new IOException("Files changed during release preparation.");
            if(File.Exists(p))File.Replace(temp,p,null);else File.Move(temp,p);
            ChannelRelease.Verify(root,"Merser",tree.Files,CancellationToken.None);
            Console.WriteLine("Merser "+args[1]+" | "+tree.Fingerprint.Substring(0,12).ToUpperInvariant()+" | "+tree.Files.Count+" files | "+tree.Bytes+" bytes");return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
