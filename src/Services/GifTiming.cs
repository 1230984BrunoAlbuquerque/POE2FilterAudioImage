using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace POE2FilterAudioImage {
    public static class GifTiming {
        public static int Cycle(string path) {
            using (var stream=File.OpenRead(path)) {
                var gif=new GifBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnDemand);
                int total=0;
                foreach (var frame in gif.Frames) {
                    var meta=frame.Metadata as BitmapMetadata;
                    int delay=meta==null ? 0 : Convert.ToInt32(meta.GetQuery("/grctlext/Delay"));
                    // GIF stores hundredths of a second. Untimed frames get 100 ms.
                    total=checked(total+(delay>0 ? delay*10 : 100));
                }
                return total;
            }
        }

        public static void Fit(int duration, ref int start, ref int end) {
            int sum=start+end;
            if (sum<=duration) return;
            start=(int)Math.Round((double)duration*start/sum);
            end=duration-start;
        }
    }
}
