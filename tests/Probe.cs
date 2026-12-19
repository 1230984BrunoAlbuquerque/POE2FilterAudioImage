using System;
using System.Diagnostics;
using System.Threading;
using NAudio.Wave;
using POE2FilterAudioImage;

class Probe {
    static float[] Tone() {
        var data=new float[24000];
        for(int i=0;i<data.Length;i++) data[i]=(float)(0.002*Math.Sin(i*(0.05+i*0.000006)));
        return data;
    }
    static void Play() {
        using(var output=new WasapiOut(NAudio.CoreAudioApi.AudioClientShareMode.Shared,false,50)) {
            var source=new BufferedWaveProvider(new WaveFormat(48000,16,1)){ReadFully=false};
            var pcm=Array.ConvertAll(Tone(),x=>(short)(32767*x));
            byte[] data=new byte[pcm.Length*2];
            Buffer.BlockCopy(pcm,0,data,0,data.Length);
            source.AddSamples(data,0,data.Length);
            output.Init(source);
            output.Play();
            var timeout=Stopwatch.StartNew();
            while(output.PlaybackState==PlaybackState.Playing && timeout.ElapsedMilliseconds<2500) Thread.Sleep(20);
        }
    }
    static int Main(string[] args) {
        if(args.Length>0) { Console.ReadLine(); Play(); Thread.Sleep(400); return 0; }
        using(var child=Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,"child"){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true })) {
            var detector=new Detector();
            detector.Register("test",Tone(),48000);
            int hits=0;
            detector.Match+=(name,score)=>{ Console.WriteLine(score); Interlocked.Increment(ref hits); };
            var audio=new GameAudio();
            audio.State+=Console.WriteLine;
            audio.MonoSamples+=detector.Process;
            audio.Start(child.Id);
            Thread.Sleep(600);
            Play();
            Thread.Sleep(400);
            int other=hits;
            child.StandardInput.WriteLine("start");
            child.WaitForExit(4000);
            audio.Stop();
            Console.WriteLine("Other process: {0}, target: {1}",other,hits-other);
            return other==0 && hits==1 ? 0 : 1;
        }
    }
}


