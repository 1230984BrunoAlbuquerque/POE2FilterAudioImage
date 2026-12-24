using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace POE2FilterAudioImage {
    internal sealed class FileProbe : IDisposable {
        internal readonly string[] Files;
        internal readonly ConcurrentQueue<string> Log=new ConcurrentQueue<string>();
        internal volatile bool Ended;
        internal int Reads,Opens,Access,Dropped;
        FileSystemWatcher watcher;
        NamedPipeServerStream pipe;
        volatile bool cancelled;
        [System.Runtime.InteropServices.DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe,out uint id);
        internal event Action<string,long> Opened;
        internal event Action Ready;
        internal string Failure;
        internal bool Denied, Elevated;
        internal FileProbe(string[] files) {
            if(files.Length<1 || files.Length>4096) throw new InvalidDataException("ETW: 1–4096 files");
            Files=files;
        }
        internal FileProbe(string filter) {
            if(!File.Exists(filter)) throw new IOException(L.Text("Select a filter first.","Selecione um filtro primeiro."));
            var root=Path.GetDirectoryName(Path.GetFullPath(filter)).TrimEnd('\\')+"\\";
            if(root.StartsWith(@"\\") || new DriveInfo(Path.GetPathRoot(root)).DriveType!=DriveType.Fixed)
                throw new IOException(L.Text("Choose a local filter.","Escolha um filtro local."));
            Files=Filters.Read(filter).Select(r=>r.Sound)
                .Where(s=>!Path.IsPathRooted(s) && !s.Contains(":") &&
                    new[]{".wav",".mp3"}.Contains(Path.GetExtension(s),StringComparer.OrdinalIgnoreCase))
                .Select(s=>Path.GetFullPath(Path.Combine(root,s)))
                .Where(s=>s.StartsWith(root,StringComparison.OrdinalIgnoreCase) && File.Exists(s))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(Files.Length==0 || Files.Length>4096)
                throw new IOException(L.Text("Expected 1–4096 local WAV/MP3 files.","São necessários de 1 a 4096 arquivos WAV/MP3 locais."));
            watcher=new FileSystemWatcher(root){NotifyFilter=NotifyFilters.LastAccess,IncludeSubdirectories=true};
            var names=new System.Collections.Generic.HashSet<string>(Files,StringComparer.OrdinalIgnoreCase);
            watcher.Changed+=(s,e)=>{
                if(!names.Contains(e.FullPath)) return;
                System.Threading.Interlocked.Increment(ref Access);
                Add(DateTime.Now,"LastAccess ? "+e.FullPath.Substring(root.Length));
            };
            watcher.Error+=(s,e)=>Add(DateTime.Now,e.GetException().Message);
        }
        internal void Watch() { watcher.EnableRaisingEvents=true; }
        internal void Add(DateTime time,string message) {
            if(Log.Count<256) Log.Enqueue(time.ToString("HH:mm:ss.fff")+"  "+message);
            else System.Threading.Interlocked.Increment(ref Dropped);
        }
        readonly BlockingCollection<Tuple<FileProbe,int>> commands=new BlockingCollection<Tuple<FileProbe,int>>();
        readonly ConcurrentQueue<FileProbe> pending=new ConcurrentQueue<FileProbe>();
        internal void Configure(FileProbe target,int pid) {
            try { commands.Add(Tuple.Create(target,pid)); }
            catch(InvalidOperationException) { if(!Ended) throw; }
        }
        void SendCommands() {
            try {
                var writer=new BinaryWriter(pipe);
                foreach(var command in commands.GetConsumingEnumerable()) {
                    if(command.Item1==null) { writer.Write((byte)0); writer.Flush(); continue; }
                    pending.Enqueue(command.Item1);
                    writer.Write(watcher==null?-command.Item2:command.Item2);
                    writer.Write(command.Item1.Files.Length);
                    foreach(var path in command.Item1.Files) {
                        var bytes=Encoding.UTF8.GetBytes(path);
                        writer.Write(bytes.Length);
                        writer.Write(bytes);
                    }
                    writer.Flush();
                }
            } catch(Exception) { pipe.Dispose(); }
        }
        internal void Start(int pid,bool admin) {
            Configure(this,pid);
            Elevated=admin;
            string token=Guid.NewGuid().ToString("N");
            pipe=new NamedPipeServerStream("POE2Read-"+token,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous);
            Task.Run(()=>Run(token,pid,admin));
        }
        async Task Run(string token,int pid,bool admin) {
            string directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "POE2FilterAudioImage","Collector-"+Guid.NewGuid().ToString("N"));
            string exe=Path.Combine(directory,"POE2FileMonitor.exe");
            Process child=null;
            bool created=false;
            try {
                Directory.CreateDirectory(directory);
                if((File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0) throw new IOException("Invalid collector directory");
                using(var resource=typeof(FileProbe).Assembly.GetManifestResourceStream("FileReadMonitor.exe")) {
                    using(var file=new FileStream(exe,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        created=true;
                        resource.CopyTo(file);
                    }
                    using(var locked=File.Open(exe,FileMode.Open,FileAccess.Read,FileShare.Read))
                    using(var hash=System.Security.Cryptography.SHA256.Create()) {
                        resource.Position=0;
                        if(!hash.ComputeHash(locked).SequenceEqual(hash.ComputeHash(resource))) throw new IOException("Invalid collector");
                        if(cancelled) return;
                        child=Process.Start(new ProcessStartInfo(exe,token){UseShellExecute=true,
                            Verb=admin?"runas":"open",WorkingDirectory=Environment.SystemDirectory});
                    }
                }
                var connection=pipe.BeginWaitForConnection(null,null);
                for(int i=0;!connection.AsyncWaitHandle.WaitOne(100);i++)
                    if(cancelled || child.HasExited || i>=300) throw new IOException("timeout");
                pipe.EndWaitForConnection(connection);
                uint client;
                if(!GetNamedPipeClientProcessId(pipe.SafePipeHandle,out client) || client!=child.Id || child.HasExited)
                    throw new IOException("Unexpected collector process");
                var sender=new System.Threading.Thread(SendCommands){IsBackground=true};
                sender.Start();
                FileProbe active=null;
                var input=new StreamReader(pipe);
                string line;
                while((line=await input.ReadLineAsync())!=null) {
                    if(line=="BEGIN") {
                        if(!pending.TryDequeue(out active)) throw new InvalidDataException();
                        continue;
                    }
                    if(line=="DENIED") {
                        Denied=true;
                        Failure=L.Text("Access denied","Acesso negado");
                        Add(DateTime.Now,"ETW "+Failure);
                        continue;
                    }
                    if(line=="READY" && active!=null && active.Ready!=null) active.Ready();
                    if(line.StartsWith("ERROR ")) Failure=line.Substring(6);
                    var fields=line.Split(' ');
                    if(fields.Length!=3 || (fields[0]!="12" && fields[0]!="15")) {
                        Add(DateTime.Now,"ETW "+line);
                        continue;
                    }
                    int index=int.Parse(fields[1]);
                    bool read=fields[0]=="15";
                    if(index<0 || active==null || index>=active.Files.Length) throw new InvalidDataException();
                    if(read) Reads++; else Opens++;
                    if(watcher==null) {
                        if(!read && active.Opened!=null) active.Opened(active.Files[index],long.Parse(fields[2])/TimeSpan.TicksPerMillisecond);
                        continue;
                    }
                    Add(DateTime.FromFileTime(long.Parse(fields[2])),(read?"READ ":"OPEN ")+Files[index]);
                }
            } catch(Exception e) { if(!cancelled) {
                    var error=e as System.ComponentModel.Win32Exception;
                    Failure=error!=null && error.NativeErrorCode==1223 ? L.Text("Permission declined","Permissão recusada") : e.Message;
                    Add(DateTime.Now,"ETW "+Failure);
                } }
            finally {
                Ended=true;
                commands.CompleteAdding();
                pipe.Dispose();
                if(child!=null) {
                    try { child.WaitForExit(5000); } catch(InvalidOperationException) {}
                    child.Dispose();
                }
                if(created) try { File.Delete(exe); Directory.Delete(directory); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
        }
        public void Dispose() {
            cancelled=true;
            if(watcher!=null) watcher.Dispose();
            if(pipe!=null) pipe.Dispose();
        }
    }
}
