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
    public sealed class Overlay : IOverlay {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd,int index,int value);
        readonly System.Collections.Generic.List<Window> open=new System.Collections.Generic.List<Window>();

        public Action<string> Error;
        internal static long LastFrameMs;
        internal int ActiveCount { get { return open.Count; } }
        public void CloseAll() { foreach(var w in open.ToArray()) w.Close(); }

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

        public void Show(Alert alert,string mediaPath) {
            alert=alert.Snapshot();
            var motion=alert.Animation;
            bool moving=motion!=null && motion.Active;
            int cycle=moving && alert.Once ? motion.Cycle : 0;
            int measured=0;
            var area=new Rect(0,0,SystemParameters.PrimaryScreenWidth,SystemParameters.PrimaryScreenHeight);
            var style=alert.Visual ?? new Visual();
            bool explicitSize=style.Width>0 && style.Height>0;
            var dpi=Application.Current==null || Application.Current.MainWindow==null ? null :
                PresentationSource.FromVisual(Application.Current.MainWindow);
            double scale=dpi==null ? 1 : dpi.CompositionTarget.TransformToDevice.M11;
            double size=explicitSize ? style.Width/scale : alert.Size;
            double targetHeight=explicitSize ? style.Height/scale : size;
            double width=Math.Min(size,area.Width), height=Math.Min(targetHeight,area.Height);
            var image=new Image { Stretch=explicitSize && !style.Locked ? Stretch.Fill : Stretch.Uniform,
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
                    transform.Matrix=value;
                }
                image.Opacity=alert.Alpha(ms,t);
            };
            var viewport=new Canvas { ClipToBounds=true };
            Canvas.SetLeft(image,(surface.Width-size)/2);
            Canvas.SetTop(image,(surface.Height-targetHeight)/2);
            viewport.Children.Add(image);
            var window=new Window {
                WindowStyle=WindowStyle.None, AllowsTransparency=true, Background=Brushes.Transparent,
                ShowActivated=false, ShowInTaskbar=false, Focusable=false, Topmost=true,
                ResizeMode=ResizeMode.NoResize, Width=surface.Width, Height=surface.Height, Content=viewport,
                Left=surface.Left, Top=surface.Top, Tag=moving
            };
            for(int i=0;!moving && i<open.Count+1;i++) {
                int offset=(i+1)/2*(i%2==0 ? -1 : 1);
                double x=area.Left+(area.Width-size)/2+offset*(size+4);
                if(x<area.Left || x+size>area.Right) continue;
                if(!open.Exists(w=>!object.Equals(w.Tag,true) && w.Left<x+size && w.Left+w.Width>x)) { window.Left=x; break; }
            }
            window.SourceInitialized+=delegate {
                IntPtr hwnd=new WindowInteropHelper(window).Handle;
                SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x08000000|0x20|0x80);
            };
            var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(16) };
            var clock=new Stopwatch();
            var cancel=new System.Threading.CancellationTokenSource();
            var token=cancel.Token;
            window.Closed+=delegate { cancel.Cancel(); timer.Stop(); open.Remove(window); };
            Action<int> planTick=ms=>{
                int fadeStart=alert.Duration-alert.FadeOut;
                int wait=moving || ms<alert.FadeIn || ms>=fadeStart ? 16 : fadeStart-ms;
                timer.Interval=TimeSpan.FromMilliseconds(Math.Max(1,Math.Min(wait,alert.Duration-ms)));
            };
            timer.Tick+=delegate {
                int ms=(int)clock.ElapsedMilliseconds;
                if(ms>=alert.Duration) { window.Close(); return; }
                render(ms);
                planTick(ms);
            };
            open.Add(window);
            int limit=(int)Math.Min(4096,Math.Max(1,Math.Max(size,targetHeight)*scale));
            System.Threading.Tasks.Task.Run(delegate {
                long next=0,last=0;
                try {
                    MediaFrames.Decode(mediaPath,style,limit,alert.Once,(frame,delay)=>{
                        if(token.IsCancellationRequested) return false;
                        int wait=(int)(next-clock.ElapsedMilliseconds);
                        if(wait>0 && token.WaitHandle.WaitOne(wait)) return false;
                        next+=delay;
                        if(clock.IsRunning && next<=clock.ElapsedMilliseconds) return true;
                        window.Dispatcher.Invoke(new Action(delegate {
                            if(token.IsCancellationRequested) return;
                            image.Source=frame;
                            if(!clock.IsRunning) {
                                render(0);
                                window.Show();
                                clock.Start();
                                planTick(0);
                                timer.Start();
                            } else LastFrameMs=clock.ElapsedMilliseconds-last;
                            last=clock.ElapsedMilliseconds;
                        }),DispatcherPriority.Background);
                        return !token.IsCancellationRequested;
                    },false,delegate {
                        if(moving && motion.Sync && alert.Once && next<=int.MaxValue)
                            System.Threading.Interlocked.CompareExchange(ref measured,(int)next,0);
                    });
                } catch(Exception e) {
                    if(!token.IsCancellationRequested) window.Dispatcher.BeginInvoke(new Action(delegate {
                        if(token.IsCancellationRequested) return;
                        window.Close();
                        if(Error!=null) Error(e.Message);
                    }));
                }
            });
        }
    }
}
