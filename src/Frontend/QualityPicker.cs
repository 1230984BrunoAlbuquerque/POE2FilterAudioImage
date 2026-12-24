using System.Windows.Controls;

namespace POE2FilterAudioImage {
    internal static class QualityPicker {
        internal static ComboBox Create(bool global,int? value) {
            var box=new ComboBox {Name=global?"GlobalQuality":"AlertQuality"};
            if(!global) box.Items.Add(L.Text("Use Global Settings","Usar configuração global"));
            box.Items.Add(L.Text("Full Quality","Qualidade máxima"));
            box.Items.Add(L.Text("Adaptive","Adaptativa"));
            box.Items.Add(L.Text("Quality","Qualidade"));
            box.Items.Add(L.Text("Balanced","Equilibrada"));
            box.Items.Add(L.Text("Performance","Desempenho"));
            box.SelectedIndex=global?(value??0):Index(value);
            box.ToolTip=L.Text("Local preference only. Adaptive adjusts to overlay timing. Display size stays unchanged.",
                "Preferência local. O modo adaptativo responde ao tempo dos quadros do overlay. O tamanho na tela não muda.");
            return box;
        }
        internal static int Index(int? value) {return (value??-1)+1;}
        internal static int? Override(ComboBox box) {return box.SelectedIndex<=0?(int?)null:box.SelectedIndex-1;}
    }
}
