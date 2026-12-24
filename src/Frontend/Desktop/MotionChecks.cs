using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace POE2FilterAudioImage {
    internal sealed partial class MotionEditor {
        static void CheckSoundPreview(Alert alert,string dir) {
            var wav=Path.Combine(dir,"silent-preview.wav");
            using(var output=new NAudio.Wave.WaveFileWriter(wav,new NAudio.Wave.WaveFormat(48000,16,1)))
                output.Write(new byte[288000],0,288000);
            var editor=new MotionEditor(alert,Path.Combine(dir,alert.Media),()=>wav);
            try {
                editor.Refresh();
                for(int attempt=0;attempt<2;attempt++) {
                    editor.Test(true);
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    while(editor.test.Started<=attempt && watch.ElapsedMilliseconds<8000) {
                        editor.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background,new Action(delegate {}));
                        System.Threading.Thread.Sleep(10);
                    }
                    if(editor.test.Started!=attempt+1 || editor.audioPlayer==null ||
                       editor.audioPlayer.PlaybackState!=NAudio.Wave.PlaybackState.Playing)
                        throw new Exception("Sound preview failed "+editor.notice.Text);
                }
                editor.Test(false);
                if(editor.audioReader!=null || editor.audioPlayer!=null) throw new Exception("Silent preview");
                editor.Test(true);
            } finally {editor.Close();}
            if(editor.audioReader!=null || editor.audioPlayer!=null || editor.test.ActiveCount!=0)
                throw new Exception("Preview cleanup");
            using(File.Open(wav,FileMode.Open,FileAccess.Read,FileShare.None)) {}
        }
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
            editor.Seek(173);
            int count=editor.motion.Tracks[2].Count, history=editor.undo.Count;
            double initial=editor.motion.Value(2,173);
            editor.BeginAdjustment(2,0);
            editor.Adjust(2,0,System.Windows.Input.ModifierKeys.None);
            if(editor.undo.Count!=history) throw new Exception("Click changed transform");
            editor.Adjust(2,10,System.Windows.Input.ModifierKeys.None);
            editor.Adjust(2,20,System.Windows.Input.ModifierKeys.Shift);
            editor.Adjust(2,21,System.Windows.Input.ModifierKeys.Control);
            editor.adjusting=false;
            if(editor.motion.Tracks[2].Count!=count+1 || editor.undo.Count!=history+1 ||
                Math.Abs(editor.motion.Value(2,173)-initial-21)>.01) throw new Exception("Transform drag");
            editor.History(editor.undo,editor.redo);
            if(editor.motion.Tracks[2].Count!=count) throw new Exception("Drag undo");
            editor.Seek(200);
            try { editor.Test(true);throw new Exception("Missing sound"); }
            catch(FileNotFoundException) {}
            editor.image.Source=MediaFrames.First(editor.file,null);
            var root=(FrameworkElement)editor.Content;
            root.Measure(new Size(1170,770));root.Arrange(new Rect(0,0,1170,770));root.UpdateLayout();
            editor.Paint();root.UpdateLayout();
            var surface=new RenderTargetBitmap(1170,770,96,96,PixelFormats.Pbgra32);
            surface.Render(root);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(surface));
            using(var f=File.Create("obj/animation-editor.png"))png.Save(f);
            editor.Close();
            if(Environment.GetEnvironmentVariable("POE_CHECK_SOUND")=="1") CheckSoundPreview(alert,dir);
            var watch=System.Diagnostics.Stopwatch.StartNew();
            double sum=0;
            for(int i=0;i<6000;i++)sum+=Overlay.Transform(m,i%2000,1920,1080).OffsetX;
            if(double.IsNaN(sum))throw new Exception("Transform");
            File.WriteAllText("obj/animation-timing.txt",watch.ElapsedMilliseconds+" ms / 6000 transforms");
            return m;
        }
    }
}
