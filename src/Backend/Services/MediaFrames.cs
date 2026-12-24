using System;
using System.IO;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using Drawing=System.Drawing;
using Imaging=System.Drawing.Imaging;

namespace POE2FilterAudioImage {
    internal static class MediaFrames {
        internal static bool External(string path) {
            switch(Path.GetExtension(path).ToLowerInvariant()) {
                case ".webp": case ".mov": case ".mp4": case ".webm": case ".mkv": return true;
                default: return false;
            }
        }

        static BitmapSource Freeze(byte[] pixels,int w,int h,Visual style,bool premultiplied=false) {
            if(style!=null) style.Apply(pixels);
            var frame=BitmapSource.Create(w,h,96,96,premultiplied?PixelFormats.Pbgra32:PixelFormats.Bgra32,null,pixels,w*4);
            frame.Freeze();
            return frame;
        }

        internal static BitmapSource First(string path,Visual style) {
            BitmapSource first=null;
            Decode(path,style,480,false,(frame,ms)=>{ first=frame; return false; },true);
            if(first==null) throw new InvalidDataException(L.Text("No video frame.","Nenhum quadro de vídeo."));
            return first;
        }

        // The consumer provides backpressure. No unbounded queue of decoded frames.
        internal static void Decode(string path,Visual style,int limit,bool loop,Func<BitmapSource,int,bool> send,bool thumbnail=false,Action cycleEnd=null,Func<int,int,int,bool> prepare=null,Func<int,int> sourceLimit=null) {
            if(External(path)) {
                string format="";
                if(Path.GetExtension(path).Equals(".webp",StringComparison.OrdinalIgnoreCase)) {
                    using(var file=File.OpenRead(path)) {
                        var header=new byte[21];
                        bool anim=file.Read(header,0,21)==21 && header[15]==88 && (header[20]&2)!=0;
                        format=anim ? "-f webp_anim " : "-f webp_pipe ";
                        if(!anim) thumbnail=true;
                    }
                }
                do {
                    if(!Video(path,style,limit,send,thumbnail,format)) break;
                    if(cycleEnd!=null) cycleEnd();
                } while(loop);
                return;
            }
            using(var src=Drawing.Image.FromFile(path)) {
                bool animated=Drawing.ImageAnimator.CanAnimate(src);
                var dim=Imaging.FrameDimension.Time;
                int count=animated ? src.GetFrameCount(dim) : 1;
                byte[] delays=animated && Array.IndexOf(src.PropertyIdList,0x5100)>=0
                    ? src.GetPropertyItem(0x5100).Value : new byte[0];
                if(sourceLimit!=null) limit=Math.Min(limit,sourceLimit(Math.Max(src.Width,src.Height)));
                double factor=Math.Min(1,limit/(double)Math.Max(src.Width,src.Height));
                int w=Math.Max(1,(int)Math.Round(src.Width*factor)), h=Math.Max(1,(int)Math.Round(src.Height*factor));
                if(prepare!=null && !prepare(w,h,count)) return;
                // Cached overlays can go directly to WPF's premultiplied format.
                // Keep straight alpha for chroma key calculations and the editor eyedropper.
                bool direct=prepare!=null && (style==null || !style.Key);
                using(var bitmap=new Drawing.Bitmap(w,h,direct?Imaging.PixelFormat.Format32bppPArgb:Imaging.PixelFormat.Format32bppArgb))
                using(var graphics=Drawing.Graphics.FromImage(bitmap)) {
                    graphics.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    byte[] pixels=new byte[checked(w*h*4)];
                    do {
                        for(int i=0;i<count;i++) {
                            if(animated) src.SelectActiveFrame(dim,i);
                            graphics.DrawImage(src,new Drawing.Rectangle(0,0,w,h));
                            var bits=bitmap.LockBits(new Drawing.Rectangle(0,0,w,h),Imaging.ImageLockMode.ReadOnly,bitmap.PixelFormat);
                            try { Marshal.Copy(bits.Scan0,pixels,0,pixels.Length); }
                            finally { bitmap.UnlockBits(bits); }
                            int delay=delays.Length>=4*(i+1) ? BitConverter.ToInt32(delays,i*4) : 0;
                            if(!send(Freeze(pixels,w,h,style,direct),delay>0 ? delay*10 : 100)) return;
                        }
                        if(animated && cycleEnd!=null) cycleEnd();
                    } while(loop && animated);
                }
            }
        }

        // Only local media containers. Never pass a media filename through a command shell.
        static bool Video(string path,Visual style,int limit,Func<BitmapSource,int,bool> send,bool thumbnail,string format) {
            string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe");
            if(!File.Exists(exe)) throw new FileNotFoundException(L.Text("Missing ffmpeg.exe","ffmpeg.exe ausente"));
            string full=Path.GetFullPath(path);
            if(full.Contains("\"")) throw new InvalidDataException();
            string args="-nostdin -loglevel error -protocol_whitelist file,pipe -format_whitelist mov,matroska,webp_anim,webp_pipe -threads 2 "+format+"-i \""+
                full+"\" -map 0:v:0 -an -sn -dn -filter_threads 2 -vf \""+(thumbnail?"":"fps=30:round=up,")+
                "scale='min(iw,"+limit+")':'min(ih,"+limit+")':force_original_aspect_ratio=decrease\" "+
                (thumbnail?"-frames:v 1 ":"")+"-pix_fmt bgra -c:v bmp -f image2pipe pipe:1";
            using(var proc=Process.Start(new ProcessStartInfo(exe,args) {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true
            })) {
                string error=null;
                proc.ErrorDataReceived+=(sender,e)=>{ if(e.Data!=null && error==null) error=e.Data; };
                proc.BeginErrorReadLine();
                using(var watchdog=new System.Threading.Timer(delegate {
                    try { if(!proc.HasExited) proc.Kill(); } catch(InvalidOperationException) {}
                },null,15000,-1))
                try {
                    var input=new BufferedStream(proc.StandardOutput.BaseStream,256*1024);
                    byte[] header=new byte[54], pixels=null;
                    int frames=0;
                    while(input.Read(header,0,1)>0) {
                        Read(input,header,1,53);
                        int w=BitConverter.ToInt32(header,18),h=BitConverter.ToInt32(header,22);
                        if(header[0]!=66 || header[1]!=77 || w<=0 || h<=0 || w>limit || h>limit ||
                           BitConverter.ToInt32(header,10)!=54 || BitConverter.ToInt16(header,28)!=32 ||
                           BitConverter.ToInt32(header,2)!=54+w*h*4) throw new InvalidDataException("BMP");
                        if(pixels==null || pixels.Length!=w*h*4) pixels=new byte[w*h*4];
                        for(int y=h-1;y>=0;y--) Read(input,pixels,y*w*4,w*4);
                        // The consumer may pause indefinitely. Only time out reads from FFmpeg.
                        watchdog.Change(System.Threading.Timeout.Infinite,-1);
                        frames++;
                        if(!send(Freeze(pixels,w,h,style),frames%3==0 ? 34 : 33)) return false;
                        watchdog.Change(15000,-1);
                    }
                    proc.WaitForExit();
                    if(frames==0 || proc.ExitCode!=0)
                        throw new InvalidDataException(L.Text("Unsupported or damaged media: ","Mídia incompatível ou danificada: ")+Path.GetFileName(path)+" "+error);
                    return frames>1;
                } finally { if(!proc.HasExited) proc.Kill(); }
            }
        }
        static void Read(Stream stream,byte[] buffer,int offset,int length) {
            while(length>0) {
                int n=stream.Read(buffer,offset,length);
                if(n==0) throw new EndOfStreamException();
                length-=n;
                offset+=n;
            }
        }
    }
}
