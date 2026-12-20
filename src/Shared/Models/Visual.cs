using System;
using System.IO;

namespace POE2FilterAudioImage {
    public sealed class Visual {
        public int Width, Height;
        public bool Locked=true, Key;
        public int Color=0x00ff00, Tolerance=35, Softness=20, Spill=45;
        public Visual Copy() { return (Visual)MemberwiseClone(); }
        public void Validate() {
            if(Width<0 || Height<0 || (Width==0)!=(Height==0) || Color<0 || Color>0xffffff ||
                Tolerance<0 || Tolerance>100 || Softness<0 || Softness>100 || Spill<0 || Spill>100)
                throw new InvalidDataException(L.Text("Invalid visual settings.","Ajustes visuais inválidos."));
        }

        // BGRA pixels with straight alpha. Despill removes the excess along the chosen hue.
        public void Apply(byte[] pixels) {
            if(!Key) return;
            int bands=Math.Min(6,Math.Max(1,Environment.ProcessorCount/2));
            if(pixels.Length<1048576 || bands==1) ApplyRange(pixels,0,pixels.Length);
            else System.Threading.Tasks.Parallel.For(0,bands,i=>{
                int stride=(pixels.Length/4/bands)*4;
                ApplyRange(pixels,i*stride,i==bands-1 ? pixels.Length : (i+1)*stride);
            });
        }
        void ApplyRange(byte[] pixels,int start,int end) {
            int b=Color&255,g=(Color>>8)&255,r=Color>>16;
            int low=Tolerance*3, high=low+Softness*2;
            int mean=(r+g+b)/3, kb=b-mean,kg=g-mean,kr=r-mean;
            int norm=kb*kb+kg*kg+kr*kr;
            for(int i=start;i<end;i+=4) {
                int db=pixels[i]-b,dg=pixels[i+1]-g,dr=pixels[i+2]-r;
                int d=db*db+dg*dg+dr*dr;
                if(d<=low*low) { pixels[i+3]=0; continue; }
                if(d<high*high) pixels[i+3]=(byte)(pixels[i+3]*(Math.Sqrt(d)-low)/(high-low));
                if(Spill==0 || norm==0 || d>=(high+100)*(high+100)) continue;
                double amount=(pixels[i]*kb+pixels[i+1]*kg+pixels[i+2]*kr)/(double)norm;
                if(amount<=0) continue;
                amount*=Spill*0.01*Math.Min(1,(high+100-Math.Sqrt(d))/100);
                pixels[i]=Clamp(pixels[i]-kb*amount);
                pixels[i+1]=Clamp(pixels[i+1]-kg*amount);
                pixels[i+2]=Clamp(pixels[i+2]-kr*amount);
            }
        }
        static byte Clamp(double x) { return (byte)Math.Max(0,Math.Min(255,x)); }
    }
}
