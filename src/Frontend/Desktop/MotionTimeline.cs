using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace POE2FilterAudioImage {
    internal sealed partial class MotionEditor {
        static void Place(Canvas c,UIElement child,double x,double y){
            Canvas.SetLeft(child,x);Canvas.SetTop(child,y);c.Children.Add(child);
        }
        static void LineOn(Canvas c,double x,double y,double x2,double y2,Brush color) {
            c.Children.Add(new Line {X1=x,Y1=y,X2=x2,Y2=y2,Stroke=color,IsHitTestVisible=false});
        }
        static double Limit(double n,double a,double b){return Math.Max(a,Math.Min(b,n));}
        double Span {get{return Math.Max(1,rail.ActualWidth-141);}}
        double X(int time){return 127+time*Span/motion.Length;}
        int Time(double x){return (int)Math.Round(Limit((x-127)/Span,0,1)*motion.Length);}
        MotionKey dragKey;
        bool scrub,dragRecorded;
        Rectangle head;
        void BuildRail(){
            rail.Focusable=true;
            rail.SizeChanged+=delegate {DrawRail();};
            rail.MouseLeftButtonDown+=(s,e)=>{
                rail.Focus();var p=e.GetPosition(rail);
                int i=(int)(p.Y/31)-1;
                if(i>=0 && i<5) track=i;
                if(p.X<118){Pause();Paint();return;}
                var k=i<0?null:motion.Tracks[track].OrderBy(a=>Math.Abs(X(a.Time)-p.X)).FirstOrDefault();
                if(k!=null && Math.Abs(X(k.Time)-p.X)<8) {
                    Seek(k.Time);dragKey=k;
                } else {
                    Seek(Time(p.X));scrub=true;
                    if(e.ClickCount==2 && i>=0) Safe(()=>Add(track));
                }
                rail.CaptureMouse();
            };
            rail.MouseMove+=(s,e)=>{
                if(!rail.IsMouseCaptured)return;
                int t=Time(e.GetPosition(rail).X);
                if(dragKey!=null && !motion.Tracks[track].Any(k=>k.Time==t)){
                    if(!dragRecorded){Mark();dragRecorded=true;}
                    dragKey.Time=t;motion.Tracks[track].Sort((a,b)=>a.Time.CompareTo(b.Time));Seek(t);
                } else if(scrub) Seek(t);
            };
            rail.MouseLeftButtonUp+=delegate {rail.ReleaseMouseCapture();};
            rail.LostMouseCapture+=delegate {dragKey=null;scrub=false;dragRecorded=false;};
            rail.ToolTip=T("Double-click to add a key. Drag to move. Ctrl+C / Ctrl+V to copy and paste.","Clique duas vezes para criar um ponto. Arraste para mover. Ctrl+C / Ctrl+V para copiar e colar.");
        }
        void DrawRail(){
            if(timer.IsEnabled && head!=null){Canvas.SetLeft(head,X(ms));return;}
            rail.Children.Clear();
            for(int j=0;j<=4;j++) {
                int t=(int)(motion.Length*(j/4.0));
                LineOn(rail,X(t),26,X(t),186,brass);
                Place(rail,Label(t+" ms"),X(t)-(j==4?68:13),0);
            }
            Place(rail,Label(T("Timeline","Linha do tempo")),0,0);
            for(int i=0;i<5;i++){
                double y=31*(i+1);
                if(track==i)Place(rail,new Rectangle {Width=rail.ActualWidth,Height=30,Fill=Ink("#453927")},0,y);
                LineOn(rail,0,y,rail.ActualWidth,y,brass);
                Place(rail,Label(names[i]),0,y+3);
                foreach(var k in motion.Tracks[i])Place(rail,new Rectangle {Width=10,Height=10,Fill=track==i && k.Time==ms?Brushes.White:gold,
                    RenderTransform=new RotateTransform(45,5,5),Cursor=Cursors.SizeWE},X(k.Time)-5,y+10);
            }
            foreach(int t in new[]{motion.Entry,motion.Length-motion.Exit})LineOn(rail,X(t),26,X(t),186,Ink("#BC8752"));
            head=new Rectangle {Fill=Brushes.LightSkyBlue,Width=1,Height=160};
            Place(rail,head,X(ms),26);
        }
        void Add(int i){
            double value;
            if(!double.TryParse(fields[i].Text,out value) || !MotionKey.Between(value,-100000,100000)) throw new FormatException(names[i]);
            Mark();track=i;motion.Put(i,ms,value);Paint();
        }
        void Numeric(TextBox box,Action apply) {
            box.Height=30;box.VerticalContentAlignment=VerticalAlignment.Center;
            box.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){rail.Focus();e.Handled=true;}};
            string previous=null;
            box.GotKeyboardFocus+=delegate {if(timer.IsEnabled){Pause();Paint();}previous=box.Text;};
            box.LostKeyboardFocus+=delegate {if(previous!=box.Text && !updating) Safe(apply);};
        }
        void CommitFields(){
            int n=int.Parse(lengthBox.Text),a=int.Parse(entry.Text),b=int.Parse(exit.Text);
            if(n<1 || n>86400000 || a<0 || b<0 || (long)a+b>n || motion.Tracks.Any(t=>t.Any(k=>k.Time>n))) {
                Refresh();throw new InvalidOperationException(T("Check length, keys and phase times.","Confira a duração, os pontos e as etapas."));
            }
            if(n==motion.Length && a==motion.Entry && b==motion.Exit)return;
            Mark();motion.Length=n;motion.Entry=a;motion.Exit=b;Refresh();
        }
        bool adjusting,adjusted;
        double previousX,adjustValue;
        int adjustTime;

        void BeginAdjustment(int index,double x) {
            rail.Focus();
            Pause();
            previousX=x;
            adjustTime=ms;
            adjustValue=motion.Value(index,ms);
            adjusting=true;
            adjusted=false;
        }
        void Adjust(int index,double x,ModifierKeys modifiers) {
            if(!adjusting) return;
            double distance=x-previousX;
            if(distance==0 || (!adjusted && Math.Abs(distance)<SystemParameters.MinimumHorizontalDragDistance)) return;
            previousX=x;
            double rate=(modifiers&ModifierKeys.Shift)!=0 ? .1 :
                (modifiers&ModifierKeys.Control)!=0 ? 10 : 1;
            double step=index<2 ? .1 : 1;
            if(!adjusted) {
                if(motion.Tracks[index].Count>=1024 && !motion.Tracks[index].Any(k=>k.Time==adjustTime))
                    throw new InvalidOperationException("1024 keyframes");
                Mark();
                adjusted=true;
            }
            track=index;
            adjustValue=motion.Put(index,adjustTime,Math.Round(adjustValue+distance*step*rate,2)).Value;
            Paint();
        }
        void AttachAdjustment(TextBlock label,int index) {
            label.Cursor=Cursors.SizeWE;
            label.Background=Brushes.Transparent;
            label.ToolTip=T("Drag horizontally · Shift for precision · Ctrl for speed",
                "Arraste na horizontal · Shift para precisão · Ctrl para acelerar");
            label.MouseLeftButtonDown+=(s,e)=>{
                if(!label.CaptureMouse()) return;
                BeginAdjustment(index,e.GetPosition(this).X);
                e.Handled=true;
            };
            label.MouseMove+=(s,e)=>{
                if(!label.IsMouseCaptured) return;
                if(e.LeftButton!=MouseButtonState.Pressed) {label.ReleaseMouseCapture();return;}
                Safe(()=>Adjust(index,e.GetPosition(this).X,Keyboard.Modifiers));
            };
            label.MouseLeftButtonUp+=(s,e)=>{
                if(label.IsMouseCaptured) label.ReleaseMouseCapture();
                e.Handled=true;
            };
            label.LostMouseCapture+=delegate {adjusting=false;};
        }
        void BuildOptions(){
            Section(T("Transform","Transformação"));
            options.Children.Add(Strip(Label(T("Time (ms)","Tempo (ms)")),timeBox));
            Numeric(timeBox,()=>Seek(int.Parse(timeBox.Text)));
            for(int i=0;i<5;i++) {
                int index=i;
                var field=fields[i]=new TextBox();
                var row=new DockPanel();
                var button=Btn("+ ◆",()=>Add(index));button.Width=60;
                DockPanel.SetDock(button,Dock.Right);row.Children.Add(button);
                var title=Label(names[i]);title.Width=125;AttachAdjustment(title,index);row.Children.Add(title);row.Children.Add(field);
                options.Children.Add(row);Numeric(field,()=>Add(index));
            }
            Section(T("Graph Editor","Editor de curvas"));
            options.Children.Add(segment);options.Children.Add(Box(graph));
            graph.SizeChanged+=delegate{DrawGraph();};
            graph.MouseMove+=MoveHandle;
            graph.MouseLeftButtonUp+=delegate{graph.ReleaseMouseCapture();};
            options.Children.Add(Strip(Btn("Easy Ease · F9",()=>Ease(0)),Btn("Linear",()=>Ease(1))));
            options.Children.Add(Strip(Btn("Ease In",()=>Ease(2)),Btn("Ease Out",()=>Ease(3))));
            options.Children.Add(Strip(Btn("Bounce",()=>Ease(4)),Btn("Elastic",()=>Ease(5))));
            Section(T("Timing · ms","Tempo · ms"));
            mode.ItemsSource=new[]{T("Fixed entry and exit","Entrada e saída fixas"),T("Absolute","Absoluto"),T("Proportional","Proporcional")};
            options.Children.Add(mode);
            sync.Content=T("Sync with media loops","Sincronizar com ciclos da mídia");options.Children.Add(sync);
            mode.SelectionChanged+=delegate {if(!updating){Mark();motion.Mode=mode.SelectedIndex;Seek(ms);}};
            sync.Click+=delegate {Mark();motion.Sync=sync.IsChecked==true;Seek(ms);};
            options.Children.Add(Strip(Label(T("Length","Duração")),Label(T("Entry","Entrada")),Label(T("Exit","Saída"))));
            options.Children.Add(Strip(lengthBox,entry,exit));
            foreach(var box in new[]{lengthBox,entry,exit})Numeric(box,CommitFields);
            options.Children.Add(Btn(T("Clear all tracks","Limpar todas as trilhas"),()=>{Mark();motion=Motion.New(alert.Duration);Refresh();}));
        }
        MotionKey left,right;
        bool outgoing;
        void Ease(int kind){
            var list=motion.Tracks[track];
            var key=list.Find(k=>k.Time==ms);
            if(key==null && left==null) return;
            Mark();
            var a=key??left;var b=key??right;
            if(kind==1 || kind>=4) {
                if(a==list.Last() && list.Count>1)a=list[list.Count-2];
                a.Curve=kind==1?1:kind-2;
            } else {
                if(kind!=2){a.Curve=0;a.OutX=.4;a.OutY=0;}
                if(kind!=3){
                    b.InX=.4;b.InY=0;
                    int i=list.IndexOf(b);if(i>0)list[i-1].Curve=0;
                }
            }
            Paint();
        }
        double GWidth {get{return Math.Max(1,graph.ActualWidth-34);}}
        double Gy(double v){return 126-v*84;}
        void Handle(bool start,double x,double y){
            LineOn(graph,start?17:GWidth+17,Gy(start?0:1),x,y,brass);
            var dot=new Ellipse {Width=13,Height=13,Fill=gold,Cursor=Cursors.Hand};
            dot.MouseLeftButtonDown+=delegate {Mark();outgoing=start;graph.CaptureMouse();};
            Place(graph,dot,x-6.5,y-6.5);
        }
        void MoveHandle(object sender,MouseEventArgs e){
            if(!graph.IsMouseCaptured || left==null)return;
            var p=e.GetPosition(graph);
            double x=Limit((p.X-17)/GWidth,0,1),y=Limit((126-p.Y)/84,-.4,1.4);
            left.Curve=0;
            if(outgoing){left.OutX=x;left.OutY=y;}else{right.InX=1-x;right.InY=1-y;}
            Paint();
        }
        void DrawGraph(){
            if(timer.IsEnabled)return;
            graph.Children.Clear();left=right=null;
            var list=motion.Tracks[track];
            if(list.Count<2){segment.Text=T("Add two keys on ","Adicione dois pontos em ")+names[track];return;}
            int i=list.FindLastIndex(k=>k.Time<=ms);
            i=Math.Max(0,Math.Min(list.Count-2,i));left=list[i];right=list[i+1];
            segment.Text=names[track]+"   "+left.Time+" – "+right.Time+" ms";
            for(int j=0;j<=4;j++){
                double x=17+GWidth*j/4;
                LineOn(graph,x,0,x,168,brass);
                LineOn(graph,17,Gy(j*.25),17+GWidth,Gy(j*.25),brass);
            }
            var curve=new Polyline {Stroke=ivory,StrokeThickness=2};
            for(int j=0;j<=100;j++)curve.Points.Add(new Point(17+GWidth*j/100,Gy(left.Ease(right,j*.01))));
            graph.Children.Add(curve);
            Handle(true,17+GWidth*left.OutX,Gy(left.OutY));
            Handle(false,17+GWidth*(1-right.InX),Gy(1-right.InY));
        }
    }
}
