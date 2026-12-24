using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing=System.Drawing;

namespace POE2FilterAudioImage {
    public sealed partial class Overlay : IOverlay {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd,int index,int value);
        sealed class View : Canvas {
            internal bool Moving;
            internal GpuOverlay.Sprite Sprite;
            internal FrameView Image;
            internal double Dpi;
            internal long Due=long.MaxValue;
            internal Action Update;
            internal Rect Bounds;
            internal double X,Y;
            internal Action Stop;
        }
        readonly System.Collections.Generic.List<View> open=new System.Collections.Generic.List<View>();
        readonly Canvas layer=new Canvas { ClipToBounds=true };
        Window host;

        // A separate layered HWND per alert blocks every other animation during Window.Show.
        internal void Prepare() {
            if(host!=null || gpu!=null) return;
            try { EnsureHost(); }
            catch(Exception e) { if(Error!=null) Error(e.Message); }
        }
        GpuOverlay gpu;
        bool gpuFailed;
        internal string Renderer {get;private set;}
        internal string LastQuality {get;private set;}
        internal string Diagnostics {get{return Renderer+" · "+LastQuality;}}
        void UseWpf(Exception error) {
            gpuFailed=true;
            Renderer="WPF · "+error.GetBaseException().Message;
            if(gpu!=null) {gpu.Dispose();gpu=null;}
            EnsureHost();
            foreach(View view in layer.Children) {
                view.Sprite=null;
                view.Image.DrawWpf();
            }
            FitHost();
        }
        void Present(View view) {
            if(gpu==null) return;
            try {
                if(view.Sprite==null) view.Sprite=gpu.AddView();
                var image=view.Image;
                var frame=image.Source;
                var rect=image.DrawingRect();
                var matrix=Matrix.Identity;
                matrix.Scale(rect.Width/frame.PixelWidth,rect.Height/frame.PixelHeight);
                matrix.Translate(rect.X-image.Width/2,rect.Y-image.Height/2);
                matrix.Append(image.RenderTransform.Value);
                matrix.Translate(view.X+view.Width/2,view.Y+view.Height/2);
                matrix.Scale(view.Dpi,view.Dpi);
                gpu.Draw(view.Sprite,frame,matrix,image.Opacity);
            } catch(Exception e) {UseWpf(e);}
        }
        void EnsureHost() {
            if(gpu!=null) return;
            if(!gpuFailed) {
                try {gpu=new GpuOverlay();Renderer="DirectComposition";return;}
                catch(Exception e) {UseWpf(e);return;}
            }
            if(host==null) {
                var window=new Window {
                    WindowStyle=WindowStyle.None, AllowsTransparency=true, Background=Brushes.Transparent,
                    ShowActivated=false, ShowInTaskbar=false, Focusable=false, Topmost=true,
                    ResizeMode=ResizeMode.NoResize, Width=SystemParameters.PrimaryScreenWidth,
                    Height=SystemParameters.PrimaryScreenHeight, Content=layer,
                    Left=0, Top=0
                };
                window.SourceInitialized+=delegate {
                    IntPtr hwnd=new WindowInteropHelper(window).Handle;
                    SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x08000000|0x20|0x80);
                };
                window.Closed+=delegate {
                    host=null;hostArea=Rect.Empty;
                    window.Content=null;
                    foreach(var item in open.ToArray()) item.Stop();
                };
                hostArea=new Rect(0,0,window.Width,window.Height);
                host=window;
                try { window.Show(); }
                catch { host=null; window.Content=null; throw; }
            }
        }

        internal readonly OverlayFrames Cache=new OverlayFrames();
        internal int Started,FrameChanges;
        public Action<string> Error;
        internal static long LastFrameMs;
        internal int ActiveCount { get { return open.Count; } }
        internal void StopAll() { foreach(var view in open.ToArray()) view.Stop(); }
        public void CloseAll() {
            StopAll();
            if(host!=null) host.Close();
            if(gpu!=null) {gpu.Dispose();gpu=null;}
        }

        internal static int FrameAt(int ms,int[] ends,bool loop) {
            if(loop) ms%=ends[ends.Length-1];
            int i=Array.BinarySearch(ends,ms+1);
            return Math.Min(ends.Length-1,i<0 ? ~i : i);
        }

        internal static Matrix Transform(Motion motion,double t,double w,double h) {
            var matrix=Matrix.Identity;
            double scale=motion.Value(2,t)/100;
            matrix.Scale(scale,scale);
            matrix.Rotate(motion.Value(3,t));
            matrix.Translate((motion.Value(0,t)/100-.5)*w,(motion.Value(1,t)/100-.5)*h);
            return matrix;
        }

        internal static Rect Surface(Motion m,Rect screen,double width,double height) {
            double x0,x1,y0,y1,minScale,maxScale;
            m.Bounds(0,out x0,out x1);m.Bounds(1,out y0,out y1);m.Bounds(2,out minScale,out maxScale);
            double radius=Math.Sqrt(width*width+height*height)*maxScale/200+3;
            var bounds=new Rect(new Point(Math.Floor(x0*screen.Width/100-radius),Math.Floor(y0*screen.Height/100-radius)),
                new Point(Math.Ceiling(x1*screen.Width/100+radius),Math.Ceiling(y1*screen.Height/100+radius)));
            bounds.Intersect(screen);
            return bounds.IsEmpty || bounds.Width<1 || bounds.Height<1 ? new Rect(0,0,1,1) : bounds;
        }

        public void Show(Alert alert,string mediaPath) { Show(alert,mediaPath,null); }
        internal void Show(Alert alert,string mediaPath,Action onStarted) {
            alert=alert.Snapshot();
            var motion=alert.Animation;
            bool moving=motion!=null && motion.Active;
            int cycle=moving && alert.Once ? motion.Cycle : 0;
            int measured=0;
            var area=new Rect(0,0,SystemParameters.PrimaryScreenWidth,SystemParameters.PrimaryScreenHeight);
            var style=alert.Visual==null?new Visual():alert.Visual.Copy();
            bool explicitSize=style.Width>0 && style.Height>0;
            var dpi=Application.Current==null || Application.Current.MainWindow==null ? null :
                PresentationSource.FromVisual(Application.Current.MainWindow);
            double scale=dpi==null ? 1 : dpi.CompositionTarget.TransformToDevice.M11;
            double size=explicitSize ? style.Width/scale : alert.Size;
            double targetHeight=explicitSize ? style.Height/scale : size;
            double width=Math.Min(size,area.Width), height=Math.Min(targetHeight,area.Height);
            var image=new FrameView { Fill=explicitSize && !style.Locked,
                Width=size, Height=targetHeight,HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center };
            var surface=moving?Surface(motion,area,size,targetHeight):
                new Rect((area.Width-width)/2,(area.Height-height)/2,width,height);
            var transform=new MatrixTransform();
            if(moving) {
                image.RenderTransformOrigin=new Point(.5,.5);
                image.RenderTransform=transform;
            }
            Action<int> render=ms=>{
                int actual=System.Threading.Volatile.Read(ref measured);
                double t=moving?motion.At(ms,alert.Duration,actual>0?actual:cycle):0;
                if(moving) {
                    var value=Transform(motion,t,area.Width,area.Height);
                    value.Translate((area.Width-surface.Width)/2-surface.X,(area.Height-surface.Height)/2-surface.Y);
                    if(transform.Matrix!=value) transform.Matrix=value;
                }
                double alpha=alert.Alpha(ms,t);
                if(image.Opacity!=alpha) image.Opacity=alpha;
            };
            var viewport=new View { ClipToBounds=true,Image=image,Dpi=scale };
            Canvas.SetLeft(image,(surface.Width-size)/2);
            Canvas.SetTop(image,(surface.Height-targetHeight)/2);
            viewport.Children.Add(image);
            viewport.Width=surface.Width;
            viewport.Height=surface.Height;
            viewport.IsHitTestVisible=false;
            viewport.Moving=moving;
            viewport.X=surface.Left;
            viewport.Y=surface.Top;
            for(int i=0;!moving && i<open.Count+1;i++) {
                int offset=(i+1)/2*(i%2==0 ? -1 : 1);
                double x=area.Left+(area.Width-size)/2+offset*(size+4);
                if(x<area.Left || x+size>area.Right) continue;
                if(!open.Exists(w=>!w.Moving && w.X<x+size && w.X+w.Width>x)) {
                    viewport.X=x;
                    break;
                }
            }
            OverlayFrames.Clip clip=null;
            int quality=alert.Quality;
            double coverage=surface.Width*surface.Height/(area.Width*area.Height);
            var clock=new Stopwatch();
            var cancel=new System.Threading.CancellationTokenSource();
            var token=cancel.Token;
            Action close=delegate {
                if(token.IsCancellationRequested) return;
                cancel.Cancel();
                open.Remove(viewport);
                layer.Children.Remove(viewport);
                if(gpu!=null) try {gpu.Drop(viewport.Sprite);} catch(Exception e) {UseWpf(e);}
                viewport.Sprite=null;
                FitHost();
                if(open.Count==0) pulse.Stop();
                image.Source=null;
                clip=null;
            };
            viewport.Stop=close;
            Action<int> planTick=ms=>{
                int fadeStart=alert.Duration-alert.FadeOut;
                int interval=FrameInterval(Effective(quality,coverage));
                int wait=moving || ms<alert.FadeIn || ms>=fadeStart ? interval : fadeStart-ms;
                if(clip!=null && clip.Frames.Length>1)
                    wait=Math.Min(wait,clip.NextDelay(ms,alert.Once,interval));
                viewport.Due=time.ElapsedMilliseconds+Math.Max(1,Math.Min(wait,alert.Duration-ms));
            };
            long last=0;
            Action<BitmapSource> display=frame=>{
                if(token.IsCancellationRequested || image.Source==frame) return;
                image.Source=frame;
                if(!clock.IsRunning) {
                    render(0);
                    EnsureHost();
                    Rect visible=image.DrawingRect();
                    visible.Offset(viewport.X+Canvas.GetLeft(image),viewport.Y+Canvas.GetTop(image));
                    viewport.Bounds=moving?surface:VisibleBounds(visible,area);
                    if(token.IsCancellationRequested) return;
                    layer.Children.Add(viewport);
                    if(gpu==null) image.DrawWpf();
                    Present(viewport);
                    FitHost();
                    string[] names={"Full Quality","Adaptive","Quality","Balanced","Performance"};
                    LastQuality=(quality==1?"Adaptive → ":"")+names[Effective(quality,coverage)]+" · "+
                        frame.PixelWidth+"×"+frame.PixelHeight;
                    Started++;
                    clock.Start();
                    planTick(0);
                    Schedule();
                    if(onStarted!=null) onStarted();
                } else {
                    if(gpu==null) image.DrawWpf();
                    else if(clip==null) Present(viewport);
                    FrameChanges++;
                    LastFrameMs=clock.ElapsedMilliseconds-last;
                }
                last=clock.ElapsedMilliseconds;
            };
            viewport.Update=delegate {
                int ms=(int)clock.ElapsedMilliseconds;
                if(ms>=alert.Duration) { close(); return; }
                if(clip!=null) {
                    if(clip.Error!=null) {
                        var error=clip.Error;
                        close();
                        if(Error!=null) Error(error.Message);
                        return;
                    }
                    if(moving && motion.Sync && alert.Once && clip.Available==clip.Ends.Length && clip.Ends.Length>1)
                        measured=clip.Ends[clip.Ends.Length-1];
                    display(clip.At(ms,alert.Once));
                }
                render(ms);
                Present(viewport);
                planTick(ms);
            };
            open.Add(viewport);
            int limit=(int)Math.Min(4096,Math.Max(1,Math.Max(size,targetHeight)*scale));
            int decodeMode=Effective(quality,coverage);
            limit=PixelLimit(limit,decodeMode);
            System.Threading.Tasks.Task.Run(async delegate {
                long next=0,previousFrame=-1000;
                try {
                    if(!MediaFrames.External(mediaPath)) {
                        var loaded=await Cache.Load(mediaPath,style,limit,decodeMode);
                        if(token.IsCancellationRequested) return;
                        if(loaded!=null) {
                            await viewport.Dispatcher.InvokeAsync(new Action(delegate {
                                if(token.IsCancellationRequested) return;
                                clip=loaded;
                                display(clip.Frames[0]);
                            }),DispatcherPriority.Render);
                            return;
                        }
                    }
                    MediaFrames.Decode(mediaPath,style,limit,alert.Once,(frame,delay)=>{
                        if(token.IsCancellationRequested) return false;
                        int wait=(int)(next-clock.ElapsedMilliseconds);
                        if(wait>0 && token.WaitHandle.WaitOne(wait)) return false;
                        next+=delay;
                        if(clock.IsRunning && next<=clock.ElapsedMilliseconds) return true;
                        if(clock.IsRunning && decodeMode>=3 && clock.ElapsedMilliseconds-previousFrame<FrameInterval(decodeMode)-1)
                            return true;
                        viewport.Dispatcher.Invoke(new Action(()=>display(frame)),DispatcherPriority.Render);
                        previousFrame=clock.ElapsedMilliseconds;
                        return !token.IsCancellationRequested;
                    },false,delegate {
                        if(moving && motion.Sync && alert.Once && next<=int.MaxValue)
                            System.Threading.Interlocked.CompareExchange(ref measured,(int)next,0);
                    });
                } catch(Exception e) {
                    if(!token.IsCancellationRequested) viewport.Dispatcher.Invoke(new Action(delegate {
                        if(token.IsCancellationRequested) return;
                        close();
                        if(Error!=null) Error(e.Message);
                    }));
                }
            });
        }
    }
}
