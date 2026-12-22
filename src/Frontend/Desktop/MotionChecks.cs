using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace POE2FilterAudioImage {
    internal sealed partial class MotionEditor {
        internal static Motion CheckMotion(Alert a,string dir) {
            var m=Motion.New(2000);m.Entry=400;m.Exit=600;
            if(m.Map(200,500)!=400 || m.Map(300,500)!=1600 || m.Map(3500,4000)!=1500)throw new Exception("Fixed timing");
            m.Mode=1;
            if(m.Map(350,4000)!=350 || m.Map(100,500)!=400)throw new Exception("Absolute timing");
            m.Mode=2;m.Sync=true;
            if(m.At(1250,4000,1000)!=500)throw new Exception("Loop timing");
            m.Sync=false;m.Mode=0;
            MotionPreset.Apply(m,0,0,0);
            MotionPreset.Apply(m,0,2,0);
            MotionPreset.Apply(m,2,5,0);
            MotionPreset.Apply(m,1,4,0);
            var alert=a.Snapshot();alert.Animation=m;alert.Opacity=50;
            if(m.Value(2,200)<110 || m.Value(0,400)!=50 || alert.Alpha(0,0)!=.5 || alert.Alpha(2000,2000)!=0)
                throw new Exception("Motion tracks");
            var file=Path.Combine(dir,"example.poeanim");
            new MotionPreset {Name="Example",Animation=m}.Save(file);
            m=MotionPreset.Load(file).Animation;
            var bad=m.Copy();bad.Tracks[0][0].Value=double.NaN;
            try {bad.Validate();throw new Exception("Invalid key");}catch(InvalidDataException){}
            for(int phase=0;phase<3;phase++)for(int effect=0;effect<(phase==1?5:6);effect++){
                var testMotion=Motion.New(2100);
                MotionPreset.Apply(testMotion,phase,effect,0);
                testMotion.Validate();
                if(!testMotion.Active)throw new Exception("Missing effect");
            }
            var editor=new MotionEditor(alert,Path.Combine(dir,a.Media));
            editor.Refresh();editor.Seek(200);editor.Mark();editor.motion.Tracks[2].Clear();
            editor.History(editor.undo,editor.redo);
            if(editor.motion.Tracks[2].Count!=3)throw new Exception("Undo");
            editor.Ease(1);
            if(editor.motion.Tracks[2][1].Curve!=1)throw new Exception("Linear");
            editor.Ease(0);
            if(editor.motion.Tracks[2][1].Curve!=0)throw new Exception("Easy Ease");
            editor.image.Source=MediaFrames.First(editor.file,null);
            var root=(FrameworkElement)editor.Content;
            root.Measure(new Size(1170,770));root.Arrange(new Rect(0,0,1170,770));root.UpdateLayout();
            editor.Paint();root.UpdateLayout();
            var surface=new RenderTargetBitmap(1170,770,96,96,PixelFormats.Pbgra32);
            surface.Render(root);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(surface));
            using(var f=File.Create("obj/animation-editor.png"))png.Save(f);
            editor.Close();
            var watch=System.Diagnostics.Stopwatch.StartNew();
            double sum=0;
            for(int i=0;i<6000;i++)sum+=Overlay.Transform(m,i%2000,1920,1080).OffsetX;
            if(double.IsNaN(sum))throw new Exception("Transform");
            File.WriteAllText("obj/animation-timing.txt",watch.ElapsedMilliseconds+" ms / 6000 transforms");
            return m;
        }
    }
}
