using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal sealed class ProgramUpdateInfo {
        internal string Name,Id,Current,Available;
        internal static readonly string Query="list --upgrade-available --source winget --disable-interactivity";
        // WinGet does not offer a JSON list on all supported versions. Locate ID and
        // version columns from the header. Never use a display name as a package ID.
        internal static List<ProgramUpdateInfo> Parse(string raw){
            var rows=new List<ProgramUpdateInfo>();
            var lines=Regex.Replace(raw,@"\x1b\[[0-9;?]*[A-Za-z]","").Split('\n');
            int sep=Array.FindIndex(lines,l=>Regex.IsMatch(l.Trim(),@"^-{8,}$"));
            if(sep<=0)throw Unsupported();
            var head=lines[sep-1].TrimEnd().Split('\r').Last();
            var columns=Regex.Matches(head,@"\S.*?(?=\s{2,}|$)").Cast<Match>().Select(m=>m.Index).ToArray();
            int idPos=head.IndexOf(" Id ",StringComparison.Ordinal);
            if(idPos>=0){
                int version=idPos+4;while(version<head.Length&&head[version]==' ')version++;
                int latest=head.LastIndexOf(' ')+1;
                if(latest>version)columns=new[]{0,idPos+1,version,latest};
            }
            if(columns.Length!=4||columns[1]<2||columns[3]<=columns[2])throw Unsupported();
            foreach(var ln in lines.Skip(sep+1)){
                string line=ln.TrimEnd();
                if(line.Length<=columns[3]||line.Any(Char.IsControl))continue;
                string id=line.Substring(columns[1],columns[2]-columns[1]).TrimEnd();
                if(!Regex.IsMatch(id,@"\A[A-Za-z0-9][A-Za-z0-9_.+\-]{1,179}\z")||!id.Contains(".")||line[columns[1]-1]!=' '||
                    line[columns[2]-1]!=' '||line[columns[3]-1]!=' ')continue;
                string name=line.Substring(0,columns[1]).Trim();
                string current=line.Substring(columns[2],columns[3]-columns[2]).Trim(),next=line.Substring(columns[3]).Trim();
                if(name==""||current==""||next==""||current.Contains("…")||next.Contains("…")||next.Length>100||
                   !Regex.IsMatch(next,@"\A[\p{L}0-9][\p{L}0-9 ._()+\-]*\z"))continue;
                rows.Add(new ProgramUpdateInfo{Name=name,Id=id,Current=current,Available=next});
            }
            var unique=rows.GroupBy(x=>x.Id,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()==1).Select(g=>g.First()).ToList();
            if(unique.Count==0)throw Unsupported();
            return unique;
        }
        static Exception Unsupported(){return new InvalidDataException(L.S("WinGet вернул список в неизвестном формате. Обновите «Установщик приложений».","Unexpected WinGet output. Update App Installer.","无法读取 WinGet 列表。请更新应用安装程序。"));}
        internal static List<ProgramUpdateInfo> Check(){
            var result=Packages.RunWinget(Packages.WinGetPath(),Query);
            if(result.Code==unchecked((int)0x8A150014)||result.Code==unchecked((int)0x8A15002B))return new List<ProgramUpdateInfo>();
            return Parse(result.Checked());
        }
        internal string Upgrade(){
            var fresh=Check().SingleOrDefault(x=>x.Id==Id&&x.Available==Available&&x.Current==Current);
            if(fresh==null)throw UninstallCatalog.Changed();
            var update=Packages.RunWinget(Packages.WinGetPath(),"upgrade --id "+fresh.Id+" --exact --version "+Platform.Quote(fresh.Available)+
                " --source winget --disable-interactivity");
            if(update.Code==3010)return L.T("Требуется перезагрузка.");
            update.Checked();
            var verify=Packages.RunWinget(Packages.WinGetPath(),"list --id "+fresh.Id+" --exact --source winget --disable-interactivity").Checked();
            if(!verify.Contains(fresh.Id)||!verify.Contains(fresh.Available))throw UninstallCatalog.Changed();
            if(Check().Any(x=>x.Id==Id&&x.Current==Current))throw UninstallCatalog.Changed();
            return Name+"  ·  "+Available;
        }
    }

    internal partial class Shell {
        List<ProgramUpdateInfo> availableUpdates;
        void DrawUpdates(){
            DrawSelfUpdate();
            if(availableUpdates==null){
                Loading(L.S("Проверяем версии через WinGet…","Checking versions with WinGet…","正在通过 WinGet 检查版本…"),
                    ct=>ProgramUpdateInfo.Check(),list=>availableUpdates=list);return;
            }
            if(availableUpdates.Count==0){
                body.Children.Add(V.Box(V.Text(L.S("WinGet не нашёл доступных обновлений.","WinGet found no updates.","WinGet 未发现更新。")), "Card",10,16));return;
            }
            var stack=new StackPanel();body.Children.Add(V.Box(stack));
            foreach(var item in availableUpdates){
                var label=V.Stack(OneLine(item.Name,14,"Ink",true),OneLine(item.Current+"   →   "+item.Available,12,"Muted"));
                label.ToolTip=item.Name+"\n"+item.Id;
                var row=V.Grid(44,-1,0);row.Margin=new Thickness(14,10,12,10);
                V.At(row,PackageArt.Logo(item.Id,item.Name));V.At(row,label,1);
                var update=V.Btn(L.T("Обновить"),()=>Upgrade(item));
                V.Name(update,"upgrade-"+item.Id,item.Name+" · "+item.Available);
                update.ToolTip=item.Id+" · "+item.Available;V.At(row,update,2);
                if(stack.Children.Count>0)stack.Children.Add(V.Rule());stack.Children.Add(row);
            }
        }
        void Upgrade(ProgramUpdateInfo picked){
            string title=L.S("Обновления программ","App updates","应用更新");
            if(!Sheet.Confirm(this,title,picked.Name+"\n"+picked.Current+"   →   "+picked.Available+"\nWinGet  ·  "+picked.Id+"\n\n"+
                L.S("Сохраните работу. Установщик может закрыть программу.","Save your work. The installer may close the app.","请先保存工作，安装程序可能会关闭应用。"),L.T("Обновить")))return;
            RunAction(title+" · "+picked.Name,async()=>{
                availableUpdates=null;string outcome=await Task.Run(()=>picked.Upgrade());
                installed=null;InvalidatePrograms();return new Outcome(outcome);
            });
        }
    }
}
