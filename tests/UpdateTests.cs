using System;
using System.IO;
using System.Linq;
using System.Threading;
using POE2FilterAudioImage;

static class UpdateTests {
    static void ExpectFailure(Action action) {
        try {action();}
        catch(InvalidDataException){return;}
        catch(IOException){return;}
        throw new Exception("Invalid update accepted");
    }
    static void WriteSet(string dir,string content) {
        Directory.CreateDirectory(dir);
        foreach(var name in Updates.Files) File.WriteAllText(Path.Combine(dir,name),content);
    }
    static void ExpectSet(string dir,string content) {
        foreach(var name in Updates.Files)
            if(File.ReadAllText(Path.Combine(dir,name))!=content)throw new Exception("Invalid update state: "+name);
    }
    internal static void Run(string temp) {
        if(Updates.Parse("0.7")!=Updates.Parse("0.7.0") || Updates.Parse("0.10")<=Updates.Parse("0.9.9"))
            throw new Exception("Version comparison");
        ExpectFailure(()=>Updates.Parse("0.8-beta"));
        ExpectFailure(()=>Updates.Authenticate(new byte[]{1,2},new byte[384],"0.1"));
        var cancel=new CancellationToken(true);
        try {Updates.Latest(cancel);throw new Exception("Ignored cancellation");}catch(OperationCanceledException){}
        string root=Path.Combine(temp,"app");
        WriteSet(root,"original");
        var media=Directory.CreateDirectory(Path.Combine(root,"Images")).FullName;
        File.WriteAllText(Path.Combine(media,"user.png"),"keep");
        for(int i=0;i<3;i++){
            string folder=Path.Combine(root,"stage"+i);
            WriteSet(Path.Combine(folder,"new"),"updated");
            if(i==0)using(File.Open(Path.Combine(root,Updates.Files[3]),FileMode.Open,FileAccess.Read,FileShare.None))
                ExpectFailure(()=>UpdateInstaller.Replace(root,folder,delegate{}));
            if(i==1)ExpectFailure(()=>UpdateInstaller.Replace(root,folder,delegate {throw new IOException("Startup failed");}));
            if(i==2)UpdateInstaller.Replace(root,folder,delegate{});
            ExpectSet(root,i==2?"updated":"original");
        }
        if(File.ReadAllText(Path.Combine(media,"user.png"))!="keep")throw new Exception("Lost media");
        Console.WriteLine("OK: version order, invalid signature, cancellation, locked file, rollback, media preservation");
        var release=Environment.GetEnvironmentVariable("POE_SIGNED_TEST");
        if(string.IsNullOrEmpty(release))return;
        var stage=Directory.CreateDirectory(Path.Combine(temp,"package")).FullName;
        var fresh=Directory.CreateDirectory(Path.Combine(stage,"extract")).FullName;
        foreach(string name in new[]{"update.json","update.sig"})File.Copy(Path.Combine(release,name),Path.Combine(stage,name));
        string archive=Path.Combine(stage,"update.zip");
        File.Copy(Directory.GetFiles(release,"*.zip").Single(),archive);
        Updates.Verify(stage,"0.0",fresh);
        ExpectFailure(()=>Updates.Verify(stage,Updates.Current,null));
        using(var file=File.OpenWrite(archive))file.WriteByte(0);
        ExpectFailure(()=>Updates.Verify(stage,"0.0",null));
        var sig=File.ReadAllBytes(Path.Combine(stage,"update.sig"));sig[0]^=1;
        ExpectFailure(()=>Updates.Authenticate(File.ReadAllBytes(Path.Combine(stage,"update.json")),sig,"0.0"));
        Console.WriteLine("OK: signed release, tampered ZIP, modified signature, downgrade prevention");
    }
}
