using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;

namespace POE2FilterAudioImage.Desktop {
    internal sealed partial class EditorWindow {
        static void Require(bool ok,string message) {if(!ok) throw new Exception(message);}
        static int CheckViews() {
            Directory.CreateDirectory("obj");
            string dir=Directory.CreateDirectory(Path.Combine("obj","preview-check-"+Guid.NewGuid().ToString("N"))).FullName;
            try {
                new Application();
                string suffix="."+Guid.NewGuid().ToString("N");
                using(var gate=SingleInstance.Acquire(suffix))
                    Require(gate!=null && SingleInstance.Acquire(suffix)==null,"Duplicate instance");
                using(var gate=SingleInstance.Acquire(suffix)) Require(gate!=null,"Instance release");
                string filter=Path.Combine(dir,"Atlas.filter");
                File.WriteAllText(filter,"#====\n# [[0300]] Currency\n#====\nShow\nBaseType \"Divine Orb\"\nCustomAlertSound \"divine.wav\"\nShow\nCustomAlertSound \"other.wav\"");
                using(var writer=new WaveFileWriter(Path.Combine(dir,"divine.wav"),new WaveFormat(48000,16,1)))
                    for(int i=0;i<24000;i++) writer.WriteSample((float)Math.Sin(i*.13));
                File.Copy(Path.Combine(dir,"divine.wav"),Path.Combine(dir,"other.wav"));
                foreach(string file in new[]{"first.png","second.png"})
                    using(var source=Asset("Doryani.png")) using(var output=File.Create(Path.Combine(dir,file))) source.CopyTo(output);
                var view=new EditorWindow(dir);
                view.Exercise(dir);
                File.WriteAllText("obj/preview-result.txt","OK: isolated settings, draft, replacement, media, profile, tabs, mutex, motion editor and curves");
                return 0;
            } catch(Exception e) {File.WriteAllText("obj/preview-result.txt",e.ToString());return 1;}
            finally {Directory.Delete(dir,true);}
        }
        void Press(int index) {
            ((Button)actions.Children[index]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }
        void Snapshot(int i) {
            root.Measure(new Size(root.Width,root.Height));
            root.Arrange(new Rect(0,0,root.Width,root.Height));
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while(preview!=null && !preview.Ready && watch.ElapsedMilliseconds<4000) {
                root.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
                System.Threading.Thread.Sleep(10);
            }
            if(preview!=null) Require(preview.Original!=null,"No media on "+i);
            root.UpdateLayout();
            var surface=new RenderTargetBitmap((int)root.Width,(int)root.Height,96,96,PixelFormats.Pbgra32);
            surface.Render(root);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(surface));
            using(var file=File.Create("obj/preview-"+i+".png")) png.Save(file);
        }
        void Exercise(string dir) {
            Require(model.Rules.Count==2 && model.Alerts.Count==0,"Filter scan");
            model.Monitor.Locate=()=>0;
            model.Monitor.Pause(false);model.Monitor.Pause(true);
            model.Data.Paused=true;
            Snapshot(0);
            Go(1);Press(0);
            Require(tab==4 && model.Draft!=null,"New Alert");
            var boxes=panel.Children.OfType<Grid>().SelectMany(r=>r.Children.OfType<Picker>()).ToArray();
            boxes[0].Target.SelectedIndex=0;
            boxes[1].Target.SelectedIndex=0;
            var draft=model.Draft;
            draft.Chance=43;
            Go(3);Go(1);Press(0);
            Require(model.Draft==draft && draft.Media=="first.png" && draft.Sound=="divine.wav","Draft lost");
            Snapshot(4);
            model.Flush();
            Require(LocalSettings.Load(dir).Alerts.Count==0,"Draft saved prematurely");
            Press(0);
            Require(model.Draft==null && model.Alerts.Count==1 && tab==1,"Create: "+status.Text);
            Snapshot(1);Go(2);Snapshot(2);
            var visual=panel.Children.OfType<VisualEditor>().Single();
            visual.Pick(12,120,45);
            Require(model.Selected.Visual.Key && model.Selected.Visual.Color==0x0C782D,"Chroma key");
            var slider=panel.Children.OfType<Grid>().SelectMany(g=>g.Children.OfType<DockPanel>()).SelectMany(d=>d.Children.OfType<Slider>()).First();
            slider.Value=76;
            Snapshot(6);
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(model.Delay.IsEnabled && timer.ElapsedMilliseconds<2500) {
                root.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
                System.Threading.Thread.Sleep(10);
            }
            Require(!model.Delay.IsEnabled,"Auto-save timer");
            Require(LocalSettings.Load(dir).Alerts[0].Opacity==76,"Auto-save");
            Go(1);Press(0);Press(1);
            Require(model.Draft==null && model.Alerts.Count==1,"Cancel");
            Begin();
            model.Draft.Sound=draft.Sound;model.Draft.Category=draft.Category;model.Draft.Media="second.png";
            Require(!model.Create((a,b)=>false) && model.Draft!=null && model.Selected==draft,"Decline");
            Require(model.Create((a,b)=>a.Media=="first.png" && b.Media=="second.png"),"Replace");
            Require(model.Alerts.Count==1 && LocalSettings.Load(dir).Alerts.Single().Media=="second.png","Replacement persistence");
            Go(3);Snapshot(3);
            query.Text="unmatched";
            Require(Find<TextBlock>("Count").Text.Contains("0 of 1"),"Empty search");
            query.Text="DIVINE";
            Require(library.Children.Count==1,"Sound search");
            ((Button)library.Children[0]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Require(tab==1 && model.Selected.Sound=="divine.wav","Open search result");
            query.Clear();
            Require(inspector.Children.Count==1 && library.Children.Count==0,"Pinned alert");
            Go(3);
            model.Selected.Animation=MotionEditor.CheckMotion(model.Selected,dir);
            var path=Path.Combine(dir,"sample.poeprofile");
            model.Data.SetQuality(3);
            model.Selected.QualityOverride=0;
            model.Flush();
            var preferences=LocalSettings.Load(dir);
            Require(preferences.GlobalQuality==3 && preferences.Alerts.Single().Quality==0,"Local quality override");
            Profiles.Export(path,model.Alerts,dir);
            using(var zip=System.IO.Compression.ZipFile.OpenRead(path))
            using(var json=new StreamReader(zip.GetEntry("profile.json").Open()))
                Require(!json.ReadToEnd().Contains("Quality"),"Profile leaked quality settings");
            model.Selected.QualityOverride=4;
            Require(model.Import(path,list=>true) && model.Selected.Quality==4,"Import overwrote local quality");
            model.Remove();
            Require(model.Import(path,list=>true) && model.Alerts.Count==1,"Profile");
            Require(model.Alerts.Single().Animation.Tracks[2].Count==3,"Motion profile");
            Require(model.Selected.Quality==3 && model.Selected.QualityOverride==null,"Imported alert inheritance");
            L.Portuguese=true;
            root.Width=1380;root.Height=710;Go(1);Snapshot(5);
            model.Stop();
            if(preview!=null) preview.Stop();
            var legacy=new MainWindow(dir);
            legacy.Close();
            var restored=LocalSettings.Load(dir).Alerts.Single();
            Require(restored.Media=="second.png" && restored.Animation!=null,"Legacy compatibility");
        }
    }
}
