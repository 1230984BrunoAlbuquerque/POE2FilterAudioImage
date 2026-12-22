using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace POE2FilterAudioImage {
    internal static class WindowsStartup {
        internal static string Label {get {return L.Text("Start with Windows","Iniciar com o Windows");}}

        internal static void SetShortcut(string folder,string executable,bool enabled) {
            if(string.IsNullOrEmpty(folder)) throw new DirectoryNotFoundException(Label);
            var path=Path.Combine(folder,"POE2FilterAudioImage.lnk");
            if(!enabled) {File.Delete(path);return;}
            Directory.CreateDirectory(folder);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            try {
                dynamic link=shell.CreateShortcut(path);
                try {
                    link.TargetPath=executable;
                    link.Arguments="";
                    link.WorkingDirectory=Path.GetDirectoryName(executable);
                    link.IconLocation=executable+",0";
                    link.Save();
                } finally {Marshal.FinalReleaseComObject(link);}
            } finally {Marshal.FinalReleaseComObject(shell);}
            if(!File.Exists(path)) throw new IOException(Label);
        }

        internal static CheckBox Create(bool legacy) {
            var box=new CheckBox {Name="StartWithWindows"};
            if(legacy) {
                box.Content=Label;
                box.Margin=new Thickness(0,8,0,6);
            }
            box.ToolTip=L.Text("Start this editor when you sign in to Windows.","Abrir esta interface ao entrar no Windows.");
            string folder=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            string link=Path.Combine(folder,"POE2FilterAudioImage.lnk");
            box.IsChecked=folder.Length>0 && File.Exists(link);
            box.Click+=delegate {
                try {
                    SetShortcut(folder,System.Windows.Forms.Application.ExecutablePath,box.IsChecked==true);
                } catch(Exception error) {
                    box.IsChecked=File.Exists(link);
                    MessageBox.Show(Window.GetWindow(box),error.Message,Label,MessageBoxButton.OK,MessageBoxImage.Warning);
                }
            };
            return box;
        }
    }
}
