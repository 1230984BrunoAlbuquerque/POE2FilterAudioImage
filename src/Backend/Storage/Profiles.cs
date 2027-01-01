using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.Serialization.Json;

namespace POE2FilterAudioImage {
    public static class Profiles {
        public static bool IsImage(string name) {
            return new[]{".gif",".png",".jpg",".jpeg",".bmp",".webp",".mp4",".mov",".webm",".mkv"}.Contains(Path.GetExtension(name).ToLowerInvariant());
        }
        static void ValidateName(string name) {
            if(string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
               name.EndsWith(".") || name!=name.Trim() ||
               System.Text.RegularExpressions.Regex.IsMatch(name,@"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])\s*(\.|$)",
                   System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                throw new InvalidDataException(L.Text("Invalid filename in profile.","Nome de arquivo inválido no perfil."));
        }

        static byte[] ReadEntry(ZipArchiveEntry entry,int limit) {
            if(entry==null || entry.Length<=0 || entry.Length>limit)
                throw new InvalidDataException(L.Text("Missing, empty or oversized file in profile.","Arquivo ausente, vazio ou grande demais no perfil."));
            var bytes=new byte[(int)entry.Length];
            using(var input=entry.Open()) {
                int pos=0;
                while(pos<bytes.Length) {
                    int n=input.Read(bytes,pos,bytes.Length-pos);
                    if(n==0) throw new InvalidDataException(L.Text("Incomplete file in profile.","Arquivo incompleto no perfil."));
                    pos+=n;
                }
                if(input.ReadByte()!=-1) throw new InvalidDataException(L.Text("Invalid file size in profile.","Tamanho inválido no perfil."));
            }
            return bytes;
        }

        internal static void ValidateRules(List<Alert> rules) {
            var comparer=StringComparer.OrdinalIgnoreCase;
            var sounds=new HashSet<string>(comparer);
            foreach(var a in rules) {
                if(a==null || string.IsNullOrWhiteSpace(a.Sound)) throw new InvalidDataException(L.Text("Invalid rule.","Regra inválida."));
                ValidateName(a.Media);
                if(a.Visual!=null) a.Visual.Validate();
                if(a.Animation!=null) a.Animation.Validate();
                foreach(var part in a.Sound.Split('/','\\')) ValidateName(part);
                string ext=Path.GetExtension(a.Sound).ToLowerInvariant();
                if((ext!=".mp3" && ext!=".wav") || !sounds.Add(a.Sound.Replace('/','\\')) || !IsImage(a.Media) ||
                   a.Duration<=0 || a.Size<=0 || a.Sensitivity<0 || a.Sensitivity>100 ||
                   a.Opacity<0 || a.Opacity>100 || a.Chance<0 || a.Chance>100 || a.FadeIn<0 || a.FadeOut<0 ||
                   (long)a.FadeIn+a.FadeOut>a.Duration)
                    throw new InvalidDataException(L.Text("Invalid or duplicate rule for ","Regra inválida ou duplicada para ")+a.Sound);
                a.Chance=a.Chance ?? 100;
                a.Opacity=a.Opacity ?? 100;
            }
        }

        public static List<Alert> Import(string path,string images,Func<List<Alert>,bool> confirm) {
            var created=new List<string>();
            var comparer=StringComparer.OrdinalIgnoreCase;
            try {
                if(new FileInfo(path).Length>300L*1024*1024) throw new InvalidDataException("Profile exceeds 300 MiB.");
                using(var zip=ZipFile.OpenRead(path)) {
                    if(zip.Entries.Count>2001) throw new InvalidDataException("Too many profile entries.");
                    List<Alert> rules;
                    using(var json=new MemoryStream(ReadEntry(zip.GetEntry("profile.json"),1024*1024)))
                        rules=(List<Alert>)new DataContractJsonSerializer(typeof(List<Alert>)).ReadObject(json);
                    if(rules==null || rules.Count==0 || rules.Count>2000)
                        throw new InvalidDataException(L.Text("Profile is empty or contains too many rules.","Perfil vazio ou com excesso de regras."));
                    ValidateRules(rules);
                    if(!confirm(rules)) return new List<Alert>();
                    Directory.CreateDirectory(images);
                    int remaining=256*1024*1024;
                    var entries=zip.Entries.ToDictionary(e=>e.FullName,comparer);
                    foreach(var group in rules.GroupBy(a=>a.Media,comparer).ToList()) {
                        ZipArchiveEntry entry;
                        if(!entries.TryGetValue("images/"+group.Key,out entry))
                            throw new InvalidDataException(L.Text("Missing profile media: ","Mídia ausente no perfil: ")+group.Key);
                        byte[] bytes=ReadEntry(entry,Math.Min(remaining,64*1024*1024));
                        remaining-=bytes.Length;
                        if(!MediaFrames.External(group.Key))
                        using(var stream=new MemoryStream(bytes))
                        using(var image=System.Drawing.Image.FromStream(stream,false,true)) {
                            if((long)image.Width*image.Height>64000000)
                                throw new InvalidDataException(L.Text("Image too large: ","Imagem muito grande: ")+group.Key);
                        }
                        string name=group.Key;
                        string target=Path.Combine(images,name);
                        for(int i=2;File.Exists(target);i++) {
                            var file=new FileInfo(target);
                            if((file.Attributes & FileAttributes.ReparsePoint)==0 && file.Length==bytes.Length &&
                                File.ReadAllBytes(target).SequenceEqual(bytes)) break;
                            name=Path.GetFileNameWithoutExtension(group.Key)+" ("+i+")"+Path.GetExtension(group.Key);
                            target=Path.Combine(images,name);
                        }
                        if(!File.Exists(target)) {
                            using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write)) {
                                created.Add(target);
                                output.Write(bytes,0,bytes.Length);
                            }
                        }
                        if(MediaFrames.External(target)) MediaFrames.First(target,null);
                        foreach(var a in group) a.Media=name;
                    }
                    return rules;
                }
            } catch {
                foreach(var file in created) File.Delete(file);
                throw;
            }
        }

        public static void Export(string path, List<Alert> alerts, string images) {
            byte[] json;
            using(var buffer=new MemoryStream()) {
                new DataContractJsonSerializer(typeof(List<Alert>)).WriteObject(buffer,alerts);
                if(buffer.Length>1024*1024) throw new InvalidDataException(L.Text("Profile data exceeds 1 MiB.","Dados do perfil excedem 1 MiB."));
                json=buffer.ToArray();
            }
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) {
                using (var data = zip.CreateEntry("profile.json").Open()) data.Write(json,0,json.Length);
                foreach (var name in alerts.Select(a=>a.Media).Distinct(StringComparer.OrdinalIgnoreCase)) {
                    if (name != Path.GetFileName(name) || !IsImage(name)) throw new InvalidDataException();
                    ValidateName(name);
                    var media=Path.Combine(images,name);
                    if((File.GetAttributes(media)&FileAttributes.ReparsePoint)!=0)
                        throw new InvalidDataException(L.Text("Cannot export linked media.","Não é possível exportar mídia vinculada."));
                    zip.CreateEntryFromFile(media,"images/"+name);
                }
            }
        }
    }
}
