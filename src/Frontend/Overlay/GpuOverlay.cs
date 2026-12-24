using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace POE2FilterAudioImage {
    // All native objects are owned and released on the WPF dispatcher.
    internal sealed class GpuOverlay : IDisposable {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr LoadLibraryExW(string path,IntPtr file,int flags);
        [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Ansi)]
        static extern IntPtr GetProcAddress(IntPtr library,string function);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr library);
        delegate IntPtr Create();
        delegate void Release(IntPtr handle);
        delegate int Add(IntPtr host,out IntPtr sprite);
        delegate int Commit(IntPtr host,int visible);
        delegate void Remove(IntPtr host,IntPtr sprite);
        delegate int UploadFrame(IntPtr host,int w,int h,byte[] pixels,int length,out IntPtr surface);
        delegate int Paint(IntPtr sprite,IntPtr surface,float[] transform,float alpha);

        static class Api {
            static readonly IntPtr library;
            internal static readonly Create CreateOverlay;
            internal static readonly Release DestroyOverlay,ReleaseSurface;
            internal static readonly Add AddSprite;
            internal static readonly Remove RemoveSprite;
            internal static readonly Commit CommitOverlay;
            internal static readonly UploadFrame Upload;
            internal static readonly Paint PaintSprite;
            static T Bind<T>(string name) where T:class {
                return Marshal.GetDelegateForFunctionPointer(GetProcAddress(library,name),typeof(T)) as T;
            }
            static Api() {
                if(!Environment.Is64BitProcess) throw new PlatformNotSupportedException();
                string path=Path.Combine(Path.GetTempPath(),"POE2Overlay-"+Guid.NewGuid().ToString("N")+".dll");
                using(var resource=typeof(Overlay).Assembly.GetManifestResourceStream("OverlayGPU.dll")) {
                    if(resource==null) throw new FileNotFoundException("OverlayGPU.dll");
                    using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        resource.CopyTo(file);
                    using(var locked=File.OpenRead(path)) {
                        resource.Position=0;
                        if(Updates.Hash(locked)!=Updates.Hash(resource)) throw new InvalidDataException();
                        library=LoadLibraryExW(path,IntPtr.Zero,0x800); // SYSTEM32 dependencies only
                        if(library==IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                    }
                }
                AppDomain.CurrentDomain.ProcessExit+=delegate {
                    FreeLibrary(library);
                    try {File.Delete(path);} catch(IOException) {} catch(UnauthorizedAccessException) {}
                };
                CreateOverlay=Bind<Create>("CreateOverlay");
                DestroyOverlay=Bind<Release>("DestroyOverlay");
                AddSprite=Bind<Add>("AddSprite");
                RemoveSprite=Bind<Remove>("RemoveSprite");
                ReleaseSurface=Bind<Release>("ReleaseSurface");
                Upload=Bind<UploadFrame>("Upload");
                PaintSprite=Bind<Paint>("PaintSprite");
                CommitOverlay=Bind<Commit>("CommitOverlay");
            }
        }
        internal sealed class Sprite {
            internal IntPtr Handle;
            internal BitmapSource Source;
            internal Matrix Transform;
            internal double Alpha=-1;
            internal readonly float[] Coordinates=new float[6];
        }
        sealed class Texture {
            internal BitmapSource Frame;
            internal IntPtr Surface;
            internal int Bytes;
        }
        readonly Dictionary<BitmapSource,LinkedListNode<Texture>> cache=new Dictionary<BitmapSource,LinkedListNode<Texture>>();
        readonly LinkedList<Texture> lru=new LinkedList<Texture>();
        readonly HashSet<Sprite> sprites=new HashSet<Sprite>();
        byte[] scratch;
        int used;
        IntPtr host;
        internal GpuOverlay() {
            host=Api.CreateOverlay();
            if(host==IntPtr.Zero) throw new InvalidOperationException("DirectComposition unavailable");
        }
        internal Sprite AddView() {
            var sprite=new Sprite();
            Marshal.ThrowExceptionForHR(Api.AddSprite(host,out sprite.Handle));
            sprites.Add(sprite);
            return sprite;
        }
        void Evict() {
            var old=lru.First.Value;
            Api.ReleaseSurface(old.Surface);
            cache.Remove(old.Frame);
            lru.RemoveFirst();
            used-=old.Bytes;
        }
        IntPtr Surface(BitmapSource frame) {
            LinkedListNode<Texture> node;
            if(cache.TryGetValue(frame,out node)) {
                lru.Remove(node);lru.AddLast(node);
                return node.Value.Surface;
            }
            int w=frame.PixelWidth,h=frame.PixelHeight,bytes=checked(w*h*4);
            while(used+bytes>160*1024*1024 || cache.Count>=512) Evict();
            if(scratch==null || scratch.Length<bytes) scratch=new byte[bytes];
            BitmapSource source=frame.Format==PixelFormats.Pbgra32?frame:
                new FormatConvertedBitmap(frame,PixelFormats.Pbgra32,null,0);
            source.CopyPixels(scratch,w*4,0);
            IntPtr surface;
            Marshal.ThrowExceptionForHR(Api.Upload(host,w,h,scratch,bytes,out surface));
            cache.Add(frame,lru.AddLast(new Texture{Frame=frame,Surface=surface,Bytes=bytes}));
            used+=bytes;
            return surface;
        }
        internal void Draw(Sprite sprite,BitmapSource frame,Matrix matrix,double opacity) {
            bool changed=sprite.Source!=frame;
            if(!changed && sprite.Transform==matrix && sprite.Alpha==opacity) return;
            var m=sprite.Coordinates;
            m[0]=(float)matrix.M11;m[1]=(float)matrix.M12;
            m[2]=(float)matrix.M21;m[3]=(float)matrix.M22;
            m[4]=(float)matrix.OffsetX;m[5]=(float)matrix.OffsetY;
            Marshal.ThrowExceptionForHR(Api.PaintSprite(sprite.Handle,changed?Surface(frame):IntPtr.Zero,m,(float)opacity));
            sprite.Source=frame;sprite.Transform=matrix;sprite.Alpha=opacity;
            CommitChanges();
        }
        void CommitChanges() {
            Marshal.ThrowExceptionForHR(Api.CommitOverlay(host,sprites.Count));
        }
        internal void Drop(Sprite sprite) {
            if(sprite==null || !sprites.Remove(sprite)) return;
            Api.RemoveSprite(host,sprite.Handle);
            CommitChanges();
        }
        public void Dispose() {
            if(host==IntPtr.Zero) return;
            foreach(var s in sprites) Api.RemoveSprite(host,s.Handle);
            sprites.Clear();
            while(cache.Count!=0) Evict();
            Api.DestroyOverlay(host);
            host=IntPtr.Zero;scratch=null;
        }
    }
}
