using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NAudio.Wave;

namespace POE2FilterAudioImage.Desktop {
    internal sealed partial class EditorWindow {
        void Begin() {
            model.Begin();
            Go(4);
        }
        void Editor() {
            bool creating=tab==4;
            Title(creating?T("New Alert","Novo alerta"):tab==1?T("Alert Settings","Configurações de alerta"):T("Overlay Settings","Configurações do overlay"));
            var add=Button(T("Add alert","Novo alerta"),Begin);
            if(!creating) {
                if(model.Alerts.Count==0) {
                    panel.Children.Add(Text(T("No saved alerts. Use Add Alert to create one.","Sem alertas salvos. Use Novo alerta para criar um.")));
                    Footer(add);return;
                }
                var existing=new ComboBox();
                foreach(var item in model.Alerts) existing.Items.Add(item.Category+" — "+item.Sound);
                existing.SelectedIndex=model.Alerts.IndexOf(model.Selected);
                var choose=new Picker(existing,model.Data.SortAudio);
                choose.ApplyOrder();
                choose.Changed+=delegate {model.Data.SortAudio=choose.Alphabetical;model.Schedule();};
                existing.SelectionChanged+=delegate {
                    var found=model.Alerts.FirstOrDefault(x=>x.Category+" — "+x.Sound==(string)existing.SelectedItem);
                    if(found==null || found==model.Selected) return;
                    model.Selected=found;model.Schedule();Render();
                };
                Row(T("Selected alert","Alerta selecionado"),choose);
            }
            var alert=Editing;
            if(alert==null) return;
            if(tab!=2) {
                var info=Text("");
                Action updateInfo=delegate {
                    var rule=model.Rules.FirstOrDefault(r=>r.Sound==alert.Sound && r.Category==alert.Category);
                    info.Text=rule==null ? (alert.Sound??T("Select a sound","Selecione um som")) :
                        rule.Items.Count==0?rule.Category:string.Join(", ",rule.Items);
                };
                if(creating) {
                    var sound=new ComboBox {ItemsSource=model.Rules};
                    var picker=new Picker(sound,model.Data.SortAudio);
                    picker.ApplyOrder();
                    picker.Changed+=delegate {model.Data.SortAudio=picker.Alphabetical;model.Schedule();};
                    if(model.DraftFilter==model.Data.Filter)
                        sound.SelectedItem=model.Rules.FirstOrDefault(r=>r.Category==alert.Category && r.Sound==alert.Sound);
                    sound.SelectionChanged+=delegate {
                        var r=sound.SelectedItem as Rule;
                        if(r==null) return;
                        alert.Category=r.Category;alert.Sound=r.Sound;model.DraftFilter=model.Data.Filter;
                        updateInfo();BuildLibrary();
                    };
                    Row(T("Category / sound","Categoria / som"),picker);
                    if(model.Rules.Count==0) panel.Children.Add(Text(T("Choose a filter with custom sounds in General.","Selecione um filtro com sons personalizados em Geral.")));
                }
                updateInfo();
                Row(T("Associated items","Itens associados"),new ScrollViewer {Content=info,MaxHeight=82,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
                var media=new ComboBox();
                foreach(var file in model.Media) media.Items.Add(file);
                var select=new Picker(media,model.Data.SortMedia);
                select.ApplyOrder();
                select.Changed+=delegate {model.Data.SortMedia=select.Alphabetical;model.Schedule();};
                media.SelectedItem=alert.Media;
                media.SelectionChanged+=delegate {
                    var name=media.SelectedItem as string;
                    if(name==null || name==alert.Media) return;
                    Guard(()=>{
                        if(!alert.Once && IsGif(name)) GifTiming.Cycle(Path.Combine(model.Images,name));
                        if(alert.Animation!=null){alert.Animation=alert.Animation.Copy();alert.Animation.Cycle=0;}
                        alert.Media=name;model.Timing(alert);model.Changed(alert,true);Render();
                    });
                };
                Row(T("Visual media","Mídia visual"),select);
            }
            var quality=QualityPicker.Create(false,alert.QualityOverride);
            Row(T("Overlay quality","Qualidade do overlay"),quality);
            quality.SelectionChanged+=delegate {
                alert.QualityOverride=QualityPicker.Override(quality);
                model.Changed(alert);
            };
            var pane=preview=new MediaPane(pt);

            if(tab!=2) {
                Range(T("Display chance","Chance de exibição"),alert.Chance??100,100,v=>{alert.Chance=v;model.Changed(alert);});
                Range(T("Sensitivity","Sensibilidade"),alert.Sensitivity,100,v=>{alert.Sensitivity=v;model.Changed(alert,true);});
            }
            if(tab!=1) VisualControls(alert,pane);
            else pane.Transform=source=>ApplyKey(source,alert.Visual);
            if(string.IsNullOrEmpty(alert.Media) && model.Media.Length>0) {
                pane.Visibility=Visibility.Collapsed;
                panel.Children.Add(Text(T("Choose media to preview it.","Escolha uma mídia para visualizar.")));
            }
            else if(string.IsNullOrEmpty(alert.Media)) pane.ShowFile(null);
            else pane.ShowFile(Path.Combine(model.Images,alert.Media));
            if(creating) {
                Footer(Button(T("Create alert","Criar alerta"),()=>{
                    if(!pane.Ready || pane.Original==null) {Note(T("Select valid media first.","Selecione uma mídia válida."));return;}
                    if(!model.Create((old,next)=>Confirm(T("Replace this alert?","Substituir este alerta?")+"\n"+old.Sound+"\n"+old.Media+" → "+next.Media))) return;
                    Go(1);Note(T("Alert saved","Alerta salvo"));
                }),Button(T("Cancel","Cancelar"),()=>{model.Cancel();Go(1);}));
            } else if(tab==1) {
                Footer(add,Button(T("Remove alert","Remover alerta"),()=>{
                    if(!Confirm(T("Remove this alert?","Remover este alerta?")+"\n"+alert.Sound)) return;
                    model.Remove();Render();
                }));
            } else Footer();
        }
        static bool IsGif(string name) {return string.Equals(Path.GetExtension(name),".gif",StringComparison.OrdinalIgnoreCase);}
        static BitmapSource ApplyKey(BitmapSource original,Visual style) {
            if(style==null || !style.Key) return original;
            int w=original.PixelWidth,h=original.PixelHeight;
            var bytes=new byte[w*h*4];
            original.CopyPixels(bytes,w*4,0);style.Apply(bytes);
            return BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,bytes,w*4);
        }
        void VisualControls(Alert a,MediaPane pane) {
            var sample=new ToggleButton {Style=(Style)root.FindResource("EyeButton"),Content=T("Eyedropper","Conta-gotas"),IsEnabled=false};
            var visual=new VisualEditor(sample,()=>new GoldSlider());
            System.Windows.Documents.TextElement.SetFontSize(visual,16);
            visual.Margin=new Thickness(6,6,6,4);
            visual.LegacySize(a.Size);visual.Load(a.Visual);
            visual.Changed+=delegate {
                a.Visual=visual.Value.Copy();
                model.Changed(a);
                pane.Redraw();Readings();
            };
            pane.LoadedImage=source=>{visual.Source(source,a.Size);sample.IsEnabled=true;};
            var image=pane.Picture;
            Action display=delegate {
                bool picking=sample.IsChecked==true;
                var v=visual.Value;
                image.Cursor=picking?System.Windows.Input.Cursors.Cross:null;
                image.Opacity=picking?1:(a.Opacity??100)/100.0;
                image.Stretch=picking || v.Locked?Stretch.Uniform:Stretch.Fill;
                image.Width=picking || v.Width<=0?double.NaN:Math.Min(246,148.0*v.Width/Math.Max(1,v.Height));
            };
            pane.Transform=frame=>{display();return sample.IsChecked==true?frame:ApplyKey(frame,visual.Value);};
            sample.Checked+=delegate {pane.BringIntoView();pane.Pause();pane.Play.IsEnabled=false;pane.Redraw();};
            sample.Unchecked+=delegate {pane.Play.IsEnabled=true;pane.Redraw();};
            image.MouseLeftButtonDown+=(s,e)=>{
                if(sample.IsChecked!=true || pane.Original==null) return;
                var pos=e.GetPosition(image);
                var source=pane.Original;
                int x=(int)(pos.X*source.PixelWidth/image.ActualWidth),y=(int)(pos.Y*source.PixelHeight/image.ActualHeight);
                if(x<0 || y<0 || x>=source.PixelWidth || y>=source.PixelHeight) return;
                var pixel=new byte[4];
                source.CopyPixels(new Int32Rect(x,y,1,1),pixel,4,0);
                if(pixel[3]==0) return;
                sample.IsChecked=false;
                visual.Pick(pixel[2],pixel[1],pixel[0]);
            };
            panel.Children.Add(Button(T("Animation Editor","Editor de animação"),()=>{
                StopAudio();
                if(MotionEditor.Edit(window,a,Path.Combine(model.Images,a.Media??""),()=>model.Audio(a))){
                    model.Changed(a,true);var offset=page.VerticalOffset;Render();page.ScrollToVerticalOffset(offset);
                }
            }));
            panel.Children.Add(visual);
            Range(T("Opacity","Opacidade"),a.Opacity??100,100,v=>{a.Opacity=v;display();model.Changed(a);});
            Title(T("Timing","Duração e transições"));
            Check(T("Show once per sound","Exibir uma vez por som"),a.Once,on=>{
                var position=page.VerticalOffset;
                try {a.Once=on;model.Timing(a);model.Changed(a,true);}
                catch {a.Once=!on;throw;}
                finally {Render();page.ScrollToVerticalOffset(position);}
            });
            bool syncing=false;
            Slider fadeIn=null,fadeOut=null;
            Action fit=delegate {
                if(syncing) return;
                syncing=true;
                GifTiming.Fit(a.Duration,ref a.FadeIn,ref a.FadeOut);
                fadeIn.Value=a.FadeIn;fadeOut.Value=a.FadeOut;
                syncing=false;model.Changed(a);
            };
            var duration=Range(T("Duration","Duração"),a.Duration,10000,v=>{a.Duration=v;fit();}," ms",1);
            duration.IsEnabled=a.Once || !IsGif(a.Media);
            if(!duration.IsEnabled) duration.Opacity=.5;
            fadeIn=Range(T("Fade in","Entrada gradual"),a.FadeIn,3000,v=>{a.FadeIn=v;fit();}," ms");
            fadeOut=Range(T("Fade out","Saída gradual"),a.FadeOut,3000,v=>{a.FadeOut=v;fit();}," ms");
            if(a.Animation!=null && a.Animation.Tracks[4].Count>0){
                fadeIn.IsEnabled=fadeOut.IsEnabled=false;
                panel.Children.Add(Text(T("Opacity keyframes control fades.","Os keyframes de opacidade controlam os fades.")));
            }
        }
        void StopAudio() {
            model.Test.CloseAll();
            var old=player;player=null;
            if(old!=null) old.Dispose();
            if(reader!=null) {reader.Dispose();reader=null;}
        }
        void TryOverlay(Alert alert,bool audio) {
            StopAudio();
            if(preview==null || preview.Original==null) throw new InvalidOperationException(T("Choose valid media.","Escolha uma mídia válida."));
            try {
                if(audio) {
                    reader=new AudioFileReader(model.Audio(alert));
                    var current=player=new WasapiOut(NAudio.CoreAudioApi.AudioClientShareMode.Shared,false,50);
                    current.PlaybackStopped+=(s,e)=>window.Dispatcher.BeginInvoke(new Action(delegate {
                        if(current!=player) return;
                        player=null;current.Dispose();reader.Dispose();reader=null;
                        if(e.Exception!=null) Note(e.Exception.Message);
                    }));
                    player.Init(reader);player.Play();
                }
                model.Test.Show(alert,Path.Combine(model.Images,alert.Media));
            } catch {StopAudio();throw;}
        }
    }
}
