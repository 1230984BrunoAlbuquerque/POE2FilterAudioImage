using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Threading;

namespace POE2FilterAudioImage {
    public sealed class GameMonitor {
        internal event Action<string,double> AudioMatch;
        readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
        readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromSeconds(2) };
        readonly Detector detector=new Detector();
        readonly Action<string> status;
        readonly Action<string,double> detected;
        volatile GameAudio session;
        internal Func<int> Locate { get; set; }

        internal int ConnectedPid { get { return pid; } }
        int pid;
        bool paused, failed;

        public GameMonitor(Action<string> state,Action<string,double> match) {
            status=state; detected=match;
            timer.Tick+=delegate { Poll(); };
            pendingOpens.Tick+=delegate {
                pendingOpens.Stop();
                if(loadGuard!=null) loadGuard.Drain();
            };
            detector.Match+=(name,score)=>{
                var current=session;
                dispatcher.BeginInvoke(new Action(delegate {
                    if(current!=null && current==session && !paused) {
                        detected(name,score);
                        var listener=AudioMatch;
                        if(listener!=null) listener(name,score);
                    }
                }));
            };
        }
        readonly Dictionary<string,Tuple<Alert,string>> rules=new Dictionary<string,Tuple<Alert,string>>();
        readonly Dictionary<string,string> mapped=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        FileProbe probe,authorized;
        readonly DispatcherTimer pendingOpens=new DispatcherTimer(DispatcherPriority.Background);
        FilterLoadGuard loadGuard;
        internal Func<string> SelectedFilter {get;set;}
        internal Func<IEnumerable<Rule>> FilterRules {get;set;}
        string watchedFilter;

        void WatchOpens(int found,bool elevate) {
            var paths=new HashSet<string>(mapped.Keys,StringComparer.OrdinalIgnoreCase);
            var filter=watchedFilter=SelectedFilter==null?null:SelectedFilter();
            if(paths.Count<4096 && !string.IsNullOrEmpty(filter) && !filter.StartsWith(@"\\") &&
               string.Equals(Path.GetExtension(filter),".filter",StringComparison.OrdinalIgnoreCase) && File.Exists(filter)) {
                filter=Path.GetFullPath(filter);
                // With only one configured alert, other sounds in this same filter
                // provide evidence of a bulk load. They can never trigger an overlay.
                if(paths.Count<3 && FilterRules!=null) {
                    try {
                        foreach(var rule in FilterRules()) {
                            var path=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(filter),rule.Sound));
                            if(File.Exists(path)) paths.Add(path);
                            if(paths.Count>=12) break;
                        }
                    } catch(IOException) {} catch(UnauthorizedAccessException) {}
                }
            } else filter=null;
            var guard=loadGuard=new FilterLoadGuard(paths.Count,OpenFile);
            if(filter!=null) paths.Add(filter);
            var current=probe=new FileProbe(paths.ToArray());
            current.Opened+=(path,ms)=>dispatcher.BeginInvoke(new Action(delegate {
                if(probe!=current) return;
                if(StringComparer.OrdinalIgnoreCase.Equals(filter,path)) guard.FilterOpened(ms);
                else guard.Open(path,ms);
                pendingOpens.Stop();
                if(guard.Pending && probe==current) {
                    pendingOpens.Interval=TimeSpan.FromMilliseconds(guard.Window+30);
                    pendingOpens.Start();
                }
            }));
            current.Ready+=()=>dispatcher.BeginInvoke(new Action(delegate {
                if(probe==current) status("ETW · PoE 2 · PID "+pid);
            }));
            status(L.Text("ETW · Starting collector…","ETW · Iniciando coletor…"));
            if(authorized!=null && !authorized.Ended) {
                authorized.Configure(current,found);
                return;
            }
            StartCollector(current,found,elevate);
            if(elevate) authorized=current;
        }
        internal Action<FileProbe,int,bool> StartCollector=(p,id,admin)=>p.Start(id,admin);
        internal event Action<string> FellBack;
        internal event Action StartingEtw;
        internal event Action PreparingOverlay,ReleaseOverlay;
        internal bool UseEtw {get;private set;}

        internal void SelectMethod(bool etw) {
            if(UseEtw==etw) return;
            Disconnect();
            UseEtw=etw;
            if(etw && StartingEtw!=null) StartingEtw();
            foreach(var pair in rules.Values) {
                detector.Remove(pair.Item1.Sound);
                if(!etw) try { RegisterAudio(pair.Item1,pair.Item2); }
                catch(Exception e) { status(pair.Item1.Sound+" · "+e.Message); }
            }
            if(timer.IsEnabled && !paused && Locate==null) Poll();
        }
        internal void Fallback(string reason) {
            if(!UseEtw) return;
            SelectMethod(false);
            if(FellBack!=null) FellBack(reason);
        }
        internal void OpenFile(string path) {
            string sound;
            Tuple<Alert,string> rule;
            if(UseEtw && !paused && mapped.TryGetValue(path,out sound) &&
               rules.TryGetValue(sound,out rule) && StringComparer.OrdinalIgnoreCase.Equals(rule.Item2,path))
                detected(sound,double.NaN);
        }
        void ConnectFiles(int found) {
            if(probe!=null && SelectedFilter!=null &&
               !StringComparer.OrdinalIgnoreCase.Equals(watchedFilter,SelectedFilter())) Disconnect();
            bool elevate=false;
            if(probe!=null && pid==found) {
                var transport=authorized ?? probe;
                if(!transport.Ended) return;
                elevate=transport.Denied && !transport.Elevated;
                if(!elevate) {
                    Fallback(transport.Failure ?? L.Text("Collector stopped","Coletor encerrado"));
                    return;
                }
            }
            Disconnect();
            if(found==0 || rules.Count==0) {
                status(found==0?L.Text("ETW · Waiting for PoE 2","ETW · Aguardando PoE 2"):
                    L.Text("ETW · No active alerts","ETW · Nenhum alerta ativo"));
                return;
            }
            try {
                pid=found;
                foreach(var pair in rules) mapped[pair.Value.Item2]=pair.Key;
                WatchOpens(found,elevate);
            } catch(Exception e) { Fallback(e.Message); }
        }
        public void Add(Alert alert,string path) {
            if(!Filters.SafeSound(alert.Sound) || string.IsNullOrEmpty(path) || path.StartsWith(@"\\") ||
               !File.Exists(path)) throw new FileNotFoundException(alert.Sound);
            path=Path.GetFullPath(path);
            if(!UseEtw) RegisterAudio(alert,path);
            rules[alert.Sound]=Tuple.Create(alert,path);
            string previous;
            if(probe!=null && (!mapped.TryGetValue(path,out previous) || previous!=alert.Sound)) Disconnect();
        }
        void RegisterAudio(Alert alert,string path) {
            double seconds;
            var samples=Detector.Read(path,out seconds);
            detector.Register(alert.Sound,samples,48000,alert.Sensitivity,alert.Once ? seconds : 0);
        }
        public void Remove(string sound) {
            rules.Remove(sound);
            detector.Remove(sound);
            if(probe!=null && rules.Count==0) Disconnect();
        }
        public void Pause(bool value) {
            paused=value;
            if(value) { timer.Stop(); Disconnect(); if(ReleaseOverlay!=null) ReleaseOverlay(); status(L.Text("Paused","Pausado")); }
            else { timer.Start(); if(Locate==null) Poll(); else Check(); }
        }
        internal void Shutdown() {
            Pause(true);
            if(authorized!=null) { authorized.Dispose(); authorized=null; }
        }
        void Disconnect() {
            pendingOpens.Stop();loadGuard=null;
            if(probe!=null) {
                if(authorized==null) probe.Dispose();
                else if(!authorized.Ended) authorized.Configure(null,0);
                probe=null;
            }
            if(authorized!=null && authorized.Ended) authorized=null;
            mapped.Clear();
            if(session!=null) session.Stop();
            session=null;
            pid=0;
            detector.Reset();
        }
        internal static int FindGame() {
            foreach(var name in new[]{"PathOfExileSteam","PathOfExile","PathOfExile_x64Steam","PathOfExile_x64",
                "PathOfExile2","PathOfExile2Steam","PathOfExileEpic","PathOfExileEGS"}) {
                foreach(var process in Process.GetProcessesByName(name)) using(process) {
                    try {
                        if(process.MainWindowTitle.IndexOf("Path of Exile 2",StringComparison.OrdinalIgnoreCase)>=0 ||
                           process.MainModule.FileName.IndexOf("Path of Exile 2",StringComparison.OrdinalIgnoreCase)>=0 ||
                           name.StartsWith("PathOfExile2")) return process.Id;
                    } catch(System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {}
                }
            }
            return 0;
        }
        internal static long AudioMs;
        bool polling;
        void Poll() {
            if(polling || paused) return;
            polling=true;
            System.Threading.Tasks.Task.Run(new Func<int>(FindGame)).ContinueWith(t=>dispatcher.BeginInvoke(new Action(delegate {
                polling=false;
                if(t.IsFaulted) { status(t.Exception.GetBaseException().Message); return; }
                Connect(t.Result);
            })));
        }
        internal void Check() { if(!paused) Connect((Locate ?? FindGame)()); }
        void Connect(int found) {
            if(paused) return;
            if(found!=0 && rules.Count!=0 && PreparingOverlay!=null) PreparingOverlay();
            if(found==0 && pid!=0 && ReleaseOverlay!=null) ReleaseOverlay();
            if(UseEtw) { ConnectFiles(found); return; }
            if(found==pid && session!=null && !failed) return;
            Disconnect();
            if(found==0) { status(L.Text("Waiting for PoE 2","Aguardando PoE 2")); return; }
            pid=found;
            failed=false;
            var audio=session=new GameAudio();
            audio.State+=message=>dispatcher.BeginInvoke(new Action(delegate {
                if(session!=audio) return;
                failed=message.StartsWith(L.Text("Audio error","Erro de áudio"));
                status(message);
            }));
            audio.MonoSamples+=(samples,rate)=>{ if(session!=audio) return;
                var clock=Stopwatch.StartNew();
                detector.Process(samples,rate);
                if(clock.ElapsedMilliseconds>AudioMs) AudioMs=clock.ElapsedMilliseconds; };
            status(L.Text("Connecting to PoE 2…","Conectando ao PoE 2…"));
            audio.Start(pid);
        }
    }
}
