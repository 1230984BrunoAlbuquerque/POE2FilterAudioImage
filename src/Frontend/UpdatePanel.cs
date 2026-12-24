using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Threading;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;

namespace POE2FilterAudioImage {
    internal sealed class UpdatePanel : StackPanel {
        readonly Window owner;
        readonly Action save;
        readonly string disabled;
        readonly CheckBox automatic=new CheckBox();
        readonly Button check=new Button {MinWidth=185,Padding=new Thickness(9,4,9,4),FontSize=14};
        readonly TextBlock status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3)};
        readonly CancellationTokenSource life=new CancellationTokenSource();
        static bool checkedOnLaunch;
        Forms.NotifyIcon balloon;
        System.Drawing.Icon icon;
        string pending;
        static string T(string en,string pt){return L.Text(en,pt);}
        public UpdatePanel(Window window,string settings,Action flush,bool live) {
            owner=window;save=flush;
            disabled=Path.Combine(settings,"disable-update-check");
            automatic.IsChecked=!File.Exists(disabled);
            automatic.Click+=delegate {
                try {
                    if(automatic.IsChecked==true)File.Delete(disabled);
                    else {Directory.CreateDirectory(settings);File.WriteAllText(disabled,"1");}
                } catch(Exception e){automatic.IsChecked=File.Exists(disabled)==false;status.Text=e.Message;}
            };
            var row=new DockPanel();
            DockPanel.SetDock(check,Dock.Right);row.Children.Add(check);
            row.Children.Add(new TextBlock {Text="POE2FilterAudioImage   v"+Updates.Current,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4)});
            Children.Add(row);Children.Add(automatic);Children.Add(status);
            Margin=new Thickness(6);
            check.Click+=delegate {Check(false);};
            Translate();
            if(!live)return;
            owner.ContentRendered+=delegate {
                if(checkedOnLaunch)return;
                checkedOnLaunch=true;
                if(automatic.IsChecked==true) Check(true);
            };
            owner.Closed+=delegate {
                life.Cancel();ClearBalloon();
                if(pending==null)return;
                try {UpdateInstaller.Start(pending);}
                catch(Exception e){UpdateInstaller.Clean(pending);MessageBox.Show(e.Message,"POE2FilterAudioImage");}
            };
        }
        public void Translate(){
            automatic.Content=T("Automatically check for updates at startup","Verificar atualizações ao iniciar");
            check.Content=T("Check for Updates","Verificar atualizações");
        }
        async void Check(bool startup) {
            if(!check.IsEnabled)return;
            check.IsEnabled=false;
            status.Text=T("Checking for updates…","Verificando atualizações…");
            try {
                var r=await Task.Run(()=>Updates.Latest(life.Token));
                if(life.IsCancellationRequested)return;
                if(r==null){status.Text=T("Up to date.","Você está na versão mais recente.");return;}
                status.Text=r.tag_name+T(" available"," disponível");
                if(startup && automatic.IsChecked!=true)return;
                if(startup && (await Task.Run(()=>GameMonitor.FindGame()!=0) || !owner.IsVisible || !owner.IsEnabled)){
                    if(!life.IsCancellationRequested)Notify(r);
                } else if(!life.IsCancellationRequested)Offer(r);
            } catch(Exception e){
                if(!life.IsCancellationRequested)status.Text=T("Check failed. ","Falha na consulta. ")+e.Message;
            } finally {check.IsEnabled=true;}
        }
        void ClearBalloon(){
            if(balloon!=null){balloon.Dispose();balloon=null;}
            if(icon!=null){icon.Dispose();icon=null;}
        }
        void Notify(ReleaseInfo r) {
            ClearBalloon();
            icon=System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
            balloon=new Forms.NotifyIcon {Icon=icon,Visible=true,Text="POE2FilterAudioImage"};
            balloon.BalloonTipClicked+=delegate {
                Dispatcher.BeginInvoke(new Action(delegate {
                    ClearBalloon();
                    if(life.IsCancellationRequested || !check.IsEnabled || !owner.IsEnabled)return;
                    owner.Show();if(owner.WindowState==WindowState.Minimized)owner.WindowState=WindowState.Normal;
                    owner.Activate();Offer(r);
                }));
            };
            balloon.BalloonTipClosed+=delegate {ClearBalloon();};
            balloon.ShowBalloonTip(10000,"POE2FilterAudioImage "+r.tag_name,T("Update available. Click for details.","Atualização disponível. Clique para ver."),Forms.ToolTipIcon.Info);
        }
        void Offer(ReleaseInfo release) {
            ClearBalloon();
            var dialog=new Window {Owner=owner,Title=T("Update available","Atualização disponível"),
                Width=535,Height=440,MinWidth=400,MinHeight=300,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Background=new SolidColorBrush(Color.FromRgb(22,20,18)),Foreground=Brushes.Wheat,FontSize=16};
            var panel=new DockPanel {Margin=new Thickness(18)};dialog.Content=panel;
            var header=new TextBlock {Text="POE2FilterAudioImage     v"+Updates.Current+"   →   "+release.tag_name,
                FontSize=20,Foreground=Brushes.Wheat,Margin=new Thickness(0,0,0,12)};
            DockPanel.SetDock(header,Dock.Top);panel.Children.Add(header);
            var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);panel.Children.Add(bottom);
            var note=new TextBlock {Text=T("The app will restart after installation.","O aplicativo será reiniciado após a instalação."),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,8)};
            var progress=new ProgressBar {Height=9,Visibility=Visibility.Collapsed,Foreground=Brushes.Goldenrod};
            var buttons=new System.Windows.Controls.Primitives.UniformGrid {Columns=2};
            var later=new Button {Content=T("Later","Mais tarde"),Height=38,Margin=new Thickness(4)};
            var accept=new Button {Content=T("Update Now","Atualizar agora"),Height=38,Margin=new Thickness(4)};
            bottom.Children.Add(note);bottom.Children.Add(progress);bottom.Children.Add(buttons);
            buttons.Children.Add(later);buttons.Children.Add(accept);
            panel.Children.Add(new ScrollViewer {Content=new TextBlock {Text=release.body??"",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.WhiteSmoke},VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            CancellationTokenSource transfer=null;
            dialog.Closing+=(s,e)=>{if(transfer!=null){e.Cancel=true;transfer.Cancel();}};
            later.Click+=delegate {dialog.Close();};
            accept.Click+=async delegate {
                string dir=null;
                try {
                    save();
                    dir=UpdateInstaller.Stage();
                    accept.IsEnabled=false;later.Content=T("Cancel","Cancelar");
                    transfer=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
                    var token=transfer.Token;
                    progress.Visibility=Visibility.Visible;progress.Value=0;
                    note.Text=T("Downloading and verifying…","Baixando e verificando…");
                    await Task.Run(()=>Updates.Download(dir,release.tag_name,v=>Dispatcher.BeginInvoke(new Action(()=>progress.Value=v)),token));
                    token.ThrowIfCancellationRequested();
                    UpdateInstaller.Prepare(dir);
                    save();
                    pending=dir;dir=null;
                } catch(Exception e) {
                    note.Text=transfer!=null && transfer.IsCancellationRequested?T("Canceled.","Cancelado."):e.Message;
                } finally {
                    if(transfer!=null){transfer.Dispose();transfer=null;}
                    if(dir!=null)UpdateInstaller.Clean(dir);
                    accept.IsEnabled=true;later.Content=T("Later","Mais tarde");
                }
                if(pending!=null)dialog.DialogResult=true;
            };
            if(dialog.ShowDialog()==true && pending!=null){
                owner.Close();
                if(!life.IsCancellationRequested){UpdateInstaller.Clean(pending);pending=null;}
            }
        }
    }
}
