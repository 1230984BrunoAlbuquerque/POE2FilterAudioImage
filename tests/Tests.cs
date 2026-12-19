using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using POE2FilterAudioImage;

class Tests {
    [STAThread] static void Main() {
        var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).FullName;
        try {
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
            var window = new MainWindow(dir);
            if (window.Title!="POE2FilterAudioImage") throw new Exception("title");
            var panel=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)window.Content).Content;
            var duration=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Slider>(panel.Children));
            var grid=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Primitives.UniformGrid>(panel.Children));
            var media=(System.Windows.Controls.ComboBox)grid.Children[3];
            duration.Value=4500;
            media.Items.Add(gif);
            media.SelectedItem=gif;
            if(window.MediaPreview.Source==null) throw new Exception("GIF thumbnail");
            using(File.Open(gif,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {}
            if(duration.IsEnabled || duration.Value!=400) throw new Exception("lock GIF");
            media.Items.Add("still.png");
            media.SelectedItem="still.png";
            if(window.MediaPreview.Source!=null) throw new Exception("missing thumbnail");
            if(!duration.IsEnabled || duration.Value!=4500) throw new Exception("restore PNG");
            var filters=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.ComboBox>(panel.Children),box=>box.Name!="Language");
            filters.Items.Add(filter);
            filters.SelectedItem=filter;
            var sounds=(System.Windows.Controls.ComboBox)grid.Children[2];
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
            var add=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Button>(panel.Children),
                button=>button.Content.ToString().StartsWith("Add or update"));
            foreach(int percent in new[]{0,1,25,50,99,100}) {
                var check=new Alert { Chance=percent };
                int hits=0;
                for(int roll=0;roll<100;roll++) if(check.ShouldShow(roll)) hits++;
                if(hits!=percent) throw new Exception("chance");
            }
            if(!new Alert { Chance=null }.ShouldShow(99)) throw new Exception("legacy chance");
            System.Linq.Enumerable.ElementAt(System.Linq.Enumerable.OfType<System.Windows.Controls.Slider>(panel.Children),5).Value=37;
            var sizeRow=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.StackPanel>(panel.Children));
            ((System.Windows.Controls.TextBox)sizeRow.Children[0]).Text="4096";
            ((System.Windows.Controls.Button)sizeRow.Children[1]).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            add.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if(LocalSettings.Load(dir).Alerts.Count!=1) throw new Exception("immediate save");
            var sliders=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OfType<System.Windows.Controls.Slider>(panel.Children));
            sliders[4].Value=71;
            window.Close();
            var restored=new MainWindow(dir);
            var view=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)restored.Content).Content;
            var row=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Primitives.UniformGrid>(view.Children));
            var controls=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OfType<System.Windows.Controls.Slider>(view.Children));
            if(controls[3].Value!=5120 || LocalSettings.Load(dir).Alerts[0].Size!=5120 || controls[5].Value!=37 || LocalSettings.Load(dir).Alerts[0].Chance!=37 || controls[4].Value!=71 || controls[0].IsEnabled || controls[0].Value!=400 ||
                ((System.Windows.Controls.ComboBox)row.Children[2]).SelectedIndex!=1 ||
                (string)((System.Windows.Controls.ComboBox)row.Children[3]).SelectedItem!="test.gif" ||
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
            var once=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.CheckBox>(editorPanel.Children));
            var editSliders=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OfType<System.Windows.Controls.Slider>(editorPanel.Children));
            if(once.IsChecked!=true || !editSliders[0].IsEnabled || editSliders[0].Value!=2000 || editSliders[6].Value!=60)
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
            list.SelectedIndex=0;
            if(editSliders[5].Value!=13 || editSliders[6].Value!=60) throw new Exception("edit selection");
            editSliders[0].Value=1740;
            editSliders[3].Value=923;
            editSliders[4].Value=74;
            editSliders[5].Value=32;
            editSliders[6].Value=42;
            var editGrid=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.Primitives.UniformGrid>(editorPanel.Children));
            ((System.Windows.Controls.ComboBox)editGrid.Children[3]).SelectedItem="new.gif";
            list.SelectedIndex=1;
            if(editSliders[5].Value!=44 || editSliders[3].Value!=350) throw new Exception("edit switched");
            previewAudio.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if(selectedAudio!=Path.Combine(dir,"extra.wav")) throw new Exception("saved preview sound");
            editSliders[5].Value=17;
            list.SelectedIndex=0;
            if(editor.MediaPreview.Source==null || (string)editor.MediaPreview.ToolTip!="new.gif") throw new Exception("saved thumbnail");
            if(editSliders[5].Value!=32 || editSliders[0].Value!=1740) throw new Exception("edit lost");
            var lang=System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Controls.ComboBox>(editorPanel.Children),b=>b.Name=="Language");
            if(lang.SelectedIndex!=0) throw new Exception("English default");
            lang.SelectedIndex=1;
            editor.Close();
            var edited=LocalSettings.Load(dir).Alerts;
            if(edited.Count!=2 || edited[0].Media!="new.gif" || edited[0].Duration!=1740 || edited[0].Size!=923 ||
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
