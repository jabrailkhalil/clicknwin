using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Clicknwin {
    internal partial class Shell {
        static int TransferOrder(string token){
            if(token.StartsWith("app:")||token.StartsWith("package:")||token.StartsWith("msstore:"))return 0;
            if(token.StartsWith("remove:"))return 3;
            if(token=="on:login")return 1;
            return token=="off:login"?4:2;
        }
        void ApplyTransfer(Transfer.Snapshot snap,string[] picked){
            var affected=picked.Where(x=>TransferOrder(x)==0||TransferOrder(x)==3).ToArray();
            if(affected.Length>0&&!Sheet.Confirm(this,Transfer.Title,
                L.S("Установка принимает условия издателей. Удаление приложений может стереть их данные. Эти операции не откатываются профилем.",
                    "Installing accepts publisher terms. Removing apps may erase data. These operations are not undone by a profile.",
                    "安装将接受发布者条款。卸载可能删除数据。这些操作无法通过配置撤销。")+"\n\n"+
                String.Join("\n",affected.Select(t=>(t.StartsWith("remove:")?"− ":"+ ")+TransferCaption(t))),L.T("Применить")))return;
            if(Platform.Windows.XamlTaskbar&&picked.Contains("on:glass")&&!Sheet.Confirm(this,TaskbarEngine.Title,
                L.S("Для прозрачности библиотека оформления загрузится в Проводник и может остаться до выхода из системы.",
                "The taskbar renderer will load in Explorer and may stay until sign-out.","任务栏组件将载入资源管理器，可能持续到注销。"),L.T("Применить")))return;
            var backup=picked.Where(t=>TransferOrder(t)!=0&&TransferOrder(t)!=3&&snap.Values.ContainsKey(ValueSlot(t))).Select(t=>snap.Values[ValueSlot(t)]).ToArray();
            if(backup.Length>0){
                Transfer.Save(Transfer.Rollback,backup);
                Transfer.Save(Path.Combine(Path.GetDirectoryName(Transfer.Rollback),"before-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,5)+".json"),backup);
            }
            RunAction(Transfer.Title,async()=>{
                int ok=0;
                var log=new List<string>();
                if(backup.Length!=0)log.Add(TransferInfo+" · "+Transfer.Rollback);
                foreach(string token in picked.OrderBy(TransferOrder)){
                    string label=TransferCaption(token);
                    SetStatus(label);
                    try{
                        string detail=await ApplyEntry(token,snap);
                        ok++;log.Add("✓ "+label+"  ·  "+detail);
                    }catch(Exception e){
                        log.Add("× "+label+"  ·  "+e.GetBaseException().Message);
                        if(e is OperationCanceledException||e is System.ComponentModel.Win32Exception&&((System.ComponentModel.Win32Exception)e).NativeErrorCode==1223)break;
                    }
                }
                packageNames=null;startups=null;installed=null;
                return new Outcome(String.Join("\r\n",log),ok+" / "+picked.Length,true,true){Partial=ok!=picked.Length};
            });
        }
        async Task<string> ApplyEntry(string token,Transfer.Snapshot snap){
            string id=ValueSlot(token);bool on=token.StartsWith("on:");
            string done=L.T("Готово");
            if(token.StartsWith("msstore:")){
                Transfer.Check(new[]{token});
                return await Task.Run(()=>Packages.NamedPackage(token));
            }
            if(token.StartsWith("package:"))return await Task.Run(()=>Packages.NamedPackage(id));
            if(token.StartsWith("app:")){
                if(id==PackageShelf.Ide||id==PackageShelf.Light){
                    bool light=id==PackageShelf.Light;
                    if(await Task.Run(()=>light?PackageShelf.FindLight()!=null:PackageShelf.FindIde()!=null))return L.T("Уже установлено");
                    await Task.Run(()=>{if(light)PackageShelf.InstallLight();else PackageShelf.InstallIde();});
                    return done;
                }
                var p=(await Sta(DirectInstall.ReadPrograms)).Single(x=>x.App.Id==id);
                if(p.Installed)return L.T("Уже установлено");
                var outcome=await ExecutePrograms(new[]{p},new[]{new InstallPlan(p.App,Packages.HasWinGet())},null);
                if(outcome.Partial||!(await Sta(DirectInstall.ReadPrograms)).Any(x=>x.App.Id==id&&x.Installed))throw new IOException(outcome.Detail);
                return outcome.Short;
            }
            if(token.StartsWith("remove:")){
                if(!snap.Removable.Contains(id))throw UninstallCatalog.Changed();
                return await Task.Run(()=>WindowsTools.Remove(id));
            }
            if(id=="key"){BindSearch(Int32.Parse(token.Split(':')[1]),true);return done;}
            if(id=="color")return SelectionColors.Apply(Int32.Parse(token.Split(':')[1]));
            if(Transfer.Tweaks.Contains(id)){
                var f=Item(id);
                await Task.Run(()=>{
                    if(!snap.Values.ContainsKey(id)||!f.Available||snap.Values[id]!=Transfer.State(id,f.Read()))throw UninstallCatalog.Changed();
                    f.Write(on);if(f.Read()!=on)throw new IOException(L.T("Windows не подтвердила настройку."));
                });pending.Remove(id);return done;
            }
            if(id=="wheel"){EnableWheel(on,true);return done;}
            if(id=="index"){ServiceLogin.Change(id,on);SetResidentIndex(on);return done;}
            if(id=="music")return await Sta(()=>MusicHost.Change(on));
            if(id=="glass")return await Sta(()=>TaskbarEngine.SwitchMode(on,true));
            if(id=="login"){ServiceLogin.Configure(on);return done;}
            return await Sta(()=>{
                var info=TrayStartup.Read().Single(p=>p.App.Id==id);
                if(!info.Installed||TrayStartup.External(info))throw new IOException(L.T("Управляется в Windows."));
                return TrayStartup.Change(info.App,on);
            });
        }
    }
}
