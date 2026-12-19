using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace POE2FilterAudioImage {
    [ComImport,Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IActivation {
        void GetActivateResult(out int result,[MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComVisible(true),Guid("41D949AB-9862-444A-80F6-C261334DA5EB"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ICompletion {
        [PreserveSig] int ActivateCompleted(IActivation operation);
    }

    [ComVisible(true),Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAgileObject {}

    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public class Completion : ICompletion, IAgileObject {
        public readonly ManualResetEvent Ready=new ManualResetEvent(false);
        public object Instance;
        public int Result;
        public int ActivateCompleted(IActivation operation) {
            try { operation.GetActivateResult(out Result,out Instance); }
            catch(Exception e) { Result=e.HResult; }
            Ready.Set();
            return 0;
        }
    }
[ComImport,Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Client {
void Init(int mode,int flags,long duration,long period,IntPtr fmt,IntPtr session);
void A();void B();void C();void D();void Format(out IntPtr p);void E();void Start();void Stop();void F();void G();
void Service(ref Guid id,[MarshalAs(UnmanagedType.Interface)]out Capture cap);}
[ComImport,Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Capture {void Buffer(out IntPtr p,out int n,out int flags,IntPtr a,IntPtr b);void Release(int n);void Next(out int n);}
    public sealed class GameAudio : IGameAudio {
        [StructLayout(LayoutKind.Sequential)]
        struct BlobVariant { public long Type; public int Size; public IntPtr Data; }

        [DllImport("Mmdevapi.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
        static extern int ActivateAudioInterfaceAsync(string device,ref Guid iid,ref BlobVariant parameters,
            ICompletion callback,out IActivation operation);

        public event Action<float[],int> MonoSamples;
        public event Action<string> State;
        volatile bool stopping;
        Thread worker;

        public void Start(int pid) {
            stopping=false;
            worker=new Thread(()=>Run(pid)) { IsBackground=true };
            worker.Start();
        }
        public void Stop() { stopping=true; }
        void Report(string message) { if (!stopping && State!=null) State(message); }

        static Client Open(int pid) {
            var callback=new Completion();
            var id=typeof(Client).GUID;
            var blob=new BlobVariant { Type=65,Size=12,Data=Marshal.AllocCoTaskMem(12) };
            IActivation op=null;
            try {
                // AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK, target PID, include process tree.
                Marshal.Copy(new int[]{1,pid,0},0,blob.Data,3);
                Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback",ref id,ref blob,callback,out op));
                if (!callback.Ready.WaitOne(5000)) throw new TimeoutException(L.Text("Audio initialization timed out.","Tempo esgotado ao abrir o áudio."));
                Marshal.ThrowExceptionForHR(callback.Result);
                return (Client)callback.Instance;
            } finally {
                if(op!=null) Marshal.ReleaseComObject(op);
                Marshal.FreeCoTaskMem(blob.Data);
                GC.KeepAlive(callback);
            }
        }

        void Run(int pid) {
            Client client=null;
            Capture capture=null;
            try {
                client=Open(pid);
                IntPtr format=Marshal.AllocCoTaskMem(18);
                try {
                    // PCM stereo, 48 kHz, 16 bits. Loopback with automatic PCM conversion.
                    Marshal.Copy(new short[]{1,2,unchecked((short)48000),0,unchecked((short)192000),2,4,16,0},0,format,9);
                    client.Init(0,unchecked((int)0x80020000),1000000,0,format,IntPtr.Zero);
                } finally { Marshal.FreeCoTaskMem(format); }
                var id=typeof(Capture).GUID;
                client.Service(ref id,out capture);
                client.Start();
                Report(L.Text("Monitoring · PID ","Monitorando · PID ")+pid);
                while (!stopping) {
                    int n,flags; IntPtr data;
                    capture.Next(out n);
                    if(n==0) { Thread.Sleep(5); continue; }
                    capture.Buffer(out data,out n,out flags,IntPtr.Zero,IntPtr.Zero);
                    var samples=new float[n];
                    try {
                        if((flags&2)==0 && data!=IntPtr.Zero) {
                            var pcm=new short[2*n];
                            Marshal.Copy(data,pcm,0,pcm.Length);
                            for(int i=0;i<n;i++) samples[i]=(pcm[2*i]+pcm[2*i+1])/65536f;
                        }
                    } finally { capture.Release(n); }
                    if(!stopping && MonoSamples!=null) MonoSamples(samples,48000);
                }
                client.Stop();
            } catch(Exception e) { Report(L.Text("Audio error · ","Erro de áudio · ")+e.Message+" ("+e.HResult.ToString("X")+")"); }
            finally {
                if(capture!=null) Marshal.ReleaseComObject(capture);
                if(client!=null) Marshal.ReleaseComObject(client);
            }
        }
    }
}
