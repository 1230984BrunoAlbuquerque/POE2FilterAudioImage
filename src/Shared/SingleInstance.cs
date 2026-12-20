using System;
using System.Security.Principal;
using System.Threading;


namespace POE2FilterAudioImage {
    internal static class SingleInstance {
        internal static string Name { get {
            string user;
            using(var id=WindowsIdentity.GetCurrent()) user=id.User.Value;
            return @"Global\POE2FilterAudioImage."+user;
        } }
        internal static Mutex Acquire(string suffix="") {
            bool created;
            var gate=new Mutex(false,Name+suffix,out created);
            if(created) return gate;
            gate.Dispose();
            return null;
        }
    }
}
