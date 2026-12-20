using System;
using System.Security.Principal;
using System.Threading;


namespace POE2FilterAudioImage {
    internal static class SingleInstance {
        internal static Mutex Acquire(string suffix="") {
            bool created;
            string user;
            using(var id=WindowsIdentity.GetCurrent()) user=id.User.Value;
            var gate=new Mutex(false,@"Global\POE2FilterAudioImage."+user+suffix,out created);
            if(created) return gate;
            gate.Dispose();
            return null;
        }
        internal static int Run(Func<int> launch,Action<bool> busy) {
            using(var gate=Acquire()) {
                if(gate!=null) return launch();
                bool pt=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="pt";
                busy(pt);
                return 1;
            }
        }
    }
}
