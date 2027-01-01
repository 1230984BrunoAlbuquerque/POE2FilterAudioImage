using System;
using System.IO;
using System.Net;
using System.Text;
using System.Security.Cryptography;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace POE2FilterAudioImage {
    public sealed class SharedState {
        public string id,name;
        public int rev;
        public SharedRow[] rows=new SharedRow[0];
    }
    public sealed class SharedRow {
        public Alert alert;
        public string hash;
        public string[] parts;
        public int size;
    }
    public sealed class CloudRequest {
        public string name,role,code,uid,token,challenge,verifier,request;
        public int rev,hours,uses;
        public SharedRow[] rows;
        public string[] parts;
    }
    public sealed class CloudInfo {
        public string id,name,role,uid,token,url,code;
        public int rev,uses;
        public long expires,used;
        public bool owner;
        public CloudInfo[] profiles,members,invites;
    }
    internal static class Wire {
        internal static byte[] Encode(object obj) {
            using(var m=new MemoryStream()){
                new DataContractJsonSerializer(obj.GetType()).WriteObject(m,obj);
                return m.ToArray();
            }
        }
        internal static T Decode<T>(byte[] bytes) {
            using(var m=new MemoryStream(bytes))return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(m);
        }
        internal static string Hash(byte[] bytes) {
            using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }
        internal static void Atomic(string path,byte[] bytes) {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.WriteAllBytes(temp,bytes);
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
            } finally {File.Delete(temp);}
        }
    }
    internal sealed class CloudApi {
        internal const int Block=4194304;
        readonly string url,session;
        internal CancellationToken Token;
        internal bool Configured {get{return url!=null;}}
        internal bool Logged {get{return Configured && File.Exists(session);}}
        internal CloudApi(string root) {
            string endpoint=ProfileEndpoint.Url;
            if(Regex.IsMatch(endpoint,@"\Ahttps://[a-z0-9-]+\.[a-z0-9-]+\.workers\.dev\z"))url=endpoint;
            session=Path.Combine(root,"discord.session");
        }
        byte[] Entropy { get{return Encoding.UTF8.GetBytes(url);} }
        internal void SaveToken(string value){
            if(!Regex.IsMatch(value??"",@"\A[a-f0-9]{64}\z"))throw new InvalidDataException();
            Wire.Atomic(session,ProtectedData.Protect(Encoding.ASCII.GetBytes(value),Entropy,DataProtectionScope.CurrentUser));
        }
        internal void Forget(){File.Delete(session);}
        internal CloudInfo Call(string path,object data=null){return Wire.Decode<CloudInfo>(Request(path,data));}
        internal byte[] Request(string path,object data=null) {
            Token.ThrowIfCancellationRequested();
            if(!Configured)throw new InvalidOperationException(L.Text("Service not configured.","Serviço não configurado."));
            var req=(HttpWebRequest)WebRequest.Create(url+"/"+path);
            req.AllowAutoRedirect=false;
            req.Headers["X-Profile-Protocol"]="2";
            req.Timeout=req.ReadWriteTimeout=30000;
            req.UserAgent="POE2FilterAudioImage/"+ReleaseVersion.Number;
            bool login=path.StartsWith("auth/",StringComparison.Ordinal);
            if(!login){
                var bytes=ProtectedData.Unprotect(File.ReadAllBytes(session),Entropy,DataProtectionScope.CurrentUser);
                req.Headers["Authorization"]="Bearer "+Encoding.ASCII.GetString(bytes);
            }
            using(Token.Register(req.Abort))try {
                if(data!=null) {
                    bool raw=data is byte[];
                    var bytes=raw?(byte[])data:Wire.Encode(data);
                    req.Method=raw?"PUT":"POST";
                    req.ContentType=raw?"application/octet-stream":"application/json";
                    req.ContentLength=bytes.Length;
                    using(var output=req.GetRequestStream())output.Write(bytes,0,bytes.Length);
                }
                using(var response=(HttpWebResponse)req.GetResponse())
                using(var input=response.GetResponseStream())
                using(var result=new MemoryStream()){
                    if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException();
                    var buf=new byte[65536];int n;
                    while((n=input.Read(buf,0,buf.Length))>0){
                        Token.ThrowIfCancellationRequested();
                        if(result.Length+n>Block)throw new InvalidDataException();
                        result.Write(buf,0,n);
                    }
                    return result.ToArray();
                }
            }catch(WebException e){
                using(var res=e.Response as HttpWebResponse){
                    int code=res==null?0:(int)res.StatusCode;
                    if(code==401 && !login)Forget();
                    throw new IOException(code+" · "+(code==409?L.Text("Sync before publishing or retry an incomplete upload.","Sincronize antes de publicar ou tente novamente o envio incompleto."):
                        code==426?L.Text("Update the app to use shared profiles.","Atualize o aplicativo para usar perfis compartilhados."):
                        code==401?L.Text("Sign in again.","Entre novamente."):
                        code==403?L.Text("Invalid invite or access denied.","Convite inválido ou acesso negado."):
                        code==413||code==507?L.Text("Storage or size limit.","Limite de espaço ou tamanho."):
                        L.Text("Sync unavailable. Check your connection or retry later.","Sincronização indisponível. Confira a conexão ou tente mais tarde.")));
                }
            }
        }
    }
}
