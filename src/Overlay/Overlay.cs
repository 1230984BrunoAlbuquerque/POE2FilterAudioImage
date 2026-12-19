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

        internal int ActiveCount { get { return open.Count; } }
        public void CloseAll() { foreach(var w in open.ToArray()) w.Close(); }

        internal static int FrameAt(int ms,int[] ends,bool loop) {
            if(loop) ms%=ends[ends.Length-1];
            int i=Array.BinarySearch(ends,ms+1);
            return Math.Min(ends.Length-1,i<0 ? ~i : i);
        }

        public void Show(Alert alert,string mediaPath) {
            var area=new Rect(0,0,SystemParameters.PrimaryScreenWidth,SystemParameters.PrimaryScreenHeight);
            double size=alert.Size;
            double width=Math.Min(size,area.Width), height=Math.Min(size,area.Height);
            // Keep the native window screen-sized and zoom its content around the center.
            double basis=Math.Min(width,height);
            var image=new Image { Stretch=Stretch.Uniform, Width=basis, Height=basis,
                RenderTransformOrigin=new Point(0.5,0.5),
                RenderTransform=new ScaleTransform(size/basis,size/basis) };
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
            var source=Drawing.Image.FromFile(mediaPath);
            var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(10) };
            window.Closed+=delegate { timer.Stop(); open.Remove(window); source.Dispose(); };
            try {
                var dimension=Drawing.Imaging.FrameDimension.Time;
                bool animated=Drawing.ImageAnimator.CanAnimate(source);
                int count=animated ? source.GetFrameCount(dimension) : 1;
                byte[] delays=animated && Array.IndexOf(source.PropertyIdList,0x5100)>=0
                    ? source.GetPropertyItem(0x5100).Value : new byte[0];
                int index=-1;
                var ends=new int[count];
                for(int i=0;i<count;i++) {
                    int delay=delays.Length>=4*(i+1) ? BitConverter.ToInt32(delays,i*4) : 0;
                    ends[i]=checked((i==0 ? 0 : ends[i-1])+(delay>0 ? delay*10 : 100));
                }
                var clock=new Stopwatch();
                Action render=delegate {
                    int ms=(int)clock.ElapsedMilliseconds;
                    if(ms>=alert.Duration) { window.Close(); return; }
                    int previous=index;
                    index=FrameAt(ms,ends,alert.Once);
                    if(index!=previous) {
                        if(animated) source.SelectActiveFrame(dimension,index);
                        using(var frame=new Drawing.Bitmap(source))
                        using(var stream=new MemoryStream()) {
                            frame.Save(stream,Drawing.Imaging.ImageFormat.Png);
                            stream.Position=0;
                            image.Source=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                        }
                    }
                    window.Opacity=alert.OpacityAt(ms);
                };
                timer.Tick+=delegate {
                    try { render(); } catch(Exception) { window.Close(); }
                };
                render();
                open.Add(window);
                window.Show();
                clock.Start();
                timer.Start();
            } catch { window.Close(); throw; }
        }
    }
}
