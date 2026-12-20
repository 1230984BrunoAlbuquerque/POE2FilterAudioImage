using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace POE2FilterAudioImage {
    internal sealed class VisualEditor : StackPanel {
        readonly TextBox w=new TextBox { Width=76 }, h=new TextBox { Width=76 };
        readonly TextBox hex=new TextBox { Width=90 };
        readonly Border swatch=new Border { Width=26, Height=20 };
        readonly CheckBox locked=new CheckBox { Content=L.Text("Lock aspect ratio","Travar proporção") };
        readonly CheckBox enabled=new CheckBox { Content=L.Text("Chroma key","Remover cor de fundo") };
        readonly Slider tolerance,softness,spill;
        readonly ComboBox presets=new ComboBox { Width=132,IsEditable=true,IsTextSearchEnabled=false, ItemsSource=new[]{"1280x720","1920x1080","2560x1440","3840x2160"} };
        internal readonly Slider Scale;
        readonly Func<Slider> makeSlider;
        readonly TextBlock percent=new TextBlock { Width=150 };
        int baseWidth,baseHeight;
        bool updating;
        double ratio;
        public Visual Value=new Visual();
        public event Action Changed;
        public event Action PreviewChanged;

        public VisualEditor(System.Windows.Controls.Primitives.ToggleButton eyedropper=null, Func<Slider> factory=null) {
            makeSlider=factory ?? (()=>new Slider());
            Scale=makeSlider();
            Scale.Minimum=1; Scale.Maximum=400; Scale.Value=100;
            Scale.IsMoveToPointEnabled=Scale.IsSnapToTickEnabled=true;
            if(factory!=null) presets.Width=158;
            var line=new WrapPanel { Margin=new Thickness(0,6,0,6) };
            Children.Add(line);
            line.Children.Add(new TextBlock { Text=L.Text("Dimensions (px)  ","Dimensões (px)  ") });
            line.Children.Add(presets);
            line.Children.Add(w);
            line.Children.Add(new TextBlock { Text=" × " });
            line.Children.Add(h);
            line.Children.Add(locked);
            var scaleRow=new DockPanel();
            scaleRow.Children.Add(percent);
            scaleRow.Children.Add(Scale);
            Children.Add(scaleRow);
            Scale.ValueChanged+=delegate {
                if(updating) return;
                Value.Width=Fit(baseWidth*Scale.Value/100);
                Value.Height=Fit(baseHeight*Scale.Value/100);
                Display(false);
                Notify(false);
            };
            var key=new WrapPanel();
            Children.Add(key);
            var hint=new TextBlock { Text=L.Text("Use the eyedropper above to pick a color.","Use o conta-gotas acima para escolher uma cor."),FontSize=12 };
            Children.Add(hint);
            var keyControls=new StackPanel { Orientation=Orientation.Horizontal };
            enabled.VerticalAlignment=VerticalAlignment.Center;
            keyControls.Children.Add(enabled);
            if(eyedropper!=null) {
                eyedropper.Margin=new Thickness(8,0,0,0);
                eyedropper.Padding=new Thickness(6,2,6,2);
                keyControls.Children.Add(eyedropper);
            }
            key.Children.Add(keyControls);
            var colors=new WrapPanel();
            key.Children.Add(colors);
            colors.Children.Add(new TextBlock { Text=L.Text("    Color (#RRGGBB) ","    Cor (#RRGGBB) ") });
            colors.Children.Add(hex);
            colors.Children.Add(swatch);
            var reset=new Button { Content=L.Text("Reset key","Restaurar cor e ajustes") };
            if(factory!=null) reset.MinWidth=L.Portuguese?196:112;
            colors.Children.Add(reset);
            tolerance=Control(L.Text("Tolerance","Tolerância"));
            softness=Control(L.Text("Edge softness","Suavização das bordas"));
            spill=Control(L.Text("Spill removal","Redução de reflexos"));
            var keyVisibility=new System.Windows.Data.Binding("IsChecked") {
                Source=enabled, Converter=new BooleanToVisibilityConverter()
            };
            foreach(var element in new FrameworkElement[] { eyedropper,colors,hint,
                (FrameworkElement)tolerance.Parent,(FrameworkElement)softness.Parent,(FrameworkElement)spill.Parent })
                if(element!=null) element.SetBinding(VisibilityProperty,keyVisibility);
            enabled.Unchecked+=delegate { if(eyedropper!=null) eyedropper.IsChecked=false; };
            presets.SelectionChanged+=delegate {
                if(updating || presets.SelectedIndex<0) return;
                var parts=presets.SelectedItem.ToString().Split('x');
                Dimensions(int.Parse(parts[0]),int.Parse(parts[1]),true);
            };
            presets.PreviewKeyDown+=(sender,e)=>{
                if(e.Key!=System.Windows.Input.Key.Enter) return;
                ApplyPair(presets.Text);
                e.Handled=true;
            };
            presets.LostKeyboardFocus+=delegate { if(!presets.IsDropDownOpen) ApplyPair(presets.Text); };

            locked.Click+=delegate {
                Value.Locked=locked.IsChecked==true;
                Dimensions(Value.Width,Value.Height,true);
            };
            w.TextChanged+=delegate { Edit(true); };
            h.TextChanged+=delegate { Edit(false); };
            w.LostFocus+=delegate { Display(); };
            h.LostFocus+=delegate { Display(); };
            enabled.Click+=delegate { UpdateKey(); };
            hex.TextChanged+=delegate { UpdateKey(); };
            hex.LostFocus+=delegate { Display(); };
            reset.Click+=delegate {
                Load(new Visual { Width=Value.Width,Height=Value.Height,Locked=Value.Locked,Key=Value.Key });
                Notify(true);
            };
            Load(null);
        }
        internal void Pick(byte red,byte green,byte blue) {
            enabled.IsChecked=true;
            hex.Text=string.Format("#{0:X2}{1:X2}{2:X2}",red,green,blue);
            UpdateKey();
        }
        Slider Control(string label) {
            var slider=makeSlider(); slider.Maximum=100; slider.IsSnapToTickEnabled=slider.IsMoveToPointEnabled=true;
            var caption=new TextBlock { Text=label, Width=220 };
            var row=new DockPanel();
            row.Children.Add(caption); row.Children.Add(slider);
            Children.Add(row);
            slider.ValueChanged+=delegate { caption.Text=label+"  "+slider.Value+"%"; UpdateKey(); };
            return slider;
        }
        void Notify(bool preview) {
            if(preview && PreviewChanged!=null) PreviewChanged();
            if(Changed!=null) Changed();
        }
        void UpdateKey() {
            if(updating) return;
            int color;
            string s=hex.Text.TrimStart('#');
            if(s.Length!=6 || !int.TryParse(s,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out color)) return;
            Value.Color=color;
            swatch.Background=new SolidColorBrush(Color.FromRgb((byte)(color>>16),(byte)(color>>8),(byte)color));
            Value.Key=enabled.IsChecked==true;
            Value.Tolerance=(int)tolerance.Value;
            Value.Softness=(int)softness.Value;
            Value.Spill=(int)spill.Value;
            Notify(true);
        }
        void ApplyPair(string text) {
            var pair=text.Split('x','X','×');
            int x,y;
            if(pair.Length==2 && int.TryParse(pair[0],out x) && x>0 && int.TryParse(pair[1],out y) && y>0) {
                if(x!=Value.Width || y!=Value.Height) Dimensions(x,y,true);
            } else Display();
        }
        void Edit(bool width) {
            if(updating) return;
            int x,y;
            var pair=(width ? w.Text : h.Text).Split('x','X','×');
            if(pair.Length==2 && int.TryParse(pair[0],out x) && x>0 && int.TryParse(pair[1],out y) && y>0) {
                Dimensions(x,y,true);
                return;
            }
            if(int.TryParse(w.Text,out x) && x>0 && int.TryParse(h.Text,out y) && y>0) Dimensions(x,y,width);
        }
        static int Fit(double n) { return (int)Math.Max(1,Math.Min(int.MaxValue,Math.Round(n))); }
        void Dimensions(int x,int y,bool width) {
            if(Value.Locked && ratio>0 && x>0) {
                if(width) y=Fit(x/ratio); else x=Fit(y*ratio);
            }
            Value.Width=x; Value.Height=y;
            Display(true);
            Notify(false);
        }
        public void Source(BitmapSource source,int size) {
            ratio=source==null ? 0 : (double)source.PixelWidth/source.PixelHeight;
            LegacySize(size);
            if(Value.Width==0) Display(true);
        }
        int DefaultSize=250;
        public void LegacySize(int size) {
            var source=PresentationSource.FromVisual(this);
            DefaultSize=Fit(size*(source==null ? 1 : source.CompositionTarget.TransformToDevice.M11));
        }
        public void Load(Visual value) {
            Value=value==null ? new Visual() : value.Copy();
            Display(true);
            if(PreviewChanged!=null) PreviewChanged();
        }
        void Display(bool resetScale=false) {
            updating=true;
            int width=Value.Width>0 ? Value.Width : Fit(DefaultSize*Math.Min(1,ratio>0 ? ratio : 1));
            int height=Value.Height>0 ? Value.Height : Fit(DefaultSize/Math.Max(1,ratio));
            if(resetScale || baseWidth==0) {
                baseWidth=width; baseHeight=height;
                Scale.Value=100;
            }
            percent.Text=L.Text("Scale  ","Escala  ")+Scale.Value+"%";
            w.Text=width.ToString(); h.Text=height.ToString();
            presets.SelectedItem=width+"x"+height;
            if(!presets.Items.Contains(width+"x"+height)) presets.SelectedIndex=-1;
            presets.Text=width+"x"+height;
            locked.IsChecked=Value.Locked;
            enabled.IsChecked=Value.Key;
            hex.Text="#"+Value.Color.ToString("X6");
            swatch.Background=new SolidColorBrush(Color.FromRgb((byte)(Value.Color>>16),(byte)(Value.Color>>8),(byte)Value.Color));
            tolerance.Value=Value.Tolerance; softness.Value=Value.Softness; spill.Value=Value.Spill;
            updating=false;
        }
    }
}
