using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace POE2FilterAudioImage {
    public sealed partial class Overlay {
        // Changing Image.Source normally invalidates measurement as well as rendering.
        // The layout box here stays fixed for the lifetime of the alert.
        sealed class FrameView : FrameworkElement {
            readonly DrawingVisual content=new DrawingVisual();
            internal FrameView() { AddVisualChild(content); }
            protected override int VisualChildrenCount {get{return 1;}}
            protected override System.Windows.Media.Visual GetVisualChild(int index) {
                if(index!=0) throw new ArgumentOutOfRangeException("index");
                return content;
            }
            internal bool Fill;
            BitmapSource source;
            internal BitmapSource Source {
                get {return source;}
                set {source=value;}
            }
            internal void DrawWpf() {
                using(var dc=content.RenderOpen()) {
                    if(source!=null) dc.DrawImage(source,DrawingRect());
                }
            }
            internal Rect DrawingRect() {
                if(Fill || source==null) return new Rect(0,0,Width,Height);
                double ratio=Math.Min(Width/source.PixelWidth,Height/source.PixelHeight);
                double w=source.PixelWidth*ratio,h=source.PixelHeight*ratio;
                return new Rect((Width-w)/2,(Height-h)/2,w,h);
            }
        }

        // All coordinates are screen DIPs. Resize only on membership changes,
        // never as a keyframe moves or an individual GIF frame changes.
        Rect hostArea=Rect.Empty;
        void FitHost() {
            if(host==null) return;
            Rect bounds=Rect.Empty;
            foreach(View view in layer.Children) bounds.Union(view.Bounds);
            // Leave an empty host transparent. Shrinking it between drops forces a new
            // backing surface on every trigger and delays the first visible frame.
            if(bounds.IsEmpty) return;
            // Avoid repeatedly reallocating near-fullscreen surfaces for alternating
            // large static and animated alerts. Drawing is still clipped per view.
            var screen=new Rect(0,0,SystemParameters.PrimaryScreenWidth,SystemParameters.PrimaryScreenHeight);
            if(bounds.Width*bounds.Height>=screen.Width*screen.Height*.5) bounds=screen;
            if(bounds!=hostArea) {
                hostArea=bounds;
                host.Left=bounds.Left;host.Top=bounds.Top;
                host.Width=bounds.Width;host.Height=bounds.Height;
            }
            foreach(View view in layer.Children) {
                System.Windows.Controls.Canvas.SetLeft(view,view.X-bounds.X);
                System.Windows.Controls.Canvas.SetTop(view,view.Y-bounds.Y);
            }
        }
        internal static Rect VisibleBounds(Rect rect,Rect area) {
            var padded=new Rect(Math.Floor(rect.Left)-1,Math.Floor(rect.Top)-1,
                Math.Ceiling(rect.Width)+3,Math.Ceiling(rect.Height)+3);
            padded.Intersect(area);
            return padded.IsEmpty?new Rect(0,0,1,1):padded;
        }

        // Local scheduling pressure is a proxy, not a reading of the game's FPS.
        internal sealed class Pressure {
            int late,healthy;
            internal int Level {get;private set;}
            internal void Observe(long overdue) {
                if(overdue>12) {
                    healthy=0;
                    if(++late>=4) {Level=Math.Min(3,Level+1);late=0;}
                } else {
                    late=0;
                    if(++healthy>=45) {Level=Math.Max(0,Level-1);healthy=0;}
                }
            }
            internal int Resolve(int mode) {return mode==1?(Level==0?0:Level+1):mode;}
        }
        readonly Pressure pressure=new Pressure();
        internal static int AdaptiveMode(int mode,double coverage,int concurrent) {
            if(mode!=1) return mode;
            if(coverage>=.75 || (coverage>=.35 && concurrent>1)) return 4;
            if(coverage>=.35 || concurrent>=3) return 3;
            if(coverage>=.15 || concurrent>=2) return 2;
            return 0;
        }
        int Effective(int quality,double coverage) {
            if(quality!=1) return quality;
            return Math.Max(AdaptiveMode(quality,coverage,open.Count),pressure.Resolve(quality));
        }
        internal static int FrameInterval(int mode) {return mode==4?42:mode==3?33:16;}
        internal static int PixelLimit(int full,int mode) {
            if(mode==0 || mode==1) return full;
            double factor=mode==2?.85:mode==3?.65:.45;
            int ceiling=mode==2?1920:mode==3?1440:960;
            return Math.Min(full,Math.Min(ceiling,Math.Max(256,(int)Math.Round(full*factor))));
        }

        readonly Stopwatch time=Stopwatch.StartNew();
        readonly DispatcherTimer pulse=new DispatcherTimer(DispatcherPriority.Render);
        public Overlay() {pulse.Tick+=Tick;}
        void Schedule() {
            long next=long.MaxValue;
            foreach(var view in open) next=Math.Min(next,view.Due);
            if(next==long.MaxValue) {pulse.Stop();return;}
            pulse.Interval=TimeSpan.FromMilliseconds(Math.Max(1,next-time.ElapsedMilliseconds));
            pulse.Start();
        }
        void Tick(object sender,EventArgs args) {
            pulse.Stop();
            long now=time.ElapsedMilliseconds,late=0;
            for(int i=open.Count-1;i>=0;i--) {
                var view=open[i];
                if(view.Due>now) continue;
                late=Math.Max(late,now-view.Due);
                view.Update();
            }
            pressure.Observe(late);
            Schedule();
        }
    }
}
