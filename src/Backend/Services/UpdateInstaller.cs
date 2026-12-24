using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Linq;

namespace POE2FilterAudioImage {
    internal static class UpdateInstaller {
        internal const string Prefix=".poe-update-";
        internal static string Root {get{return AppDomain.CurrentDomain.BaseDirectory;}}
        static string LocalExe {get{return typeof(UpdateInstaller).Assembly.Location;}}
        internal static string Stage() {
            string folder=Path.Combine(Root,Prefix+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }
        internal static void CheckAccess(string root) {
            foreach(var name in Updates.Files){
                var path=Path.Combine(root,name);
                if(!File.Exists(path))continue;
                if((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.ReadOnly))!=0)
                    throw new IOException(L.Text("Cannot replace ","Não foi possível substituir ")+name);
            }
        }
        internal static void Prepare(string folder) {
            CheckAccess(Root);
            File.Copy(LocalExe,Path.Combine(folder,"Apply.exe"));
        }
        internal static void Start(string folder) {
            string args="--apply-update "+Process.GetCurrentProcess().Id+" "+Path.GetFileName(LocalExe);
            using(Process.Start(new ProcessStartInfo(Path.Combine(folder,"Apply.exe"),args) {
                UseShellExecute=false,WorkingDirectory=folder
            })) {}
        }
        static void PlainDirectory(string path) {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Unexpected link.");
        }
        // Never extract arbitrary names or remove a user's directory tree.
        internal static void Clean(string dir) {
            try {
                PlainDirectory(dir);
                foreach(var sub in new[]{"new","backup"}) {
                    string path=Path.Combine(dir,sub);
                    if(!Directory.Exists(path))continue;
                    PlainDirectory(path);
                    foreach(var name in Updates.Files) File.Delete(Path.Combine(path,name));
                    Directory.Delete(path);
                }
                foreach(var name in new[]{"update.zip","update.sig","update.json","Apply.exe"}) File.Delete(Path.Combine(dir,name));
                Directory.Delete(dir);
            } catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static void CleanupAfterRestart(string id) {
            Guid guid;
            if(!Guid.TryParseExact(id,"N",out guid))return;
            string dir=Path.Combine(Root,Prefix+id);
            // The helper exits after the replacement window has rendered.
            System.Threading.Tasks.Task.Run(delegate {
                for(int i=0;i<60;i++){
                    Thread.Sleep(1000);
                    if(!File.Exists(Path.Combine(dir,"complete")))continue;
                    try { PlainDirectory(dir);File.Delete(Path.Combine(dir,"complete"));Clean(dir); }catch(IOException){}catch(UnauthorizedAccessException){}
                    break;
                }
            });
        }
        internal static void Replace(string root,string folder,Action start) {
            var installed=new List<string>();
            string backup=Directory.CreateDirectory(Path.Combine(folder,"backup")).FullName;
            PlainDirectory(backup);CheckAccess(root);
            try {
                foreach(string file in Updates.Files) {
                    var path=Path.Combine(root,file);
                    var next=Path.Combine(folder,"new",file);
                    if(File.Exists(path)) File.Replace(next,path,Path.Combine(backup,file));
                    else File.Move(next,path);
                    installed.Add(file);
                }
                start();
            } catch(Exception failure) {
                var errors=new List<Exception>{failure};
                installed.Reverse();
                foreach(string file in installed)try {
                    var path=Path.Combine(root,file);var old=Path.Combine(backup,file);
                    if(File.Exists(old))File.Replace(old,path,null);
                    else File.Delete(path);
                }catch(Exception e){errors.Add(e);}
                if(errors.Count>1)throw new AggregateException("Recovery files: "+backup,errors);
                throw;
            }
        }
        internal static void Apply(string[] args) {
            var dir=new DirectoryInfo(Root);
            Guid id;
            if(args.Length!=3 || !dir.Name.StartsWith(Prefix,StringComparison.Ordinal) ||
               !Guid.TryParseExact(dir.Name.Substring(Prefix.Length),"N",out id) ||
               (args[2]!=Updates.Files[0] && args[2]!=Updates.Files[1]))throw new InvalidDataException();
            PlainDirectory(dir.FullName);
            string root=dir.Parent.FullName;
            string exe=Path.Combine(root,args[2]);
            int pid=int.Parse(args[1]);
            Process parent=null;
            try {parent=Process.GetProcessById(pid);}catch(ArgumentException){}
            if(parent!=null)using(parent){
                if(!parent.WaitForExit(30000))throw new TimeoutException("Application still running.");
            }
            using(var gate=SingleInstance.Acquire()) {
                if(gate==null)throw new IOException("Application already running.");
                using(var old=File.OpenRead(exe))
                using(var helper=File.OpenRead(LocalExe))
                    if(Updates.Hash(old)!=Updates.Hash(helper))throw new InvalidDataException("Application changed.");
                string fresh=Path.Combine(Root,"new");
                if(Directory.Exists(fresh) || Directory.Exists(Path.Combine(Root,"backup")))throw new IOException("Invalid staging directory.");
                Directory.CreateDirectory(fresh);
                Updates.Verify(Root,Updates.Current,fresh);
                string key=id.ToString("N");
                Replace(root,Root,delegate {
                    using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,SingleInstance.Name+".ready."+key)){
                        gate.Dispose();
                        using(var child=Process.Start(new ProcessStartInfo(exe,"--updated "+key) {UseShellExecute=false,WorkingDirectory=root})){
                            for(int i=0;i<300;i++){
                                if(ready.WaitOne(100))return;
                                if(child.HasExited)throw new IOException("Updated app exited during startup.");
                            }
                            if(!child.HasExited){child.CloseMainWindow();child.WaitForExit(5000);}
                            throw new TimeoutException("Updated app did not start.");
                        }
                    }
                });
                File.WriteAllText(Path.Combine(Root,"complete"),"ok");
            }
        }
    }
}
