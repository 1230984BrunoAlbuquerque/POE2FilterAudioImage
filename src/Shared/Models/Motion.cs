using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;

namespace POE2FilterAudioImage {
    public sealed class MotionKey {
        public int Time, Curve;
        public double Value, InX=.33, InY=0, OutX=.33, OutY=0;
        public MotionKey Copy(){return (MotionKey)MemberwiseClone();}
        internal static bool Between(double n,double min,double max){return n>=min && n<=max;}
        public static double Cubic(double t,double a,double b) {
            double u=1-t;
            return 3*u*t*(u*a+t*b)+t*t*t;
        }
        public double Ease(MotionKey next,double x) {
            if(x<=0 || x>=1 || Curve==1) return x;
            if(Curve==2) {
                if(x<1/2.75) return 7.5625*x*x;
                if(x<2/2.75) {x-=1.5/2.75;return 7.5625*x*x+.75;}
                if(x<2.5/2.75) {x-=2.25/2.75;return 7.5625*x*x+.9375;}
                x-=2.625/2.75;return 7.5625*x*x+.984375;
            }
            if(Curve==3) return 1-Math.Pow(2,-10*x)*Math.Cos(x*20.94);
            double lo=0,hi=1;
            for(int i=0;i<18;i++) {
                double mid=(lo+hi)*.5;
                if(Cubic(mid,OutX,1-next.InX)<x) lo=mid;else hi=mid;
            }
            return Cubic((lo+hi)*.5,OutY,1-next.InY);
        }
    }

    public sealed class Motion {
        public int Length,Entry,Exit,Mode,Cycle;
        public bool Sync;
        // X and Y are percentages of the primary screen, relative to the image center.
        public List<MotionKey>[] Tracks=Enumerable.Range(0,5).Select(i=>new List<MotionKey>()).ToArray();
        public bool Active {get{return Tracks.Any(t=>t.Count!=0);}}
        public static Motion New(int duration) {
            int n=Math.Max(1,duration);
            return new Motion {Length=n,Entry=Math.Min(n/2,300),Exit=Math.Min(n/2,300)};
        }
        public Motion Copy() {
            var m=(Motion)MemberwiseClone();
            m.Tracks=Tracks.Select(t=>t.Select(k=>k.Copy()).ToList()).ToArray();
            return m;
        }
        public void Validate() {
            if(Length<1 || Length>86400000 || Entry<0 || Exit<0 || (long)Entry+Exit>Length ||
               Mode<0 || Mode>2 || Cycle<0 || Cycle>86400000 || Tracks==null || Tracks.Length!=5)
                throw new InvalidDataException("Animation");
            foreach(var t in Tracks) {
                if(t==null || t.Count>1024) throw new InvalidDataException("Animation track");
                int prev=-1;
                foreach(var k in t) {
                    if(k==null || k.Time<=prev || k.Time>Length || k.Curve<0 || k.Curve>3 ||
                       !MotionKey.Between(k.Value,-100000,100000) || !MotionKey.Between(k.InX,0,1) ||
                       !MotionKey.Between(k.OutX,0,1) || !MotionKey.Between(k.InY,-4,5) ||
                       !MotionKey.Between(k.OutY,-4,5)) throw new InvalidDataException("Keyframe");
                    prev=k.Time;
                }
            }
        }
        public MotionKey Put(int index,int ms,double value) {
            var t=Tracks[index];
            ms=Math.Max(0,Math.Min(Length,ms));
            var k=t.Find(p=>p.Time==ms);
            if(k==null) {
                if(t.Count>=1024) throw new InvalidOperationException("1024 keyframes");
                k=new MotionKey {Time=ms};
                t.Add(k);t.Sort((a,b)=>a.Time.CompareTo(b.Time));
            }
            k.Value=Clamp(index,value);
            return k;
        }
        static double Clamp(int i,double n) {
            return Math.Max(i==2 || i==4?0:-100000,Math.Min(i==4?100:i==2?10000:100000,n));
        }
        public double Value(int i,double time) {
            var t=Tracks[i];
            if(t.Count==0) return i<2?50:i==3?0:100;
            int lo=0,hi=t.Count-1;
            if(time<=t[lo].Time) return Clamp(i,t[lo].Value);
            if(time>=t[hi].Time) return Clamp(i,t[hi].Value);
            while(hi-lo>1) {
                int mid=(lo+hi)/2;
                if(time<t[mid].Time) hi=mid;else lo=mid;
            }
            var a=t[lo];var b=t[hi];
            return Clamp(i,a.Value+(b.Value-a.Value)*a.Ease(b,(time-a.Time)/(b.Time-a.Time)));
        }
        // A cubic segment stays within its control hull. Elastic may overshoot
        // by at most one segment. Use the hull to bound the transparent surface.
        internal void Bounds(int i,out double low,out double high) {
            var list=Tracks[i];
            low=high=Value(i,0);
            for(int j=1;j<list.Count;j++){
                var a=list[j-1];var b=list[j];
                double delta=b.Value-a.Value;
                double p=a.Value+delta*(a.Curve==0?a.OutY:0);
                double q=a.Value+delta*(a.Curve==0?1-b.InY:a.Curve==3?2:1);
                low=Math.Min(low,Math.Min(b.Value,Math.Min(p,q)));
                high=Math.Max(high,Math.Max(b.Value,Math.Max(p,q)));
            }
            low=Clamp(i,low);high=Clamp(i,high);
        }
        public double Map(double ms,int duration) {
            double d=Math.Max(1,duration);
            ms=Math.Max(0,Math.Min(ms,d));
            if(Mode==1) return Math.Min(Length,ms* Math.Max(1,Length/d));
            if(Mode==2) return ms*Length/d;
            double fit=Entry+Exit==0?1:Math.Min(1,d/(Entry+Exit));
            if(ms<=Entry*fit) return ms/fit;
            if(ms>=d-Exit*fit) return Length-(d-ms)/fit;
            return Entry+(ms-Entry)*(Length-Entry-Exit)/(d-Entry-Exit);
        }
        public double At(int elapsed,int duration,int cycle) {
            if(Sync && cycle>0 && cycle<duration) return Map(elapsed%cycle,cycle);
            return Map(elapsed,duration);
        }
    }
}
