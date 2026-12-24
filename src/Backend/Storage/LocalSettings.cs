using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.Serialization.Json;

namespace POE2FilterAudioImage {
    public sealed class LocalSettings {
        public string Filter, Category, Sound, Media;
        public int Duration, FadeIn, FadeOut, Size, Sensitivity;
        public int? Chance, Opacity;
        public bool Once;
        public string Language;
        public Visual Visual;
        public bool SortAudio, SortMedia;
        public bool Paused, UseEtw;
        public List<Alert> Alerts;
        public Dictionary<string,string> Paths;

        public static string DefaultFolder {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"POE2FilterAudioImage"); }
        }

        public static LocalSettings Load(string folder) {
            var path=Path.Combine(folder,"settings.json");
            if(!File.Exists(path)) return null;
            using(var file=File.OpenRead(path)) {
                var value=(LocalSettings)new DataContractJsonSerializer(typeof(LocalSettings)).ReadObject(file);
                if(value==null || value.Alerts==null || value.Paths==null ||
                   value.Alerts.Exists(a=>a==null || string.IsNullOrEmpty(a.Sound) || string.IsNullOrEmpty(a.Media) || !value.Paths.ContainsKey(a.Sound)))
                    throw new InvalidDataException(L.Text("Incomplete settings.","Configurações incompletas."));
                foreach(var alert in value.Alerts) if(alert.Animation!=null) alert.Animation.Validate();
                return value;
            }
        }

        public void Save(string folder) {
            Directory.CreateDirectory(folder);
            var path=Path.Combine(folder,"settings.json");
            var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                using(var file=File.Create(temp))
                    new DataContractJsonSerializer(typeof(LocalSettings)).WriteObject(file,this);
                if(File.Exists(path)) File.Replace(temp,path,path+".bak");
                else File.Move(temp,path);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }
    }
}
