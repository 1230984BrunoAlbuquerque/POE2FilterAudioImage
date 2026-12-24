using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Threading;

namespace POE2FilterAudioImage.Desktop {
    // All persistent state uses the same schema and path as the original window.
    internal sealed class EditorState {
        internal readonly LocalSettings Data;
        internal readonly string Images, DirectoryPath;
        internal readonly List<Rule> Rules=new List<Rule>();
        internal readonly List<string> FiltersFound=new List<string>();
        internal string[] Media;
        internal Alert Selected, Draft;
        internal string DraftFilter;
        internal readonly GameMonitor Monitor;
        internal readonly List<string> Issues=new List<string>();
        internal readonly Overlay Live=new Overlay(), Test=new Overlay();
        internal readonly DispatcherTimer Delay=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(300)};
        readonly HashSet<Alert> pending=new HashSet<Alert>();
        readonly Random random=new Random();
        internal Action<string> Report=delegate {};
        internal Action<string> Connection=delegate {};
        internal Action<string> History=delegate {};
        internal bool Diagnostics;
        internal List<Alert> Alerts {get{return Data.Alerts;}}
        static bool Same(string a,string b) {return string.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        internal EditorState(string directory,string images) {
            DirectoryPath=directory;Images=images;
            Data=LocalSettings.Load(directory) ?? new LocalSettings {
                Language="en-US",Alerts=new List<Alert>(),Paths=new Dictionary<string,string>(),Duration=3000,
                FadeIn=200,FadeOut=400,Size=250,Sensitivity=85,Opacity=100,Chance=100
            };
            L.Portuguese=Data.Language=="pt-BR";
            Selected=Alerts.FirstOrDefault(a=>Same(a.Sound,Data.Sound)) ?? Alerts.FirstOrDefault();
            Monitor=new GameMonitor(s=>Connection(s),Detected);
            Monitor.SelectedFilter=()=>Data.Filter;
            Monitor.FilterRules=()=>Rules;
            Monitor.PreparingOverlay+=Live.Prepare;
            Monitor.ReleaseOverlay+=Live.CloseAll;
            Monitor.SelectMethod(Data.UseEtw);
            Monitor.FellBack+=reason=>{Data.UseEtw=false;Schedule();};
            Live.Error=Test.Error=s=>Report(s);
            Delay.Tick+=delegate {try {Flush();} catch(Exception e){Report(e.Message);}};
        }
        void Detected(string sound,double score) {
            var a=Alerts.Find(x=>x.Sound==sound);
            if(a==null) return;
            bool show=a.ShouldShow(random.Next(100));
            History(string.Format("{0:HH:mm:ss}   {1}   {2} {3}",DateTime.Now,sound,double.IsNaN(score)?"ETW":score.ToString("P0"),show?"":L.Text("Skipped","Ignorado")));
            if(show) try {Live.Show(a,Path.Combine(Images,a.Media));}catch(Exception e){Report(e.Message);}
        }
        internal string Audio(Alert a) {
            if(a!=Draft) return Data.Paths[a.Sound];
            if(string.IsNullOrEmpty(DraftFilter) || string.IsNullOrEmpty(a.Sound))
                throw new InvalidDataException(L.Text("Select a sound.","Selecione um áudio."));
            return Path.Combine(Path.GetDirectoryName(DraftFilter),a.Sound);
        }
        internal void Refresh(string defaultFolder) {
            Issues.Clear();Rules.Clear();FiltersFound.Clear();
            Media=MediaPane.Files(Images);
            var locations=new HashSet<string>(StringComparer.OrdinalIgnoreCase){defaultFolder};
            if(!string.IsNullOrEmpty(Data.Filter)) locations.Add(Path.GetDirectoryName(Data.Filter));
            foreach(string dir in locations.Where(Directory.Exists))
                try {FiltersFound.AddRange(Directory.GetFiles(dir,"*.filter"));}catch(Exception e){Issues.Add(e.Message);}
            FiltersFound.Sort(StringComparer.OrdinalIgnoreCase);
            if(Data.Filter==null) Data.Filter=FiltersFound.FirstOrDefault();
            if(Data.Filter!=null) {
                if(!FiltersFound.Contains(Data.Filter)) FiltersFound.Add(Data.Filter);
                try {Rules.AddRange(Filters.Read(Data.Filter));}catch(Exception e){Issues.Add(e.Message);}
            }
            foreach(var a in Alerts) Register(a);
        }
        void Register(Alert a) {
            try {
                if(!File.Exists(Path.Combine(Images,a.Media))) throw new FileNotFoundException(a.Media);
                Timing(a);
                Monitor.Add(a,Audio(a));
            } catch(Exception e) {
                Monitor.Remove(a.Sound);
                var message=L.Text("Suspended: ","Suspenso: ")+a.Sound+" · "+e.Message;
                Issues.Add(message);Report(message);
            }
        }
        internal void Timing(Alert a) {
            if(!a.Once && Same(Path.GetExtension(a.Media),".gif")) a.Duration=GifTiming.Cycle(Path.Combine(Images,a.Media));
            GifTiming.Fit(a.Duration,ref a.FadeIn,ref a.FadeOut);
        }
        internal void Begin() {
            if(Draft!=null) return;
            Draft=new Alert {Visual=new Visual(),GlobalQuality=Data.GlobalQuality};
            DraftFilter=Data.Filter;
        }
        internal void Cancel() {Draft=null;DraftFilter=null;}
        internal void Changed(Alert a,bool updateDetector=false) {
            if(a==Draft || !Alerts.Contains(a)) return;
            if(updateDetector) pending.Add(a);
            Schedule();
        }
        internal void Schedule() {Delay.Stop();Delay.Start();}
        internal void Flush() {
            Delay.Stop();
            foreach(var a in pending.Where(Alerts.Contains)) Register(a);
            pending.Clear();
            if(Selected!=null) {
                var a=Selected;
                Data.Sound=a.Sound;Data.Category=a.Category;Data.Media=a.Media;
                Data.Size=a.Size;Data.Sensitivity=a.Sensitivity;Data.Once=a.Once;
                Data.FadeIn=a.FadeIn;Data.FadeOut=a.FadeOut;Data.Duration=a.Duration;
                Data.Visual=a.Visual;Data.Chance=a.Chance;Data.Opacity=a.Opacity;
            } else Data.Sound=Data.Category=Data.Media=null;
            Data.Save(DirectoryPath);
        }
        // Save the new list before retiring old monitor registrations.
        void Replace(List<Alert> additions,Dictionary<string,string> paths,List<Alert> removed) {
            var oldList=Data.Alerts;var oldPaths=Data.Paths;var oldSelected=Selected;
            Data.Alerts=oldList.Except(removed).Concat(additions).ToList();
            Data.Paths=new Dictionary<string,string>(oldPaths);
            foreach(var a in removed) Data.Paths.Remove(a.Sound);
            foreach(var item in paths) Data.Paths[item.Key]=item.Value;
            Selected=additions.FirstOrDefault() ?? Alerts.FirstOrDefault();
            try {Flush();}
            catch {Data.Alerts=oldList;Data.Paths=oldPaths;Selected=oldSelected;throw;}
            foreach(var a in removed) Monitor.Remove(a.Sound);
        }
        internal bool Create(Func<Alert,Alert,bool> confirm) {
            var a=Draft;
            if(a==null || string.IsNullOrEmpty(a.Sound) || string.IsNullOrEmpty(a.Media))
                throw new InvalidDataException(L.Text("Choose sound and media.","Escolha áudio e mídia."));
            if(!Same(DraftFilter,Data.Filter) || !Rules.Any(r=>Same(r.Sound,a.Sound) && r.Category==a.Category))
                throw new InvalidDataException(L.Text("Reselect the sound in the active filter.","Selecione novamente o som no filtro ativo."));
            var old=Alerts.Where(x=>Same(x.Sound,a.Sound)).ToList();
            if(old.Count!=0 && !confirm(old[0],a)) return false;
            var path=Audio(a);
            if(!File.Exists(path)) throw new FileNotFoundException(path);
            if(!File.Exists(Path.Combine(Images,a.Media))) throw new FileNotFoundException(a.Media);
            Timing(a);
            if(!Monitor.UseEtw) {
                double seconds;
                var samples=Detector.Read(path,out seconds);
                new Detector().Register(a.Sound,samples,48000,a.Sensitivity,a.Once?seconds:0);
            }
            Replace(new List<Alert>{a},new Dictionary<string,string>{{a.Sound,path}},old);
            Cancel();Register(a);
            return true;
        }
        internal void Remove() {
            if(Selected!=null) Replace(new List<Alert>(),new Dictionary<string,string>(),new List<Alert>{Selected});
        }
        internal bool Import(string file,Func<List<Alert>,bool> confirm) {
            var imported=Profiles.Import(file,Images,confirm);
            if(imported.Count==0) return false;
            var paths=new Dictionary<string,string>();
            foreach(var a in imported) {
                a.GlobalQuality=Data.GlobalQuality;
                var local=Alerts.FirstOrDefault(x=>Same(x.Sound,a.Sound));
                if(local!=null) a.QualityOverride=local.QualityOverride;
                var rule=Rules.FirstOrDefault(r=>Same(r.Sound,a.Sound) && r.Category==a.Category) ??
                    Rules.FirstOrDefault(r=>Same(r.Sound,a.Sound));
                if(rule!=null) a.Category=rule.Category;
                string dir=Data.Filter==null?Filters.Folder:Path.GetDirectoryName(Data.Filter);
                string audio=Path.Combine(dir,a.Sound);
                if(!File.Exists(audio) && File.Exists(Path.Combine(Filters.Folder,a.Sound))) audio=Path.Combine(Filters.Folder,a.Sound);
                paths[a.Sound]=audio;
            }
            Replace(imported,paths,Alerts.Where(a=>imported.Any(i=>Same(i.Sound,a.Sound))).ToList());
            Media=MediaPane.Files(Images);
            Issues.Clear();
            foreach(var a in imported) Register(a);
            return true;
        }
        internal void Stop() {
            Delay.Stop();Monitor.Shutdown();Live.CloseAll();Test.CloseAll();
        }
    }
}
