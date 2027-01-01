using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace POE2FilterAudioImage {
    internal static class DiscordReturn {
        const string Scheme="poe2filteraudioimage";
        const string Prefix="POE2FilterAudioImage.Discord.";
        internal static void Register(){
            string exe=System.Windows.Forms.Application.ExecutablePath;
            using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Classes\"+Scheme)){
                key.SetValue("","URL:POE2FilterAudioImage Discord");
                key.SetValue("URL Protocol","");
                using(var cmd=key.CreateSubKey(@"shell\open\command"))
                    cmd.SetValue("","\""+exe+"\" --discord-return \"%1\"");
            }
        }

        // This path runs before single-instance activation. No second editor opens.
        internal static int Forward(string uri){
            var parts=Regex.Match(uri,@"\Apoe2filteraudioimage://discord/([a-f0-9]{32})/([a-f0-9]{32}|denied)\z");
            if(!parts.Success)return 1;
            try {
                using(var pipe=new NamedPipeClientStream(".",Prefix+parts.Groups[1].Value,PipeDirection.Out,
                    PipeOptions.None,TokenImpersonationLevel.Identification)){
                    pipe.Connect(1200);
                    var bytes=Encoding.ASCII.GetBytes(parts.Groups[2].Value.PadRight(32));
                    pipe.Write(bytes,0,bytes.Length);
                }
                return 0;
            }catch(TimeoutException){return 1;}
             catch(IOException){return 1;}
             catch(UnauthorizedAccessException){return 1;}
        }

        internal static async Task<string> Wait(string url,CancellationToken cancel){
            var match=Regex.Match(url,@"[?&]state=([a-f0-9]{32})(?:&|\z)");
            if(!match.Success)throw new InvalidDataException();
            cancel.ThrowIfCancellationRequested();
            using(var pipe=new NamedPipeServerStream(Prefix+match.Groups[1].Value,PipeDirection.In,1,
                PipeTransmissionMode.Byte,PipeOptions.Asynchronous))
            using(cancel.Register(pipe.Dispose)){
                try {
                    await Task.Factory.FromAsync(pipe.BeginWaitForConnection,pipe.EndWaitForConnection,null).ConfigureAwait(false);
                    var bytes=new byte[32];
                    for(int offset=0;offset<bytes.Length;){
                        int n=await pipe.ReadAsync(bytes,offset,bytes.Length-offset,cancel).ConfigureAwait(false);
                        if(n==0)throw new EndOfStreamException();
                        offset+=n;
                    }
                    cancel.ThrowIfCancellationRequested();
                    string code=Encoding.ASCII.GetString(bytes).TrimEnd();
                    if(code=="denied")return null;
                    if(!Regex.IsMatch(code,@"\A[a-f0-9]{32}\z"))throw new InvalidDataException();
                    return code;
                }catch{cancel.ThrowIfCancellationRequested();throw;}
            }
        }
    }
}
