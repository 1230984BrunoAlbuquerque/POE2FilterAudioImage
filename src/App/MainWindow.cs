using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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
        readonly ComboBox filters = new ComboBox(), sounds = new ComboBox(), media = new ComboBox();
        readonly TextBox items = new TextBox { IsReadOnly=true, TextWrapping=TextWrapping.Wrap,
            Height=85, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        readonly ListBox saved = new ListBox { Height=95 };

        Slider Setting(string label, int value, int max) {
            var caption = new TextBlock();
            var slider = new Slider { Maximum=max, TickFrequency=1, IsSnapToTickEnabled=true };
            slider.ValueChanged += delegate { caption.Text=label+"   "+slider.Value; };
            slider.Value=value;
            panel.Children.Add(caption);
            panel.Children.Add(slider);
            return slider;
        }

        void ButtonFor(string label, Action action) {
            var button = new Button { Content=label, Padding=new Thickness(8), Margin=new Thickness(0,6,0,6) };
            button.Click += delegate {
                try { action(); } catch(Exception e) { status.Text=e.Message; }
            };
            panel.Children.Add(button);
        }

        internal Action<string,Func<List<Alert>,bool>> ImportProfile;
        public MainWindow() : this(null) {}
        internal MainWindow(string imageFolder) {
            if(imageFolder!=null) images=imageFolder;
            var paths=new Dictionary<string,string>();
            string settingsFolder=imageFolder ?? LocalSettings.DefaultFolder;
            Action save=delegate {};
            Action showList=delegate {
                saved.ItemsSource=alerts.Select(a=>a.Category+" — "+a.Sound+"   →   "+a.Media+"   ·   "+(a.Chance ?? 100)+"%").ToList();
            };
            Title="POE2FilterAudioImage";
            Width=780; Height=830; MinWidth=500;
            FontFamily=new System.Windows.Media.FontFamily("Segoe UI");
            FontSize=14;
            Content=new ScrollViewer { Content=panel, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            panel.Children.Add(new TextBlock { Text=Title, FontSize=26, FontWeight=FontWeights.SemiBold });
            var connection=new TextBlock { TextWrapping=TextWrapping.Wrap };
            panel.Children.Add(connection);
            var overlay=new Overlay();
            var history=new ListBox { Height=54 };
            var random=new Random();
            var monitor=new GameMonitor(message=>connection.Text=message,(sound,score)=>{
                var alert=alerts.Find(a=>a.Sound==sound);
                if(alert==null) return;
                bool show=alert.ShouldShow(random.Next(100));
                history.Items.Insert(0,string.Format("{0:HH:mm:ss}   {1}   ·   Similaridade {2:P0}{3}",DateTime.Now,sound,score,
                    show ? "" : " · Não exibido (chance "+alert.Chance+"%)"));
                if(history.Items.Count>20) history.Items.RemoveAt(20);
                if(!show) return;
                try { overlay.Show(alert,Path.Combine(images,alert.Media)); }
                catch(Exception e) { status.Text=e.Message; }
            });
            var pause=new Button { Content="Pausar monitoramento", Padding=new Thickness(4) };
            bool paused=false;
            pause.Click+=delegate {
                paused=!paused;
                monitor.Pause(paused);
                save();
                pause.Content=paused ? "Retomar monitoramento" : "Pausar monitoramento";
            };
            panel.Children.Add(pause);
            panel.Children.Add(history);
            Loaded+=delegate { monitor.Pause(paused); };
            Closed+=delegate { monitor.Pause(true); overlay.CloseAll(); };
            panel.Children.Add(new TextBlock { Text="Filtro local" });
            panel.Children.Add(filters);
            ButtonFor("Abrir outro filtro…", delegate {
                var dlg=new OpenFileDialog { Filter="Filtros|*.filter" };
                if (dlg.ShowDialog()==true) {
                    if (!filters.Items.Contains(dlg.FileName)) filters.Items.Add(dlg.FileName);
                    filters.SelectedItem=dlg.FileName;
                }
            });
            var summary=new TextBlock { TextWrapping=TextWrapping.Wrap };
            bool refreshing=false;
            Action refresh=delegate {
                refreshing=true;
                try {
                var previous=sounds.SelectedItem as Rule;
                string selected=(string)media.SelectedItem;
                string filter=(string)filters.SelectedItem;
                var issues=new List<string>();
                var names=Directory.Exists(images) ? Directory.GetFiles(images).Where(Profiles.IsImage)
                    .Select(Path.GetFileName).OrderBy(n=>n).ToArray() : new string[0];
                media.Items.Clear();
                foreach(var name in names) media.Items.Add(name);
                if(selected!=null) media.SelectedItem=selected;

                if(Directory.Exists(Filters.Folder))
                    foreach(var file in Directory.GetFiles(Filters.Folder,"*.filter"))
                        if(!filters.Items.Contains(file)) filters.Items.Add(file);
                int found=0;
                if(filter!=null) {
                    try {
                        var rules=Filters.Read(filter);
                        sounds.ItemsSource=rules;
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
                            alert.Duration=GifTiming.Cycle(path);
                            GifTiming.Fit(alert.Duration,ref alert.FadeIn,ref alert.FadeOut);
                        }
                        monitor.Add(alert,paths[alert.Sound]);
                    } catch(Exception e) {
                        monitor.Remove(alert.Sound);
                        issues.Add("Alerta suspenso ("+alert.Sound+"): "+e.Message);
                    }
                }
                summary.Text=(filter==null ? "Selecione um filtro para conferir os áudios" : found+" áudios localizados")
                    +" · "+names.Length+" imagens/GIFs";
                if(issues.Count>0) summary.Text+="\nAusentes ou com erro: "+string.Join(", ",issues.Distinct());
                } finally { refreshing=false; }
            };
            ButtonFor("↻ Atualizar áudios e imagens",delegate { refresh(); save(); });
            panel.Children.Add(summary);
            var row=new System.Windows.Controls.Primitives.UniformGrid { Columns=2 };
            row.Children.Add(new TextBlock { Text="Categoria / áudio" });
            row.Children.Add(new TextBlock { Text="Imagem ou GIF", ToolTip=images });
            row.Children.Add(sounds); row.Children.Add(media);
            panel.Children.Add(row);
            panel.Children.Add(items);
            var duration=Setting("Duração (ms)",3000,10000);
            var fadeIn=Setting("Fade in (ms)",200,3000);
            var fadeOut=Setting("Fade out (ms)",400,3000);
            var timing=new TextBlock();
            panel.Children.Add(timing);
            double manualDuration=duration.Value;
            int effectiveIn=0, effectiveOut=0;
            Action updateTiming=delegate {
                effectiveIn=(int)fadeIn.Value;
                effectiveOut=(int)fadeOut.Value;
                timing.Text="";
                if (duration.IsEnabled) return;
                if (duration.Value==0) {
                    timing.Text="Não foi possível ler o GIF. Selecione outro arquivo.";
                    return;
                }
                GifTiming.Fit((int)duration.Value,ref effectiveIn,ref effectiveOut);
                timing.Text=string.Format("GIF · 1 ciclo automático · Entrada {0} ms · Saída {1} ms",effectiveIn,effectiveOut);
            };
            fadeIn.ValueChanged += delegate { updateTiming(); };
            fadeOut.ValueChanged += delegate { updateTiming(); };
            media.SelectionChanged += delegate {
                if (duration.IsEnabled) manualDuration=duration.Value;
                string name=media.SelectedItem as string;
                bool gif=string.Equals(Path.GetExtension(name),".gif",StringComparison.OrdinalIgnoreCase);
                duration.IsEnabled=!gif;
                double ms=manualDuration;
                if (gif) {
                    try { ms=GifTiming.Cycle(Path.Combine(images,name)); }
                    catch (Exception e) { ms=0; status.Text=e.Message; }
                }
                duration.Maximum=Math.Max(10000,ms);
                duration.Value=ms;
                updateTiming();
            };
            var size=Setting("Tamanho (px)",250,2000);
            size.Minimum=1;
            var sizeRow=new StackPanel { Orientation=Orientation.Horizontal };
            var pixels=new TextBox { Text="250", Width=110, Name="ImageSize", Padding=new Thickness(4) };
            var enlarge=new Button { Content="+ 25%", Padding=new Thickness(10,3,10,3) };
            sizeRow.Children.Add(pixels);
            sizeRow.Children.Add(enlarge);
            sizeRow.Children.Add(new TextBlock { Text="  Digite um tamanho em px ou amplie a escala.", VerticalAlignment=VerticalAlignment.Center });
            panel.Children.Add(sizeRow);
            Action<int> setSize=value=>{
                if(value>size.Maximum) size.Maximum=Math.Min(int.MaxValue,Math.Ceiling(value*1.25));
                size.Value=value;
            };
            size.ValueChanged+=delegate {
                if(pixels.Text!=size.Value.ToString()) pixels.Text=size.Value.ToString();
            };
            pixels.TextChanged+=delegate {
                int value;
                if(int.TryParse(pixels.Text,out value) && value>0) setSize(value);
            };
            pixels.LostFocus+=delegate { pixels.Text=size.Value.ToString(); };
            enlarge.Click+=delegate { setSize((int)Math.Min(int.MaxValue,Math.Ceiling(size.Value*1.25))); };
            var sensitivity=Setting("Sensibilidade (%)",85,100);
            var chance=Setting("Chance de exibição (%)",100,100);
            chance.ToolTip="0% nunca exibe, 100% sempre exibe. A prévia ignora a chance.";
            Func<Alert> selection=delegate {
                var r=sounds.SelectedItem as Rule;
                if (r==null || media.SelectedItem==null) { status.Text="Selecione um som e uma imagem."; return null; }
                if (duration.Value<=0 || size.Value<=0 || effectiveIn+effectiveOut>duration.Value) {
                    status.Text="Confira tamanho, duração e soma dos fades."; return null;
                }

                return new Alert { Category=r.Category, Sound=r.Sound, Media=(string)media.SelectedItem,
                    Duration=(int)duration.Value, FadeIn=effectiveIn, FadeOut=effectiveOut,
                    Size=(int)size.Value, Chance=(int)chance.Value, Sensitivity=(int)sensitivity.Value };
            };
            ButtonFor("Testar overlay",delegate {
                var alert=selection();
                if(alert!=null) overlay.Show(alert,Path.Combine(images,alert.Media));
            });
            ButtonFor("Adicionar ou atualizar alerta",delegate {
                var alert=selection();
                if(alert==null) return;
                var file=Path.Combine(Path.GetDirectoryName((string)filters.SelectedItem),alert.Sound);
                monitor.Add(alert,file);
                paths[alert.Sound]=file;
                alerts.RemoveAll(a=>a.Sound==alert.Sound);
                alerts.Add(alert);
                showList();
                save();
                status.Text="Associação atualizada para todas as categorias deste som.";
            });
            panel.Children.Add(saved);
            saved.SelectionChanged+=delegate {
                if(saved.SelectedIndex<0 || saved.SelectedIndex>=alerts.Count) return;
                var alert=alerts[saved.SelectedIndex];
                var rule=sounds.Items.Cast<Rule>().FirstOrDefault(r=>r.Sound==alert.Sound && r.Category==alert.Category);
                if(rule==null || Path.Combine(Path.GetDirectoryName((string)filters.SelectedItem),alert.Sound)!=paths[alert.Sound]) {
                    status.Text="Abra o filtro original para editar este alerta.";
                    return;
                }
                sounds.SelectedItem=rule;
                media.SelectedItem=alert.Media;
                if(duration.IsEnabled) duration.Value=alert.Duration;
                fadeIn.Value=alert.FadeIn;
                fadeOut.Value=alert.FadeOut;
                setSize(alert.Size);
                sensitivity.Value=alert.Sensitivity;
                chance.Value=alert.Chance ?? 100;
            };
            ButtonFor("Remover alerta selecionado",delegate {
                if(saved.SelectedIndex<0) { status.Text="Selecione um alerta na lista."; return; }
                var alert=alerts[saved.SelectedIndex];
                monitor.Remove(alert.Sound);
                paths.Remove(alert.Sound);
                alerts.Remove(alert);
                showList();
                save();
                status.Text="Alerta removido.";
            });
            ImportProfile=(file,confirm)=>{
                var selectedFilter=filters.SelectedItem as string;
                string folder=selectedFilter==null ? Filters.Folder : Path.GetDirectoryName(selectedFilter);
                var imported=Profiles.Import(file,images,confirm);
                if(imported.Count==0) return;
                foreach(var alert in imported) {
                    var existing=alerts.Find(a=>string.Equals(a.Sound,alert.Sound,StringComparison.OrdinalIgnoreCase));
                    if(existing!=null) {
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
                status.Text=imported.Count+" alerta(s) importado(s).";
                if(summary.Text.Contains("Alerta suspenso"))
                    status.Text+=" Confira os arquivos indicados em Atualizar áudios e imagens.";
            };
            ButtonFor("Importar perfil…",delegate {
                var dlg=new OpenFileDialog { Filter="Perfil|*.poeprofile", DefaultExt=".poeprofile" };
                if(dlg.ShowDialog()!=true) return;
                try {
                    ImportProfile(dlg.FileName,rules=>{
                        int conflicts=rules.Count(r=>alerts.Any(a=>string.Equals(a.Sound,r.Sound,StringComparison.OrdinalIgnoreCase)));
                        if(conflicts==0) return true;
                        return MessageBox.Show(this,string.Format("O perfil contém {0} alertas. Substituir os {1} alertas com o mesmo som e manter os demais?",rules.Count,conflicts),
                            "Importar perfil",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
                    });
                } catch(Exception e) { status.Text="Falha ao importar o perfil: "+e.Message; }
            });
            ButtonFor("Exportar perfil…",delegate {
                if (alerts.Count==0) { status.Text="Adicione um alerta primeiro."; return; }
                var dlg=new SaveFileDialog { Filter="Perfil|*.poeprofile", DefaultExt=".poeprofile", OverwritePrompt=false };
                if (dlg.ShowDialog()!=true) return;
                if (File.Exists(dlg.FileName)) { status.Text="Selecione um nome de arquivo novo."; return; }
                Profiles.Export(dlg.FileName,alerts,images);
                status.Text="Perfil exportado.";
            });
            panel.Children.Add(status);
            sounds.SelectionChanged += delegate {
                var r=sounds.SelectedItem as Rule;
                var active=r==null ? null : alerts.Find(a=>a.Sound==r.Sound);
                if(!refreshing) chance.Value=active==null ? 100 : active.Chance ?? 100;
                items.Text=r==null ? "" : string.Join(", ",r.Items);
                if (r!=null) status.Text=File.Exists(Path.Combine(Path.GetDirectoryName((string)filters.SelectedItem),r.Sound))
                    ? "Áudio localizado." : "Áudio ausente: "+r.Sound;
            };
            filters.SelectionChanged += delegate {
                summary.Text="";
                sounds.ItemsSource=null;
                try {
                    sounds.ItemsSource=Filters.Read((string)filters.SelectedItem);
                    sounds.SelectedIndex=0;
                    if (sounds.Items.Count==0) status.Text="Nenhum som personalizado encontrado.";
                } catch(Exception e) { status.Text=e.Message; }
            };
            if (Directory.Exists(Filters.Folder))
                foreach (var file in Directory.GetFiles(Filters.Folder,"*.filter")) filters.Items.Add(file);
            if (Directory.Exists(images))
                foreach (var file in Directory.GetFiles(images).Where(Profiles.IsImage)) media.Items.Add(Path.GetFileName(file));
            status.Text="Coloque imagens em "+images+" e abra o filtro usado no jogo.";

            var persistence=new TextBlock { TextWrapping=TextWrapping.Wrap };
            panel.Children.Add(persistence);
            try {
                var previous=LocalSettings.Load(settingsFolder);
                if(previous!=null) {
                    paused=previous.Paused;
                    pause.Content=paused ? "Retomar monitoramento" : "Pausar monitoramento";
                    paths=previous.Paths;
                    alerts.AddRange(previous.Alerts);
                    showList();
                    if(previous.Filter!=null) {
                        if(!filters.Items.Contains(previous.Filter)) filters.Items.Add(previous.Filter);
                        filters.SelectedItem=previous.Filter;
                    }
                    sounds.SelectedItem=sounds.Items.Cast<Rule>().FirstOrDefault(r=>r.Sound==previous.Sound && r.Category==previous.Category);
                    duration.Value=previous.Duration;
                    fadeIn.Value=previous.FadeIn;
                    fadeOut.Value=previous.FadeOut;
                    setSize(previous.Size);
                    sensitivity.Value=previous.Sensitivity;
                    chance.Value=previous.Chance ?? 100;
                    media.SelectedItem=previous.Media;
                    refresh();
                    persistence.Text="Configurações restauradas.";
                }
            } catch(Exception e) { persistence.Text="Falha ao restaurar configurações: "+e.Message; }

            var delay=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(300) };
            save=delegate {
                delay.Stop();
                var rule=sounds.SelectedItem as Rule;
                try {
                    new LocalSettings {
                        Filter=filters.SelectedItem as string, Media=media.SelectedItem as string,
                        Category=rule==null ? null : rule.Category, Sound=rule==null ? null : rule.Sound,
                        Duration=(int)(duration.IsEnabled ? duration.Value : manualDuration),
                        FadeIn=(int)fadeIn.Value, FadeOut=(int)fadeOut.Value,
                        Size=(int)size.Value, Chance=(int)chance.Value, Sensitivity=(int)sensitivity.Value,
                        Paused=paused, Alerts=alerts, Paths=paths
                    }.Save(settingsFolder);
                    persistence.Text="Configurações salvas automaticamente.";
                } catch(Exception e) { persistence.Text="Falha ao salvar configurações: "+e.Message; }
            };
            delay.Tick+=delegate { save(); };
            Action schedule=delegate { delay.Stop(); delay.Start(); };
            foreach(var slider in new[]{duration,fadeIn,fadeOut,size,sensitivity,chance})
                slider.ValueChanged+=delegate { schedule(); };
            foreach(var box in new[]{filters,sounds,media})
                box.SelectionChanged+=delegate { schedule(); };
            Closing+=delegate { if(delay.IsEnabled) save(); };
        }

        [STAThread] public static void Main() { new Application().Run(new MainWindow()); }
    }
}
