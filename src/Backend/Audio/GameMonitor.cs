using System;
using System.Diagnostics;
using System.Windows.Threading;

namespace POE2FilterAudioImage {
    public sealed class GameMonitor {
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
            detector.Match+=(name,score)=>{
                var current=session;
                dispatcher.BeginInvoke(new Action(delegate {
                    if(current!=null && current==session && !paused) detected(name,score);
                }));
            };
        }
        public void Add(Alert alert,string path) {
            double seconds;
            var samples=Detector.Read(path,out seconds);
            detector.Register(alert.Sound,samples,48000,alert.Sensitivity,alert.Once ? seconds : 0);
        }
        public void Remove(string sound) { detector.Remove(sound); }
        public void Pause(bool value) {
            paused=value;
            if(value) { timer.Stop(); Disconnect(); status(L.Text("Paused","Pausado")); }
            else { timer.Start(); if(Locate==null) Poll(); else Check(); }
        }
        void Disconnect() {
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
