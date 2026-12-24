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
    public sealed class UpdateManifest {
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
                            int percent=(int)(count*100L/limit);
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
        static byte[] ReadMetadata(string path,int limit) {
            using(var input=File.OpenRead(path)) {
                if(input.Length<1 || input.Length>limit) throw new InvalidDataException("Invalid update metadata size.");
                using(var reader=new BinaryReader(input)) return reader.ReadBytes((int)input.Length);
            }
        }
        internal static void Verify(string folder,string current,string extract) {
            var m=Authenticate(ReadMetadata(Path.Combine(folder,"update.json"),16384),ReadMetadata(Path.Combine(folder,"update.sig"),384),current);
            using(var input=File.OpenRead(Path.Combine(folder,"update.zip"))){
                if(input.Length!=m.size || Hash(input)!=m.sha256)throw new InvalidDataException("SHA-256 mismatch.");
                input.Position=0;
                using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
                    var expected=new HashSet<string>(Files);
                    long left=512L*1024*1024;
                    foreach(var entry in zip.Entries){
                        if(entry.FullName=="Images/" && entry.Length==0)continue;
                        if(!expected.Remove(entry.FullName) || entry.Length<1 || (left-=entry.Length)<0)
                            throw new InvalidDataException("Invalid ZIP entry.");
                        if(extract!=null) {
                            string path=Path.Combine(extract,entry.FullName);
                            using(var source=entry.Open())
                            using(var dest=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){
                                byte[] buf=new byte[65536];int n;
                                while((n=source.Read(buf,0,buf.Length))>0){
                                    if(dest.Position+n>entry.Length)throw new InvalidDataException();
                                    dest.Write(buf,0,n);
                                }
                                if(dest.Length!=entry.Length)throw new InvalidDataException();
                            }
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
            byte[] json=Fetch(url+"update.json",16384,null,null,token);
            byte[] sig=Fetch(url+"update.sig",1024,null,null,token);
            var m=Authenticate(json,sig,Current);
            if("v"+m.version!=tag)throw new InvalidDataException("Unexpected version.");
            File.WriteAllBytes(Path.Combine(folder,"update.json"),json);
            File.WriteAllBytes(Path.Combine(folder,"update.sig"),sig);
            using(var output=new FileStream(Path.Combine(folder,"update.zip"),FileMode.CreateNew,FileAccess.Write))
                Fetch(url+m.file,(int)m.size,output,progress,token);
            Verify(folder,Current,null);
        }
    }
}
