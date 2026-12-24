using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class Collector {
    const string Api="advapi32.dll";
    static Guid provider=new Guid("edd08927-9cc4-4e65-b970-c2560fb5c289");
    [StructLayout(LayoutKind.Explicit,Size=448)]
    struct Log {
        [FieldOffset(8)] public IntPtr Name;
        [FieldOffset(28)] public uint Mode;
        [FieldOffset(424)] public IntPtr Callback;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Filter { public ulong Address; public uint Size,Type; }
    [StructLayout(LayoutKind.Sequential)]
    struct Parameters {
        public uint Version,Property,Flags;
        public Guid Source;
        public IntPtr Descriptor;
        public uint Count;
    }
    delegate void Callback(IntPtr record);
    static readonly Callback callback=Receive;
    [DllImport(Api,CharSet=CharSet.Unicode)] static extern uint StartTraceW(out ulong handle,string name,IntPtr properties);
    [DllImport(Api,CharSet=CharSet.Unicode)] static extern uint ControlTraceW(ulong handle,string name,IntPtr properties,uint code);
    [DllImport(Api)] static extern uint EnableTraceEx2(ulong handle,ref Guid id,uint control,byte level,ulong any,ulong all,uint timeout,ref Parameters options);
    [DllImport(Api,SetLastError=true)] static extern ulong OpenTraceW(ref Log log);
    [DllImport(Api)] static extern uint ProcessTrace(ulong[] handles,uint count,IntPtr start,IntPtr end);
    [DllImport(Api)] static extern uint CloseTrace(ulong handle);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern uint QueryDosDevice(string drive,StringBuilder result,int capacity);
    static int pid;
    static bool opensOnly;
    static StreamWriter output;
    static readonly Dictionary<string,int> files=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<long,int> opened=new Dictionary<long,int>();
    static readonly ManualResetEvent done=new ManualResetEvent(false);

    static void Receive(IntPtr r) {
        try {
            if(Marshal.ReadInt32(r,12)!=pid || (Guid)Marshal.PtrToStructure(IntPtr.Add(r,24),typeof(Guid))!=provider) return;
            int id=Marshal.ReadInt16(r,40);
            if(id!=12 && (opensOnly || (id!=14 && id!=15))) return;
            int index=Decode(id,Marshal.ReadByte(r,42),(Marshal.ReadInt16(r,4)&32)!=0?4:8,
                Marshal.ReadIntPtr(r,96),(ushort)Marshal.ReadInt16(r,86),files,opened);
            if(opensOnly) opened.Clear();
            if(index>=0) output.WriteLine(id+" "+index+" "+Marshal.ReadInt64(r,16));
        } catch { done.Set(); }
    }

    // Microsoft-Windows-Kernel-File v0/v1. A read contains an object, not a path.
    internal static int Decode(int id,int version,int width,IntPtr data,int length,
        Dictionary<string,int> paths,Dictionary<long,int> objects) {
        if(version>1 || data==IntPtr.Zero) return -1;
        int offset=(version==1?1:2)*width+(id==15?8:0);
        if(length<offset+width) return -1;
        long key=width==8?Marshal.ReadInt64(data,offset):Marshal.ReadInt32(data,offset);
        int index;
        if(key==0) return -1;
        if(id==15) return objects.TryGetValue(key,out index)?index:-1;
        objects.Remove(key);
        if(id!=12) return -1;
        int start=offset+width+(version==1?16:12);
        if(length<=start) return -1;
        var path=Marshal.PtrToStringUni(IntPtr.Add(data,start),(length-start)/2).TrimEnd('\0');
        if(!paths.TryGetValue(path,out index)) return -1;
        objects[key]=index;
        return index;
    }

    static void Check(uint error) {
        if(error!=0) throw new System.ComponentModel.Win32Exception((int)error);
    }
    static void Trace(Process game) {
        string name="POE2FilterAudioImage-"+Process.GetCurrentProcess().Id;
        IntPtr props=Marshal.AllocHGlobal(1144), logger=Marshal.StringToHGlobalUni(name);
        IntPtr target=Marshal.AllocHGlobal(4), descriptor=Marshal.AllocHGlobal(16);
        ulong handle=0,consumer=ulong.MaxValue;
        bool started=false;
        Thread worker=null;
        try {
            Marshal.Copy(new byte[1144],0,props,1144);
            Marshal.WriteInt32(props,0,1144);
            Marshal.WriteInt32(props,40,1);
            Marshal.WriteInt32(props,44,0x20000);
            Marshal.WriteInt32(props,48,64);
            Marshal.WriteInt32(props,64,0x100);
            Marshal.WriteInt32(props,68,1);
            Marshal.WriteInt32(props,116,120);
            Check(StartTraceW(out handle,name,props));
            started=true;
            Marshal.WriteInt32(target,pid);
            Marshal.StructureToPtr(new Filter{Address=(ulong)target.ToInt64(),Size=4,Type=0x80000004},descriptor,false);
            var options=new Parameters{Version=2,Descriptor=descriptor,Count=1};
            Check(EnableTraceEx2(handle,ref provider,1,5,opensOnly?0x80UL:0x1a0UL,0,5000,ref options));
            var log=new Log{Name=logger,Mode=0x10000100,Callback=Marshal.GetFunctionPointerForDelegate(callback)};
            consumer=OpenTraceW(ref log);
            if(consumer==ulong.MaxValue) Check((uint)Marshal.GetLastWin32Error());
            output.WriteLine("READY");
            worker=new Thread(delegate() {
                ProcessTrace(new[]{consumer},1,IntPtr.Zero,IntPtr.Zero);
                done.Set();
            }){IsBackground=true};
            worker.Start();
            while(!done.WaitOne(opensOnly?50:500) && !game.HasExited) {
                if(opensOnly) ControlTraceW(handle,null,props,3);
            }
        } finally {
            if(started) ControlTraceW(handle,null,props,1);
            if(consumer!=ulong.MaxValue) CloseTrace(consumer);
            if(worker!=null && !worker.Join(5000)) Environment.Exit(6);
            Marshal.FreeHGlobal(target);
            Marshal.FreeHGlobal(descriptor);
            Marshal.FreeHGlobal(logger);
            Marshal.FreeHGlobal(props);
        }
    }

    static int Main(string[] args) {
        Guid token;
        if(args.Length!=1 || !Guid.TryParseExact(args[0],"N",out token)) return 1;
        try {
            using(var pipe=new NamedPipeClientStream(".","POE2Read-"+token.ToString("N"),PipeDirection.InOut,
                PipeOptions.Asynchronous,System.Security.Principal.TokenImpersonationLevel.Identification)) {
                pipe.Connect(5000);
                output=new StreamWriter(pipe,new UTF8Encoding(false)){AutoFlush=true};
                var input=new BinaryReader(pipe);
                while(true) {
                    done.Reset();
                    files.Clear();
                    opened.Clear();
                    // Negative PID selects OPEN-only delivery. Positive PID includes diagnostic reads.
                    int target=input.ReadInt32();
                    opensOnly=target<0;
                    pid=Math.Abs(target);
                    int count=input.ReadInt32();
                    if(count<1 || count>4096) return 2;
                    for(int i=0;i<count;i++) {
                        int size=input.ReadInt32();
                        if(size<4 || size>32768) return 2;
                        string path=Encoding.UTF8.GetString(input.ReadBytes(size));
                        if(path.Length<4 || path[1]!=':' || path[2]!='\\') return 2;
                        var drive=new StringBuilder(1024);
                        if(QueryDosDevice(path.Substring(0,2),drive,1024)!=0)
                            files[drive.ToString()+path.Substring(2)]=i;
                    }
                    if(files.Count==0) return 2;
                    output.WriteLine("BEGIN");
                    // A zero byte stops only this trace. EOF ends the helper.
                    bool idle=false;
                    var reader=new Thread(delegate() {
                        try { idle=input.ReadByte()==0; }
                        catch(IOException) {} catch(ObjectDisposedException) {}
                        finally {done.Set();}
                    }){IsBackground=true};
                    reader.Start();
                    try {
                        using(var game=Process.GetProcessById(pid)) {
                            if(!System.Text.RegularExpressions.Regex.IsMatch(game.ProcessName,
                                @"^PathOfExile(2Steam|2|Steam|_x64Steam|_x64|Epic|EGS)?$",System.Text.RegularExpressions.RegexOptions.IgnoreCase)) {
                                output.WriteLine("ERROR Invalid PoE 2 process");
                                return 3;
                            }
                            Trace(game);
                        }
                    } catch(System.ComponentModel.Win32Exception e) {
                        output.WriteLine((e.NativeErrorCode==5 || e.NativeErrorCode==1314)?"DENIED":"ERROR "+e.Message);
                        return 4;
                    } catch(Exception e) { output.WriteLine("ERROR "+e.Message); return 4; }
                    if(!opensOnly) return 0;
                    reader.Join();
                    if(!idle) return 0;
                }
            }
        } catch {return 5;}
    }
}
