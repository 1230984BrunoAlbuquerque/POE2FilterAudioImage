using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace POE2FilterAudioImage {
    internal sealed class SharedProfiles {
        readonly Window host;
        readonly ProfileSync sync;
        readonly Action save;
        readonly Action<LocalSettings> apply;
        readonly Action<string> notify;
        readonly CancellationTokenSource life=new CancellationTokenSource();
        readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMinutes(15)};
        CloudApi api {get{return sync.Api;}}
        Window dialog;
        StackPanel list;
        TextBlock message;
        CloudInfo catalog;
        bool busy;
        CancellationTokenSource waiting;
        string active,activeName,lastNotice;
        readonly HashSet<string> pendingSelection=new HashSet<string>();
        static string Role(string role){
            switch(role){
                case "owner":return T("Owner","Proprietário");
                case "editor":return T("Editor","Editor");
                default:return T("Subscriber","Assinante");
            }
        }
        static string T(string en,string pt){return L.Text(en,pt);}
        internal string Current {get{return activeName??"Local Profile";}}
        internal SharedProfiles(Window parent,string root,string images,SharedState state,Action flush,
            Action<LocalSettings> reload,Action<string> note,bool enable) {
            host=parent;save=flush;apply=reload;notify=note;
            sync=new ProfileSync(root,images);api.Token=life.Token;
            Active(state);
            if(!enable)return;
            timer.Tick+=delegate {Auto();};
            parent.Loaded+=delegate {timer.Start();Auto();};
            parent.Closed+=delegate {timer.Stop();life.Cancel();};
        }
        void Active(SharedState s){active=s==null?null:s.id;activeName=s==null?null:s.name;}
        LocalSettings Snapshot(){
            save();
            return LocalSettings.Load(sync.Root);
        }
        static string Stamp(LocalSettings s){return Wire.Hash(Wire.Encode(s.Alerts));}
        void Commit(LocalSettings previous,LocalSettings result,bool switching){
            life.Token.ThrowIfCancellationRequested();
            var latest=Snapshot();
            if(Stamp(previous)!=Stamp(latest)||latest.Filter!=previous.Filter)
                throw new IOException(T("Settings changed. Sync again.","Ajustes alterados. Sincronize novamente."));
            if(!switching){
                foreach(var a in result.Alerts){
                    var original=latest.Alerts.FirstOrDefault(x=>ProfileSync.Key(x)==ProfileSync.Key(a));
                    if(original!=null)a.QualityOverride=original.QualityOverride;
                }
            }
            if(switching)latest.Save(sync.Archive(active));
            else latest.Save(Path.Combine(sync.Root,"recovery"));
            latest.Shared=result.Shared;
            latest.Alerts=result.Alerts;latest.Paths=result.Paths;
            latest.SetQuality(latest.GlobalQuality);
            latest.Sound=latest.Category=latest.Media=null;
            latest.Save(sync.Root);
            Active(latest.Shared);
            apply(latest);
        }
        void Status(string text){
            if(life.IsCancellationRequested)return;
            if(dialog!=null)message.Text=text;
            else notify(text);
        }
        async void Run(Func<Task> work){
            if(busy||life.IsCancellationRequested)return;
            busy=true;
            if(dialog!=null){list.IsEnabled=false;Status(T("Working…","Aguarde…"));}
            try{await work();}
            catch(OperationCanceledException){}
            catch(Exception e){
                if(dialog!=null && waiting==null && api.Configured && !api.Logged){
                    list.Children.Clear();Btn(Line(),T("Sign in with Discord","Entrar com Discord"),Login);
                }
                Status(e.Message);
            }
            finally{busy=false;if(dialog!=null)list.IsEnabled=true;}
        }
        void Auto(){
            if(!api.Logged||active==null||dialog!=null||busy||!host.IsEnabled)return;
            Run(async ()=>{
                catalog=await Task.Run(()=>api.Call("profiles"));
                var profile=catalog.profiles.FirstOrDefault(x=>x.id==active);
                if(profile==null){Status(T("Profile access revoked.","Acesso ao perfil revogado."));return;}
                var saved=await Task.Run(()=>LocalSettings.Load(sync.Root));
                if(saved.Shared!=null&&saved.Shared.rev<profile.rev)await Sync(profile,true);
            });
        }
        internal void Open(){
            if(busy){notify(T("Sync in progress.","Sincronização em andamento."));return;}
            dialog=new Window{Owner=host,Title=T("Shared Profiles","Perfis compartilhados"),Width=720,Height=Math.Min(730,SystemParameters.WorkArea.Height*.88),
                MinWidth=480,MinHeight=350,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Background=new SolidColorBrush(Color.FromRgb(20,18,16)),Foreground=Brushes.Wheat,FontSize=15};
            var layout=new DockPanel{Margin=new Thickness(18)};
            message=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Brushes.BurlyWood,Margin=new Thickness(4,14,4,0)};
            DockPanel.SetDock(message,Dock.Bottom);layout.Children.Add(message);
            list=new StackPanel();
            layout.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            dialog.Content=layout;
            dialog.Closing+=(s,e)=>{if(busy&&!life.IsCancellationRequested){e.Cancel=true;if(waiting!=null)waiting.Cancel();}};
            dialog.Loaded+=delegate {Run(Reload);};
            dialog.ShowDialog();dialog=null;
        }
        void Label(string value,bool heading=false){
            list.Children.Add(new TextBlock{Text=value,FontSize=heading?20:15,TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(4,heading?16:6,4,6),Foreground=heading?Brushes.Goldenrod:Brushes.Wheat});
        }
        TextBox Input(string value=""){
            var box=new TextBox{Text=value,MinHeight=30,Margin=new Thickness(4),MaxLength=128};
            list.Children.Add(box);return box;
        }
        WrapPanel Line(){
            var row=new WrapPanel();list.Children.Add(row);return row;
        }
        void Btn(Panel row,string title,Func<Task> action){
            var b=new Button{Content=title,MinWidth=108,MinHeight=34,Margin=new Thickness(4),Padding=new Thickness(9,3,9,3)};
            b.Click+=delegate {Run(action);};row.Children.Add(b);
        }
        void Back(){Btn(Line(),T("Back","Voltar"),Reload);}
        async Task Reload(){
            list.Children.Clear();
            Label(T("Active   ·   ","Ativo   ·   ")+Current,true);
            if(active!=null)Btn(Line(),T("Activate Local Profile","Ativar Local Profile"),()=> {
                var old=Snapshot();var local=LocalSettings.Load(sync.Archive(null));
                if(local==null)throw new IOException("Local Profile");
                Commit(old,local,true);
                return Reload();
            });
            var recovery=Path.Combine(sync.Root,"recovery");
            if(active!=null && File.Exists(Path.Combine(recovery,"settings.json"))){
                var backup=LocalSettings.Load(recovery);
                if(backup.Shared!=null && backup.Shared.id==active)
                    Btn(Line(),T("Restore previous alerts","Restaurar alertas anteriores"),async ()=>{
                        if(MessageBox.Show(dialog,T("Restore the previous alerts as local changes?","Restaurar os alertas anteriores como alterações locais?"),
                            Current,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
                            var old=Snapshot();
                            backup.Shared=old.Shared;
                            Commit(old,backup,false);
                        }
                        await Reload();
                    });
            }
            if(!api.Configured){Status(T("This build has no sync server. See the setup guide.","Esta compilação está sem servidor. Consulte o guia de configuração."));return;}
            if(!api.Logged){
                Btn(Line(),T("Sign in with Discord","Entrar com Discord"),Login);
                Status(T("Local Profile works offline.","Local Profile funciona offline."));return;
            }
            var account=Line();
            Btn(account,T("Refresh","Atualizar"),Reload);
            Btn(account,T("Sign out","Sair da conta"),async ()=>{
                bool remote=true;
                try{await Task.Run(()=>api.Call("logout",new CloudRequest()));}
                catch{remote=false;}
                api.Forget();catalog=null;pendingSelection.Clear();await Reload();
                if(!remote)Status(T("Signed out locally. The server session could not be revoked.","Saída local. Não foi possível revogar a sessão remota."));
            });
            catalog=await Task.Run(()=>api.Call("profiles"));
            Label(catalog.name+(catalog.owner?"   ·   "+(catalog.used/1000000.0).ToString("0.0")+" / 800 MB":""));
            var stored=LocalSettings.Load(sync.Root);
            foreach(var p in catalog.profiles){
                var current=p.id==active;
                int version=current&&stored.Shared!=null?stored.Shared.rev:-1;
                Label(p.name+"   ·   v"+p.rev+"   ·   "+Role(p.role)+(current?(version==p.rev?T("   ·   Active","   ·   Ativo"):T("   ·   Update available","   ·   Atualização disponível")):""),true);
                var row=Line();
                Btn(row,current?T("Sync now","Sincronizar"):T("Activate","Ativar"),async ()=>{
                    if(await Sync(p,false)){await Reload();Status(T("Synchronized","Sincronizado"));}
                });
                if(current&&p.role!="subscriber")Btn(row,T("Publish changes","Publicar mudanças"),()=>Publish(p,false));
                if(catalog.owner)Btn(row,T("Manage","Gerenciar"),()=>Manage(p));
            }
            Label(catalog.owner?T("New profile name","Nome do novo perfil"):T("Invitation code","Código de convite"),true);
            var input=Input();
            Btn(Line(),catalog.owner?T("Create profile","Criar perfil"):T("Join","Participar"),async ()=>{
                if(catalog.owner){
                    string name=input.Text.Trim();
                    var result=await Task.Run(()=>api.Call("profiles",new CloudRequest{name=name}));
                    await Publish(new CloudInfo{id=result.id,name=name,role="owner"},true);
                }else{
                    string code=input.Text.Trim();
                    await Task.Run(()=>api.Call("join",new CloudRequest{code=code}));await Reload();
                }
            });
            Status(T("Updates are checked every 15 minutes while a shared profile is active.","Verificação a cada 15 minutos com um perfil compartilhado ativo."));
        }
        async Task Login(){
            var verifier=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
            var login=await Task.Run(()=>api.Call("auth/start",new CloudRequest{challenge=Wire.Hash(Encoding.UTF8.GetBytes(verifier))}));
            if(!login.url.StartsWith("https://discord.com/oauth2/authorize?",StringComparison.Ordinal))throw new InvalidDataException();
            DiscordReturn.Register();
            list.Children.Clear();
            Label(T("Authorize Discord in your browser","Autorize o Discord no navegador"),true);
            Label(T("Allow Windows to open POE2FilterAudioImage. If needed, click Open app in the browser.",
                "Permita que o Windows abra o POE2FilterAudioImage. Se necessário, clique em Abrir aplicativo no navegador."));
            Status(T("Waiting for Discord…","Aguardando o Discord…"));
            string proof=null;
            bool canceled=false;
            using(var attempt=CancellationTokenSource.CreateLinkedTokenSource(life.Token)){
                waiting=attempt;
                attempt.CancelAfter(TimeSpan.FromMinutes(5));
                var cancel=new Button{Content=T("Cancel","Cancelar"),MinHeight=36,Margin=new Thickness(4)};
                cancel.Click+=delegate {canceled=true;attempt.Cancel();};
                list.Children.Add(cancel);list.IsEnabled=true;
                try {
                    var pending=DiscordReturn.Wait(login.url,attempt.Token);
                    if(!pending.IsFaulted)Process.Start(new ProcessStartInfo(login.url){UseShellExecute=true});
                    proof=await pending;
                    attempt.Token.ThrowIfCancellationRequested();
                    canceled=proof==null;
                }catch(OperationCanceledException){proof=null;}
                finally {waiting=null;attempt.Cancel();list.IsEnabled=false;}
            }
            life.Token.ThrowIfCancellationRequested();
            if(proof==null){
                await Reload();
                Status(canceled?T("Authorization canceled.","Autorização cancelada."):T("Login expired. Try again.","Login expirado. Tente novamente."));
                return;
            }
            Status(T("Completing sign-in…","Concluindo login…"));
            await Task.Run(()=>api.SaveToken(api.Call("auth/finish",new CloudRequest{verifier=verifier,code=proof}).token));
            await Reload();
            dialog.Activate();
        }
        async Task Manage(CloudInfo profile){
            string path=profile.id+"/";
            var state=await Task.Run(()=>api.Call(path+"manage"));
            list.Children.Clear();Back();Label(profile.name,true);
            foreach(var member in state.members){
                Label(member.name+"  ·  "+Role(member.role));
                var row=Line();
                foreach(string role in new[]{member.role=="editor"?"subscriber":"editor","remove"}){
                    Btn(row,role=="remove"?T("Remove","Remover"):Role(role),async ()=>{
                        await Task.Run(()=>api.Call(path+"member",new CloudRequest{uid=member.uid,role=role}));
                        await Manage(profile);
                    });
                }
            }
            Label(T("Invitations","Convites"),true);
            foreach(var inv in state.invites){
                Label(inv.token.Substring(0,8)+" · "+Role(inv.role)+" · "+inv.uses+T(" uses left · "," usos restantes · ")+new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(inv.expires).ToLocalTime());
                Btn(Line(),T("Revoke","Revogar"),async ()=>{
                    await Task.Run(()=>api.Call(path+"revoke",new CloudRequest{token=inv.token}));
                    await Manage(profile);
                });
            }
            Label(T("Validity in hours (1–720)","Validade em horas (1–720)"));var hours=Input("24");
            Label(T("Maximum uses (1–100)","Máximo de usos (1–100)"));var uses=Input("1");
            var actions=Line();
            foreach(string role in new[]{"subscriber","editor"})Btn(actions,T("Invite ","Convidar ")+Role(role),async ()=>{
                var data=new CloudRequest{role=role,hours=int.Parse(hours.Text),uses=int.Parse(uses.Text)};
                var result=await Task.Run(()=>api.Call(path+"invite",data));
                await Manage(profile);
                Label(T("Copy this code now. It will only appear once.","Copie o código agora. Ele só aparece uma vez."));
                var field=Input(result.code);field.IsReadOnly=true;field.SelectAll();field.BringIntoView();
                Status(T("Invite ID ","ID do convite ")+Wire.Hash(Encoding.UTF8.GetBytes(result.code)).Substring(0,8));
            });
            Status(profile.name);
        }
        async Task Publish(CloudInfo profile,bool seed){
            var current=Snapshot();
            var basis=seed?new SharedState{id=profile.id,name=profile.name}:current.Shared;
            var remote=await Task.Run(()=>sync.Fetch(profile));
            if(basis==null||basis.id!=profile.id||basis.rev!=remote.rev)throw new IOException(T("Sync first.","Sincronize primeiro."));
            var rows=await Task.Run(()=>sync.Local(current));
            var changes=ProfileSync.Compare(basis.rows,rows,remote.rows);
            list.Children.Clear();Back();
            Label(T("Select changes to publish to ","Selecione as mudanças para publicar em ")+profile.name,true);
            foreach(var c in changes.Where(x=>x.Modified)){
                var check=new CheckBox{Foreground=Brushes.Wheat,Margin=new Thickness(4)};
                string choice=profile.id+":"+c.Sound+":"+Wire.Hash(Wire.Encode(new[]{c.Local}));
                check.Checked+=delegate {c.Publish=true;pendingSelection.Add(choice);};
                check.Unchecked+=delegate {c.Publish=false;pendingSelection.Remove(choice);};
                check.IsChecked=pendingSelection.Contains(choice);
                var line=Line();line.Children.Add(check);
                var label=new TextBlock{Foreground=Brushes.Wheat,Text=(c.Local==null?T("Remove ","Excluir "):c.Before==null?T("Add ","Adicionar "):T("Change ","Modificar "))+c.Sound+(c.Local!=null?"  →  "+c.Local.alert.Media:""),Margin=new Thickness(6),TextWrapping=TextWrapping.Wrap};
                label.MouseLeftButtonUp+=delegate {check.IsChecked=check.IsChecked!=true;};line.Children.Add(label);
            }
            if(changes.Any(x=>x.Modified))Btn(Line(),T("Publish selected","Publicar selecionados"),async ()=>{
                if(!changes.Any(x=>x.Publish))throw new IOException(T("Select changes.","Selecione mudanças."));
                var result=await Task.Run(()=>sync.Publish(basis,changes));
                pendingSelection.RemoveWhere(x=>x.StartsWith(profile.id+":",StringComparison.Ordinal));
                if(!seed){
                    var latest=Snapshot();
                    latest.Shared=result;
                    latest.Save(sync.Root);
                    apply(latest);
                }
                await Reload();Status(T("Published v","Publicado v")+result.rev);
            });
            Status(changes.Any(x=>x.Modified)?T("Unchecked changes stay private.","Mudanças desmarcadas ficam privadas."):T("No changes.","Sem mudanças."));
        }
        async Task<bool> Sync(CloudInfo profile,bool auto){
            bool switching=active!=profile.id;
            var previous=Snapshot();
            var target=switching?LocalSettings.Load(sync.Archive(profile.id)):Wire.Decode<LocalSettings>(Wire.Encode(previous));
            if(target==null)target=new LocalSettings{Alerts=new List<Alert>()};
            var incoming=await Task.Run(()=>sync.Fetch(profile));
            var basis=target.Shared??new SharedState();
            if(incoming.rev<basis.rev)throw new IOException("Version mismatch");
            var local=await Task.Run(()=>sync.Local(target));
            var diff=ProfileSync.Compare(basis.rows,local,incoming.rows);
            var conflicts=diff.Where(x=>x.Conflict).ToList();
            if(auto&&conflicts.Count!=0){
                string text=T("Profile update needs review. Open Profiles → Sync now.","Atualização pendente. Abra Perfis → Sincronizar.");
                Status(text);
                string key=profile.id+":"+incoming.rev;
                if(key!=lastNotice){NotificationArea.ProfileNotice(host,text);lastNotice=key;}
                return false;
            }
            var edited=conflicts.Where(x=>!x.Deleted).ToList();
            if(edited.Count>0){
                var answer=MessageBox.Show(dialog,string.Join("\n",edited.Take(12).Select(x=>x.Sound))+
                    T("\nKeep your entire customized alerts? Yes keeps local alerts and applies other updates. No replaces them with published alerts.",
                      "\nManter seus alertas personalizados inteiros? Sim mantém os locais e aplica as outras novidades. Não substitui pelos publicados."),
                    T("Review changes","Revisar mudanças")+" · "+edited.Count,MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Cancel);
                if(answer==MessageBoxResult.Cancel){Status(T("Canceled","Cancelado"));return false;}
                foreach(var c in edited)c.Keep=answer==MessageBoxResult.Yes;
            }
            foreach(var c in conflicts.Where(x=>x.Deleted)){
                var answer=MessageBox.Show(dialog,c.Sound+T("\nRemoved by editor. Keep a local copy?","\nRemovido pelo editor. Manter cópia local?"),
                    profile.name,MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Cancel);
                if(answer==MessageBoxResult.Cancel){Status(T("Canceled","Cancelado"));return false;}
                c.Keep=answer==MessageBoxResult.Yes;
            }
            var merged=await Task.Run(()=>sync.Merge(target,incoming,diff,previous.Filter));
            if(auto&&!host.IsEnabled)return false;
            Commit(previous,merged,switching);
            return true;
        }
    }
}
