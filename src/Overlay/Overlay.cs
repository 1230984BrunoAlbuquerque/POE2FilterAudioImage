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

        public void Show(Alert alert,string mediaPath) {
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
            var viewport=new Grid { ClipToBounds=true };
            viewport.Children.Add(image);
            var window=new Window {
                WindowStyle=WindowStyle.None, AllowsTransparency=true, Background=Brushes.Transparent,
                ShowActivated=false, ShowInTaskbar=false, Focusable=false, Topmost=true,
                ResizeMode=ResizeMode.NoResize, Width=width, Height=height, Content=viewport,
                Left=area.Left+(area.Width-width)/2, Top=area.Top+(area.Height-height)/2
            };
            for(int i=0;i<open.Count+1;i++) {
                int offset=(i+1)/2*(i%2==0 ? -1 : 1);
                double x=area.Left+(area.Width-size)/2+offset*(size+4);
                if(x<area.Left || x+size>area.Right) continue;
                if(!open.Exists(w=>w.Left<x+size && w.Left+w.Width>x)) { window.Left=x; break; }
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
                int wait=ms<alert.FadeIn || ms>=fadeStart ? 16 : fadeStart-ms;
                timer.Interval=TimeSpan.FromMilliseconds(Math.Max(1,Math.Min(wait,alert.Duration-ms)));
            };
            timer.Tick+=delegate {
                int ms=(int)clock.ElapsedMilliseconds;
                if(ms>=alert.Duration) { window.Close(); return; }
                double alpha=alert.OpacityAt(ms);
                if(window.Opacity!=alpha) window.Opacity=alpha;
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
                                window.Opacity=alert.OpacityAt(0);
                                window.Show();
                                clock.Start();
                                planTick(0);
                                timer.Start();
                            } else LastFrameMs=clock.ElapsedMilliseconds-last;
                            last=clock.ElapsedMilliseconds;
                        }),DispatcherPriority.Background);
                        return !token.IsCancellationRequested;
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
