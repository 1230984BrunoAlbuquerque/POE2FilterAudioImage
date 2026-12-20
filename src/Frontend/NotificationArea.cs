using System;
using System.Windows;
using Forms = System.Windows.Forms;

namespace POE2FilterAudioImage {
    internal static class NotificationArea {
        internal static void Attach(Window window) {
            var previous=WindowState.Normal;
            var image=System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
            var menu=new Forms.ContextMenuStrip();
            var tray=new Forms.NotifyIcon {Icon=image,Text=window.Title,ContextMenuStrip=menu};
            var open=menu.Items.Add("Open");
            var exit=menu.Items.Add("Exit");

            Action restore=delegate {
                if(!tray.Visible) return;
                window.WindowState=previous;
                window.Show();
                window.Activate();
            };
            open.Click+=delegate {restore();};
            tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left) restore();};
            exit.Click+=delegate {
                // Keep the draft and save confirmation dialogs visible.
                restore();
                window.Close();
            };
            window.StateChanged+=delegate {
                if(window.WindowState==WindowState.Minimized) {
                    open.Text=L.Text("Open","Abrir");
                    exit.Text=L.Text("Exit","Sair");
                    tray.Visible=true;
                    window.Hide();
                } else {
                    previous=window.WindowState;
                    tray.Visible=false;
                }
            };
            window.Closed+=delegate {
                tray.Dispose();
                menu.Dispose();
                if(image!=null) image.Dispose();
            };
        }
    }
}
