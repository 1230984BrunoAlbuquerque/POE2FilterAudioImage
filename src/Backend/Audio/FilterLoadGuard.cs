using System;
using System.Collections.Generic;

namespace POE2FilterAudioImage {
    // ETW can deliver several events at once. Classify them by game event time,
    // not by when the UI thread happened to process the pipe messages.
    internal sealed class FilterLoadGuard {
        const int WindowMs=80;
        const int QuietMs=250;
        const int FilterMs=1500;
        readonly int sounds;
        readonly Action<string> deliver;
        readonly Queue<Tuple<long,string>> waiting=new Queue<Tuple<long,string>>();
        readonly Dictionary<string,int> counts=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        long ignoreUntil=long.MinValue,maximum;

        internal FilterLoadGuard(int soundCount,Action<string> deliver) {
            sounds=soundCount;
            this.deliver=deliver;
        }
        internal bool Pending { get {return waiting.Count!=0;} }
        internal int Window { get {return sounds==2?25:WindowMs;} }
        void Clear() {
            waiting.Clear();
            counts.Clear();
        }
        internal void FilterOpened(long ms) {
            Flush(ms);
            Clear();
            ignoreUntil=ms+FilterMs;
            maximum=ms+3000;
        }
        internal void Open(string path,long ms) {
            if(ms<=ignoreUntil) {
                ignoreUntil=Math.Min(maximum,Math.Max(ignoreUntil,ms+QuietMs));
                return;
            }
            if(sounds<2) {deliver(path);return;}
            Flush(ms);
            waiting.Enqueue(Tuple.Create(ms,path));
            int n;
            counts.TryGetValue(path,out n);
            counts[path]=n+1;
            // Repeated opens of one sound do not qualify as a preload.
            if(counts.Count>=Math.Min(3,sounds)) {
                Clear();
                ignoreUntil=ms+QuietMs;
                maximum=ms+1500;
            }
        }
        internal void Flush(long ms) {
            while(Pending && ms-waiting.Peek().Item1>Window) {
                var path=waiting.Dequeue().Item2;
                if(--counts[path]==0) counts.Remove(path);
                deliver(path);
            }
        }
        internal void Drain() {
            while(Pending) deliver(waiting.Dequeue().Item2);
            counts.Clear();
        }
    }
}
