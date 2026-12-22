using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace POE2FilterAudioImage {
    public sealed class MotionPreset {
        public string Name;
        public Motion Animation;
        public static MotionPreset Load(string file) {
            using(var f=File.OpenRead(file)) {
                if(f.Length>2097152) throw new InvalidDataException("2 MB");
                var p=(MotionPreset)new DataContractJsonSerializer(typeof(MotionPreset)).ReadObject(f);
                if(p==null || p.Animation==null || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length>80)
                    throw new InvalidDataException("Preset");
                p.Animation.Validate();
                return p;
            }
        }
        public void Save(string file) {
            Animation.Validate();
            string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                using(var f=File.Create(tmp)) new DataContractJsonSerializer(typeof(MotionPreset)).WriteObject(f,this);
                if(File.Exists(file)) File.Replace(tmp,file,null);
                else File.Move(tmp,file);
            } finally {if(File.Exists(tmp)) File.Delete(tmp);}
        }

        // Replace only the interval on tracks owned by this effect.
        public static void Apply(Motion m,int phase,int effect,int direction) {
            int start=phase==0?0:phase==1?m.Entry:m.Length-m.Exit;
            int end=phase==0?m.Entry:phase==1?m.Length-m.Exit:m.Length;
            if(end<=start) throw new InvalidOperationException(L.Text("Increase the phase duration.","Aumente a duração da etapa."));
            bool leave=phase==2;
            Action<int,double[]> write=(track,values)=>{
                var list=m.Tracks[track];
                list.RemoveAll(k=>k.Time>=start && k.Time<=end);
                for(int i=0;i<values.Length;i++)
                    m.Put(track,start+(int)Math.Round((end-start)*(double)i/(values.Length-1)),values[i]);
            };
            Func<int,double> basis=i=>m.Value(i,leave?start:end);
            if(phase==1) {
                int i=new[]{1,2,0,1,3}[effect];
                double v=m.Value(i,start);
                switch(effect) {
                    case 0:write(i,new[]{v,v-3,v,v+3,v});break;
                    case 1:write(i,new[]{v,v*1.12,v,v*1.12,v});break;
                    case 2:write(i,new[]{v,v-2,v+2,v-1.6,v+1.6,v-1,v+1,v});break;
                    case 3:write(i,new[]{v,v-10,v,v-5,v,v-2,v});break;
                    case 4:write(i,new[]{v,v+360});m.Tracks[i].Find(k=>k.Time==start).Curve=1;break;
                }
                return;
            }
            Action<int,double> slide=(i,from)=>{
                double v=basis(i);
                write(i,leave?new[]{v,from}:new[]{from,v});
            };
            double size=basis(2);
            switch(effect) {
                case 0:write(2,leave?new[]{size,size*1.12,0}:new[]{0,size*1.12,size});break;
                case 1:slide(direction%2,direction<2?-15:115);break;
                case 2:slide(0,direction%2==0?-15:115);slide(1,direction<2?-15:115);break;
                case 3:slide(3,basis(3)+(leave?360:-360));break;
                case 4:slide(2,size*.12);break;
                case 5:slide(4,0);break;
            }
        }
    }
}
