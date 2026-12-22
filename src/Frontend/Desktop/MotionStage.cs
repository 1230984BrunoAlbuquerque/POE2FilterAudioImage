using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Threading.Tasks;

namespace POE2FilterAudioImage {
    internal sealed partial class MotionEditor {
        readonly Polyline trajectory=new Polyline {Stroke=brass,StrokeThickness=3,StrokeDashArray=new DoubleCollection {3,3},IsHitTestVisible=false};
        readonly MatrixTransform matrix=new MatrixTransform();
        readonly Rectangle outline=new Rectangle {Stroke=gold,StrokeThickness=2,Fill=Brushes.Transparent,Cursor=Cursors.SizeAll};
        readonly Ellipse resize=new Ellipse {Width=24,Height=24,Fill=gold,Cursor=Cursors.SizeNWSE};
        readonly Ellipse rotate=new Ellipse {Width=24,Height=24,Fill=Brushes.LightSkyBlue,Cursor=Cursors.Hand};
        List<BitmapSource> frames=new List<BitmapSource>();
        int[] ends;
        int drag,mediaCycle;
        Point anchor,center;
        double originalAngle,originalScale;
        void BuildStage(){
            var v=alert.Visual??new Visual();
            var source=Application.Current.MainWindow==null?null:PresentationSource.FromVisual(Application.Current.MainWindow);
            double dpi=source==null?1:source.CompositionTarget.TransformToDevice.M11;
            image.Width=outline.Width=v.Width>0?v.Width/dpi:alert.Size;
            image.Height=outline.Height=v.Height>0?v.Height/dpi:alert.Size;
            image.Stretch=v.Width>0 && !v.Locked?Stretch.Fill:Stretch.Uniform;
            stage.Children.Add(trajectory);
            foreach(FrameworkElement element in new FrameworkElement[]{image,outline}) {
                element.RenderTransformOrigin=new Point(.5,.5);
                element.RenderTransform=matrix;
                Place(stage,element,(stage.Width-image.Width)/2,(stage.Height-image.Height)/2);
            }
            stage.Children.Add(resize);stage.Children.Add(rotate);
            rotate.ToolTip=T("Rotate","Girar");resize.ToolTip=T("Scale","Escala");
            stage.MouseLeftButtonDown+=(s,e)=>{
                rail.Focus();Mark();
                drag=e.OriginalSource==resize?2:e.OriginalSource==rotate?3:1;
                anchor=e.GetPosition(stage);
                center=new Point(stage.Width*motion.Value(0,ms)/100,stage.Height*motion.Value(1,ms)/100);
                originalScale=motion.Value(2,ms);originalAngle=motion.Value(3,ms);
                stage.CaptureMouse();
                if(e.OriginalSource==stage){
                    center=anchor;MoveStage(anchor);
                }
            };
            stage.MouseMove+=(s,e)=>{if(stage.IsMouseCaptured)MoveStage(e.GetPosition(stage));};
            stage.MouseLeftButtonUp+=delegate {stage.ReleaseMouseCapture();};
        }
        void MoveStage(Point point){
            Safe(delegate {
                if(drag==1){
                    track=0;
                    motion.Put(0,ms,100*(center.X+point.X-anchor.X)/stage.Width);
                    motion.Put(1,ms,100*(center.Y+point.Y-anchor.Y)/stage.Height);
                } else {
                    track=drag;
                    double val=drag==2?Math.Max(1,originalScale)*(point-center).Length/Math.Max(1,(anchor-center).Length)
                        :originalAngle+Vector.AngleBetween(anchor-center,point-center);
                    if(!double.IsNaN(val)) motion.Put(track,ms,val);
                }
                Paint();
            });
        }
        void DrawStage(){
            trajectory.Visibility=timer.IsEnabled?Visibility.Hidden:Visibility.Visible;
            if(!timer.IsEnabled) {
                trajectory.Points.Clear();
                for(int j=0;j<=96;j++) {
                    double t=motion.Length*(j/96.0);
                    trajectory.Points.Add(new Point(stage.Width*motion.Value(0,t)/100,stage.Height*motion.Value(1,t)/100));
                }
            }
            matrix.Matrix=Overlay.Transform(motion,ms,stage.Width,stage.Height);
            image.Opacity=alert.Alpha(elapsed,ms);
            if(ends!=null)image.Source=frames[Overlay.FrameAt(elapsed,ends,alert.Once)];
            var edge=matrix.Transform(new Point(image.Width/2,image.Height/2));
            var top=matrix.Transform(new Point(0,-image.Height/2));
            var up=matrix.Matrix.Transform(new Vector(0,-1));
            if(up.Length>0)up.Normalize();else up=new Vector(0,-1);
            Position(resize,edge);Position(rotate,top+up*45);
        }
        void Position(FrameworkElement knob,Point offset) {
            System.Windows.Controls.Canvas.SetLeft(knob,stage.Width/2+offset.X-12);
            System.Windows.Controls.Canvas.SetTop(knob,stage.Height/2+offset.Y-12);
        }
        // Keep a bounded, downsampled timeline for random-access scrubbing.
        async void LoadFrames(){
            try {
                var samples=new List<BitmapSource>();var times=new List<int>();
                int total=0;bool complete=true;
                int maxTime=Math.Max(alert.Duration,motion.Length);
                await Task.Run(delegate {
                    long bytes=0;int step=1,index=0;
                    MediaFrames.Decode(file,alert.Visual,480,false,(frame,delay)=>{
                        if(disposed)return false;
                        if(index==0)Dispatcher.BeginInvoke(new Action(delegate {if(!disposed && ends==null)image.Source=frame;}));
                        total=checked(total+delay);
                        if(index++%step==0){
                            samples.Add(frame);times.Add(total);
                            bytes+=(long)frame.PixelWidth*frame.PixelHeight*4;
                        } else times[times.Count-1]=total;
                        if(bytes>48*1024*1024 || samples.Count>900){
                            for(int i=samples.Count-1;i>=1;i--) if(i%2==1){
                                times[i-1]=times[i];times.RemoveAt(i);samples.RemoveAt(i);
                            }
                            step*=2;bytes=(long)samples.Count*frame.PixelWidth*frame.PixelHeight*4;
                        }
                        if(total>maxTime){complete=false;return false;}
                        return true;
                    });
                });
                if(disposed || samples.Count==0)return;
                frames=samples;ends=times.ToArray();
                mediaCycle=motion.Cycle=complete && total>0 && (samples.Count>1 || System.IO.Path.GetExtension(file).ToLowerInvariant()==".gif")?total:0;
                if(timer.IsEnabled) Paint();else Seek(ms);
            } catch(Exception e){if(!disposed)notice.Text=e.Message;}
        }
    }
}
