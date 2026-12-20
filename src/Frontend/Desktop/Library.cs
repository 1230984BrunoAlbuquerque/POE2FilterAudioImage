using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Path=System.IO.Path;

namespace POE2FilterAudioImage.Desktop {
    internal sealed partial class EditorWindow {
        readonly Dictionary<string,BitmapSource> thumbnails=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
        readonly SemaphoreSlim slots=new SemaphoreSlim(2);
        int generation;
        TextBox query;
        StackPanel library;
        Grid inspector;
        ScrollViewer results;
        readonly List<Action> updateReadings=new List<Action>();
        void SetupLibrary() {
            query=Find<TextBox>("Query");
            library=Find<StackPanel>("Library");
            inspector=Find<Grid>("Inspector");
            results=Find<ScrollViewer>("Results");
            query.TextChanged+=delegate {results.ScrollToTop();BuildLibrary();};
            query.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape) {query.Clear();e.Handled=true;}
                if(e.Key==Key.Enter || e.Key==Key.Down) {
                    var first=library.Children.OfType<Button>().FirstOrDefault();
                    if(first!=null) {
                        if(e.Key==Key.Enter) first.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                        else first.Focus();
                    }
                    e.Handled=true;
                }
            };
            Find<Grid>("ResultsHeader").MouseLeftButtonDown+=(s,e)=>{if(!e.Handled) window.DragMove();};
            var minimize=Find<Button>("Minimize");
            minimize.Click+=delegate {window.WindowState=WindowState.Minimized;};
            window.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control) {query.Focus();query.SelectAll();e.Handled=true;}
            };
        }
        static LinearGradientBrush Metal(string top,string bottom) {
            return new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top),(Color)ColorConverter.ConvertFromString(bottom),90);
        }
        FrameworkElement Engraving(string title) {
            var plaque=new Grid {Height=45,Margin=new Thickness(0,0,0,7)};
            var paint=Metal("#443726","#110E0C");
            paint.GradientStops.Add(new GradientStop(Color.FromRgb(51,42,30),.49));
            paint.GradientStops.Add(new GradientStop(Color.FromRgb(27,22,17),.51));
            plaque.Children.Add(new Border {Background=paint,BorderBrush=Ink("#BF9950"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14)});
            plaque.Children.Add(new Border {BorderBrush=Ink("#66512D"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Margin=new Thickness(3),Background=(Brush)Application.Current.Resources["Grain"],Opacity=.29});
            foreach(bool right in new[]{false,true}) {
                plaque.Children.Add(new System.Windows.Shapes.Path {
                    HorizontalAlignment=right?HorizontalAlignment.Right:HorizontalAlignment.Left,
                    VerticalAlignment=VerticalAlignment.Center,RenderTransformOrigin=new Point(.5,.5),
                    RenderTransform=new ScaleTransform(right?-1:1,1),
                    Data=Geometry.Parse("M1,21 Q5,0 40,2 Q18,3 12,17 L22,14 Q29,4 34,12 Q38,19 29,17 Q33,13 29,13 Q25,15 28,20 L41,21 28,22 Q25,27 29,29 Q33,29 29,25 Q38,23 34,30 Q29,38 22,28 L12,25 Q18,39 40,40 Q5,42 1,21 Z M4,21 L11,15 17,21 11,27Z"),
                    Stroke=Ink("#D6B064"),StrokeThickness=.8,Fill=Metal("#C99B42","#4D3016")
                });
            }
            var name=new TextBlock {Text=title,ToolTip=title,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(44,0,44,0),Foreground=Ink("#F6D779"),FontSize=18,FontWeight=FontWeights.SemiBold};
            Typography.SetCapitals(name,FontCapitals.SmallCaps);
            plaque.Children.Add(name);
            return plaque;
        }
        async void Thumbnail(Image image,string path,int ticket) {
            try {
                BitmapSource bitmap;
                if(!thumbnails.TryGetValue(path,out bitmap)) {
                    await slots.WaitAsync().ConfigureAwait(false);
                    try {
                        if(ticket!=generation) return;
                        bitmap=await Task.Run(()=>MediaFrames.First(path,null)).ConfigureAwait(false);
                    } finally {slots.Release();}
                }
                root.Dispatcher.Invoke(new Action(delegate {
                    if(ticket!=generation) return;
                    if(thumbnails.Count<48) thumbnails[path]=bitmap;
                    image.Source=bitmap;
                }));
            } catch(Exception e) {
                if(!root.Dispatcher.HasShutdownStarted) root.Dispatcher.Invoke(new Action(()=>image.ToolTip=e.Message));
            }
        }
        TextBlock Line(string value,string color,int size=16) {
            return new TextBlock {Text=value,ToolTip=value,Foreground=Ink(color),FontSize=size,TextAlignment=TextAlignment.Center,
                TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(3,1,3,1)};
        }
        void Readings() {foreach(var update in updateReadings) update();}
        FrameworkElement Record(Alert a,bool live) {
            bool selected=a==model.Selected && tab!=4;
            var grid=new Grid {Margin=new Thickness(10,12,10,12),MinHeight=live?210:165};
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(live?250:166)});
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(live?168:157)});
            if(live) {
                if(preview.Visibility==Visibility.Visible) grid.Children.Add(preview);
                else grid.Children.Add(Line(T("Select media","Escolha a mídia"),"#BEAD88"));
            } else {
                var image=new Image {Margin=new Thickness(6),Height=130,Stretch=Stretch.Uniform};
                grid.Children.Add(image);
                var path=Path.Combine(model.Images,a.Media);
                if(File.Exists(path)) Thumbnail(image,path,generation);
                else grid.Children.Add(Line(T("Missing media","Mídia ausente"),"#E09678",14));
            }
            var stats=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,8,0),Background=Ink("#99000000")};
            Grid.SetColumn(stats,1);grid.Children.Add(stats);
            stats.Children.Add(Engraving(a.Category??T("New Alert","Novo alerta")));
            stats.Children.Add(Line(a.Sound??T("Choose a sound","Selecione um áudio"),"#C3B9FB",17));
            stats.Children.Add(Line(a.Media??"—","#DAD1B8",15));
            stats.Children.Add(new Border {Height=1,Margin=new Thickness(32,7,32,6),Background=(Brush)root.FindResource("Brass")});
            var values=Line("","#A6A5FF",15);
            var effects=Line("","#BAC7EB",15);
            stats.Children.Add(values);stats.Children.Add(effects);
            Action update=delegate {
                values.Text=T("Chance ","Chance ")+(a.Chance??100)+"%     "+T("Opacity ","Opacidade ")+(a.Opacity??100)+"%";
                effects.Text=T("Duration ","Duração ")+a.Duration+" ms"+(a.Visual!=null && a.Visual.Key?"   ·   Chroma Key":"");
            };
            update();updateReadings.Add(update);
            var right=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            Grid.SetColumn(right,2);grid.Children.Add(right);
            if(live) {
                right.Children.Add(Button(T("Preview","Testar"),()=>TryOverlay(a,false)));
                right.Children.Add(Button(T("With audio","Com áudio"),()=>TryOverlay(a,true)));
                right.Children.Add(Button(T("Stop","Parar"),StopAudio));
                foreach(Button b in right.Children) b.Margin=new Thickness(3,4,3,4);
            } else {
                right.Children.Add(Line(T("Sensitivity","Sensibilidade"),"#C9B585",15));
                var sensitivity=Line(a.Sensitivity+"%","#EBE2CD",19);
                updateReadings.Add(()=>sensitivity.Text=a.Sensitivity+"%");
                right.Children.Add(sensitivity);
                var badge=Line(selected?T("Selected","Selecionado"):T("Edit","Editar"),selected?"#EBD17B":"#DBCEAC",16);
                right.Children.Add(new Border {Child=badge,Margin=new Thickness(8,12,8,0),BorderBrush=Ink(selected?"#A5803C":"#544A37"),BorderThickness=new Thickness(1),Padding=new Thickness(3,5,3,5),Background=Metal("#27231C","#100E0D")});
            }
            return grid;
        }
        void BuildLibrary() {
            generation++;
            updateReadings.Clear();
            library.Children.Clear();
            if(preview!=null && preview.Parent is Panel) ((Panel)preview.Parent).Children.Remove(preview);
            inspector.Children.Clear();
            if(preview!=null && Editing!=null) {
                inspector.Children.Add(new Border {Child=Record(Editing,true),Background=Metal("#161513","#080809"),BorderBrush=Ink("#846934"),BorderThickness=new Thickness(0,0,0,2)});
            }
            var term=query.Text.Trim();
            Find<TextBlock>("SearchHint").Text=term.Length>0?"":T("Search alerts, sounds or media","Buscar alertas, sons ou mídias");
            Find<TextBlock>("ResultsTitle").Text=T("Alert Library","Biblioteca de alertas");
            Find<Border>("Exit").ToolTip=T("Close","Fechar");
            Find<Button>("Minimize").ToolTip=T("Minimize to tray","Minimizar para a área de notificação");
            bool pinned=term.Length==0 && inspector.Children.Count>0 && model.Alerts.Contains(Editing);
            var list=model.Alerts.Where(a=>!pinned || a!=Editing).Where(a=>(a.Category+" "+a.Sound+" "+a.Media).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0).ToList();
            Find<TextBlock>("Count").Text=string.Format(model.Alerts.Count==1?T("Showing {0} of {1} alert","Exibindo {0} de {1} alerta"):T("Showing {0} of {1} alerts","Exibindo {0} de {1} alertas"),list.Count+(pinned?1:0),model.Alerts.Count);
            foreach(var a in list) {
                var button=new Button {Style=(Style)root.FindResource("Record"),Content=Record(a,false)};
                System.Windows.Automation.AutomationProperties.SetName(button,a.Category+" "+a.Sound);
                button.Click+=delegate {
                    int index=list.IndexOf(a);
                    model.Selected=a;model.Schedule();Go(tab==2?2:1);
                    if(index<library.Children.Count) library.Children[index].Focus();else query.Focus();
                };
                library.Children.Add(button);
            }
            if(list.Count==0 && !pinned) {
                var empty=Line(model.Alerts.Count==0?T("No alerts yet","Nenhum alerta cadastrado"):T("No matching alerts","Nenhum alerta encontrado"),"#D5BB80",22);
                empty.Margin=new Thickness(0,40,0,14);library.Children.Add(empty);
                var action=Button(model.Alerts.Count==0?T("Add alert","Novo alerta"):T("Clear search","Limpar busca"),delegate {
                    if(model.Alerts.Count==0) Begin();else query.Clear();
                });
                action.Width=204;library.Children.Add(action);
            }
        }
    }
}
