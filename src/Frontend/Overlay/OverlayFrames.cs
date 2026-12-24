using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace POE2FilterAudioImage {
    // All players share immutable pixels, never the playback clock or transform.
    internal sealed class OverlayFrames {
        internal sealed class Clip {
            internal BitmapSource[] Frames;
            internal int[] Ends;
            internal volatile int Available;
            internal volatile Exception Error;
            internal readonly TaskCompletionSource<Clip> First=new TaskCompletionSource<Clip>();
            internal string Key;
            internal long Bytes;

            internal int NextDelay(int ms,bool loop,int interval) {
                if(Available!=Frames.Length) return interval;
                int length=Ends[Ends.Length-1];
                if(loop) ms%=length;
                int i=Overlay.FrameAt(ms,Ends,false);
                if(!loop && i==Ends.Length-1) return int.MaxValue;
                int delay=Ends[i]-ms;
                return interval==16 ? Math.Max(1,delay) : Math.Max(interval,delay);
            }

            internal BitmapSource At(int ms,bool loop) {
                int count=Available;
                if(count==Frames.Length)
                    return Frames[Overlay.FrameAt(ms,Ends,loop)];
                int i=Array.BinarySearch(Ends,0,count,ms+1);
                return Frames[Math.Min(count-1,i<0?~i:i)];
            }
        }

        const long Budget=256L*1024*1024;
        readonly List<Clip> recent=new List<Clip>();
        long reserved;
        internal int Decodes;
        internal Task<Clip> Load(string path,Visual style,int limit,int mode=0) {
            var file=new FileInfo(path);
            string key=string.Join("|",file.FullName,file.Length,file.LastWriteTimeUtc.Ticks,limit,mode,
                style.Key,style.Color,style.Tolerance,style.Softness,style.Spill);
            lock(recent) {
                var clip=recent.Find(c=>c.Key==key);
                if(clip!=null) {
                    recent.Remove(clip);
                    recent.Add(clip);
                    return clip.First.Task;
                }
                clip=new Clip{Key=key};
                recent.Add(clip);
                Task.Run(()=>Decode(clip,path,style,limit,mode));
                return clip.First.Task;
            }
        }
        bool Reserve(Clip clip,int w,int h,int count) {
            long bytes=((long)w*h*4+512)*count;
            lock(recent) {
                if(bytes>Budget || count>8192) return false;
                while(reserved+bytes>Budget || recent.Count>32) {
                    var old=recent.Find(c=>c.Frames!=null && c.Available==c.Frames.Length);
                    if(old==null) return false;
                    Remove(old);
                }
                clip.Frames=new BitmapSource[count];
                clip.Ends=new int[count];
                clip.Bytes=bytes;
                reserved+=bytes;
                return true;
            }
        }
        void Remove(Clip clip) {
            lock(recent) if(recent.Remove(clip)) reserved-=clip.Bytes;
        }
        void Decode(Clip clip,string path,Visual style,int limit,int mode) {
            try {
                Interlocked.Increment(ref Decodes);
                int end=0;
                MediaFrames.Decode(path,style,limit,false,(frame,delay)=>{
                    int index=clip.Available;
                    clip.Frames[index]=frame;
                    clip.Ends[index]=end=checked(end+delay);
                    clip.Available=index+1;
                    if(index==0) clip.First.TrySetResult(clip);
                    return true;
                },prepare:(w,h,n)=>Reserve(clip,w,h,n),sourceLimit:n=>Overlay.PixelLimit(n,mode));
                if(clip.Available==0) {
                    Remove(clip);
                    clip.First.TrySetResult(null);
                }
            } catch(Exception e) {
                Remove(clip);
                clip.Error=e;
                clip.First.TrySetException(e);
            }
        }
    }
}
