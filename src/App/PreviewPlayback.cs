using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace POE2FilterAudioImage {
    internal sealed class PreviewPlayback {
        internal volatile bool Paused,Stopped;

        internal void Start(string path,Dispatcher ui,Action<BitmapSource> display,Action<Exception> done) {
            Task.Run(delegate {
                Exception error=null;
                try {
                    MediaFrames.Decode(path,null,480,false,(frame,ms)=>{
                        bool shown=false;
                        while(!Stopped && !shown) {
                            if(Paused) { Thread.Sleep(25); continue; }
                            ui.Invoke(DispatcherPriority.Background,new Action(delegate {
                                if(Stopped || Paused) return;
                                display(frame);
                                shown=true;
                            }));
                        }
                        while(!Stopped && ms>0) {
                            int step=Math.Min(ms,25);
                            Thread.Sleep(step);
                            if(!Paused) ms-=step;
                        }
                        return !Stopped;
                    });
                } catch(Exception e) { error=e; }
                if(!Stopped && !ui.HasShutdownStarted) ui.BeginInvoke(new Action(()=>done(error)));
            });
        }
    }
}
