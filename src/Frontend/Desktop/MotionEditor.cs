using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Markup;

namespace POE2FilterAudioImage {
    internal sealed partial class MotionEditor : Window {
        readonly Alert alert;
        readonly string file;
        readonly Func<string> resolveAudio;
        NAudio.Wave.WasapiOut audioPlayer;
        NAudio.Wave.AudioFileReader audioReader;
        Motion motion;
        readonly Stack<Motion> undo=new Stack<Motion>(),redo=new Stack<Motion>();
        readonly Overlay test=new Overlay();
        readonly Canvas stage=new Canvas {Background=Ink("#141518"),ClipToBounds=true};
        readonly Canvas rail=new Canvas {Background=Ink("#111113"),ClipToBounds=true};
        readonly Canvas graph=new Canvas {Background=Ink("#101012"),Height=168,ClipToBounds=true};
        readonly Image image=new Image();
        readonly TextBlock notice=Label(""),clock=Label(""),segment=Label("");
        readonly StackPanel options=new StackPanel();
        readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(16)};
        readonly Stopwatch watch=new Stopwatch();
        readonly TextBox[] fields=new TextBox[5];
        readonly TextBox entry=new TextBox(),exit=new TextBox(),timeBox=new TextBox(),lengthBox=new TextBox();
        readonly ComboBox mode=new ComboBox();
        readonly CheckBox sync=new CheckBox();
        readonly string[] names={"X (%)","Y (%)",T("Scale %","Escala %"),T("Rotation °","Rotação °"),T("Opacity %","Opacidade %")};
        int track=2,ms,elapsed,origin;
        bool updating;
        volatile bool disposed;
        Button play;
        static string T(string en,string pt){return L.Text(en,pt);}
        static Brush Ink(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
        static readonly Brush gold=Ink("#DBB873"),ivory=Ink("#F4E9D1"),brass=Ink("#725632");
        static TextBlock Label(string s) {
            return new TextBlock {Text=s,Foreground=ivory,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,2,5,2),TextTrimming=TextTrimming.CharacterEllipsis};
        }
        void Safe(Action action) {
            try {notice.Text="";action();}
            catch(Exception e){notice.Text=e.Message;notice.ToolTip=e.Message;}
        }
        Button Btn(string name,Action action) {
            var b=new Button {Content=name,FontSize=14,Height=32,MinWidth=39,Margin=new Thickness(2),Padding=new Thickness(6,0,6,0)};
            b.Click+=delegate {Safe(action);};
            return b;
        }
        static UniformGrid Strip(params UIElement[] items) {
            var row=new UniformGrid {Rows=1,Columns=items.Length};
            foreach(var item in items) row.Children.Add(item);
            return row;
        }
        static Border Box(UIElement child) {
            return new Border {Child=child,BorderBrush=brass,BorderThickness=new Thickness(1),Margin=new Thickness(3),Padding=new Thickness(4),Background=Ink("#100F0F")};
        }
        void Section(string title) {
            var t=Label(title);t.Foreground=gold;t.FontSize=17;t.FontWeight=FontWeights.Bold;
            t.Margin=new Thickness(6,14,0,6);options.Children.Add(t);
        }
        internal static bool Edit(Window owner,Alert a,string path,Func<string> audio) {
            if(!File.Exists(path)) throw new FileNotFoundException(T("Choose media first.","Selecione a mídia primeiro."));
            var editor=new MotionEditor(a,path,audio){Owner=owner};
            if(editor.ShowDialog()!=true) return false;
            a.Animation=editor.motion.Active?editor.motion:null;
            return true;
        }
        internal MotionEditor(Alert source,string path,Func<string> audio=null) {
            resolveAudio=audio;
            alert=source.Snapshot();file=path;
            mediaCycle=alert.Animation==null?0:alert.Animation.Cycle;
            motion=alert.Animation==null?Motion.New(alert.Duration):alert.Animation.Copy();
            alert.Animation=motion;
            Title=T("Animation Editor","Editor de animação")+"  ·  "+alert.Media;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Width=Math.Min(1320,SystemParameters.WorkArea.Width*.96);
            Height=Math.Min(890,SystemParameters.WorkArea.Height*.94);
            MinWidth=Math.Min(900,Width);MinHeight=Math.Min(620,Height);
            Background=Ink("#090909");FontFamily=new FontFamily("Palatino Linotype");FontSize=15;
            using(var stream=typeof(MotionEditor).Assembly.GetManifestResourceStream("Theme.xaml"))
                Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
            var root=new DockPanel {Margin=new Thickness(6)};Content=root;
            var footer=new DockPanel();
            var actions=new StackPanel {Orientation=Orientation.Horizontal};
            actions.Children.Add(Btn(T("Overlay test","Testar overlay"),()=>Test(false)));
            actions.Children.Add(Btn(T("Overlay test with audio","Testar overlay com áudio"),()=>Test(true)));
            actions.Children.Add(Btn(T("Cancel","Cancelar"),Close));
            actions.Children.Add(Btn(T("Save","Salvar"),()=>{
                    CommitFields();
                    if(motion.Active && motion.Sync && alert.Once && ends==null)
                        throw new InvalidOperationException(T("Wait for the media preview before syncing.","Aguarde a prévia da mídia antes de sincronizar."));
                    motion.Validate();DialogResult=true;
                }));
            foreach(Button button in actions.Children) {
                button.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                button.MinWidth=button.DesiredSize.Width+28;
            }
            DockPanel.SetDock(actions,Dock.Right);footer.Children.Add(actions);footer.Children.Add(notice);
            DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
            var scroll=new ScrollViewer {Content=options,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var inspector=new DockPanel();
            var shortcuts=Strip(Btn(T("Transform","Ajustes"),scroll.ScrollToTop),Btn(T("Curves","Curvas"),()=>graph.BringIntoView()),
                Btn("Presets",scroll.ScrollToEnd));
            DockPanel.SetDock(shortcuts,Dock.Top);inspector.Children.Add(shortcuts);inspector.Children.Add(scroll);
            var side=Box(inspector);
            side.Width=350;DockPanel.SetDock(side,Dock.Right);root.Children.Add(side);
            var timeline=Box(rail);timeline.Height=202;DockPanel.SetDock(timeline,Dock.Bottom);root.Children.Add(timeline);
            play=Btn(T("Play","Reproduzir"),Play);
            var transport=Strip(Btn(T("Undo","Desfazer"),()=>History(undo,redo)),Btn(T("Redo","Refazer"),()=>History(redo,undo)),
                Btn("│◀",()=>Seek(0)),play,clock,Btn(T("Delete","Excluir"),Delete));
            DockPanel.SetDock(transport,Dock.Bottom);root.Children.Add(transport);
            stage.Width=SystemParameters.PrimaryScreenWidth;stage.Height=SystemParameters.PrimaryScreenHeight;
            root.Children.Add(Box(new Viewbox {Child=stage,Stretch=Stretch.Uniform}));
            notice.Text=T("Drag to move · Gold handle to scale · Blue handle to rotate","Arraste para mover · Dourado para escala · Azul para girar");
            BuildStage();BuildOptions();BuildLibrary();BuildRail();
            PreviewKeyDown+=Keys;
            timer.Tick+=delegate {
                elapsed=Math.Min(alert.Duration,origin+(int)watch.ElapsedMilliseconds);
                ms=(int)Math.Round(motion.At(elapsed,alert.Duration,alert.Once?motion.Cycle:0));
                if(elapsed>=alert.Duration) Pause();
                Paint();
            };
            test.Error=message=>{ReleaseSound();notice.Text=message;notice.ToolTip=message;};
            Closed+=delegate {disposed=true;Pause();test.CloseAll();ReleaseSound();};
            Loaded+=delegate {Refresh();LoadFrames();};
        }
        void ReleaseSound() {
            var old=audioPlayer;audioPlayer=null;
            var reader=audioReader;audioReader=null;
            try { if(old!=null) old.Dispose(); }
            finally { if(reader!=null) reader.Dispose(); }
        }
        void Test(bool withAudio) {
            Pause();Paint();test.StopAll();ReleaseSound();
            var copy=alert.Snapshot();
            copy.Animation=motion.Copy();
            if(!withAudio) {test.Show(copy,file);return;}
            string path=resolveAudio==null?null:resolveAudio();
            if(!File.Exists(path)) throw new FileNotFoundException(T("Choose an available alert sound.","Selecione um som de alerta disponível."));
            try {
                audioReader=new NAudio.Wave.AudioFileReader(path);
                var current=audioPlayer=new NAudio.Wave.WasapiOut(NAudio.CoreAudioApi.AudioClientShareMode.Shared,false,50);
                current.PlaybackStopped+=(s,e)=>Dispatcher.BeginInvoke(new Action(delegate {
                    if(current!=audioPlayer) return;
                    ReleaseSound();
                    if(e.Exception!=null) notice.Text=e.Exception.Message;
                }));
                current.Init(audioReader);
                test.Show(copy,file,()=>{if(current==audioPlayer) current.Play();});
            } catch {ReleaseSound();throw;}
        }
        void Pause(){timer.Stop();watch.Stop();play.Content=T("Play","Reproduzir");}
        void Play(){
            if(timer.IsEnabled){Pause();Paint();return;}
            rail.Focus();
            if(elapsed>=alert.Duration) elapsed=0;
            origin=elapsed;watch.Restart();timer.Start();play.Content=T("Pause","Pausar");
        }
        void Seek(int position){
            Pause();ms=Math.Max(0,Math.Min(motion.Length,position));
            int duration=alert.Once && motion.Sync && motion.Cycle>0?Math.Min(alert.Duration,motion.Cycle):alert.Duration;
            int lo=0,hi=duration;
            while(lo<hi) {
                int mid=(lo+hi)/2;
                if(motion.Map(mid,duration)<ms) lo=mid+1; else hi=mid;
            }
            elapsed=lo;Paint();
        }
        void Mark(){
            Pause();undo.Push(motion.Copy());redo.Clear();
            if(undo.Count>80) {
                var keep=undo.Take(64).Reverse().ToArray();undo.Clear();
                foreach(var m in keep) undo.Push(m);
            }
        }
        void History(Stack<Motion> from,Stack<Motion> to) {
            if(from.Count==0)return;
            to.Push(motion);motion=from.Pop();Refresh();
        }
        void Refresh(){
            updating=true;motion.Cycle=mediaCycle;alert.Animation=motion;
            mode.SelectedIndex=motion.Mode;sync.IsChecked=motion.Sync;
            entry.Text=motion.Entry.ToString();exit.Text=motion.Exit.ToString();lengthBox.Text=motion.Length.ToString();
            updating=false;Seek(ms);
        }
        void Paint(){
            clock.Text=ms+" ms";clock.ToolTip=elapsed+" / "+alert.Duration+" ms";
            if(!timeBox.IsKeyboardFocused) timeBox.Text=ms.ToString();
            for(int i=0;i<5;i++) if(!fields[i].IsKeyboardFocused) fields[i].Text=motion.Value(i,ms).ToString("0.##");
            DrawStage();DrawRail();DrawGraph();
        }
        void Delete(){
            var k=motion.Tracks[track].Find(x=>x.Time==ms);
            if(k!=null){Mark();motion.Tracks[track].Remove(k);Paint();}
        }
        MotionKey clipboard;
        void Keys(object sender,KeyEventArgs e) {
            if(adjusting) {e.Handled=true;return;}
            if(e.OriginalSource is TextBox || Keyboard.FocusedElement is TextBox) return;
            bool ctrl=(Keyboard.Modifiers&ModifierKeys.Control)!=0;
            bool shift=(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
            if(e.Key==Key.Space) Play();
            else if(e.Key==Key.Delete) Delete();
            else if(e.Key==Key.F9) Ease(shift?(ctrl?3:2):0);
            else if(ctrl && e.Key==Key.Z) History(undo,redo);
            else if(ctrl && e.Key==Key.Y) History(redo,undo);
            else if(ctrl && e.Key==Key.C) {var k=motion.Tracks[track].Find(x=>x.Time==ms);if(k!=null)clipboard=k.Copy();}
            else if(ctrl && e.Key==Key.V && clipboard!=null) Safe(delegate {
                Mark();var k=motion.Put(track,ms,clipboard.Value);
                k.InX=clipboard.InX;k.OutX=clipboard.OutX;k.InY=clipboard.InY;k.OutY=clipboard.OutY;k.Curve=clipboard.Curve;Paint();
            });
            else return;
            e.Handled=true;
        }
    }
}
