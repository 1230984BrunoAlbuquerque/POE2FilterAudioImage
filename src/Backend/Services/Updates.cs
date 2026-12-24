using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Diagnostics;
using System.Threading;

namespace POE2FilterAudioImage {
    public sealed class ReleaseInfo {
        public string tag_name,body;
        public bool draft,prerelease;
    }
    public sealed class SignedFile {
        public string name,sha256;
    }
    public sealed class UpdateManifest {
        public SignedFile[] entries;
        public string version,file,sha256;
        public long size;
    }
    internal static class Updates {
        internal const string Repository="1230984BrunoAlbuquerque/POE2FilterAudioImage";
        internal const string Current=ReleaseVersion.Number;
        internal static readonly string[] Files={"POE2FilterAudioImage.exe","POE2FilterAudioImage.Legacy.exe",
            "NAudio.dll","NAudio-LICENSE.txt","ffmpeg.exe","FFmpeg-LICENSE.txt","FFmpeg-NOTICE.txt"};
        const int MaxZip=256*1024*1024;
        internal static Version Parse(string value) {
            if(value==null || !Regex.IsMatch(value,@"\A(0|[1-9]\d{0,4})\.(0|[1-9]\d{0,4})(\.(0|[1-9]\d{0,4}))?\z"))
                throw new InvalidDataException("Invalid release version.");
            return new Version(value.Split('.').Length==2?value+".0":value);
        }
        internal static T Read<T>(byte[] data) {
            using(var input=new MemoryStream(data))return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(input);
        }
        static byte[] Fetch(string address,int limit,Stream output,Action<int> progress,CancellationToken cancel) {
            if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var uri=new Uri(address);
            for(int hop=0;hop<5;hop++) {
                cancel.ThrowIfCancellationRequested();
                if(uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo!="" ||
                   !(uri.Host=="api.github.com" || uri.Host=="github.com" || uri.Host=="release-assets.githubusercontent.com" || uri.Host=="objects.githubusercontent.com"))
                    throw new InvalidDataException("Unexpected download location.");
                var req=(HttpWebRequest)WebRequest.Create(uri);
                req.AllowAutoRedirect=false;
                req.UserAgent="POE2FilterAudioImage/"+Current;
                req.Timeout=20000;req.ReadWriteTimeout=30000;
                using(cancel.Register(req.Abort))
                using(var response=(HttpWebResponse)req.GetResponse()) {
                    if((int)response.StatusCode>=300 && (int)response.StatusCode<400) {
                        uri=new Uri(uri,response.Headers["Location"]);continue;
                    }
                    if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>limit)throw new InvalidDataException("Invalid response.");
                    using(var input=response.GetResponseStream())
                    using(var memory=new MemoryStream()){
                        byte[] buffer=new byte[65536];int n,count=0,last=-1;
                        while((n=input.Read(buffer,0,buffer.Length))>0){
                            cancel.ThrowIfCancellationRequested();
                            count+=n;
                            if(count>limit)throw new InvalidDataException("Download exceeds limit.");
                            (output??memory).Write(buffer,0,n);
                            int percent=(int)Math.Min(100,count*100L/(response.ContentLength>0?response.ContentLength:limit));
                            if(progress!=null && last!=percent){last=percent;progress(percent);}
                        }
                        return memory.ToArray();
                    }
                }
            }
            throw new InvalidDataException("Too many redirects.");
        }
        internal static ReleaseInfo Latest(CancellationToken token) {
            var r=Read<ReleaseInfo>(Fetch("https://api.github.com/repos/"+Repository+"/releases/latest",1048576,null,null,token));
            if(r==null || r.draft || r.prerelease || r.tag_name==null || !r.tag_name.StartsWith("v"))throw new InvalidDataException("Invalid release.");
            return Parse(r.tag_name.Substring(1))>Parse(Current)?r:null;
        }
        internal static UpdateManifest Authenticate(byte[] json,byte[] signature,string current) {
            if(json.Length>16384 || signature.Length!=384)throw new InvalidDataException("Invalid signature.");
            using(var stream=typeof(Updates).Assembly.GetManifestResourceStream("update-public.cer"))
            using(var data=new MemoryStream()){
                stream.CopyTo(data);
                using(var cert=new X509Certificate2(data.ToArray()))
                using(var rsa=cert.GetRSAPublicKey())
                    if(!rsa.VerifyData(json,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
                        throw new InvalidDataException(L.Text("Invalid update signature.","Assinatura da atualização inválida."));
            }
            var m=Read<UpdateManifest>(json);
            if(m==null || Parse(m.version)<=Parse(current) || m.file!="POE2FilterAudioImage-v"+m.version+"-Windows.zip" ||
                m.size<=0 || m.size>MaxZip || m.sha256==null || !Regex.IsMatch(m.sha256,@"\A[A-F0-9]{64}\z"))
                throw new InvalidDataException("Invalid update manifest.");
            return m;
        }
        internal static string Hash(Stream stream) {
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
        }
        const int CommentSize=4096;
        static string HashExactly(Stream source,long remaining,Stream dest) {
            using(var sha=SHA256.Create()){
                var buffer=new byte[65536];
                while(remaining>0){
                    int n=source.Read(buffer,0,(int)Math.Min(buffer.Length,remaining));
                    if(n==0) throw new InvalidDataException("Truncated update.");
                    sha.TransformBlock(buffer,0,n,buffer,0);
                    if(dest!=null) dest.Write(buffer,0,n);
                    remaining-=n;
                }
                sha.TransformFinalBlock(buffer,0,0);
                return BitConverter.ToString(sha.Hash).Replace("-","");
            }
        }
        static UpdateManifest ReadEnvelope(Stream input,string current) {
            if(input.Length<CommentSize+22 || input.Length>MaxZip)throw new InvalidDataException("Invalid package size.");
            input.Position=input.Length-CommentSize-2;
            var reader=new BinaryReader(input);
            if(reader.ReadUInt16()!=CommentSize)throw new InvalidDataException("Missing signed ZIP comment.");
            var comment=System.Text.Encoding.ASCII.GetString(reader.ReadBytes(CommentSize));
            var parts=comment.TrimEnd(' ').Split('.');
            if(parts.Length!=3 || parts[0]!="POE2-v1")throw new InvalidDataException("Unknown update format.");
            UpdateManifest m;
            try {
                var json=Convert.FromBase64String(parts[1]);
                var sig=Convert.FromBase64String(parts[2]);
                if(Convert.ToBase64String(json)!=parts[1] || Convert.ToBase64String(sig)!=parts[2])
                    throw new InvalidDataException("Invalid encoding.");
                m=Authenticate(json,sig,current);
            } catch(FormatException e){throw new InvalidDataException("Invalid update encoding.",e);}
            input.Position=0;
            if(m.entries==null || m.entries.Length!=Files.Length || input.Length!=m.size ||
               HashExactly(input,input.Length-CommentSize,null)!=m.sha256)
                throw new InvalidDataException("Invalid ZIP digest or manifest.");
            return m;
        }
        internal static void Verify(string folder,string current,string extract,string tag=null) {
            using(var input=File.OpenRead(Path.Combine(folder,"update.zip"))){
                var m=ReadEnvelope(input,current);
                if(tag!=null && "v"+m.version!=tag)throw new InvalidDataException("Unexpected version.");
                input.Position=0;
                using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
                    var expected=new HashSet<string>(Files);
                    long left=512L*1024*1024;
                    foreach(var entry in zip.Entries){
                        if(entry.FullName=="Images/" && entry.Length==0)continue;
                        if(!expected.Remove(entry.FullName) || entry.Length<1 || (left-=entry.Length)<0)
                            throw new InvalidDataException("Invalid ZIP entry.");
                        var signed=m.entries.FirstOrDefault(x=>x!=null && x.name==entry.FullName);
                        if(signed==null)throw new InvalidDataException("Unsigned file.");
                        string path=extract==null?null:Path.Combine(extract,entry.FullName);
                        using(var source=entry.Open())
                        using(var dest=path==null?null:new FileStream(path,FileMode.CreateNew,FileAccess.Write)){
                            if(HashExactly(source,entry.Length,dest)!=signed.sha256 || source.ReadByte()!=-1)
                                throw new InvalidDataException("File digest mismatch.");
                        }
                        if(path!=null) {
                            if(path.EndsWith(".exe") && entry.FullName!= "ffmpeg.exe" && FileVersionInfo.GetVersionInfo(path).ProductVersion!=m.version)
                                throw new InvalidDataException("Version mismatch.");
                        }
                    }
                    if(expected.Count!=0)throw new InvalidDataException("Incomplete package.");
                }
            }
        }
        internal static void Download(string folder,string tag,Action<int> progress,CancellationToken token) {
            string url="https://github.com/"+Repository+"/releases/download/"+tag+"/";
            if(!tag.StartsWith("v"))throw new InvalidDataException("Invalid tag.");
            Parse(tag.Substring(1));
            using(var output=new FileStream(Path.Combine(folder,"update.zip"),FileMode.CreateNew,FileAccess.Write))
                Fetch(url+"POE2FilterAudioImage-"+tag+"-Windows.zip",MaxZip,output,progress,token);
            token.ThrowIfCancellationRequested();
            Verify(folder,Current,null,tag);
        }
    }
}
