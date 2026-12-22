using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace POE2FilterAudioImage {
    internal sealed partial class MotionEditor {
        readonly string folder=Path.Combine(LocalSettings.DefaultFolder,"Animations");
        readonly ComboBox library=new ComboBox();
        readonly TextBox presetName=new TextBox {MaxLength=80,Height=30};
        void BuildLibrary(){
            Section(T("Quick presets","Presets rápidos"));
            var phase=new ComboBox {ItemsSource=new[]{T("Entry","Entrada"),T("Hold","Permanência"),T("Exit","Saída")}};
            var effect=new ComboBox();var direction=new ComboBox();
            effect.SelectionChanged+=delegate {
                direction.Visibility=phase.SelectedIndex!=1 && (effect.SelectedIndex==1 || effect.SelectedIndex==2)?Visibility.Visible:Visibility.Collapsed;
                direction.ItemsSource=effect.SelectedIndex==1?
                    new[]{T("Left","Esquerda"),T("Top","Topo"),T("Right","Direita"),T("Bottom","Base")}:
                    new[]{T("Top left","Superior esquerdo"),T("Top right","Superior direito"),T("Bottom left","Inferior esquerdo"),T("Bottom right","Inferior direito")};
                direction.SelectedIndex=0;
            };
            phase.SelectionChanged+=delegate {
                effect.ItemsSource=phase.SelectedIndex==1?
                    new[]{T("Float","Flutuar"),T("Pulse","Pulsar"),T("Shake","Tremer"),T("Bounce","Quicar"),T("Rotate","Girar")}:
                    new[]{"Pop",T("Slide","Deslizar"),T("Corner","Canto"),T("Spin","Girar"),"Zoom","Fade"};
                effect.SelectedIndex=0;
            };
            phase.SelectedIndex=0;
            options.Children.Add(Strip(phase,effect));options.Children.Add(direction);
            options.Children.Add(Btn(T("Apply effect","Aplicar efeito"),()=>{
                var next=motion.Copy();
                MotionPreset.Apply(next,phase.SelectedIndex,effect.SelectedIndex,direction.SelectedIndex);
                Mark();motion=next;Refresh();
                Seek(phase.SelectedIndex==0?0:phase.SelectedIndex==1?motion.Entry:motion.Length-motion.Exit);
                Play();
            }));
            Section(T("My animations","Minhas animações"));

            library.SelectionChanged+=delegate {
                var item=library.SelectedItem as ComboBoxItem;
                if(item!=null)presetName.Text=item.Content.ToString();
            };

            options.Children.Add(library);
            options.Children.Add(Strip(Label(T("Name","Nome")),presetName));
            presetName.ToolTip=T("Preset name","Nome do preset");
            options.Children.Add(Strip(Btn(T("Save as","Salvar como"),()=>Store(motion,presetName.Text,null)),
                Btn(T("Apply","Aplicar"),()=>{
                    var preset=MotionPreset.Load(SelectedFile());
                    Mark();motion=preset.Animation;motion.Cycle=mediaCycle;ms=0;Refresh();
                })));
            options.Children.Add(Strip(Btn(T("Rename","Renomear"),()=>{
                string path=SelectedFile();Store(MotionPreset.Load(path).Animation,presetName.Text,path);
            }),Btn(T("Duplicate","Duplicar"),()=>{
                var p=MotionPreset.Load(SelectedFile());Store(p.Animation,p.Name.Substring(0,Math.Min(76,p.Name.Length))+" (2)",null);
            }),Btn(T("Delete","Excluir"),()=>{
                string path=SelectedFile();
                if(MessageBox.Show(this,T("Delete preset?","Excluir preset?"),Title,MessageBoxButton.YesNo)==MessageBoxResult.Yes){
                    File.Delete(path);Reload(null);
                }
            })));
            const string filter="POE2 Animation|*.poeanim";
            options.Children.Add(Strip(Btn(T("Import","Importar"),()=>{
                var dlg=new OpenFileDialog {Filter=filter};
                if(dlg.ShowDialog(this)!=true)return;
                var p=MotionPreset.Load(dlg.FileName);Store(p.Animation,p.Name,null);
            }),Btn(T("Export","Exportar"),()=>{
                var p=MotionPreset.Load(SelectedFile());
                var dlg=new SaveFileDialog {Filter=filter,DefaultExt=".poeanim"};
                if(dlg.ShowDialog(this)==true)p.Save(dlg.FileName);
            })));
            Safe(()=>Reload(null));
        }
        string SelectedFile(){
            var item=library.SelectedItem as ComboBoxItem;
            if(item==null)throw new InvalidOperationException(T("Select a preset.","Selecione um preset."));
            return (string)item.Tag;
        }
        void Store(Motion data,string name,string path){
            name=name.Trim();
            if(name.Length==0 || name.Length>80)throw new InvalidDataException(T("Enter a name (1–80 characters).","Digite um nome (1–80 caracteres)."));
            Directory.CreateDirectory(folder);
            path=path??Path.Combine(folder,Guid.NewGuid().ToString("N")+".poeanim");
            new MotionPreset {Animation=data,Name=name}.Save(path);Reload(path);
        }
        void Reload(string selected){
            library.Items.Clear();presetName.Clear();
            if(!Directory.Exists(folder))return;
            foreach(string path in Directory.GetFiles(folder,"*.poeanim").OrderBy(p=>p)){
                try {
                    var item=new ComboBoxItem {Content=MotionPreset.Load(path).Name,Tag=path};
                    library.Items.Add(item);if(selected==path)library.SelectedItem=item;
                }catch(Exception e){notice.Text=e.Message;}
            }
        }
    }
}
