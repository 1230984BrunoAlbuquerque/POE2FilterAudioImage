using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace POE2FilterAudioImage {
    internal sealed class FileDiagnostics : Window {
        readonly TextBlock status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        readonly ListBox events=new ListBox();
        readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
        readonly Func<string> filter;
        readonly Button admin;
        FileProbe probe;
        int matches,marks;
        string mode="";
        DateTime retryAt;

        internal static void Open(Window owner,Func<string> filter,GameMonitor monitor) {
            if(monitor.UseEtw) {
                MessageBox.Show(owner,L.Text("Switch to audio detection before comparing ETW with audio.",
                    "Selecione detecção por áudio antes de comparar o ETW com o áudio."));
                return;
            }
            var existing=owner.OwnedWindows.OfType<FileDiagnostics>().FirstOrDefault();
            if(existing!=null) { existing.Activate(); return; }
            new FileDiagnostics(filter,monitor){Owner=owner}.Show();
        }

        FileDiagnostics(Func<string> getFilter,GameMonitor monitor) {
            filter=getFilter;
            Title=L.Text("File access · Experimental","Acesso a arquivos · Experimental");
            Width=810; Height=510; MinWidth=560; MinHeight=350;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var panel=new DockPanel{Margin=new Thickness(12)};
            Content=panel;
            var info=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4),Text=L.Text(
                "LastAccess can be delayed or absent and includes other apps. ETW tracks PoE 2 only. Start with the game open, reload the filter, then mark each drop. One sound can produce many reads or none. Only audio triggers overlays.",
                "LastAccess pode atrasar, faltar ou vir de outros apps. ETW acompanha apenas o PoE 2. Inicie com o jogo aberto, recarregue o filtro e marque cada drop. Um som pode gerar várias leituras ou nenhuma. Só o áudio dispara overlays.")};
            var buttons=new WrapPanel();
            foreach(UIElement item in new UIElement[]{info,buttons,status}) {
                DockPanel.SetDock(item,Dock.Top);
                panel.Children.Add(item);
            }
            panel.Children.Add(events);
            Add(buttons,L.Text("Start","Iniciar"),()=>Start(false));
            admin=Add(buttons,L.Text("Retry ETW as admin","Repetir ETW como admin"),()=>Start(true));
            admin.IsEnabled=false;
            Add(buttons,L.Text("Mark drop","Marcar drop"),()=>{if(probe!=null) probe.Add(DateTime.Now,"DROP "+(++marks));});
            Add(buttons,L.Text("Clear","Limpar"),ClearLog);
            Add(buttons,L.Text("Stop","Parar"),Stop);
            monitor.StartingEtw+=Close;
            monitor.AudioMatch+=Audio;
            timer.Tick+=delegate { Refresh(); };
            Closed+=delegate { monitor.StartingEtw-=Close; monitor.AudioMatch-=Audio; Stop(); };
        }
        Button Add(Panel row,string text,Action click) {
            var button=new Button{Content=text,Padding=new Thickness(8,5,8,5),Margin=new Thickness(3)};
            button.Click+=delegate {click();};
            row.Children.Add(button);
            return button;
        }
        void Audio(string name,double score) {
            if(probe!=null) { matches++; probe.Add(DateTime.Now,"AUDIO "+name+" "+score.ToString("P0")); }
        }
        void ClearLog() {
            events.Items.Clear();
            marks=matches=0;
            if(probe==null) return;
            string ignored;
            while(probe.Log.TryDequeue(out ignored)) {}
            probe.Reads=probe.Opens=probe.Access=probe.Dropped=0;
        }
        void Start(bool elevated) {
            Stop();
            ClearLog();
            try {
                probe=new FileProbe(filter());
                probe.Watch();
                int pid=GameMonitor.FindGame();
                mode=pid==0?L.Text("Game closed. Start again in game.","Jogo fechado. Inicie novamente no jogo."):"PID "+pid;
                retryAt=pid==0 || elevated?DateTime.MaxValue:DateTime.UtcNow.AddSeconds(15);
                if(pid!=0) probe.Start(pid,elevated);
                timer.Start();
                Refresh();
            } catch(Exception e) { Stop(); status.Text=e.Message; }
        }
        void Refresh() {
            if(probe==null) return;
            string line;
            for(int i=0;i<64 && probe.Log.TryDequeue(out line);i++) {
                if(events.Items.Count>=200) events.Items.RemoveAt(0);
                events.Items.Add(line);
                if(probe.Log.IsEmpty) events.ScrollIntoView(line);
            }
            admin.IsEnabled=probe.Ended || (probe.Reads==0 && DateTime.UtcNow>=retryAt);
            status.Text=mode+(probe.Ended?L.Text(" · ETW stopped"," · ETW parado"):"")+" · "+
                probe.Files.Length+L.Text(" files"," arquivos")+" · LastAccess ? "+probe.Access+
                " · OPEN "+probe.Opens+" · READ "+probe.Reads+" · AUDIO "+matches+" · DROP "+marks+
                (probe.Dropped>0?L.Text(" · omitted "," · omitidos ")+probe.Dropped:"");
        }
        void Stop() {
            timer.Stop();
            admin.IsEnabled=false;
            if(probe==null) return;
            Refresh();
            admin.IsEnabled=false;
            probe.Dispose();
            probe=null;
            status.Text+=L.Text(" · Stopped"," · Parado");
        }
    }
}
