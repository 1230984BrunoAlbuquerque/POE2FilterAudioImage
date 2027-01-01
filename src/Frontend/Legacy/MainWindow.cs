using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using Microsoft.Win32;

namespace POE2FilterAudioImage {
    public class MainWindow : Window {
        readonly StackPanel panel = new StackPanel { Margin=new Thickness(26) };
        readonly List<Alert> alerts = new List<Alert>();
        readonly string images = FindImages();
        static string FindImages() {
            var folder = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            for (var dir=folder; dir!=null; dir=dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName,"POE2FilterAudioImage.csproj")))
                    return Path.Combine(dir.FullName,"Images");
            return Path.Combine(folder.FullName,"Images");
        }
        readonly TextBlock status = new TextBlock { TextWrapping=TextWrapping.Wrap };
        readonly ComboBox filters = new ComboBox {Name="LootFilter"}, sounds = new ComboBox(), media = new ComboBox();
        readonly TextBox items = new TextBox { IsReadOnly=true, TextWrapping=TextWrapping.Wrap,
            Height=144, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        internal readonly Image MediaPreview=new Image { Stretch=Stretch.Uniform, Margin=new Thickness(5) };

        readonly VisualEditor visual;
        int currentSize=250;
        internal readonly Button play=new Button { IsEnabled=false,MinWidth=78 };
        internal readonly System.Windows.Controls.Primitives.ToggleButton sample=new System.Windows.Controls.Primitives.ToggleButton { IsEnabled=false };
        Border CreatePreview() {
            var hint=new TextBlock {
                Text=L.Text("Select an image or GIF","Selecione uma imagem ou GIF"),
                Foreground=Brushes.WhiteSmoke, HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center, TextWrapping=TextWrapping.Wrap
            };
            var content=new Grid();
            content.Children.Add(hint);
            content.Children.Add(MediaPreview);
            var bar=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center };
            bar.Children.Add(play);
            sample.Content=L.Text("Eyedropper","Conta-gotas");
            var layout=new DockPanel();
            DockPanel.SetDock(bar,Dock.Bottom);
            layout.Children.Add(bar);
            layout.Children.Add(content);
            PreviewPlayback player=null;
            Action pause=delegate {
                if(player!=null) player.Paused=true;
                play.Content=L.Text("Play","Reproduzir");
            };
            pause();
            BitmapSource original=null;
            int request=0;
            Action draw=delegate {
                if(original==null) return;
                if(sample.IsChecked==true || !visual.Value.Key) { MediaPreview.Source=original; return; }
                int w=original.PixelWidth,h=original.PixelHeight;
                var pixels=new byte[w*h*4];
                original.CopyPixels(pixels,w*4,0);
                visual.Value.Apply(pixels);
                MediaPreview.Source=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
            };
            visual.PreviewChanged+=draw;
            sample.Checked+=delegate {
                pause();
                MediaPreview.Cursor=System.Windows.Input.Cursors.Cross;
                draw();
            };
            sample.Unchecked+=delegate { MediaPreview.Cursor=null; draw(); };
            play.Click+=delegate {
                if(player!=null && !player.Paused) { pause(); return; }
                sample.IsChecked=false;
                play.Content=L.Text("Pause","Pausar");
                if(player!=null) { player.Paused=false; return; }
                int version=request;
                player=new PreviewPlayback();
                player.Start(Path.Combine(images,(string)media.SelectedItem),Dispatcher,
                    frame=>{ original=frame; draw(); },
                    error=>{
                        if(version!=request) return;
                        player=null;
                        pause();
                        if(error!=null) {
                            hint.Text=L.Text("Preview unavailable","Prévia indisponível");
                            hint.ToolTip=error.Message;
                            hint.Visibility=Visibility.Visible;
                        }
                    });
            };
            MediaPreview.MouseLeftButtonDown+=(sender,e)=>{
                if(original==null) return;
                if(sample.IsChecked!=true) return;
                var point=e.GetPosition(MediaPreview);
                if(MediaPreview.ActualWidth<=0 || MediaPreview.ActualHeight<=0) return;
                int x=(int)(point.X*original.PixelWidth/MediaPreview.ActualWidth);
                int y=(int)(point.Y*original.PixelHeight/MediaPreview.ActualHeight);
                if(x<0 || y<0 || x>=original.PixelWidth || y>=original.PixelHeight) return;
                var pixel=new byte[4];
                original.CopyPixels(new Int32Rect(x,y,1,1),pixel,4,0);
                if(pixel[3]>0) { sample.IsChecked=false; visual.Pick(pixel[2],pixel[1],pixel[0]); }
            };
            Closed+=delegate { request++; if(player!=null) player.Stopped=true; };
            media.SelectionChanged+=delegate {
                int version=++request;
                if(player!=null) player.Stopped=true;
                player=null;
                pause();
                sample.IsChecked=false;
                sample.IsEnabled=play.IsEnabled=false;
                MediaPreview.Source=original=null;
                visual.Source(null,currentSize);
                string name=media.SelectedItem as string;
                MediaPreview.ToolTip=name;
                hint.Visibility=Visibility.Visible;
                hint.ToolTip=null;
                hint.Text=L.Text("Select media","Selecione uma mídia");
                if(name==null) return;
                hint.Text=L.Text("Loading…","Carregando…");
                // Settings can restore the selection before Application.Run installs the WPF context.
                Dispatcher.BeginInvoke(new Action(async delegate {
                    if(version!=request) return;
                    try {
                        string path=Path.Combine(images,name);
                        await System.Threading.Tasks.Task.Delay(100);
                        if(version!=request) return;
                        var frame=await System.Threading.Tasks.Task.Run(()=>MediaFrames.First(path,null));
                        if(version!=request) return;
                        original=frame;
                        sample.IsEnabled=true;
                        play.IsEnabled=MediaFrames.External(path) || Path.GetExtension(path).Equals(".gif",StringComparison.OrdinalIgnoreCase);
                        visual.Source(frame,currentSize);
                        draw();
                        hint.Visibility=Visibility.Collapsed;
                    } catch(Exception e) {
                        if(version!=request) return;
                        hint.Text=L.Text("Preview unavailable","Prévia indisponível");
                        hint.ToolTip=e.Message;
                    }
                }));
            };
            return new Border { Background=new SolidColorBrush(Color.FromRgb(40,44,52)), Child=layout, Height=144 };
        }
        readonly ListBox saved = new ListBox { Height=95 };

        Slider Setting(string label, int value, int max) {
            var caption = new TextBlock();
            var slider = new Slider { IsMoveToPointEnabled=true, Maximum=max, TickFrequency=1, IsSnapToTickEnabled=true };
            slider.ValueChanged += delegate { caption.Text=label+"   "+slider.Value; };
            slider.Value=value;
            panel.Children.Add(caption);
            panel.Children.Add(slider);
            return slider;
        }

        Button ButtonFor(string label, Action action, Panel parent=null) {
            var button = new Button { Content=label, Padding=new Thickness(8), Margin=new Thickness(0,6,0,6) };
            button.Click += delegate {
                try { action(); } catch(Exception e) { status.Text=e.Message; }
            };
            (parent ?? panel).Children.Add(button);
            return button;
        }

        internal Action<string,Func<List<Alert>,bool>> ImportProfile;
        internal Action<string,Action> PlayPreview;
        public MainWindow() : this(null) {}
        internal MainWindow(string imageFolder) {
            if(imageFolder!=null) images=imageFolder;
            string settingsFolder=imageFolder ?? LocalSettings.DefaultFolder;
            LocalSettings initial=null;
            string loadError=null;
            try { initial=LocalSettings.Load(settingsFolder); }
            catch(Exception e) { loadError=e.Message; }
            L.Portuguese=initial!=null && initial.Language=="pt-BR";
            visual=new VisualEditor(this.sample);
            var paths=new Dictionary<string,string>();

            SharedState sharedState=initial==null?null:initial.Shared;
            Action save=delegate {};
            var pendingAudio=new HashSet<string>();
            Func<Alert,string> describe=a=>a.Category+" — "+a.Sound+"   →   "+a.Media+"   ·   "+(a.Chance ?? 100)+"%";
            Action showList=delegate {
                saved.Items.Clear();
                foreach(var a in alerts) saved.Items.Add(new TextBlock { Text=describe(a) });
            };
            Title="POE2FilterAudioImage · Legacy";
            Width=780; Height=830; MinWidth=500;
            FontFamily=new System.Windows.Media.FontFamily("Segoe UI");
            FontSize=14;
            Content=new ScrollViewer { Content=panel, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            panel.Children.Add(new TextBlock { Text=Title, FontSize=26, FontWeight=FontWeights.SemiBold });
            var language=new ComboBox { Name="Language", ItemsSource=new[]{"English (US)","Português (BR)"}, SelectedIndex=L.Portuguese ? 1 : 0 };
            panel.Children.Add(new TextBlock { Text=L.Text("Language","Idioma") });
            panel.Children.Add(language);
            var quality=QualityPicker.Create(true,initial==null?0:initial.GlobalQuality);
            panel.Children.Add(new TextBlock {Text=L.Text("Global overlay quality","Qualidade global do overlay")});
            panel.Children.Add(quality);
            panel.Children.Add(WindowsStartup.Create(true));
            PreviewMouseWheel+=(sender,e)=>{
                var element=e.OriginalSource as DependencyObject;
                while(element is System.Windows.Media.Visual) {
                    var box=element as ComboBox;
                    if(box!=null) {
                        if(!box.IsDropDownOpen) {
                            var scroll=(ScrollViewer)Content;
                            scroll.ScrollToVerticalOffset(scroll.VerticalOffset-e.Delta*0.6);
                            e.Handled=true;
                        }
                        return;
                    }
                    element=VisualTreeHelper.GetParent(element);
                }
            };
            var connection=new TextBlock { TextWrapping=TextWrapping.Wrap };
            panel.Children.Add(connection);
            var overlay=new Overlay();
            var history=new ListBox { Height=54 };
            var random=new Random();
            var monitor=new GameMonitor(message=>connection.Text=message,(sound,score)=>{
                var alert=alerts.Find(a=>a.Sound==sound);
                if(alert==null) return;
                bool show=alert.ShouldShow(random.Next(100));
                history.Items.Insert(0,string.Format(double.IsNaN(score)?"{0:HH:mm:ss}   {1}   ·   ETW{3}":L.Text("{0:HH:mm:ss}   {1}   ·   Similarity {2:P0}{3}","{0:HH:mm:ss}   {1}   ·   Similaridade {2:P0}{3}"),DateTime.Now,sound,score,
                    show ? "" : L.Text(" · Skipped (chance "," · Não exibido (chance ")+alert.Chance+"%)"));
                if(history.Items.Count>20) history.Items.RemoveAt(20);
                if(!show) return;
                try { overlay.Show(alert,Path.Combine(images,alert.Media)); }
                catch(Exception e) { status.Text=e.Message; }
            });
            monitor.SelectedFilter=()=>filters.SelectedItem as string;
            monitor.FilterRules=()=>sounds.Items.Cast<Rule>();
            monitor.PreparingOverlay+=overlay.Prepare;
            monitor.ReleaseOverlay+=overlay.CloseAll;
            monitor.SelectMethod(initial!=null && initial.UseEtw);
            var method=DetectionPicker.Create(monitor,etw=>save());
            panel.Children.Add(new TextBlock{Text=L.Text("Detection method","Método de detecção")});
            panel.Children.Add(method);
            monitor.FellBack+=reason=>{
                method.SelectedIndex=0;
                save();
                DetectionPicker.Notify(this,reason);
            };
            var pause=new Button { Content=L.Text("Pause monitoring","Pausar monitoramento"), Padding=new Thickness(4) };
            bool paused=false;
            pause.Click+=delegate {
                paused=!paused;
                monitor.Pause(paused);
                save();
                pause.Content=paused ? L.Text("Resume monitoring","Retomar monitoramento") : L.Text("Pause monitoring","Pausar monitoramento");
            };
            panel.Children.Add(pause);
            panel.Children.Add(history);
            ButtonFor(L.Text("File access monitor","Monitor de arquivos"),()=>FileDiagnostics.Open(this,()=>filters.SelectedItem as string,monitor));
            Loaded+=delegate { monitor.Pause(paused); };
            var previewOverlay=new Overlay();
            previewOverlay.Error=overlay.Error=message=>status.Text=message;
            var metrics=new TextBlock();
            var diagnostics=new Expander { Header=L.Text("Performance diagnostics","Diagnóstico de desempenho"),Content=metrics };
            panel.Children.Add(diagnostics);
            var sample=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
            var process=System.Diagnostics.Process.GetCurrentProcess();
            var clock=new System.Diagnostics.Stopwatch();
            var cpu=TimeSpan.Zero;
            diagnostics.Expanded+=delegate { cpu=process.TotalProcessorTime; clock.Restart(); sample.Start(); };
            diagnostics.Collapsed+=delegate { sample.Stop(); };
            sample.Tick+=delegate {
                var current=process.TotalProcessorTime;
                double usage=(current-cpu).TotalMilliseconds/Math.Max(1,clock.ElapsedMilliseconds)/Environment.ProcessorCount;
                cpu=current; clock.Restart();
                metrics.Text=string.Format(L.Text("CPU {0:P1} · Peak audio block {1} ms · Last frame interval {2} ms","CPU {0:P1} · Pico de áudio {1} ms · Intervalo do último quadro {2} ms"),
                    usage,System.Threading.Interlocked.Exchange(ref GameMonitor.AudioMs,0),Overlay.LastFrameMs)+"\n"+overlay.Diagnostics;
            };
            Closed+=delegate { sample.Stop(); process.Dispose(); };
            NAudio.Wave.WasapiOut player=null;
            NAudio.Wave.AudioFileReader reader=null;
            Action releaseAudio=delegate {
                var oldPlayer=player;
                var oldReader=reader;
                player=null;
                reader=null;
                try { if(oldPlayer!=null) oldPlayer.Dispose(); }
                finally { if(oldReader!=null) oldReader.Dispose(); }
            };
            Action stopPreview=delegate {
                releaseAudio();
                previewOverlay.CloseAll();
            };
            PlayPreview=(path,show)=>{
                if(!File.Exists(path)) throw new FileNotFoundException(L.Text("Missing audio: ","Áudio ausente: ")+path);
                try {
                    reader=new NAudio.Wave.AudioFileReader(path);
                    var current=player=new NAudio.Wave.WasapiOut(NAudio.CoreAudioApi.AudioClientShareMode.Shared,false,50);
                    current.PlaybackStopped+=(sender,args)=>Dispatcher.BeginInvoke(new Action(delegate {
                        if(current!=player) return;
                        releaseAudio();
                        if(args.Exception!=null)
                            status.Text=L.Text("Could not play audio: ","Não foi possível reproduzir o áudio: ")+args.Exception.Message;
                    }));
                    current.Init(reader);
                    show();
                    current.Play();
                } catch { stopPreview(); throw; }
            };
            Closed+=delegate { stopPreview(); monitor.Shutdown(); overlay.CloseAll(); };
            var filterHeader=new DockPanel { Margin=new Thickness(0,6,0,4) };
            var scan=new Button { Content=L.Text("↻ Refresh filters","↻ Atualizar filtros"), Padding=new Thickness(8,4,8,4) };
            DockPanel.SetDock(scan,Dock.Right);
            filterHeader.Children.Add(scan);
            filterHeader.Children.Add(new TextBlock { Text=L.Text("Local filter","Filtro local"), VerticalAlignment=VerticalAlignment.Center });
            panel.Children.Add(filterHeader);
            panel.Children.Add(filters);
            ButtonFor(L.Text("Open another filter…","Abrir outro filtro…"), delegate {
                var dlg=new OpenFileDialog { Filter=L.Text("Filters|*.filter","Filtros|*.filter") };
                if (dlg.ShowDialog()==true) {
                    if (!filters.Items.Contains(dlg.FileName)) filters.Items.Add(dlg.FileName);
                    filters.SelectedItem=dlg.FileName;
                }
            });
            var audioPicker=new Picker(sounds,initial!=null && initial.SortAudio);
            var mediaPicker=new Picker(media,initial!=null && initial.SortMedia);
            var summary=new TextBlock { TextWrapping=TextWrapping.Wrap };
            bool refreshing=false;
            scan.Click+=delegate {
                var current=filters.SelectedItem as string;
                var previous=sounds.SelectedItem as Rule;
                refreshing=true;
                try {
                    var folders=new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Filters.Folder };
                    if(current!=null) folders.Add(Path.GetDirectoryName(current));
                    var files=new HashSet<string>(filters.Items.Cast<string>().Where(File.Exists),StringComparer.OrdinalIgnoreCase);
                    foreach(var folder in folders.Where(Directory.Exists))
                        files.UnionWith(Directory.GetFiles(folder,"*.filter"));
                    for(int i=filters.Items.Count-1;i>=0;i--)
                        if(!files.Contains((string)filters.Items[i])) filters.Items.RemoveAt(i);
                    var listed=new HashSet<string>(filters.Items.Cast<string>(),StringComparer.OrdinalIgnoreCase);
                    foreach(var file in files.OrderBy(f=>f,StringComparer.OrdinalIgnoreCase))
                        if(listed.Add(file)) filters.Items.Add(file);
                    summary.Text=string.Format(L.Text("Filters found: {0}","Filtros encontrados: {0}"),files.Count);
                    if(current==null) return;
                    if(!files.Contains(current)) {
                        summary.Text+=L.Text(" · Selected filter removed. Choose another filter."," · Filtro selecionado removido. Escolha outro filtro.");
                        return;
                    }
                    var rules=Filters.Read(current);
                    sounds.ItemsSource=rules;
                    audioPicker.ApplyOrder();
                    if(previous!=null) sounds.SelectedItem=rules.Find(r=>r.Category==previous.Category && r.Sound==previous.Sound);
                    if(sounds.SelectedIndex<0 && saved.SelectedIndex<0 && rules.Count>0) sounds.SelectedIndex=0;
                } catch(Exception e) { summary.Text=L.Text("Could not refresh filters: ","Falha ao atualizar filtros: ")+e.Message; }
                finally { refreshing=false; }
            };
            Action refresh=delegate {
                refreshing=true;
                try {
                var previous=sounds.SelectedItem as Rule;
                string selected=(string)media.SelectedItem;
                string filter=(string)filters.SelectedItem;
                var issues=new List<string>();
                var names=Directory.Exists(images) ? Directory.GetFiles(images).Where(Profiles.IsImage)
                    .Select(Path.GetFileName).ToArray() : new string[0];
                media.Items.Clear();
                foreach(var name in names) media.Items.Add(name);
                mediaPicker.ApplyOrder();
                if(selected!=null) media.SelectedItem=selected;

                if(Directory.Exists(Filters.Folder))
                    foreach(var file in Directory.GetFiles(Filters.Folder,"*.filter"))
                        if(!filters.Items.Contains(file)) filters.Items.Add(file);
                int found=0;
                if(filter!=null) {
                    try {
                        var rules=Filters.Read(filter);
                        sounds.ItemsSource=rules;
                    audioPicker.ApplyOrder();
                        if(previous!=null) sounds.SelectedItem=rules.Find(r=>r.Sound==previous.Sound && r.Category==previous.Category);
                        if(sounds.SelectedIndex<0 && rules.Count>0) sounds.SelectedIndex=0;
                        foreach(var sound in rules.Select(r=>r.Sound).Distinct(StringComparer.OrdinalIgnoreCase)) {
                            if(File.Exists(Path.Combine(Path.GetDirectoryName(filter),sound))) found++;
                            else issues.Add(sound);
                        }
                    } catch(Exception e) { sounds.ItemsSource=null; issues.Add(e.Message); }
                }
                foreach(var alert in alerts) {
                    try {
                        string path=Path.Combine(images,alert.Media);
                        if(!File.Exists(path)) throw new FileNotFoundException(alert.Media);
                        if(Path.GetExtension(path).Equals(".gif",StringComparison.OrdinalIgnoreCase)) {
                            int cycle=GifTiming.Cycle(path);
                            if(!alert.Once) alert.Duration=cycle;
                            GifTiming.Fit(alert.Duration,ref alert.FadeIn,ref alert.FadeOut);
                        }
                        monitor.Add(alert,paths[alert.Sound]);
                    } catch(Exception e) {
                        monitor.Remove(alert.Sound);
                        issues.Add(L.Text("Suspended alert (","Alerta suspenso (")+alert.Sound+"): "+e.Message);
                    }
                }
                summary.Text=(filter==null ? L.Text("Select a filter to check audio files","Selecione um filtro para conferir os áudios") : found+L.Text(" audio files found"," áudios localizados"))
                    +" · "+names.Length+L.Text(" media files"," arquivos de mídia");
                if(issues.Count>0) summary.Text+=L.Text("\nMissing or invalid: ","\nAusentes ou com erro: ")+string.Join(", ",issues.Distinct());
                } finally { refreshing=false; }
            };
            ButtonFor(L.Text("↻ Refresh audio and images / videos","↻ Atualizar áudios e imagens / vídeos"),delegate { refresh(); save(); });
            panel.Children.Add(summary);
            var row=new System.Windows.Controls.Primitives.UniformGrid { Columns=2 };
            row.Children.Add(new TextBlock { Text=L.Text("Category / sound","Categoria / áudio") });
            row.Children.Add(new TextBlock { Text=L.Text("Image, GIF or video","Imagem, GIF ou vídeo"), ToolTip=images });
            row.Children.Add(audioPicker); row.Children.Add(mediaPicker);
            panel.Children.Add(row);
            var details=new Grid();
            details.ColumnDefinitions.Add(new ColumnDefinition());
            details.ColumnDefinitions.Add(new ColumnDefinition());
            details.Children.Add(items);
            var preview=CreatePreview();
            Grid.SetColumn(preview,1);
            details.Children.Add(preview);
            panel.Children.Add(details);
            var once=new CheckBox { Content=L.Text("Show once per sound · loop media for the selected duration","Exibir uma vez por áudio · repetir a mídia pela duração escolhida"), Margin=new Thickness(0,8,0,6) };
            panel.Children.Add(once);
            var duration=Setting(L.Text("Duration (ms)","Duração (ms)"),3000,10000);
            var fadeIn=Setting(L.Text("Fade in (ms)","Entrada (ms)"),200,3000);
            var fadeOut=Setting(L.Text("Fade out (ms)","Saída (ms)"),400,3000);
            var timing=new TextBlock();
            panel.Children.Add(timing);
            double manualDuration=duration.Value;
            int effectiveIn=0, effectiveOut=0;
            Action updateTiming=delegate {
                effectiveIn=(int)fadeIn.Value;
                effectiveOut=(int)fadeOut.Value;
                timing.Text="";
                if (duration.IsEnabled && once.IsChecked!=true) return;
                if (duration.Value==0) {
                    timing.Text=L.Text("Unable to read GIF. Select another file.","Não foi possível ler o GIF. Selecione outro arquivo.");
                    return;
                }
                GifTiming.Fit((int)duration.Value,ref effectiveIn,ref effectiveOut);
                timing.Text=string.Format(once.IsChecked==true ? L.Text("Single alert · Fade in {0} ms · Fade out {1} ms","Exibição única · Entrada {0} ms · Saída {1} ms") : L.Text("GIF · 1 automatic cycle · Fade in {0} ms · Fade out {1} ms","GIF · 1 ciclo automático · Entrada {0} ms · Saída {1} ms"),effectiveIn,effectiveOut);
            };
            fadeIn.ValueChanged += delegate { updateTiming(); };
            fadeOut.ValueChanged += delegate { updateTiming(); };
            duration.ValueChanged+=delegate { updateTiming(); };
            Action syncDuration=delegate {
                if (duration.IsEnabled) manualDuration=duration.Value;
                string name=media.SelectedItem as string;
                bool gif=string.Equals(Path.GetExtension(name),".gif",StringComparison.OrdinalIgnoreCase);
                duration.IsEnabled=!gif || once.IsChecked==true;
                double ms=manualDuration;
                if (!duration.IsEnabled) {
                    try { ms=GifTiming.Cycle(Path.Combine(images,name)); }
                    catch (Exception e) { ms=0; status.Text=e.Message; }
                }
                duration.Maximum=Math.Max(10000,ms);
                duration.Value=ms;
                updateTiming();
            };
            media.SelectionChanged+=delegate { syncDuration(); };
            once.Checked+=delegate { syncDuration(); };
            once.Unchecked+=delegate { syncDuration(); };
            var sensitivity=Setting(L.Text("Sensitivity (%)","Sensibilidade (%)"),85,100);
            var chance=Setting(L.Text("Display chance (%)","Chance de exibição (%)"),100,100);
            chance.ToolTip=L.Text("0% never shows, 100% always shows. Preview ignores chance.","0% nunca exibe, 100% sempre exibe. A prévia ignora a chance.");
            var opacity=Setting(L.Text("Opacity (%)","Opacidade (%)"),100,100);
            panel.Children.Add(visual);
            Motion animation=null;
            Action<Motion> setAnimation=m=>{
                animation=m;
                fadeIn.IsEnabled=fadeOut.IsEnabled=m==null || m.Tracks[4].Count==0;
            };
            bool loadingAlert=false;
            var editNotice=new TextBlock { Height=23,TextTrimming=TextTrimming.CharacterEllipsis,FontWeight=FontWeights.SemiBold };
            panel.Children.Insert(panel.Children.IndexOf(row),editNotice);
            var individual=QualityPicker.Create(false,null);
            panel.Children.Add(new TextBlock {Text=L.Text("Alert quality","Qualidade do alerta")});
            panel.Children.Add(individual);
            Func<Alert> selection=delegate {
                var r=sounds.SelectedItem as Rule;
                if(saved.SelectedIndex>=0 && saved.SelectedIndex<alerts.Count) {
                    var current=alerts[saved.SelectedIndex];
                    r=new Rule { Category=current.Category,Sound=current.Sound };
                }
                if (r==null || media.SelectedItem==null) { status.Text=L.Text("Select a sound and a media file.","Selecione um som e uma mídia."); return null; }
                if (duration.Value<=0 || currentSize<=0 || effectiveIn+effectiveOut>duration.Value) {
                    status.Text=L.Text("Check the size, duration and combined fade times.","Confira tamanho, duração e soma dos fades."); return null;
                }

                return new Alert { GlobalQuality=quality.SelectedIndex,QualityOverride=QualityPicker.Override(individual), Animation=animation, Category=r.Category, Sound=r.Sound, Media=(string)media.SelectedItem,
                    Duration=(int)duration.Value, FadeIn=effectiveIn, FadeOut=effectiveOut,
                    Visual=visual.Value.Copy(), Once=once.IsChecked==true, Opacity=(int)opacity.Value,
                    Size=currentSize, Chance=(int)chance.Value, Sensitivity=(int)sensitivity.Value };
            };
            ButtonFor(L.Text("Animation Editor","Editor de animação"),delegate {
                var a=selection();if(a==null)return;
                stopPreview();
                if(!MotionEditor.Edit(this,a,Path.Combine(images,a.Media),()=>saved.SelectedIndex>=0
                    ? paths[a.Sound] : Path.Combine(Path.GetDirectoryName((string)filters.SelectedItem),a.Sound)))return;
                setAnimation(a.Animation);
                if(saved.SelectedIndex>=0 && saved.SelectedIndex<alerts.Count){
                    alerts[saved.SelectedIndex].Animation=animation;
                    pendingAudio.Add(a.Sound);save();
                }
            });
            var previews=new Grid();
            previews.ColumnDefinitions.Add(new ColumnDefinition());
            previews.ColumnDefinitions.Add(new ColumnDefinition());
            panel.Children.Add(previews);
            ButtonFor(L.Text("Preview overlay","Testar overlay"),delegate {
                var alert=selection();
                if(alert==null) return;
                stopPreview();
                previewOverlay.Show(alert,Path.Combine(images,alert.Media));
            },previews);
            var withAudio=ButtonFor(L.Text("Preview overlay with audio","Testar overlay com áudio"),delegate {
                var alert=selection();
                if(alert==null) return;
                string path=saved.SelectedIndex>=0 ? paths[alert.Sound] :
                    Path.Combine(Path.GetDirectoryName((string)filters.SelectedItem),alert.Sound);
                stopPreview();
                PlayPreview(path,()=>previewOverlay.Show(alert,Path.Combine(images,alert.Media)));
            },previews);
            withAudio.Name="PreviewWithAudio";
            Grid.SetColumn(withAudio,1);
            var addButton=ButtonFor(L.Text("Add or update alert","Adicionar ou atualizar alerta"),delegate {
                if(saved.SelectedIndex>=0) {
                    if(selection()==null) return;
                    save();
                    saved.SelectedIndex=-1;
                    return;
                }
                var alert=selection();
                if(alert==null) return;
                var existingAlert=alerts.Find(a=>string.Equals(a.Sound,alert.Sound,StringComparison.OrdinalIgnoreCase));
                if(existingAlert!=null && MessageBox.Show(this,L.Text("Replace this alert?","Substituir este alerta?")+"\n"+alert.Sound+
                    "\n"+existingAlert.Media+" → "+alert.Media,Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
                var file=Path.Combine(Path.GetDirectoryName((string)filters.SelectedItem),alert.Sound);
                monitor.Add(alert,file);
                paths[alert.Sound]=file;
                if(existingAlert!=null && existingAlert.Sound!=alert.Sound) {
                    monitor.Remove(existingAlert.Sound);
                    paths.Remove(existingAlert.Sound);
                }
                alerts.RemoveAll(a=>string.Equals(a.Sound,alert.Sound,StringComparison.OrdinalIgnoreCase));
                alerts.Add(alert);
                showList();
                save();
                status.Text=L.Text("Updated all categories using this sound.","Associação atualizada para todas as categorias deste som.");
            });

            object addLabel=addButton.Content;
            panel.Children.Add(new TextBlock { Text=L.Text("Select an alert to edit it. Changes are saved automatically.","Selecione um alerta para editar. As alterações são salvas automaticamente."),TextWrapping=TextWrapping.Wrap });
            panel.Children.Add(saved);
            Action<Alert> edit=alert=>{
                individual.SelectedIndex=QualityPicker.Index(alert.QualityOverride);
                setAnimation(alert.Animation);
                once.IsChecked=alert.Once;
                opacity.Value=alert.Opacity ?? 100;
                media.SelectedItem=alert.Media;
                if(duration.IsEnabled) duration.Value=alert.Duration;
                fadeIn.Value=alert.FadeIn;
                fadeOut.Value=alert.FadeOut;
                currentSize=alert.Size; visual.LegacySize(currentSize);
                visual.Load(alert.Visual);
                sensitivity.Value=alert.Sensitivity;
                chance.Value=alert.Chance ?? 100;
            };
            saved.SelectionChanged+=delegate {
                addButton.Content=addLabel;
                editNotice.Text="";
                if(saved.SelectedIndex<0 || saved.SelectedIndex>=alerts.Count) return;
                var alert=alerts[saved.SelectedIndex];
                var rule=sounds.Items.Cast<Rule>().FirstOrDefault(r=>r.Sound==alert.Sound && r.Category==alert.Category);
                loadingAlert=true;
                try {
                    sounds.SelectedItem=rule;
                    edit(alert);
                } finally { loadingAlert=false; }
                editNotice.Text=L.Text("Editing · ","Editando · ")+alert.Sound+L.Text(" · Auto-save on"," · Salvamento automático");
                addButton.Content=L.Text("Done editing","Concluir edição");

            };
            ButtonFor(L.Text("Remove selected alert","Remover alerta selecionado"),delegate {
                if(saved.SelectedIndex<0) { status.Text=L.Text("Select an alert from the list.","Selecione um alerta na lista."); return; }
                var alert=alerts[saved.SelectedIndex];
                monitor.Remove(alert.Sound);
                paths.Remove(alert.Sound);
                alerts.Remove(alert);
                showList();
                save();
                status.Text=L.Text("Alert removed.","Alerta removido.");
            });
            ImportProfile=(file,confirm)=>{
                var selectedFilter=filters.SelectedItem as string;
                string folder=selectedFilter==null ? Filters.Folder : Path.GetDirectoryName(selectedFilter);
                var imported=Profiles.Import(file,images,confirm);
                if(imported.Count==0) return;
                foreach(var alert in imported) {
                    var existing=alerts.Find(a=>string.Equals(a.Sound,alert.Sound,StringComparison.OrdinalIgnoreCase));
                    alert.GlobalQuality=quality.SelectedIndex;
                    if(existing!=null) {
                        alert.QualityOverride=existing.QualityOverride;
                        monitor.Remove(existing.Sound);
                        paths.Remove(existing.Sound);
                        alerts.Remove(existing);
                    }
                    var local=sounds.Items.Cast<Rule>().FirstOrDefault(r=>r.Sound==alert.Sound);
                    if(local!=null && !sounds.Items.Cast<Rule>().Any(r=>r.Sound==alert.Sound && r.Category==alert.Category))
                        alert.Category=local.Category;
                    var audio=Path.Combine(folder,alert.Sound);
                    if(!File.Exists(audio) && File.Exists(Path.Combine(Filters.Folder,alert.Sound)))
                        audio=Path.Combine(Filters.Folder,alert.Sound);
                    paths[alert.Sound]=audio;
                    alerts.Add(alert);
                }
                showList();
                refresh();
                saved.SelectedIndex=alerts.Count-imported.Count;
                save();
                status.Text=imported.Count+L.Text(" alert(s) imported."," alerta(s) importado(s).");
                if(summary.Text.Contains(L.Text("Suspended alert","Alerta suspenso")))
                    status.Text+=L.Text(" Check the files listed under Refresh audio and images / videos."," Confira os arquivos indicados em Atualizar áudios e imagens / vídeos.");
            };
            ButtonFor(L.Text("Import profile…","Importar perfil…"),delegate {
                var dlg=new OpenFileDialog { Filter=L.Text("Profile|*.poeprofile","Perfil|*.poeprofile"), DefaultExt=".poeprofile" };
                if(dlg.ShowDialog()!=true) return;
                try {
                    ImportProfile(dlg.FileName,rules=>{
                        int conflicts=rules.Count(r=>alerts.Any(a=>string.Equals(a.Sound,r.Sound,StringComparison.OrdinalIgnoreCase)));
                        if(conflicts==0) return true;
                        return MessageBox.Show(this,string.Format(L.Text("The profile contains {0} alerts. Replace the {1} matching sounds and keep the others?","O perfil contém {0} alertas. Substituir os {1} alertas com o mesmo som e manter os demais?"),rules.Count,conflicts),
                            L.Text("Import profile","Importar perfil"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
                    });
                } catch(Exception e) { status.Text=L.Text("Profile import failed: ","Falha ao importar o perfil: ")+e.Message; }
            });
            ButtonFor(L.Text("Export profile…","Exportar perfil…"),delegate {
                if (alerts.Count==0) { status.Text=L.Text("Add an alert first.","Adicione um alerta primeiro."); return; }
                var dlg=new SaveFileDialog { Filter=L.Text("Profile|*.poeprofile","Perfil|*.poeprofile"), DefaultExt=".poeprofile", OverwritePrompt=false };
                if (dlg.ShowDialog()!=true) return;
                if (File.Exists(dlg.FileName)) { status.Text=L.Text("Choose a new filename.","Selecione um nome de arquivo novo."); return; }
                Profiles.Export(dlg.FileName,alerts,images);
                status.Text=L.Text("Profile exported.","Perfil exportado.");
            });
            SharedProfiles shared=null;
            ButtonFor(L.Text("Shared profiles","Perfis compartilhados"),delegate {shared.Open();});
            panel.Children.Add(status);
            bool restoring=true;
            sounds.SelectionChanged += delegate {
                var r=sounds.SelectedItem as Rule;
                var active=r==null ? null : alerts.Find(a=>a.Sound==r.Sound);
                if(!refreshing && !restoring && !loadingAlert) {
                    saved.SelectedIndex=-1;
                    if(active!=null) edit(active);
                    else {
                        individual.SelectedIndex=0;
                        setAnimation(null);
                        chance.Value=100;
                        opacity.Value=100;
                        once.IsChecked=false;
                    }
                }
                items.Text=r==null ? "" : string.Join(", ",r.Items);
                if (r!=null) status.Text=File.Exists(Path.Combine(Path.GetDirectoryName((string)filters.SelectedItem),r.Sound))
                    ? L.Text("Audio file found.","Áudio localizado.") : L.Text("Missing audio: ","Áudio ausente: ")+r.Sound;
            };
            filters.SelectionChanged += delegate {
                saved.SelectedIndex=-1;
                summary.Text="";
                sounds.ItemsSource=null;
                if(filters.SelectedItem==null) return;
                try {
                    sounds.ItemsSource=Filters.Read((string)filters.SelectedItem);
                    audioPicker.ApplyOrder();
                    sounds.SelectedIndex=0;
                    if (sounds.Items.Count==0) status.Text=L.Text("No custom sounds found.","Nenhum som personalizado encontrado.");
                } catch(Exception e) { status.Text=e.Message; }
            };
            if (Directory.Exists(Filters.Folder))
                foreach (var file in Directory.GetFiles(Filters.Folder,"*.filter")) filters.Items.Add(file);
            if (Directory.Exists(images))
                foreach (var file in Directory.GetFiles(images).Where(Profiles.IsImage)) media.Items.Add(Path.GetFileName(file));
            mediaPicker.ApplyOrder();
            status.Text=L.Text("Put media in ","Coloque mídias em ")+images+L.Text(" and open the filter used in game."," e abra o filtro usado no jogo.");

            var persistence=new TextBlock { TextWrapping=TextWrapping.Wrap };
            panel.Children.Add(persistence);
            try {
                if(loadError!=null) throw new InvalidDataException(loadError);
                var previous=initial;
                if(previous!=null) {
                    paused=previous.Paused;
                    pause.Content=paused ? L.Text("Resume monitoring","Retomar monitoramento") : L.Text("Pause monitoring","Pausar monitoramento");
                    paths=previous.Paths;
                    alerts.AddRange(previous.Alerts);
                    showList();
                    if(previous.Filter!=null) {
                        if(!filters.Items.Contains(previous.Filter)) filters.Items.Add(previous.Filter);
                        filters.SelectedItem=previous.Filter;
                    }
                    sounds.SelectedItem=sounds.Items.Cast<Rule>().FirstOrDefault(r=>r.Sound==previous.Sound && r.Category==previous.Category);
                    var last=alerts.Find(item=>item.Sound==previous.Sound);
                    individual.SelectedIndex=last==null?0:QualityPicker.Index(last.QualityOverride);
                    setAnimation(last==null?null:last.Animation);
                    once.IsChecked=previous.Once;
                    opacity.Value=previous.Opacity ?? 100;
                    duration.Value=previous.Duration;
                    fadeIn.Value=previous.FadeIn;
                    fadeOut.Value=previous.FadeOut;
                    currentSize=previous.Size; visual.LegacySize(currentSize);
                    visual.Load(previous.Visual);
                    sensitivity.Value=previous.Sensitivity;
                    chance.Value=previous.Chance ?? 100;
                    media.SelectedItem=previous.Media;
                    refresh();
                    persistence.Text=L.Text("Settings restored.","Configurações restauradas.");
                }
            } catch(Exception e) { persistence.Text=L.Text("Could not restore settings: ","Falha ao restaurar configurações: ")+e.Message; }

            restoring=false;
            bool saveSucceeded=false;
            var delay=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(300) };
            save=delegate {
                delay.Stop();
                saveSucceeded=false;
                var rule=sounds.SelectedItem as Rule;
                foreach(var sound in pendingAudio) {
                    var updated=alerts.Find(a=>a.Sound==sound);
                    if(updated==null) continue;
                    try { monitor.Add(updated,paths[sound]); }
                    catch(Exception e) {
                        monitor.Remove(sound);
                        status.Text=L.Text("Suspended alert: ","Alerta suspenso: ")+e.Message;
                    }
                }
                pendingAudio.Clear();
                try {
                    new LocalSettings {
                        Shared=sharedState,
                        Filter=filters.SelectedItem as string, Media=media.SelectedItem as string,
                        Category=rule==null ? null : rule.Category, Sound=rule==null ? null : rule.Sound,
                        Duration=(int)(duration.IsEnabled ? duration.Value : manualDuration),
                        FadeIn=(int)fadeIn.Value, FadeOut=(int)fadeOut.Value,
                        Visual=visual.Value.Copy(), Once=once.IsChecked==true, Opacity=(int)opacity.Value,
                        Size=currentSize, Chance=(int)chance.Value, Sensitivity=(int)sensitivity.Value,
                        SortAudio=audioPicker.Alphabetical, SortMedia=mediaPicker.Alphabetical,
                        Language=language.SelectedIndex==1 ? "pt-BR" : "en-US",
                        GlobalQuality=quality.SelectedIndex, Paused=paused, UseEtw=monitor.UseEtw, Alerts=alerts, Paths=paths
                    }.Save(settingsFolder);
                    saveSucceeded=true;
                    persistence.Text=L.Text("Settings saved automatically.","Configurações salvas automaticamente.");
                } catch(Exception e) { persistence.Text=L.Text("Could not save settings: ","Falha ao salvar configurações: ")+e.Message; }
            };
            delay.Tick+=delegate { save(); };
            Action schedule=delegate {
                delay.Stop();
                delay.Start();
                int index=saved.SelectedIndex;
                if(loadingAlert || refreshing || index<0 || index>=alerts.Count) return;
                var previous=alerts[index];
                var updated=selection();
                if(updated==null) return;
                if(updated.Sensitivity!=previous.Sensitivity || updated.Once!=previous.Once || updated.Media!=previous.Media)
                    pendingAudio.Add(updated.Sound);
                updated.X=previous.X;
                updated.Y=previous.Y;
                alerts[index]=updated;
                ((TextBlock)saved.Items[index]).Text=describe(updated);
            };
            foreach(var slider in new[]{duration,fadeIn,fadeOut,sensitivity,chance,opacity})
                slider.ValueChanged+=delegate { schedule(); };
            foreach(var box in new[]{filters,sounds,media})
                box.SelectionChanged+=delegate { schedule(); };
            quality.SelectionChanged+=delegate {
                foreach(var alert in alerts) alert.GlobalQuality=quality.SelectedIndex;
                save();
            };
            individual.SelectionChanged+=delegate {schedule();};
            visual.Changed+=schedule;
            audioPicker.Changed+=save;
            mediaPicker.Changed+=save;
            once.Checked+=delegate { schedule(); };
            once.Unchecked+=delegate { schedule(); };
            language.SelectionChanged+=delegate {
                save();
                if(!saveSucceeded || !IsLoaded || Application.Current==null) return;
                var replacement=new MainWindow(imageFolder) { Left=Left,Top=Top,Width=Width,Height=Height };
                Application.Current.MainWindow=replacement;
                NotificationArea.Attach(replacement);
                replacement.Show();
                Close();
            };
            shared=new SharedProfiles(this,settingsFolder,images,sharedState,delegate {
                if(loadError!=null)throw new InvalidDataException(loadError);
                save();if(!saveSucceeded)throw new IOException(persistence.Text);
            },state=>{
                saved.SelectedIndex=-1;
                foreach(var a in alerts)monitor.Remove(a.Sound);
                alerts.Clear();paths.Clear();
                sharedState=state.Shared;
                alerts.AddRange(state.Alerts);
                foreach(var pair in state.Paths)paths[pair.Key]=pair.Value;
                showList();refresh();
                if(alerts.Count>0)saved.SelectedIndex=0;
                status.Text=shared.Current;
            },text=>status.Text=text,imageFolder==null);
            Closing+=delegate { if(delay.IsEnabled) save(); };
            panel.Children.Insert(panel.Children.IndexOf(language)+2,new UpdatePanel(this,settingsFolder,delegate {
                if(loadError!=null)throw new InvalidDataException(loadError);
                save();
                if(!saveSucceeded)throw new IOException(persistence.Text);
            },imageFolder==null));
        }

        [STAThread] public static int Main() {
            return DesktopStartup.Run(()=>new MainWindow());
        }
    }
}
