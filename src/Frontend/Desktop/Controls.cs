using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;

namespace POE2FilterAudioImage.Desktop {
    internal sealed class GoldSlider : Slider {
        public GoldSlider() { SetResourceReference(StyleProperty,typeof(Slider)); }
        internal double End {
            get {
                var track=Template.FindName("PART_Track",this) as System.Windows.Controls.Primitives.Track;
                if(track==null || track.Thumb==null) return 0;
                double left=track.TranslatePoint(new Point(),this).X;
                double width=track.Thumb.ActualWidth;
                return left+width/2+(track.ActualWidth-width)*(Value-Minimum)/Math.Max(double.Epsilon,Maximum-Minimum);
            }
        }
        protected override void OnValueChanged(double oldValue,double newValue) {
            base.OnValueChanged(oldValue,newValue);
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc) {
            base.OnRender(dc);
            if(ActualWidth<43) return;
            double y=ActualHeight/2;
            dc.DrawRoundedRectangle(Brushes.Black,new Pen(Brushes.DarkGoldenrod,1),new Rect(2,y-8,ActualWidth-4,16),8,8);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(40,37,32)),null,new Rect(6,y-4,ActualWidth-12,8),4,4);
            var gold=new LinearGradientBrush(Color.FromRgb(246,213,134),Color.FromRgb(134,93,33),90);
            dc.PushClip(new RectangleGeometry(new Rect(0,0,End,ActualHeight)));
            dc.DrawRoundedRectangle(gold,null,new Rect(6,y-4,ActualWidth-12,8),4,4);
            dc.Pop();
        }
    }

    internal sealed class MediaPane : Grid {
        internal readonly Image Picture=new Image { Height=148, RenderTransformOrigin=new Point(.5,.5) };
        readonly TextBlock hint=new TextBlock {HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,FontSize=14};
        internal readonly Button Play=new Button {Width=150,Height=38,FontSize=14};
        readonly bool pt;
        PreviewPlayback player;
        internal BitmapSource Original {get;private set;}
        internal Action<BitmapSource> LoadedImage;
        internal Func<BitmapSource,BitmapSource> Transform;
        internal void Redraw() {
            if(Original!=null) Picture.Source=Transform==null?Original:Transform(Original);
        }
        internal void Pause() { if(player!=null && !player.Paused) Toggle(); }
        internal bool Ready { get; private set; }
        int version;
        string path;
        string StartLabel { get {return pt?"REPRODUZIR":"PLAY";} }
        internal static string[] Files(string folder) {
            string[] extensions={".gif",".jpg",".jpeg",".png",".bmp",".webp",".mov",".mp4",".webm",".mkv"};
            try {
                return Directory.GetFiles(folder).Where(f=>extensions.Contains(Path.GetExtension(f),StringComparer.OrdinalIgnoreCase))
                    .Select(f=>Path.GetFileName(f)).OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToArray();
            } catch(IOException) {return new string[0];}
              catch(UnauthorizedAccessException) {return new string[0];}
        }
        internal MediaPane(bool portuguese) {
            pt=portuguese;
            var frame=new Grid {ClipToBounds=true,Height=160,Background=Brushes.Black};
            frame.Children.Add(Picture);frame.Children.Add(hint);
            RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            Children.Add(new Border {BorderBrush=new SolidColorBrush(Color.FromRgb(89,72,42)),BorderThickness=new Thickness(1),Child=frame});
            Play.Margin=new Thickness(0,5,0,0);
            SetRow(Play,1); Children.Add(Play);
            Play.Click+=delegate {Toggle();};
        }
        internal void Stop() {
            version++;
            if(player!=null) player.Stopped=true;
            player=null;
        }
        void Error(Exception ex) {
            Picture.Source=Original=null;
            hint.Text=pt?"Prévia indisponível":"Preview unavailable";
            hint.ToolTip=ex.Message; Ready=true;
            Play.IsEnabled=false;
        }
        internal async void ShowFile(string file) {
            Stop();
            int request=version;
            Ready=false;
            path=file;
            Play.Content=StartLabel;
            Play.IsEnabled=false;
            Play.Visibility=Visibility.Collapsed;
            Picture.Source=Original=null;
            hint.ToolTip=null;
            if(file==null) {
                Ready=true;
                hint.Text=pt?"Sem mídias em Images":"No media in Images";
                return;
            }
            hint.Text=pt?"Carregando…":"Loading…";
            try {
                var image=await Task.Run(()=>MediaFrames.First(file,null)).ConfigureAwait(false);
                Dispatcher.Invoke(new Action(delegate {
                    if(version!=request) return;
                    Original=image;hint.Text=""; Ready=true;
                    if(LoadedImage!=null) LoadedImage(image);
                    Redraw();
                    if(MediaFrames.External(file) || Path.GetExtension(file).Equals(".gif",StringComparison.OrdinalIgnoreCase)) {
                        Play.IsEnabled=true; Play.Visibility=Visibility.Visible;
                    }
                }));
            } catch(Exception e) {
                Dispatcher.Invoke(new Action(delegate {if(version==request) Error(e);}));
            }
        }
        internal void Toggle() {
            if(!Play.IsEnabled) return;
            if(player==null) {
                int request=version;
                player=new PreviewPlayback();
                player.Start(path,Dispatcher,frame=>{Original=frame;Redraw();},error=>{
                    if(request!=version) return;
                    player=null; Play.Content=StartLabel;
                    if(error!=null) Error(error);
                });
            } else player.Paused=!player.Paused;
            Play.Content=player.Paused?StartLabel:(pt?"PAUSAR":"PAUSE");
        }
    }
}
