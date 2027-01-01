using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using POE2FilterAudioImage;

static class SyncTests {
    static void Check(bool ok){if(!ok)throw new Exception("Profile sync check failed");}
    static SharedRow Row(string sound,int opacity,string media="alert.png"){
        string sha=Wire.Hash(new byte[]{1,2});
        return new SharedRow{alert=new Alert{Sound=sound,Opacity=opacity,Media=media,Size=250,Duration=3000,Sensitivity=90},
            parts=new[]{sha},hash=sha,size=2};
    }
    internal static void Run(string root){
        string state=Guid.NewGuid().ToString("N"),proof=Guid.NewGuid().ToString("N");
        string url="https://discord.com/oauth2/authorize?state="+state;
        string uri="poe2filteraudioimage://discord/"+state+"/";
        using(var cancel=new System.Threading.CancellationTokenSource(5000)){
            var pending=DiscordReturn.Wait(url,cancel.Token);
            Check(DiscordReturn.Forward(uri+"malformed")==1);
            Check(DiscordReturn.Forward(uri+proof)==0 && pending.GetAwaiter().GetResult()==proof);
            var denied=DiscordReturn.Wait(url,cancel.Token);
            Check(DiscordReturn.Forward(uri+"denied")==0 && denied.GetAwaiter().GetResult()==null);
            var expired=DiscordReturn.Wait(url,cancel.Token);
            cancel.Cancel();
            try {expired.GetAwaiter().GetResult();throw new Exception("Pending login");}
            catch(OperationCanceledException){}
        }
        Console.WriteLine("OK: Discord return, invalid link, denial and cancellation");
        var b=new[]{Row("a.wav",100),Row("b.mp3",100),Row("removed.wav",100)};
        var l=new[]{Row("a.wav",60),Row("b.mp3",100),Row("removed.wav",50)};
        var r=new[]{Row("a.wav",100,"new.gif"),Row("b.mp3",80),Row("added.mp3",90)};
        ProfileSync.Validate(r);
        var changes=ProfileSync.Compare(b,l,r);
        Check(changes.Count(c=>c.Conflict)==2);
        Check(changes.Single(c=>c.Sound=="removed.wav").Deleted);
        Check(changes.Single(c=>c.Sound=="a.wav").Conflict);
        Check(!changes.Single(c=>c.Sound=="b.mp3").Keep);
        Check(!ProfileSync.Compare(r,l,r).Any(c=>c.Conflict));
        var sync=new ProfileSync(root,root);
        var original=new LocalSettings{Alerts=l.Select(x=>x.alert).ToList(),Paths=l.ToDictionary(x=>x.alert.Sound,x=>"path")};
        original.Save(sync.Archive(null));
        original.Shared=new SharedState{id=Guid.NewGuid().ToString("N"),rows=r,rev=1};
        original.Save(sync.Archive(original.Shared.id));
        Check(LocalSettings.Load(sync.Archive(null)).Shared==null);
        Check(LocalSettings.Load(sync.Archive(original.Shared.id)).Shared.rows.Length==3);
        foreach(var bad in new[]{Row("../x.wav",100),Row("a.wav",101),Row("a.wav",20,"x.exe")}){
            try{ProfileSync.Validate(new[]{bad});throw new Exception("Invalid profile");}catch(InvalidDataException){}
        }
        string path=Path.Combine(root,"overlay.png");
        File.WriteAllBytes(path,Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        var incoming=new SharedState{id=Guid.NewGuid().ToString("N"),rows=new[]{
            ProfileSync.Describe(path,Row("a.wav",100,"overlay.png").alert),
            ProfileSync.Describe(path,Row("b.mp3",80,"overlay.png").alert),
            ProfileSync.Describe(path,Row("added.mp3",90,"overlay.png").alert)}};
        var selected=ProfileSync.Compare(b,l,incoming.rows);
        foreach(var c in selected)c.Keep=c.Conflict;
        var merged=sync.Merge(new LocalSettings(),incoming,selected,null);
        Check(merged.Alerts.Count==4 && merged.Alerts.Single(a=>a.Sound=="a.wav").Opacity==60);
        Check(merged.Alerts.Single(a=>a.Sound=="a.wav").Media=="alert.png");
        Check(merged.Alerts.Single(a=>a.Sound=="b.mp3").Opacity==80);
        foreach(var c in selected)c.Keep=false;
        var overwritten=sync.Merge(new LocalSettings(),incoming,selected,null);
        Check(overwritten.Alerts.Count==3 && overwritten.Alerts.Single(a=>a.Sound=="a.wav").Opacity==100);
        string fake=Path.Combine(root,"fake.png");
        File.WriteAllBytes(fake,new byte[100]);
        var invalid=ProfileSync.Describe(fake,Row("bad.wav",50,"fake.png").alert);
        try {ProfileSync.Validate(new[]{invalid}); ProfileSync.VerifyHeader(fake,"fake.png");throw new Exception("Invalid header");}
        catch(InvalidDataException){}
        Console.WriteLine("OK: independent local profile, conflict, private edit, deletion, invalid media and paths");
    }
    internal static void Client(){
        var url=new Uri(Environment.GetEnvironmentVariable("POE_SYNC_LOOPBACK"));
        Check(url.Host=="127.0.0.1" && url.Scheme=="http");
        var root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))).FullName;
        try{
            var dest=Directory.CreateDirectory(Path.Combine(root,"other")).FullName;
            var sync=new ProfileSync(root,root);
            typeof(CloudApi).GetField("url",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(sync.Api,url.GetLeftPart(UriPartial.Authority));
            sync.Api.SaveToken(new string('d',64));
            var profile=sync.Api.Call("profiles",new CloudRequest{name="Windows"});
            Check(sync.Api.Call("profiles").profiles.Any(x=>x.id==profile.id));
            var state=sync.Fetch(profile);
            var file=Path.Combine(root,"alert.png");
            File.WriteAllBytes(file,Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
            var local=new LocalSettings{Alerts=new List<Alert>{Row("drop.mp3",70).alert,Row("private.wav",55).alert}};
            var diff=ProfileSync.Compare(state.rows,sync.Local(local),state.rows);
            diff[0].Publish=true;
            sync.Publish(state,diff);
            var received=sync.Fetch(profile);
            Check(received.rows.Length==1&&received.rows[0].alert.Opacity==70);
            var other=new ProfileSync(root,dest);
            typeof(CloudApi).GetField("url",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(other.Api,url.GetLeftPart(UriPartial.Authority));
            var result=other.Merge(new LocalSettings(),received,ProfileSync.Compare(state.rows,state.rows,received.rows),null);
            Check(File.ReadAllBytes(Path.Combine(dest,result.Alerts[0].Media)).SequenceEqual(File.ReadAllBytes(file)));
            Console.WriteLine("Windows sync OK");
        }finally{Directory.Delete(root,true);}
    }
}
