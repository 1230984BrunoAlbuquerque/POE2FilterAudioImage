using System.Windows.Documents;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;

namespace POE2FilterAudioImage.Desktop {
    internal sealed partial class EditorWindow {
        readonly EditorState model;
        readonly UpdatePanel updates;
        readonly string filterFolder;
        MediaPane preview;
        Alert Editing { get {return tab==4?model.Draft:model.Selected;} }
        readonly TextBlock connection=new TextBlock {TextWrapping=TextWrapping.Wrap};
        readonly TextBlock metrics=new TextBlock {TextWrapping=TextWrapping.Wrap};
        readonly ListBox history=new ListBox {Height=84,Background=Brushes.Transparent,Foreground=Brushes.Wheat};
        readonly System.Windows.Threading.DispatcherTimer diagnostics=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};
        readonly System.Diagnostics.Process process=System.Diagnostics.Process.GetCurrentProcess();
        readonly System.Diagnostics.Stopwatch clock=new System.Diagnostics.Stopwatch();
        TimeSpan cpu;
        NAudio.Wave.WasapiOut player;
        NAudio.Wave.AudioFileReader reader;
        static string ImagesFolder() {
            var dir=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            for(var parent=dir;parent!=null;parent=parent.Parent)
                if(File.Exists(Path.Combine(parent.FullName,"POE2FilterAudioImage.csproj")))
                    return Path.Combine(parent.FullName,"Images");
            return Path.Combine(dir.FullName,"Images");
        }
        static Brush Grain() {
            var bytes=new byte[256*256*4];
            var random=new Random(31);
            for(int i=0;i<bytes.Length;i+=4) {
                byte c=(byte)random.Next(24,190);
                bytes[i]=bytes[i+1]=bytes[i+2]=c; bytes[i+3]=(byte)random.Next(20,170);
            }
            var brush=new ImageBrush(BitmapSource.Create(256,256,96,96,PixelFormats.Bgra32,null,bytes,1024)) {
                TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,256,256)
            };
            brush.Freeze();return brush;
        }
        readonly Grid root;
        readonly ScrollViewer page;
        readonly UniformGrid tabs,actions;
        readonly Window window;
        readonly TextBlock status;
        StackPanel panel;
        int tab,rows;
        bool pt {get{return L.Portuguese;}}
        string T(string en,string br){return pt?br:en;}
        static Stream Asset(string name) {return typeof(EditorWindow).Assembly.GetManifestResourceStream(name);}
        static object Load(string name) {using(var stream=Asset(name)) return XamlReader.Load(stream);}
        static Brush Ink(string hex) {return (Brush)new BrushConverter().ConvertFromString(hex);}
        TControl Find<TControl>(string name) where TControl:FrameworkElement {return (TControl)root.FindName(name);}

        EditorWindow(string sandbox=null) {
            filterFolder=sandbox ?? Filters.Folder;
            model=new EditorState(sandbox ?? LocalSettings.DefaultFolder,sandbox ?? ImagesFolder());
            model.Refresh(filterFolder);
            var app=Application.Current;
            foreach(string name in typeof(EditorWindow).Assembly.GetManifestResourceNames().Where(n=>n.EndsWith(".png"))) {
                using(var stream=Asset(name)) {
                    var image=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                    image.Freeze();
                    app.Resources[Path.GetFileNameWithoutExtension(name)]=image;
                }
            }
            app.Resources["Grain"]=Grain();
            app.Resources.MergedDictionaries.Add((ResourceDictionary)Load("Theme.xaml"));
            root=(Grid)Load("Shell.xaml");
            root.DataContext=model;
            tabs=Find<UniformGrid>("Tabs"); actions=Find<UniformGrid>("Actions");
            page=Find<ScrollViewer>("Page"); status=Find<TextBlock>("Status");
            status.TextTrimming=TextTrimming.CharacterEllipsis;
            var area=SystemParameters.WorkArea;
            double scale=Math.Min(1,Math.Min(area.Width*.985/1380,area.Height*.97/710));
            double height=Math.Min(900,area.Height*.95/scale);
            root.Width=Math.Min(1540,area.Width*.985/scale); root.Height=height;
            window=new Window { Title="POE2FilterAudioImage",Background=Brushes.Black,
                WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen,
                Width=root.Width*scale,Height=height*scale,Content=new Viewbox {Child=root} };
            SetupLibrary();
            model.Report=Note;
            model.Monitor.FellBack+=reason=>{
                if(tab==0) Render();
                DetectionPicker.Notify(window,reason);
            };
            model.Connection=s=>connection.Text=s;
            model.History=s=>{history.Items.Insert(0,s);if(history.Items.Count>20) history.Items.RemoveAt(20);};
            diagnostics.Tick+=delegate {
                var current=process.TotalProcessorTime;
                var load=(current-cpu).TotalMilliseconds/Math.Max(1,clock.ElapsedMilliseconds)/Environment.ProcessorCount;
                cpu=current;clock.Restart();
                metrics.Text=string.Format(T("CPU {0:P1} · Audio peak {1} ms · Frame {2} ms","CPU {0:P1} · Pico de áudio {1} ms · Quadro {2} ms"),
                    load,System.Threading.Interlocked.Exchange(ref GameMonitor.AudioMs,0),POE2FilterAudioImage.Overlay.LastFrameMs)+"\n"+model.Live.Diagnostics;
            };
            window.Loaded+=delegate {model.Monitor.Pause(model.Data.Paused);};
            window.Closing+=(s,e)=>{
                if(model.Draft!=null && !Confirm(T("Discard the new alert?","Descartar o novo alerta?"))) {e.Cancel=true;return;}
                try {model.Flush();} catch(Exception ex) {e.Cancel=!Confirm(ex.Message+T(" Close without saving?"," Fechar sem salvar?"));}
            };
            window.Closed+=delegate {if(preview!=null) preview.Stop();StopAudio();diagnostics.Stop();process.Dispose();model.Stop();};
            updates=new UpdatePanel(window,sandbox??LocalSettings.DefaultFolder,delegate {
                if(model.Draft!=null)throw new InvalidOperationException(T("Save or cancel the new alert first.","Salve ou cancele o novo alerta primeiro."));
                model.Flush();
            },sandbox==null);
            shared=new SharedProfiles(window,model.DirectoryPath,model.Images,model.Data.Shared,delegate {
                if(model.Draft!=null)throw new InvalidOperationException(T("Save or cancel the new alert first.","Salve ou cancele o novo alerta primeiro."));
                model.Flush();
            },state=>{
                foreach(var a in model.Alerts)model.Monitor.Remove(a.Sound);
                model.Data.Shared=state.Shared;
                model.Data.Alerts=state.Alerts;model.Data.Paths=state.Paths;
                model.Data.QualityOverrides=state.QualityOverrides;
                model.Selected=model.Alerts.FirstOrDefault();
                model.Refresh(Filters.Folder);
                Render();
                Note(model.Issues.FirstOrDefault()??shared.Current);
            },Note,sandbox==null);
            var close=Find<Border>("Exit");
            close.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;window.Close();};
            close.MouseEnter+=delegate {close.Effect=new System.Windows.Media.Effects.DropShadowEffect {Color=Colors.Gold,ShadowDepth=0,BlurRadius=12};};
            close.MouseLeave+=delegate {close.Effect=null;};
            Find<Grid>("Header").MouseLeftButtonDown+=delegate {window.DragMove();};
            window.KeyDown+=(s,e)=>{if(e.Key==Key.Escape && !(Keyboard.FocusedElement is ComboBox)) window.Close();};
            for(int i=0;i<5;i++) {
                int index=i;
                var button=new RadioButton {GroupName="Menu",FontSize=14};
                button.Checked+=delegate {tab=index;Render();};
                tabs.Children.Add(button);
            }
            ((RadioButton)tabs.Children[0]).IsChecked=true;
        }

        void Note(string message) {status.ToolTip=message; status.Text=message;}
        void Title(string text) {
            var label=new TextBlock {Text=text,FontSize=20,FontWeight=FontWeights.SemiBold,Foreground=Ink("#F1E3BE"),Margin=new Thickness(9,3,9,3)};
            Typography.SetCapitals(label,FontCapitals.SmallCaps);
            label.Effect=new System.Windows.Media.Effects.DropShadowEffect {ShadowDepth=1,BlurRadius=2};
            var band=new Grid {Background=Metal("#413627","#171512")};
            band.Children.Add(new Border {Background=(Brush)Application.Current.Resources["Grain"],Opacity=.34});
            band.Children.Add(label);
            band.Children.Add(new System.Windows.Shapes.Path {Data=Geometry.Parse("M0,8 L8,0 16,8 8,16 Z M4,8 L8,4 12,8 8,12 Z"),Fill=Ink("#B59D63"),Margin=new Thickness(12,0,12,0),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right});
            panel.Children.Add(new Border {Child=band,BorderThickness=new Thickness(1),BorderBrush=Ink("#72603C"),Margin=new Thickness(0,rows==0?4:12,0,5)});
        }
        Grid Row(string text,FrameworkElement field) {
            var row=new Grid {MinHeight=44,Background=++rows%2==0?Ink("#44000000"):Ink("#09FFFFFF")};
            row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(210)});
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var label=new TextBlock {Text=text,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(7,0,0,0),FontSize=16,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold};
            Typography.SetCapitals(label,FontCapitals.SmallCaps);
            row.Children.Add(label);
            field.VerticalAlignment=VerticalAlignment.Center;
            field.Margin=new Thickness(0,3,7,3);
            AutomationProperties.SetName(field,text);
            Grid.SetColumn(field,1);row.Children.Add(field);panel.Children.Add(row);
            return row;
        }
        void Guard(Action action) {
            try {action();}catch(Exception e){Note(e.Message);}
        }
        bool Confirm(string message) {
            return MessageBox.Show(window,message,"POE2FilterAudioImage",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        }
        Button Button(string label,Action action) {
            var b=new Button {Content=label.ToUpperInvariant(),FontSize=14};
            b.Click+=delegate {Guard(action);};return b;
        }
        void Footer(params Button[] buttons) {
            actions.Columns=buttons.Length+1;
            foreach(var b in buttons) actions.Children.Add(b);
            actions.Children.Add(Button(T("Close","Fechar"),window.Close));
        }
        void Go(int index) {
            var button=(RadioButton)tabs.Children[index];
            if(button.IsChecked==true) Render();
            else button.IsChecked=true;
        }
        void Render() {
            if(preview!=null) {preview.Stop();preview=null;StopAudio();}
            diagnostics.Stop();
            if(connection.Parent!=null) ((Panel)connection.Parent).Children.Remove(connection);
            if(history.Parent!=null) ((Panel)history.Parent).Children.Remove(history);
            if(metrics.Parent!=null) ((Panel)metrics.Parent).Children.Remove(metrics);
            string[] names=pt?new[]{"GERAL","ALERTAS","OVERLAY","PERFIS","NOVO ALERTA"}:new[]{"GENERAL","ALERTS","OVERLAY","PROFILES","NEW ALERT"};
            tabs.Columns=model.Draft==null?4:5;
            tabs.Margin=new Thickness(model.Draft==null?32:2,0,model.Draft==null?32:2,0);
            tabs.Children[4].Visibility=model.Draft==null?Visibility.Collapsed:Visibility.Visible;
            for(int i=0;i<names.Length;i++) ((RadioButton)tabs.Children[i]).Content=names[i];
            rows=0;panel=new StackPanel();page.Content=panel;page.ScrollToTop();actions.Children.Clear();
            Note(tab==4?T("Unsaved draft","Rascunho não salvo"):T("Automatic saving","Salvamento automático"));
            if(tab==0) General();
            else if(tab==3) ProfilePage();
            else Editor();
            BuildLibrary();
        }
        TextBlock Text(string text) {return new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,FontSize=16,Foreground=Brushes.Wheat};}
        CheckBox Check(string label,bool value,Action<bool> changed) {
            var box=new CheckBox {IsChecked=value};
            Row(label,box);
            box.Click+=delegate {Guard(()=>changed(box.IsChecked==true));};
            return box;
        }
        Slider Range(string label,int value,int max,Action<int> changed,string unit="%",int min=0) {
            var slider=new GoldSlider {Minimum=min,Maximum=Math.Max(max,value),Value=value,TickFrequency=1};
            var line=new DockPanel();
            var number=new TextBlock {Width=78,TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.WhiteSmoke};
            number.SetBinding(TextBlock.TextProperty,new Binding("Value"){Source=slider,StringFormat="{0:0}"+unit});
            DockPanel.SetDock(number,Dock.Right);line.Children.Add(number);line.Children.Add(slider);
            Row(label,line);
            slider.ValueChanged+=delegate {Guard(()=>{changed((int)slider.Value);Readings();});};
            return slider;
        }
        void Refresh() {thumbnails.Clear();model.Refresh(filterFolder);model.Schedule();Render();}
        void General() {
            Title(T("General Settings","Configurações gerais"));
            var language=new ComboBox {ItemsSource=new[]{"English (US)","Português (BR)"},SelectedIndex=pt?1:0};
            Row(T("Language","Idioma"),language);
            var quality=QualityPicker.Create(true,model.Data.GlobalQuality);
            Row(T("Overlay quality","Qualidade do overlay"),quality);
            quality.SelectionChanged+=delegate {
                model.Data.SetQuality(quality.SelectedIndex);
                if(model.Draft!=null) model.Draft.GlobalQuality=model.Data.GlobalQuality;
                model.Schedule();
            };
            Row(WindowsStartup.Label,WindowsStartup.Create(false));
            var previous=updates.Parent as Panel;
            if(previous!=null)previous.Children.Remove(updates);
            updates.Translate();
            panel.Children.Add(updates);
            language.SelectionChanged+=delegate {
                L.Portuguese=language.SelectedIndex==1;
                model.Data.Language=pt?"pt-BR":"en-US";model.Schedule();Render();
            };
            var filter=new ComboBox();
            foreach(var path in model.FiltersFound) filter.Items.Add(new ComboBoxItem {Content=Path.GetFileName(path),ToolTip=path,Tag=path});
            filter.SelectedIndex=model.FiltersFound.IndexOf(model.Data.Filter);
            filter.SelectionChanged+=delegate {
                var item=filter.SelectedItem as ComboBoxItem;
                if(item!=null) Guard(()=>{model.Data.Filter=(string)item.Tag;Refresh();});
            };
            Row(T("Loot filter","Filtro de itens"),filter);
            Row(T("Filter location","Local do filtro"),Button(T("Open filter…","Abrir filtro…"),()=>{
                var dlg=new Microsoft.Win32.OpenFileDialog {Filter="PoE 2|*.filter"};
                if(dlg.ShowDialog(window)==true) {model.Data.Filter=dlg.FileName;Refresh();}
            }));
            Row(T("Library","Biblioteca"),Text(string.Format(T("{0} sounds · {1} media files","{0} sons · {1} mídias"),model.Rules.Select(r=>r.Sound).Distinct().Count(),model.Media.Length)));
            if(model.Issues.Count>0) panel.Children.Add(Text(string.Join("\n",model.Issues)));
            Title(T("Detection","Detecção"));
            Row(T("Detection method","Método de detecção"),DetectionPicker.Create(model.Monitor,etw=>{
                model.Data.UseEtw=etw;model.Schedule();
            }));
            Check(T("Monitoring","Monitoramento"),!model.Data.Paused,on=>{
                model.Data.Paused=!on;model.Monitor.Pause(!on);model.Schedule();
            });
            Row(T("Detector status","Estado do detector"),connection);
            Row(T("Recent detections","Detecções recentes"),history);
            Row(T("Experimental","Experimental"),Button(T("File access monitor","Monitor de arquivos"),()=>FileDiagnostics.Open(window,()=>model.Data.Filter,model.Monitor)));
            Check(T("Show diagnostics","Exibir diagnósticos"),model.Diagnostics,on=>{model.Diagnostics=on;ShowDiagnostics();});
            panel.Children.Add(metrics);ShowDiagnostics();
            Footer(Button(T("Refresh filters","Atualizar filtros"),Refresh),Button(T("Refresh media & audio","Atualizar mídia e áudio"),Refresh));
        }
        void ShowDiagnostics() {
            metrics.Visibility=model.Diagnostics?Visibility.Visible:Visibility.Collapsed;
            if(model.Diagnostics) {cpu=process.TotalProcessorTime;clock.Restart();diagnostics.Start();}
            else diagnostics.Stop();
        }
        SharedProfiles shared;
        void ProfilePage() {
            Title(T("Profiles","Perfis"));
            Row(shared.Current,Button(T("Shared profiles","Perfis compartilhados"),shared.Open));
            panel.Children.Add(Text(T("Import merges alerts by sound. Export includes settings and visual media.","A importação combina alertas por som. A exportação inclui ajustes e mídias visuais.")));
            Row(T("Saved alerts","Alertas salvos"),Text(model.Alerts.Count.ToString()));
            if(model.Alerts.Count==0) panel.Children.Add(Text(T("No alerts yet.","Nenhum alerta cadastrado.")));
            Footer(Button(T("Import profile","Importar perfil"),()=>{
                var dlg=new Microsoft.Win32.OpenFileDialog {Filter="Profile|*.poeprofile"};
                if(dlg.ShowDialog(window)!=true) return;
                if(model.Import(dlg.FileName,list=>{
                    var conflicts=list.Where(a=>model.Alerts.Any(b=>string.Equals(a.Sound,b.Sound,StringComparison.OrdinalIgnoreCase))).ToList();
                    return conflicts.Count==0 || Confirm(T("Replace matching alerts?","Substituir alertas correspondentes?")+"\n"+string.Join("\n",conflicts.Select(a=>a.Sound+" → "+a.Media)));
                })) {
                    Render(); Note(model.Issues.FirstOrDefault()??T("Profile imported","Perfil importado"));
                }
            }),Button(T("Export profile","Exportar perfil"),()=>{
                if(model.Alerts.Count==0) {Note(T("Add an alert first.","Adicione um alerta primeiro."));return;}
                var dlg=new Microsoft.Win32.SaveFileDialog {Filter="Profile|*.poeprofile",DefaultExt=".poeprofile",OverwritePrompt=false};
                if(dlg.ShowDialog(window)!=true) return;
                if(File.Exists(dlg.FileName)) {Note(T("Choose a new file name.","Escolha um novo nome."));return;}
                Profiles.Export(dlg.FileName,model.Alerts,model.Images);Note(T("Profile exported","Perfil exportado"));
            }));
        }
        [STAThread] static int Main(string[] args) {
            if(args.Length==1 && args[0]=="--check") return CheckViews();
            return DesktopStartup.Run(()=>new EditorWindow().window);
        }
    }
}
