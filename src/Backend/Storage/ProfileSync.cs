using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace POE2FilterAudioImage {
    internal sealed class Change {
        internal SharedRow Before,Local,Remote;
        internal string Sound;
        internal bool Conflict,Keep;
        internal bool Publish {get;set;}
        internal bool Deleted {get{return Remote==null;}}
        internal bool Modified {get{return !ProfileSync.Equal(Before,Local);}}
    }
    internal sealed class ProfileSync {
        readonly string images,cache;
        internal readonly string Root;
        internal readonly CloudApi Api;
        internal ProfileSync(string root,string folder) {
            Root=root;images=folder;cache=Path.Combine(root,"parts");
            Api=new CloudApi(root);
        }
        internal static void CheckId(string id) {
            if(!Regex.IsMatch(id??"",@"\A[a-f0-9]{32}\z"))throw new InvalidDataException();
        }
        internal string Archive(string id) {
            if(id!=null)CheckId(id);
            return Path.Combine(Root,"profiles",id??"local");
        }
        internal static string Key(Alert a){return a.Sound.Replace('/','\\').ToUpperInvariant();}
        static string Signature(Alert a){
            var copy=a.Snapshot();copy.Category=null;copy.Sound=Key(copy);
            copy.Media=Path.GetExtension(a.Media).ToLowerInvariant();
            return Wire.Hash(Wire.Encode(copy));
        }
        internal static bool Equal(SharedRow a,SharedRow b){
            return a==null||b==null?a==b:a.hash==b.hash && Signature(a.alert)==Signature(b.alert);
        }
        static bool Digest(string value){return Regex.IsMatch(value??"",@"\A[a-f0-9]{64}\z");}
        internal static void Validate(SharedRow[] rows) {
            if(rows==null||rows.Length>2000)throw new InvalidDataException();
            var names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            long total=0;
            foreach(var r in rows) {
                if(r==null||r.alert==null||!Digest(r.hash)||r.size<1||r.size>268435456||
                   r.parts==null||r.parts.Length!=1+(r.size-1)/CloudApi.Block||!r.parts.All(Digest))throw new InvalidDataException();
                string old;
                var a=r.alert;
                if(a.Media==null||a.Media.Length>220||a.Sound==null||a.Sound.Length>512||
                   a.Duration>86400000||a.Size>100000||Math.Abs((long)a.X)>100000||Math.Abs((long)a.Y)>100000||
                   (a.Visual!=null&&(a.Visual.Width>32768||a.Visual.Height>32768)))throw new InvalidDataException();
                if(names.TryGetValue(a.Media,out old)){
                    if(old!=r.hash)throw new InvalidDataException();
                } else {names.Add(a.Media,r.hash);total+=r.size;}
            }
            if(total>268435456)throw new InvalidDataException("256 MiB");
            Profiles.ValidateRules(rows.Select(r=>r.alert).ToList());
        }
        internal static List<Change> Compare(SharedRow[] baseline,SharedRow[] local,SharedRow[] remote){
            var b=baseline.ToDictionary(x=>Key(x.alert));
            var l=local.ToDictionary(x=>Key(x.alert));
            var r=remote.ToDictionary(x=>Key(x.alert));
            var changes=new List<Change>();
            foreach(var key in b.Keys.Union(l.Keys).Union(r.Keys)){
                var c=new Change();
                b.TryGetValue(key,out c.Before);l.TryGetValue(key,out c.Local);r.TryGetValue(key,out c.Remote);
                c.Sound=(c.Local??c.Remote??c.Before).alert.Sound;
                c.Keep=Equal(c.Before,c.Remote);
                c.Conflict=!c.Keep&&c.Modified&&!Equal(c.Local,c.Remote);
                changes.Add(c);
            }
            return changes;
        }
        internal SharedState Fetch(CloudInfo profile) {
            CheckId(profile.id);
            var incoming=Wire.Decode<SharedState>(Api.Request(profile.id+"/snapshot"));
            Validate(incoming.rows);
            incoming.id=profile.id;incoming.name=profile.name;
            return incoming;
        }
        internal static byte[] Part(Stream file){
            var data=new byte[(int)Math.Min(CloudApi.Block,file.Length-file.Position)];
            int offset=0;
            while(offset<data.Length){
                int n=file.Read(data,offset,data.Length-offset);
                if(n==0)throw new EndOfStreamException();
                offset+=n;
            }
            return data;
        }
        static string FileHash(Stream f){return Updates.Hash(f).ToLowerInvariant();}
        internal static SharedRow Describe(string path,Alert a){
            var row=new SharedRow{alert=a};
            if(!File.Exists(path))return row;
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
            using(var f=File.OpenRead(path)){
                if(f.Length>268435456||f.Length==0)return row;
                row.size=(int)f.Length;
                row.hash=FileHash(f);f.Position=0;
                var parts=new List<string>();
                while(f.Position<f.Length)parts.Add(Wire.Hash(Part(f)));
                row.parts=parts.ToArray();
            }
            return row;
        }
        internal SharedRow[] Local(LocalSettings state) {
            Profiles.ValidateRules(state.Alerts);
            var files=new Dictionary<string,SharedRow>(StringComparer.OrdinalIgnoreCase);
            return state.Alerts.Select(a=>{
                SharedRow r;
                if(!files.TryGetValue(a.Media,out r))files[a.Media]=r=Describe(Path.Combine(images,a.Media),a);
                return new SharedRow{alert=a,size=r.size,hash=r.hash,parts=r.parts};
            }).ToArray();
        }
        internal SharedState Publish(SharedState current,List<Change> diff) {
            var rows=diff.Select(c=>c.Publish?c.Local:c.Before).Where(x=>x!=null).ToArray();
            Validate(rows);
            string prefix=current.id+"/";
            var data=new CloudRequest {rev=current.rev,rows=rows,request=Guid.NewGuid().ToString("N")};
            if(Wire.Encode(data).Length>1048576)throw new InvalidDataException("1 MiB");
            var send=diff.Where(c=>c.Publish&&c.Local!=null).Select(x=>x.Local).ToArray();
            foreach(var row in send)VerifyHeader(Path.Combine(images,row.alert.Media),row.alert.Media);
            var parts=send.SelectMany(r=>r.parts).Distinct().ToArray();
            var existing=new HashSet<string>();
            for(int i=0;i<parts.Length;i+=500)
                existing.UnionWith(Wire.Decode<string[]>(Api.Request(prefix+"available",new CloudRequest {parts=parts.Skip(i).Take(500).ToArray()})));
            foreach(var row in send.GroupBy(x=>x.hash+Path.GetExtension(x.alert.Media)).Select(x=>x.First())){
                using(var f=File.OpenRead(Path.Combine(images,row.alert.Media))){
                    if(!Header(f,Path.GetExtension(row.alert.Media)))throw new InvalidDataException(row.alert.Media);
                    foreach(string part in row.parts){
                        var bytes=Part(f);
                        if(Wire.Hash(bytes)!=part)throw new IOException("Media changed");
                        if(existing.Add(part))Api.Request(prefix+"chunk/"+part,bytes);
                    }
                    if(f.Position!=f.Length)throw new IOException("Media changed");
                }
            }
            var result=Api.Call(prefix+"publish",data);
            return new SharedState{id=current.id,name=current.name,rev=result.rev,rows=rows};
        }
        static bool Header(Stream stream,string extension) {
            var bytes=new byte[12];
            if(stream.Read(bytes,0,bytes.Length)!=bytes.Length)return false;
            stream.Position=0;
            var text=System.Text.Encoding.ASCII.GetString(bytes);
            switch(extension.ToLowerInvariant()){
                case ".png":return bytes[0]==137 && text.Substring(1,7)=="PNG\r\n\x1a\n";
                case ".jpg":case ".jpeg":return bytes[0]==255 && bytes[1]==216 && bytes[2]==255;
                case ".bmp":return text.StartsWith("BM",StringComparison.Ordinal);
                case ".gif":return text.StartsWith("GIF87a")||text.StartsWith("GIF89a");
                case ".webp":return text.StartsWith("RIFF") && text.EndsWith("WEBP");
                case ".mkv":case ".webm":return bytes[0]==26 && bytes[1]==69 && bytes[2]==223 && bytes[3]==163;
                case ".mov":case ".mp4":return new[]{"ftyp","moov","mdat","free","wide"}.Contains(text.Substring(4,4));
                default:return false;
            }
        }
        internal static void VerifyHeader(string path,string media){
            using(var f=File.OpenRead(path))
                if(!Header(f,Path.GetExtension(media)))throw new InvalidDataException(media);
        }
        static bool Match(string path,SharedRow r) {
            if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
            using(var f=File.OpenRead(path))return f.Length==r.size && Header(f,Path.GetExtension(r.alert.Media)) && FileHash(f)==r.hash;
        }
        string Obtain(string id,SharedRow row) {
            Directory.CreateDirectory(images);
            string name=row.alert.Media;
            if(Match(Path.Combine(images,name),row))return name;
            name="sync-"+row.hash+Path.GetExtension(name);
            string target=Path.Combine(images,name);
            if(Match(target,row))return name;
            if(File.Exists(target)){
                name=Guid.NewGuid().ToString("N")+"-"+name;
                target=Path.Combine(images,name);
            }
            Directory.CreateDirectory(cache);
            string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)){
                    foreach(string hash in row.parts){
                        string path=Path.Combine(cache,hash);
                        byte[] bytes=null;
                        if(File.Exists(path)&&new FileInfo(path).Length<=CloudApi.Block)bytes=File.ReadAllBytes(path);
                        if(bytes==null||Wire.Hash(bytes)!=hash){
                            bytes=Api.Request(id+"/chunk/"+hash);
                            if(Wire.Hash(bytes)!=hash)throw new InvalidDataException("SHA-256");
                            Wire.Atomic(path,bytes);
                        }
                        if(bytes.Length!=Math.Min(CloudApi.Block,row.size-f.Position))throw new InvalidDataException();
                        f.Write(bytes,0,bytes.Length);
                    }
                }
                if(!Match(temp,row))throw new InvalidDataException("SHA-256");
                File.Move(temp,target);
                foreach(var h in row.parts)File.Delete(Path.Combine(cache,h));
                return name;
            } finally {File.Delete(temp);}
        }
        internal LocalSettings Merge(LocalSettings target,SharedState incoming,List<Change> changes,string filter){
            var old=target.QualityOverrides;
            var media=new Dictionary<string,string>();
            target.Alerts=new List<Alert>();target.Paths=new Dictionary<string,string>();
            foreach(var c in changes){
                var row=c.Keep?c.Local:c.Remote;
                if(row==null)continue;
                var a=row.alert.Snapshot();
                if(!c.Keep){
                    string key=row.hash+Path.GetExtension(a.Media);
                    if(!media.ContainsKey(key))media[key]=Obtain(incoming.id,row);
                    a.Media=media[key];
                }
                int quality;
                if(old!=null&&old.TryGetValue(a.Sound,out quality))a.QualityOverride=quality;
                string dir=string.IsNullOrEmpty(filter)?Filters.Folder:Path.GetDirectoryName(filter);
                string path=Path.Combine(dir,a.Sound);
                if(!File.Exists(path))path=Path.Combine(Filters.Folder,a.Sound);
                target.Paths.Add(a.Sound,path);
                target.Alerts.Add(a);
            }
            target.Shared=incoming;
            return target;
        }
    }
}
