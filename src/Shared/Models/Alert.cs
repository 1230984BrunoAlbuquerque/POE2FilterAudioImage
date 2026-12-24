using System;
namespace POE2FilterAudioImage {
    public class Alert {
        // Older profiles lack this field. Zero is an explicit choice.
        public int? Chance = 100, Opacity = 100;
        // Runtime only. Profiles serialize public alert fields, never local quality choices.
        internal int GlobalQuality;
        internal int? QualityOverride;
        internal int Quality { get {return QualityOverride??GlobalQuality;} }
        public bool Once;
        public Motion Animation;
        public Alert Snapshot() {return (Alert)MemberwiseClone();}
        public double Alpha(int ms,double time) {
            if(Animation!=null && Animation.Tracks[4].Count>0)
                return Animation.Value(4,time)*Math.Max(0,Math.Min(100,Opacity??100))/10000;
            return OpacityAt(ms);
        }
        public double OpacityAt(int ms) {
            double enter=FadeIn==0 ? 1 : (double)ms/FadeIn;
            double exit=FadeOut==0 ? 1 : (double)(Duration-ms)/FadeOut;
            return Math.Max(0,Math.Min(1,Math.Min(enter,exit)))*(Opacity ?? 100)/100.0;
        }
        public bool ShouldShow(int roll) { return roll < (Chance ?? 100); }
        public Visual Visual;
        public string Sound, Media, Category;
        public int Duration = 3000, FadeIn = 200, FadeOut = 400, Size = 250, Sensitivity = 85, X, Y;
    }
}
