using System;
using System.Threading;
using System.Windows;

namespace POE2FilterAudioImage {
    internal static class DesktopStartup {
        internal static int Run(Func<Window> createWindow) {
            var args=Environment.GetCommandLineArgs();
            if(args.Length>=2 && args[1]=="--discord-return")
                return args.Length==3?DiscordReturn.Forward(args[2]):1;
            bool applying=args.Length>=2 && args[1]=="--apply-update";
            try {
                if(applying){
                    UpdateInstaller.Apply(new[]{args[1],args.Length>2?args[2]:"",args.Length>3?args[3]:""});
                    return 0;
                }
                // Create the signal before arbitration so a rapid second launch can
                // request activation even before the first window has loaded.
                using(var activate=new EventWaitHandle(false,EventResetMode.AutoReset,SingleInstance.Name+".Activate"))
                using(var gate=SingleInstance.Acquire()) {
                    if(gate==null) {
                        activate.Set();
                        return 0;
                    }
                    var app=new Application();
                    var main=createWindow();
                    app.MainWindow=main;
                    NotificationArea.Attach(main);
                    Guid id;
                    if(args.Length==3 && args[1]=="--updated" && Guid.TryParseExact(args[2],"N",out id)){
                        string key=id.ToString("N");
                        main.ContentRendered+=delegate {
                            EventWaitHandle ready;
                            if(EventWaitHandle.TryOpenExisting(SingleInstance.Name+".ready."+key,out ready))
                                using(ready) ready.Set();
                        };
                        UpdateInstaller.CleanupAfterRestart(key);
                    }
                    var listener=ThreadPool.RegisterWaitForSingleObject(activate,delegate {
                        app.Dispatcher.BeginInvoke(new Action(delegate {
                            var current=app.MainWindow;
                            if(current==null) return;
                            if(!current.IsVisible) current.Show();
                            if(current.WindowState==WindowState.Minimized) current.WindowState=WindowState.Normal;
                            current.Activate();
                        }));
                    },null,Timeout.Infinite,false);
                    try {return app.Run(main);}
                    finally {listener.Unregister(null);}
                }
            } catch(Exception error) {
                MessageBox.Show(error.Message,"POE2FilterAudioImage");
                return 1;
            }
        }
    }
}
