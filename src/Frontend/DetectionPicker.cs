using System;
using System.Windows;
using System.Windows.Controls;

namespace POE2FilterAudioImage {
    internal static class DetectionPicker {
        internal static ComboBox Create(GameMonitor monitor,Action<bool> save) {
            var picker=new ComboBox { ItemsSource=new[]{
                L.Text("Audio · Less reliable · No admin","Áudio · Menos confiável · Sem admin"),
                L.Text("ETW · More reliable · May need admin","ETW · Mais confiável · Pode pedir admin")
            },SelectedIndex=monitor.UseEtw?1:0,ToolTip=L.Text(
                "ETW matches file opens by PoE 2. Audio compares the game sound and can miss quiet drops.",
                "ETW identifica arquivos abertos pelo PoE 2. O áudio compara o som do jogo e pode perder drops baixos.")};
            picker.SelectionChanged+=delegate {
                bool enabled=picker.SelectedIndex==1;
                if(enabled==monitor.UseEtw) return;
                monitor.SelectMethod(enabled);
                save(enabled);
            };
            return picker;
        }

        internal static void Notify(Window owner,string reason) {
            MessageBox.Show(owner,L.Text("Switched to audio detection without administrator permissions. Select ETW again to retry.",
                "Detecção por áudio ativada sem permissões de administrador. Selecione ETW novamente para tentar de novo.")+
                Environment.NewLine+reason,"POE2FilterAudioImage",MessageBoxButton.OK,MessageBoxImage.Information);
        }
    }
}
