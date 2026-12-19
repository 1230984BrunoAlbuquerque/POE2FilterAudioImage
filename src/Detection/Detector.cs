using System;
using System.Collections.Generic;
using NAudio.Dsp;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace POE2FilterAudioImage {
    public sealed class Detector : IDetector {
        const int Bits=11, N=1<<Bits, Hop=512, Rate=8000;
        sealed class Pattern {
            public Complex[] Spectrum=new Complex[N];
            public int Length;
            public long Cooldown;
            public double Energy, Threshold;
            public long Next;
        }
        readonly Dictionary<string,Pattern> patterns=new Dictionary<string,Pattern>();
        readonly float[] ring=new float[N];
        readonly Complex[] signal=new Complex[N], product=new Complex[N];
        readonly double[] energy=new double[N+1];
        long position;
        int phase;
        float sum;
        public event Action<string,double> Match;

        public static float[] Read(string path) {
            double ignored;
            return Read(path,out ignored);
        }
        public static float[] Read(string path,out double seconds) {
            using(var file=new AudioFileReader(path)) {
                seconds=file.TotalTime.TotalSeconds;
                ISampleProvider source=file;
                if(file.WaveFormat.Channels==2) source=new StereoToMonoSampleProvider(source);
                if(source.WaveFormat.Channels!=1) throw new NotSupportedException(L.Text("Use mono or stereo audio.","Use áudio mono ou estéreo."));
                var resampled=new WdlResamplingSampleProvider(source,48000);
                var buffer=new float[48000*2];
                int used=0,n;
                while(used<buffer.Length && (n=resampled.Read(buffer,used,buffer.Length-used))>0) used+=n;
                Array.Resize(ref buffer,used);
                return buffer;
            }
        }

        public void Register(string sound,float[] mono,int sampleRate) { Register(sound,mono,sampleRate,85); }
        public void Register(string sound,float[] mono,int sampleRate,int sensitivity,double onceSeconds=0) {
            if(sampleRate!=48000) throw new ArgumentException("48 kHz");
            var data=new float[mono.Length/6];
            for(int i=0;i<data.Length;i++)
                for(int j=0;j<6;j++) data[i]+=mono[i*6+j]/6;
            int first=0;
            float peak=0;
            foreach(float v in data) peak=Math.Max(peak,Math.Abs(v));
            while(first<data.Length && Math.Abs(data[first])<peak*0.07) first++;
            var p=new Pattern { Length=Math.Min(1440,data.Length-first),Cooldown=onceSeconds>0 ? (long)Math.Ceiling(onceSeconds*Rate) : Math.Max(Rate/2,data.Length+Rate/4),Threshold=0.76-0.005*sensitivity };
            if(peak<0.00001 || p.Length<240) throw new ArgumentException(L.Text("Audio is empty or too short.","Som vazio ou curto demais."));
            for(int i=0;i<p.Length;i++) {
                float v=data[first+i];
                p.Spectrum[i].X=v;
                p.Energy+=v*v;
            }
            FastFourierTransform.FFT(true,Bits,p.Spectrum);
            lock(patterns) patterns[sound]=p;
        }

        public void Remove(string sound) {
            lock(patterns) patterns.Remove(sound);
        }

        public void Reset() {
            lock(patterns) {
                Array.Clear(ring,0,N);
                position=phase=0;
                sum=0;
                foreach(var p in patterns.Values) p.Next=0;
            }
        }
        public void Process(float[] mono,int sampleRate) {
            if(sampleRate!=48000) throw new ArgumentException("48 kHz");
            lock(patterns) foreach(float v in mono) {
                sum+=v;
                if(++phase!=6) continue;
                ring[position++%N]=sum/6;
                phase=0; sum=0;
                if(position%Hop==0 && patterns.Count!=0) Compare();
            }
        }

        // Cross-correlate the last block against each reference, normalized by local energy.
        void Compare() {
            for(int i=0;i<N;i++) {
                float v=ring[(position+i)%N];
                signal[i].X=v; signal[i].Y=0;
                energy[i+1]=energy[i]+v*v;
            }
            if(energy[N]<1e-9) return;
            FastFourierTransform.FFT(true,Bits,signal);
            foreach(var pair in patterns) {
                var p=pair.Value;
                if(position<p.Next) continue;
                for(int i=0;i<N;i++) {
                    var a=signal[i]; var b=p.Spectrum[i];
                    product[i].X=a.X*b.X+a.Y*b.Y;
                    product[i].Y=a.Y*b.X-a.X*b.Y;
                }
                FastFourierTransform.FFT(false,Bits,product);
                double best=0;
                for(int i=N-p.Length-Hop+1;i<=N-p.Length;i++) {
                    double power=energy[i+p.Length]-energy[i];
                    if(power>1e-9) best=Math.Max(best,product[i].X*N/Math.Sqrt(power*p.Energy));
                }
                if(best<p.Threshold) continue;
                p.Next=position+p.Cooldown;
                if(Match!=null) Match(pair.Key,Math.Min(1,best));
            }
        }
    }
}
