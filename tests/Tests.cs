using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using POE2FilterAudioImage;
using POE2FilterAudioImage.Frontend.Views;
using POE2FilterAudioImage.Frontend.ViewModels;

class Tests {
    static void WaitForPreview(MainWindow window) {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        while(window.MediaPreview.Source==null && clock.ElapsedMilliseconds<4000) {
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background,new Action(delegate {}));
            System.Threading.Thread.Sleep(10);
        }
    }
    static void CheckBlankViews() {
        foreach (var model in new ViewModelBase[] {
            new MainViewModel(), new DashboardViewModel(), new AlertsViewModel(), new SettingsViewModel()
        }) {
            var view = ViewLoader.Create(model);
            var grid = view.Content as System.Windows.Controls.Grid;
            if (view.DataContext != model || grid == null || grid.Children.Count != 0)
                throw new Exception("Invalid blank view for " + model.GetType().Name);
        }
        Console.WriteLine("OK: four embedded XAML views and their view models");
    }

    static void CheckFilterLoading() {
        var seen=new List<string>();
        var guard=new FilterLoadGuard(8,seen.Add);
        guard.FilterOpened(1000);
        for(int i=0;i<8;i++) guard.Open(i+".wav",1100+150*i);
        guard.Drain();
        if(seen.Count!=0) throw new Exception("Login preload with filter");
        guard.Open("first.wav",3000);
        guard.Drain();
        if(seen.Count!=1) throw new Exception("First drop after login");
        seen.Clear();
        for(int i=0;i<8;i++) guard.Open(i+".wav",8000+i*25);
        guard.Drain();
        if(seen.Count!=0) throw new Exception("Unmarked preload");
        for(int i=0;i<5;i++) guard.Open("repeat.wav",10000+i*10);
        guard.Drain();
        if(seen.Count!=5) throw new Exception("Repeated opens were lost");
        seen.Clear();
        guard.Open("a",12000);guard.Open("b",12010);guard.Open("c",12300);
        guard.Drain();
        if(string.Join(",",seen)!="a,b,c") throw new Exception("Normal drops in delayed batch");
        seen.Clear();
        guard=new FilterLoadGuard(2,seen.Add);
        guard.Open("a",1);guard.Open("b",3);guard.Drain();
        if(seen.Count!=0) throw new Exception("Two-file preload");
        guard=new FilterLoadGuard(1,seen.Add);
        guard.FilterOpened(0);guard.Open("a",100);guard.Open("a",4000);
        if(seen.Count!=1) throw new Exception("Single sound reload");
        Console.WriteLine("OK: ETW login, reload, unmarked preload, repeated and overlapping drops");
    }
    static void CheckDetectionModes(string wav) {
        if(Filters.SafeSound(@"..\outside.wav") || Filters.SafeSound(@"\\host\share\x.wav") ||
            Filters.SafeSound(@"C:\x.wav") || Filters.SafeSound("NUL.mp3") || !Filters.SafeSound(@"sounds\drop.wav"))
            throw new Exception("Path validation");
        int hits=0,starts=0,fallback=0;
        var monitor=new GameMonitor(s=>{},(name,score)=>{
            if(name!="other.wav" || !double.IsNaN(score)) throw new Exception("Unexpected alert");
            hits++;
        });
        FileProbe active=null;
        monitor.StartCollector=(p,id,admin)=>{starts++;active=p;p.Elevated=admin;};
        monitor.Locate=()=>123;
        monitor.SelectMethod(true);
        var alert=new Alert{Sound="other.wav",Once=true,Sensitivity=85};
        monitor.Add(alert,wav);
        monitor.Pause(false);
        for(int i=0;i<5;i++) monitor.OpenFile(wav);
        monitor.OpenFile(wav+".missing");
        monitor.Pause(true);
        monitor.OpenFile(wav);
        if(hits!=5 || starts!=1) throw new Exception("ETW independent OPEN");
        monitor.Pause(false);
        monitor.FellBack+=reason=>fallback++;
        active.Denied=true;
        active.Ended=true;
        monitor.Check();
        if(!active.Elevated || starts!=3) throw new Exception("ETW elevation retry");
        monitor.Pause(true);
        monitor.Pause(false);
        monitor.SelectMethod(false);
        monitor.SelectMethod(true);
        monitor.Check();
        monitor.Locate=()=>0;
        monitor.Check();
        monitor.Locate=()=>456;
        monitor.Check();
        if(starts!=3 || !monitor.UseEtw) throw new Exception("ETW session lost after resume or PID change");
        active.Failure="permission declined";
        active.Ended=true;
        monitor.Check();
        monitor.OpenFile(wav);
        monitor.Pause(true);
        if(monitor.UseEtw || starts!=3 || fallback!=1 || hits!=5) throw new Exception("ETW fallback");
        var settings=new LocalSettings{Alerts=new List<Alert>(),Paths=new Dictionary<string,string>(),UseEtw=true};
        string folder=Path.Combine(Path.GetDirectoryName(wav),"mode");
        settings.Save(folder);
        if(!LocalSettings.Load(folder).UseEtw) throw new Exception("Detection settings");
        Console.WriteLine("OK: ETW repeated OPEN, pause, simulated denial, settings, filter paths");
    }
    static void CheckFileProbe() {
        var paths=new Dictionary<string,int>{{@"\Device\Volume\drop.mp3",7}};
        var objects=new Dictionary<long,int>();
        var memory=System.Runtime.InteropServices.Marshal.AllocHGlobal(256);
        try {
            foreach(int width in new[]{4,8}) foreach(int version in new[]{0,1}) {
                int offset=width*(version==1?1:2);
                int start=offset+width+(version==1?16:12);
                var bytes=new byte[256];
                bytes[offset]=42;
                bytes[offset+8]=42;
                System.Text.Encoding.Unicode.GetBytes(@"\Device\Volume\drop.mp3").CopyTo(bytes,start);
                System.Runtime.InteropServices.Marshal.Copy(bytes,0,memory,256);
                Func<int,int> decode=id=>Collector.Decode(id,version,width,memory,256,paths,objects);
                if(decode(15)!=-1 || decode(12)!=7 || decode(15)!=7 || decode(15)!=7 ||
                   decode(14)!=-1 || decode(15)!=-1 || decode(12)!=7)
                    throw new Exception("Invalid file event correlation");
                System.Runtime.InteropServices.Marshal.WriteByte(memory,start,65);
                if(decode(12)!=-1 || decode(15)!=-1 ||
                   Collector.Decode(12,version,width,memory,3,paths,objects)!=-1)
                    throw new Exception("Unexpected file match");
            }
        } finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(memory); }
        Console.WriteLine("OK: ETW synthetic create/read/close, reuse, truncated events, v0/v1 x86/x64");
    }
    [STAThread] static void Main() {
        if(Environment.GetEnvironmentVariable("POE_SYNC_LOOPBACK")!=null){SyncTests.Client();return;}
        CheckFilterLoading();
        CheckFileProbe();
        if(Overlay.AdaptiveMode(1,.8,1)!=4 || Overlay.AdaptiveMode(1,.4,1)!=3 ||
           Overlay.AdaptiveMode(1,.1,1)!=0 || Overlay.AdaptiveMode(0,1,5)!=0)
            throw new Exception("Adaptive sizing");
        var pressure=new Overlay.Pressure();
        for(int i=0;i<12;i++) pressure.Observe(30);
        if(pressure.Resolve(1)!=4 || pressure.Resolve(0)!=0 || Overlay.PixelLimit(2560,0)!=2560 ||
            Overlay.PixelLimit(2560,4)!=960 || Overlay.PixelLimit(128,3)!=128) throw new Exception("Quality limits");
        for(int i=0;i<135;i++) pressure.Observe(0);
        if(pressure.Resolve(1)!=0) throw new Exception("Adaptive recovery");
        var bounds=Overlay.VisibleBounds(new System.Windows.Rect(120,250,300,200),new System.Windows.Rect(0,0,2560,1440));
        if(bounds.Width>304 || bounds.Height>204) throw new Exception("Overlay surface");
        Console.WriteLine("OK: quality modes, adaptive recovery, overlay surface");
            var burst=Environment.GetEnvironmentVariable("POE_OVERLAY_BURST");
            if(!string.IsNullOrEmpty(burst)) {
                int mode=int.Parse(Environment.GetEnvironmentVariable("POE_BURST_MODE")??"0");
                var demo=new Overlay();
                demo.Prepare();
                Console.WriteLine("Renderer: "+demo.Renderer);
                var run=new System.Windows.Threading.DispatcherFrame();
                var clock=System.Diagnostics.Stopwatch.StartNew();
                var timer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(85) };
                int fired=0,peak=0;
                string error=null;
                demo.Error=message=>error=message;
                timer.Tick+=delegate {
                    if(fired<12) {
                        fired++;
                        demo.Show(new Alert { GlobalQuality=mode, Duration=340, FadeIn=0, FadeOut=0,
                            Visual=new Visual {Width=2560,Height=1440} },burst);
                    }
                    peak=Math.Max(peak,demo.ActiveCount);
                    if(clock.ElapsedMilliseconds>6000 || (fired==12 && demo.ActiveCount==0)) {
                        timer.Stop();
                        run.Continue=false;
                    }
                };
                timer.Start();
                System.Windows.Threading.Dispatcher.PushFrame(run);
                Console.WriteLine("Burst: starts={0}, frame changes={1}, decodes={2}, peak={3}, total={4}ms",
                    demo.Started,demo.FrameChanges,demo.Cache.Decodes,peak,clock.ElapsedMilliseconds);
                if(error!=null || demo.Started!=12 || demo.FrameChanges<24 || demo.Cache.Decodes!=1 ||
                   demo.ActiveCount!=0 || peak<2) throw new Exception("Repeated GIF playback failed "+error);
                Console.WriteLine("After burst: "+demo.Diagnostics);
                demo.CloseAll();
            }

        CheckBlankViews();
        var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).FullName;
        try {
            UpdateTests.Run(dir);
            SyncTests.Run(dir);
            var filter=Path.Combine(dir,"a.filter");
            File.WriteAllText(filter,"# [[0100]] Index\n#====\n# [[0300]] Gems\n#====\n# Subcategory\nShow\nBaseType == \"A\" \"B\"\nCustomAlertSound \"low sound.mp3\" 50\nHide\nCustomAlertSound \"x.wav\"");
            var rules=Filters.Read(filter);
            if (rules.Count!=1 || rules[0].Items.Count!=2 || rules[0].Category!="Gems") throw new Exception("filter");
            // Two 1x1 frames with delays of 10 and 30 hundredths.
            var gif=Path.Combine(dir,"test.gif");
            string header="47494638396101000100800000000000FFFFFF";
            string frame="00002C0000000001000100000202440100";
            string hex=header+"21F904000A00"+frame+"21F904001E00"+frame+"3B";
            var bytes=new byte[hex.Length/2];
            for(int i=0;i<bytes.Length;i++) bytes[i]=Convert.ToByte(hex.Substring(i*2,2),16);
            File.WriteAllBytes(gif,bytes);
            int start=200,end=400;
            GifTiming.Fit(GifTiming.Cycle(gif),ref start,ref end);
            if(start!=133 || end!=267) throw new Exception("GIF timing");
            File.AppendAllText(filter,"\n# Another subcategory\nShow\nBaseType == \"B\" \"C\"\nCustomAlertSound \"low sound.mp3\"\nShow\nCustomAlertSound \"other.wav\"\n#====\n# [[9999]] Other\n#====\nShow\nCustomAlertSound \"other.wav\"");
            var grouped=Filters.Read(filter);
            if(grouped.Count!=3 || grouped[0].Items.Count!=3 || grouped[1].Category!="Gems" || grouped[2].Category!="Other")
                throw new Exception("categories");
            var path=Path.Combine(dir,"profile.poeprofile");
            Profiles.Export(path,new List<Alert>{new Alert{Sound=rules[0].Sound,Media="test.gif"}},dir);
            using(var zip=ZipFile.OpenRead(path))
                if(zip.Entries.Count!=2 || zip.GetEntry("profile.json")==null || zip.GetEntry("images/test.gif")==null)
                    throw new Exception("profile");
            var dest=Directory.CreateDirectory(Path.Combine(dir,"recipient")).FullName;
            File.WriteAllText(Path.Combine(dest,"test.gif"),"local");
            var recipient=new MainWindow(dest);
            recipient.ImportProfile(path,entries=>true);
            var received=LocalSettings.Load(dest);
            if(received.Alerts.Count!=1 || received.Alerts[0].Media!="test (2).gif" ||
               received.Alerts[0].Duration!=400 || File.ReadAllText(Path.Combine(dest,"test.gif"))!="local")
                throw new Exception("import media collision");
            recipient.ImportProfile(path,entries=>false);
            recipient.ImportProfile(path,entries=>true);
            recipient.Close();
            if(Directory.GetFiles(dest,"*.gif").Length!=2 || LocalSettings.Load(dest).Alerts.Count!=1)
                throw new Exception("duplicate import");
            var reopened=new MainWindow(dest);
            reopened.Close();
            var invalid=Path.Combine(dir,"bad.poeprofile");
            Profiles.Export(invalid,new List<Alert>{new Alert{Sound="../bad.wav",Media="test.gif"}},dir);
            try { Profiles.Import(invalid,dest,entries=>true); throw new Exception("unsafe path"); }
            catch(InvalidDataException) {}
            var partial=Path.Combine(dir,"partial.poeprofile");
            using(var zip=ZipFile.Open(partial,ZipArchiveMode.Create)) {
                using(var output=zip.CreateEntry("profile.json").Open())
                    new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(List<Alert>)).WriteObject(output,
                        new List<Alert>{new Alert{Sound="a.wav",Media="first.gif"},new Alert{Sound="b.wav",Media="absent.gif"}});
                zip.CreateEntryFromFile(gif,"images/first.gif");
            }
            try { Profiles.Import(partial,dest,entries=>true); throw new Exception("incomplete profile"); }
            catch(InvalidDataException) {}
            if(File.Exists(Path.Combine(dest,"first.gif"))) throw new Exception("import rollback");
            string state="";
            var monitor=new GameMonitor(s=>state=s,(name,score)=>{});
            int simulated=0;
            monitor.Locate=()=>simulated;
            monitor.Pause(false);
            if(state!="Waiting for PoE 2") throw new Exception("wait");
            simulated=System.Diagnostics.Process.GetCurrentProcess().Id;
            monitor.Check();
            if(monitor.ConnectedPid!=simulated) throw new Exception("attach");
            monitor.Pause(true);
            monitor.Check();
            if(state!="Paused" || monitor.ConnectedPid!=0) throw new Exception("paused");
            monitor.Pause(false);
            if(monitor.ConnectedPid!=simulated) throw new Exception("resume");
            simulated=0;
            monitor.Check();
            if(monitor.ConnectedPid!=0) throw new Exception("detach");
            simulated=System.Diagnostics.Process.GetCurrentProcess().Id;
            monitor.Check();
            if(monitor.ConnectedPid!=simulated) throw new Exception("reconnect");
            monitor.Pause(true);
            var startupFolder=Path.Combine(dir,"Startup test");
            var shortcut=Path.Combine(startupFolder,"POE2FilterAudioImage.lnk");
            WindowsStartup.SetShortcut(startupFolder,System.Windows.Forms.Application.ExecutablePath,true);
            if(new FileInfo(shortcut).Length==0) throw new Exception("Startup shortcut");
            WindowsStartup.SetShortcut(startupFolder,System.Windows.Forms.Application.ExecutablePath,false);
            if(File.Exists(shortcut)) throw new Exception("Startup shortcut removal");
            var window = new MainWindow(dir);
            if (window.Title!="POE2FilterAudioImage · Legacy") throw new Exception("title");
            var panel=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)window.Content).Content;
            var duration=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Slider>(panel.Children));
            var grid=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Primitives.UniformGrid>(panel.Children));
            var media=((Picker)grid.Children[3]).Target;
            duration.Value=4500;
            media.Items.Add(gif);
            media.SelectedItem=gif;
            WaitForPreview(window);
            if(window.MediaPreview.Source==null) throw new Exception("GIF thumbnail");
            using(File.Open(gif,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {}
            if(duration.IsEnabled || duration.Value!=400) throw new Exception("lock GIF");
            media.Items.Add("still.png");
            media.SelectedItem="still.png";
            if(window.MediaPreview.Source!=null) throw new Exception("missing thumbnail");
            if(!duration.IsEnabled || duration.Value!=4500) throw new Exception("restore PNG");
            var filters=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.ComboBox>(panel.Children),box=>box.Name=="LootFilter");
            filters.Items.Add(filter);
            filters.SelectedItem=filter;
            var sounds=((Picker)grid.Children[2]).Target;
            sounds.SelectedIndex=1;
            var headerPanel=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.DockPanel>(panel.Children));
            var scan=(System.Windows.Controls.Button)headerPanel.Children[0];
            var newFilter=Path.Combine(dir,"new.filter");
            File.Copy(filter,newFilter);
            scan.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if(!filters.Items.Contains(newFilter) || (string)filters.SelectedItem!=filter || sounds.SelectedIndex!=1)
                throw new Exception("filter discovery");
            File.Move(newFilter,newFilter+".off");
            scan.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if(filters.Items.Contains(newFilter) || (string)filters.SelectedItem!=filter || sounds.SelectedIndex!=1)
                throw new Exception("filter removal");
            var refresh=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Button>(panel.Children),
                button=>button.Content.ToString().Contains("Refresh audio"));
            media.SelectedItem="test.gif";
            File.Copy(gif,Path.Combine(dir,"new.gif"));
            File.AppendAllText(filter,"\nShow\nCustomAlertSound \"new.mp3\"");
            refresh.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if(!media.Items.Contains("new.gif") || media.Items.Contains("still.png") ||
                (string)media.SelectedItem!="test.gif" || duration.IsEnabled || sounds.Items.Count!=4 ||
                sounds.SelectedIndex!=1) throw new Exception("refresh");
            string wav=Path.Combine(dir,"other.wav");
            using(var writer=new NAudio.Wave.WaveFileWriter(wav,new NAudio.Wave.WaveFormat(48000,16,1))) {
                for(int i=0;i<12000;i++) writer.WriteSample((float)Math.Sin(i*0.1));
            }
            CheckDetectionModes(wav);
            var add=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Button>(panel.Children),
                button=>button.Content.ToString().StartsWith("Add or update"));
            foreach(int percent in new[]{0,1,25,50,99,100}) {
                var check=new Alert { Chance=percent };
                int hits=0;
                for(int roll=0;roll<100;roll++) if(check.ShouldShow(roll)) hits++;
                if(hits!=percent) throw new Exception("chance");
            }
            if(!new Alert { Chance=null }.ShouldShow(99)) throw new Exception("legacy chance");
            System.Linq.Enumerable.ElementAt(System.Linq.Enumerable.OfType<System.Windows.Controls.Slider>(panel.Children),4).Value=37;
            var sizeEditor=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<VisualEditor>(panel.Children));
            sizeEditor.Load(new Visual { Width=4096,Height=2048,Locked=false });
            sizeEditor.Scale.Value=125;
            var qualityBoxes=System.Linq.Enumerable.OfType<System.Windows.Controls.ComboBox>(panel.Children);
            var globalQuality=System.Linq.Enumerable.First(qualityBoxes,x=>x.Name=="GlobalQuality");
            var alertQuality=System.Linq.Enumerable.First(qualityBoxes,x=>x.Name=="AlertQuality");
            if(globalQuality.SelectedIndex!=0 || alertQuality.SelectedIndex!=0) throw new Exception("Quality defaults");
            globalQuality.SelectedIndex=3;
            alertQuality.SelectedIndex=2;
            add.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            globalQuality.SelectedIndex=4;
            if(LocalSettings.Load(dir).Alerts[0].Quality!=1) throw new Exception("Legacy override");
            if(LocalSettings.Load(dir).Alerts.Count!=1) throw new Exception("immediate save");
            var sliders=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OfType<System.Windows.Controls.Slider>(panel.Children));
            sliders[3].Value=71;
            window.Close();
            var restored=new MainWindow(dir);
            WaitForPreview(restored);
            if(restored.MediaPreview.Source==null) throw new Exception("Saved preview did not load at startup");
            var firstPreview=restored.MediaPreview.Source;
            restored.play.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            var previewClock=System.Diagnostics.Stopwatch.StartNew();
            while(restored.MediaPreview.Source==firstPreview && previewClock.ElapsedMilliseconds<2000) {
                restored.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate {}));
                System.Threading.Thread.Sleep(10);
            }
            if(restored.MediaPreview.Source==firstPreview) throw new Exception("preview playback");
            restored.sample.IsChecked=true;
            if(restored.play.Content.ToString()!="Play") throw new Exception("eyedropper pause");
            restored.sample.IsChecked=false;
            var view=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)restored.Content).Content;
            var row=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Primitives.UniformGrid>(view.Children));
            var controls=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OfType<System.Windows.Controls.Slider>(view.Children));
            if(LocalSettings.Load(dir).Alerts[0].Visual.Width!=5120 || controls[4].Value!=37 || LocalSettings.Load(dir).Alerts[0].Chance!=37 || controls[3].Value!=71 || controls[0].IsEnabled || controls[0].Value!=400 ||
                (((Picker)row.Children[2]).Target).SelectedIndex!=1 ||
                (string)(((Picker)row.Children[3]).Target).SelectedItem!="test.gif" ||
                System.Linq.Enumerable.Last(System.Linq.Enumerable.OfType<System.Windows.Controls.ListBox>(view.Children)).Items.Count!=1)
                throw new Exception("restore");
            restored.Close();
            File.Move(wav,wav+".off");
            var missing=new MainWindow(dir);
            var missingView=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)missing.Content).Content;
            if(!System.Linq.Enumerable.Any(System.Linq.Enumerable.OfType<System.Windows.Controls.TextBlock>(missingView.Children),
                label=>label.Text.Contains("Suspended alert"))) throw new Exception("missing sound");
            File.Move(wav+".off",wav);
            System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Button>(missingView.Children),
                button=>button.Content.ToString().Contains("Refresh audio")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if(System.Linq.Enumerable.Any(System.Linq.Enumerable.OfType<System.Windows.Controls.TextBlock>(missingView.Children),
                label=>label.Text.Contains("Suspended alert"))) throw new Exception("reconnect sound");
            var replacement=Path.Combine(dir,"replace.poeprofile");
            Profiles.Export(replacement,new List<Alert>{new Alert { Sound="other.wav",Category="Gems",Media="test.gif",Chance=13,Size=830,Sensitivity=69,Once=true,Duration=2000,Opacity=60 }},dir);
            missing.ImportProfile(replacement,entries=>false);
            if(LocalSettings.Load(dir).Alerts[0].Chance!=37) throw new Exception("cancel import");
            missing.ImportProfile(replacement,entries=>true);
            missing.Close();
            var restoredRule=LocalSettings.Load(dir).Alerts[0];
            if(restoredRule.Quality!=1 || restoredRule.GlobalQuality!=4) throw new Exception("Legacy local quality import");
            if(!restoredRule.Once || restoredRule.Opacity!=60 || restoredRule.Duration!=2000 || restoredRule.Chance!=13 || restoredRule.Size!=830 || restoredRule.Sensitivity!=69)
                throw new Exception("imported settings");
            if(restoredRule.OpacityAt(100)!=0.3 || restoredRule.OpacityAt(400)!=0.6 ||
                restoredRule.OpacityAt(1800)!=0.3 || restoredRule.OpacityAt(2000)!=0)
                throw new Exception("opacity curve");
            int[] ends={100,400};
            if(Overlay.FrameAt(400,ends,true)!=0 || Overlay.FrameAt(400,ends,false)!=1 ||
                Overlay.FrameAt(900,ends,true)!=1) throw new Exception("loop");
            var editor=new MainWindow(dir);
            var editorPanel=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)editor.Content).Content;
            var once=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.CheckBox>(editorPanel.Children),box=>box.Name!="StartWithWindows");
            var editSliders=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OfType<System.Windows.Controls.Slider>(editorPanel.Children));
            if(once.IsChecked!=true || !editSliders[0].IsEnabled || editSliders[0].Value!=2000 || editSliders[5].Value!=60)
                throw new Exception("restore loop");
            once.IsChecked=false;
            if(editSliders[0].IsEnabled || editSliders[0].Value!=400) throw new Exception("automatic cycle");
            once.IsChecked=true;
            if(editSliders[0].Value!=2000) throw new Exception("manual duration");
            if(Environment.GetEnvironmentVariable("POE_TEST_PLAYBACK")=="1") {
                var silent=Path.Combine(dir,"silent.wav");
                using(var writer=new NAudio.Wave.WaveFileWriter(silent,new NAudio.Wave.WaveFormat(44100,16,1)))
                    writer.Write(new byte[22050],0,22050);
                bool opened=false;
                editor.PlayPreview(silent,delegate { opened=true; });
                if(!opened) throw new Exception("WAV preview failed");
            }
            var previewRow=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Grid>(editorPanel.Children),
                g=>g.Children.Count==2 && g.Children[1] is System.Windows.Controls.Button);
            var previewAudio=(System.Windows.Controls.Button)previewRow.Children[1];
            string selectedAudio=null;
            editor.PlayPreview=(file,show)=>selectedAudio=file;
            previewAudio.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if(selectedAudio!=wav) throw new Exception("selected preview sound");
            // Changing rows before the debounce expires must not overwrite the next alert.
            var extra=Path.Combine(dir,"extra.poeprofile");
            Profiles.Export(extra,new List<Alert>{new Alert { Sound="extra.wav", Category="Other", Media="test.gif", Chance=44, Size=350 }},dir);
            editor.ImportProfile(extra,entries=>true);
            var list=System.Linq.Enumerable.Last(System.Linq.Enumerable.OfType<System.Windows.Controls.ListBox>(editorPanel.Children));
            var scroller=(System.Windows.Controls.ScrollViewer)editor.Content;
            scroller.Measure(new System.Windows.Size(740,480));
            scroller.Arrange(new System.Windows.Rect(0,0,740,480));
            scroller.UpdateLayout();
            scroller.ScrollToBottom();
            scroller.UpdateLayout();
            double offset=scroller.VerticalOffset;
            list.SelectedIndex=0;
            scroller.UpdateLayout();
            if(offset<=0 || Math.Abs(scroller.VerticalOffset-offset)>1 || list.SelectedIndex!=0)
                throw new Exception("scroll selection moved");
            if(editSliders[4].Value!=13 || editSliders[5].Value!=60) throw new Exception("edit selection");
            editSliders[0].Value=1740;
            var editSize=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<VisualEditor>(editorPanel.Children));
            editSize.Load(new Visual { Width=923,Height=460 });
            editSliders[3].Value=74;
            editSliders[4].Value=32;
            editSliders[5].Value=42;
            var editGrid=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Primitives.UniformGrid>(editorPanel.Children));
            (((Picker)editGrid.Children[3]).Target).SelectedItem="new.gif";
            list.SelectedIndex=1;
            if(editSliders[4].Value!=44 || editSize.Value.Width!=0) throw new Exception("edit switched");
            previewAudio.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if(selectedAudio!=Path.Combine(dir,"extra.wav")) throw new Exception("saved preview sound");
            editSliders[4].Value=17;
            list.SelectedIndex=0;
            WaitForPreview(editor);
            if(editor.MediaPreview.Source==null || (string)editor.MediaPreview.ToolTip!="new.gif") throw new Exception("saved thumbnail");
            if(editSliders[4].Value!=32 || editSliders[0].Value!=1740) throw new Exception("edit lost");
            var lang=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.ComboBox>(editorPanel.Children),b=>b.Name=="Language");
            if(lang.SelectedIndex!=0) throw new Exception("English default");
            lang.SelectedIndex=1;
            editor.Close();
            var edited=LocalSettings.Load(dir).Alerts;
            if(edited.Count!=2 || edited[0].Media!="new.gif" || edited[0].Duration!=1740 || edited[0].Visual.Width!=923 ||
                edited[0].Sensitivity!=74 || edited[0].Chance!=32 || edited[0].Opacity!=42 ||
                edited[1].Chance!=17 || edited[1].Size!=350) throw new Exception("edit persistence");
            var pt=new MainWindow(dir);
            var ptPanel=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)pt.Content).Content;
            var ptRow=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Grid>(ptPanel.Children),
                g=>g.Children.Count==2 && g.Children[1] is System.Windows.Controls.Button);
            if(((System.Windows.Controls.Button)ptRow.Children[0]).Content.ToString()!="Testar overlay" ||
                ((System.Windows.Controls.Button)ptRow.Children[1]).Content.ToString()!="Testar overlay com áudio")
                throw new Exception("Portuguese");
            pt.Close();
            var longPath=Path.Combine(dir,"long.wav");
            var noise=new Random(40);
            using(var writer=new NAudio.Wave.WaveFileWriter(longPath,new NAudio.Wave.WaveFormat(48000,16,1))) {
                for(int i=0;i<240000;i++) writer.WriteSample(i<12000 ? (float)noise.NextDouble()-0.5f : 0f);
            }
            double seconds;
            var sound=Detector.Read(longPath,out seconds);
            if(seconds!=5 || sound.Length>96000) throw new Exception("full length");
            var single=new Detector();
            single.Register("long",sound,48000,85,seconds);
            int matches=0;
            single.Match+=(name,score)=>matches++;
            single.Process(sound,48000);
            single.Process(new float[48000],48000);
            single.Process(sound,48000);
            if(matches!=1) throw new Exception("duplicate at 3s");
            single.Process(new float[24000],48000);
            single.Process(sound,48000);
            if(matches!=2) throw new Exception("second sound");
            Console.WriteLine("OK: audio preview + thumbnails + direct alert editing + 5s lockout + looping GIF + opacity + English/Portuguese + profile restore");
            Console.WriteLine("OK: categories + profile import/export + WPF + GIF timing + monitor lifecycle + refresh + autosave + chance + 5120px");
            var key=new Visual { Key=true };
            byte[] colors={0,255,0,255,0,0,255,123};
            key.Apply(colors);
            if(colors[3]!=0 || colors[7]!=123 || colors[6]!=255) throw new Exception("chroma");
            if(!Picker.Matches(grouped[0],"GEMS") || !Picker.Matches(grouped[0],"low sound") ||
               !Picker.Matches("test.PNG","esT")) throw new Exception("search");
            var styled=Path.Combine(dir,"styled.poeprofile");
            Profiles.Export(styled,new List<Alert>{new Alert{Sound="x.wav",Media="test.gif",Visual=new Visual{
                Key=true,Width=860,Height=326,Locked=false,Color=255,Tolerance=40,Softness=15,Spill=60 }}},dir);
            var style=Profiles.Import(styled,dir,entries=>true)[0].Visual;
            if(style.Locked || style.Width!=860 || style.Height!=326 || style.Color!=255 || !style.Key ||
                style.Spill!=60 || style.Tolerance!=40 || style.Softness!=15) throw new Exception("visual profile");
            var sorted=new System.Windows.Controls.ComboBox();
            sorted.Items.Add("z.png"); sorted.Items.Add("a.png"); sorted.SelectedIndex=0;
            new Picker(sorted,true).ApplyOrder();
            if((string)sorted.Items[0]!="a.png" || (string)sorted.SelectedItem!="z.png") throw new Exception("media order");
            var rulesBox=new System.Windows.Controls.ComboBox { ItemsSource=grouped,SelectedIndex=1 };
            new Picker(rulesBox,true).ApplyOrder();
            if(rulesBox.SelectedItem!=grouped[1]) throw new Exception("sound order");
            var dropper=new System.Windows.Controls.Primitives.ToggleButton();
            var dimensions=new VisualEditor(dropper);
            if(dropper.Visibility!=System.Windows.Visibility.Collapsed) throw new Exception("inactive key controls");
            var wide=System.Windows.Media.Imaging.BitmapSource.Create(160,90,96,96,System.Windows.Media.PixelFormats.Bgra32,null,new byte[160*90*4],640);
            dimensions.Source(wide,250);
            var sizing=(System.Windows.Controls.WrapPanel)dimensions.Children[0];
            ((System.Windows.Controls.ComboBox)sizing.Children[1]).SelectedIndex=2;
            if(dimensions.Value.Width!=2560 || dimensions.Value.Height!=1440) throw new Exception("preset");
            var widthBox=(System.Windows.Controls.TextBox)sizing.Children[2];
            widthBox.Text="640";
            if(dimensions.Value.Height!=360) throw new Exception("aspect lock");
            dimensions.Load(new Visual { Locked=false });
            widthBox.Text="860x326";
            if(dimensions.Value.Width!=860 || dimensions.Value.Height!=326) throw new Exception("custom dimensions");
            dimensions.Scale.Value=200;
            if(dimensions.Value.Width!=1720 || dimensions.Value.Height!=652) throw new Exception("scale");
            dimensions.Pick(1,2,3);
            if(dropper.Visibility!=System.Windows.Visibility.Visible) throw new Exception("active key controls");
            dropper.IsChecked=true;
            var keyed=dimensions.Value.Copy();
            dimensions.Load(null);
            if(dropper.IsChecked==true || dropper.Visibility!=System.Windows.Visibility.Collapsed) throw new Exception("key reset");
            dimensions.Load(keyed);
            if(!dimensions.Value.Key || dimensions.Value.Color!=0x010203) throw new Exception("color picker");
            if(!duration.IsMoveToPointEnabled) throw new Exception("click to move");
            var examples=Environment.GetEnvironmentVariable("POE_OVERLAY_TEST");
            if(!string.IsNullOrEmpty(examples)) {
                var demo=new Overlay();
                string error=null;
                demo.Error=message=>error=message;
                foreach(string file in new[]{"test.mp4","test.gif","test.webp"}) {
                    var animation=Motion.New(1400);
                    animation.Sync=file=="test.gif";
                    MotionPreset.Apply(animation,0,0,0);
                    MotionPreset.Apply(animation,1,4,0);
                    MotionPreset.Apply(animation,2,2,file=="test.mp4"?0:file=="test.gif"?1:3);
                    animation.Put(0,0,file=="test.mp4"?24:file=="test.gif"?50:76);
                    demo.Show(new Alert { Animation=animation, Duration=1400,Visual=new Visual { Width=240,Height=136,Key=true }, Once=true },
                        Path.Combine(examples,file));
                }
                var run=new System.Windows.Threading.DispatcherFrame();
                int ticks=0,peak=0;
                var stop=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(20) };
                stop.Tick+=delegate {
                    ticks++;
                    peak=Math.Max(peak,demo.ActiveCount);
                    if(ticks>180 || demo.ActiveCount==0) { stop.Stop();run.Continue=false; }
                };
                stop.Start();
                System.Windows.Threading.Dispatcher.PushFrame(run);
                if(error!=null || peak!=3 || demo.ActiveCount!=0 || ticks<15) throw new Exception("parallel overlay peak="+peak+" active="+demo.ActiveCount+" ticks="+ticks+" "+error);
                Console.WriteLine("OK: 3 simultaneous overlays, {0} UI ticks",ticks);
            }
            Console.WriteLine("OK: chroma + custom dimensions + profile + search");
            foreach(string folder in Environment.GetCommandLineArgs()) {
                if(!Directory.Exists(folder)) continue;
                foreach(var pathToMedia in Directory.GetFiles(folder)) {
                    if(!Profiles.IsImage(pathToMedia)) continue;
                    if(MediaFrames.External(pathToMedia)) {
                        var archive=Path.Combine(dir,Guid.NewGuid().ToString()+".poeprofile");
                        Profiles.Export(archive,new List<Alert>{new Alert{Sound="clip.wav",Media=Path.GetFileName(pathToMedia),Visual=style}},folder);
                        var imported=Profiles.Import(archive,dest,entries=>true);
                        if(imported[0].Visual.Width!=860 || !File.Exists(Path.Combine(dest,imported[0].Media)))
                            throw new Exception("video profile");
                    }
                    int decoded=0;
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    MediaFrames.Decode(pathToMedia,key,2560,false,(decodedFrame,ms)=>{
                        if(!decodedFrame.IsFrozen || decodedFrame.PixelWidth==0 || ms<=0) throw new Exception("bad frame");
                        decoded++;
                        return true;
                    });
                    Console.WriteLine("{0}: {1} frames in {2} ms",Path.GetFileName(pathToMedia),decoded,watch.ElapsedMilliseconds);
                    if(decoded==0 || (Path.GetFileName(pathToMedia)=="test.webp" && decoded<2)) throw new Exception("missing frames");
                }
            }
            foreach (var input in Environment.GetCommandLineArgs()) {
                if (input.EndsWith(".gif")) {
                    int ms=GifTiming.Cycle(input);
                    var overlay=new Overlay();
                    overlay.Show(new Alert { Duration=ms },input);
                    var loop=new System.Windows.Threading.DispatcherFrame();
                    var timeout=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(ms+250) };
                    timeout.Tick+=delegate { timeout.Stop(); loop.Continue=false; };
                    timeout.Start();
                    System.Windows.Threading.Dispatcher.PushFrame(loop);
                    if(overlay.ActiveCount!=0) throw new Exception("Overlay timeout");
                    Console.WriteLine("GIF overlay: {0} ms",ms);
                }
                if(input.EndsWith(".mp3") || input.EndsWith(".wav")) {
                    var samples=Detector.Read(input);
                    var detector=new Detector();
                    detector.Register(input,samples,48000);
                    int count=0;
                    detector.Match+=(name,score)=>{ count++; Console.WriteLine("{0}: {1:P1}",Path.GetFileName(name),score); };
                    var random=new Random(21);
                    var mix=new float[samples.Length+48000];
                    for(int i=0;i<mix.Length;i++) mix[i]=(float)((random.NextDouble()-0.5)*0.0001);
                    for(int i=0;i<samples.Length;i++) mix[24003+i]+=samples[i]*0.01f;
                    detector.Process(mix,48000);
                    if(count!=1) throw new Exception("FAIL "+count+" "+input);
                }
                if (!input.EndsWith(".filter")) continue;
                var parsed=Filters.Read(input);
                var unique=new HashSet<string>();
                foreach(var rule in parsed) {
                    unique.Add(rule.Sound);
                    if(rule.Category=="Exceptional Items" || rule.Category=="Gold" || rule.Category=="High Unidentified Mod Tier")
                        Console.WriteLine("{0}: {1} items",rule,rule.Items.Count);
                }
                Console.WriteLine("{0} groups, {1} sounds",parsed.Count,unique.Count);
            }
        } finally { Directory.Delete(dir,true); }
    }
}
