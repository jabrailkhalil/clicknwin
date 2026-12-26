using System;
using System.IO;
using System.Linq;
using System.Management;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal static class DiskMaintenance {
        internal sealed class Volume {
            internal string Letter,Format,Label,Id;
            internal long Free;
            internal bool System;
            internal string Ticket(string mode){return "volume-"+mode+"-"+Letter[0]+"-"+Id;}
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern bool GetVolumeNameForVolumeMountPoint(string path,StringBuilder name,int length);
        internal static Volume[] Ready(){
            var result=new List<Volume>();
            foreach(var d in DriveInfo.GetDrives()){
                try{
                    if(d.DriveType!=DriveType.Fixed||!d.IsReady)continue;
                    if(!new[]{"NTFS","FAT","FAT32","exFAT"}.Contains(d.DriveFormat,StringComparer.OrdinalIgnoreCase))continue;
                    var name=new StringBuilder(128);
                    if(!GetVolumeNameForVolumeMountPoint(d.Name,name,name.Capacity))continue;
                    var match=Regex.Match(name.ToString(),@"\{([a-fA-F0-9-]{36})\}");
                    Guid guid;if(!Guid.TryParse(match.Groups[1].Value,out guid))continue;
                    result.Add(new Volume{Letter=d.Name.Substring(0,2).ToUpperInvariant(),Format=d.DriveFormat,Free=d.AvailableFreeSpace,
                        Label=d.VolumeLabel,Id=guid.ToString("N"),System=d.Name.Equals(Path.GetPathRoot(Platform.Win),StringComparison.OrdinalIgnoreCase)});
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return result.ToArray();
        }
        internal static Volume Validate(string request,out string mode){
            var m=Regex.Match(request,@"\Avolume-(check|fix|schedule)-([A-Z])-([0-9a-f]{32})\z");
            if(!m.Success)throw new ArgumentException(L.T("Некорректный запрос проверки диска."));
            mode=m.Groups[1].Value;
            var volume=Ready().FirstOrDefault(d=>d.Id==m.Groups[3].Value&&d.Letter==m.Groups[2].Value+":");
            if(volume==null)throw new IOException(L.T("Состав дисков изменился. Обновите список клавишей F5."));
            return volume;
        }
        internal static string RepairResult(string drive,int code,bool schedule){
            if(code==0)return drive+L.T("  ·  CHKDSK завершил проверку с исправлением ошибок.");
            if(code==1&&schedule)return drive+L.T("  ·  Диск занят. Windows назначила проверку при следующей загрузке. Перезагрузите компьютер, когда будете готовы.");
            if(code==2||code==3)throw new IOException(drive+L.T("  ·  Windows не поддерживает проверку этой файловой системы."));
            if(code==4)throw new IOException(drive+L.T("  ·  Диск недоступен."));
            throw new IOException(drive+L.T("  ·  Windows не подтвердила исправление (код ")+code+L.T("). Закройте программы, использующие диск, или разрешите проверку при следующей загрузке."));
        }
        internal static string Execute(string request){
            string mode;var volume=Validate(request,out mode);
            if(!Platform.Admin)throw new UnauthorizedAccessException(L.T("Для CHKDSK нужны права администратора."));
            if(mode=="check"){
                var r=Platform.Command("chkdsk.exe",volume.Letter);
                if(r.Code!=0)throw new IOException(volume.Letter+L.T("  ·  Проверка не подтвердила исправность диска. Код CHKDSK ")+r.Code+".\r\n"+r.Text);
                return volume.Letter+L.T("  ·  Ошибки файловой системы не обнаружены.\r\n")+r.Text;
            }
            using(var query=new ManagementObjectSearcher("SELECT * FROM Win32_Volume WHERE DriveLetter='"+volume.Letter+"'"))
            using(var rows=query.Get()){
                foreach(ManagementObject row in rows)using(row){
                    if(!String.Equals((string)row["DeviceID"],@"\\?\Volume{"+Guid.ParseExact(volume.Id,"N").ToString("D")+@"}\",StringComparison.OrdinalIgnoreCase))continue;
                    using(var input=row.GetMethodParameters("Chkdsk")){
                        input["FixErrors"]=true;input["ForceDismount"]=false;input["RecoverBadSectors"]=false;
                        input["SkipFolderCycle"]=false;input["VigorousIndexCheck"]=true;input["OkToRunAtBootUp"]=mode=="schedule";
                        using(var output=row.InvokeMethod("Chkdsk",input,new InvokeMethodOptions())){
                            if(output==null||output["ReturnValue"]==null)throw new IOException(L.T("Нет ответа CHKDSK."));
                            return RepairResult(volume.Letter,Convert.ToInt32(output["ReturnValue"]),mode=="schedule");
                        }
                    }
                }
            }
            throw new IOException(L.T("Том не найден. Обновите список дисков."));
        }
    }

    internal partial class Shell {
        readonly HashSet<string> selectedVolumes=new HashSet<string>();
        readonly Dictionary<string,string> volumeResults=new Dictionary<string,string>();
        void DrawDisks(){
            var drives=DiskMaintenance.Ready();
            var items=new Dictionary<DiskMaintenance.Volume,CheckBox>();
            var top=V.Grid(-1,0);top.Margin=V.M(0,4);
            V.At(top,V.Text(L.T("Локальные диски"),17,"Ink",true));
            var check=V.Btn(L.T("Проверить"),()=>CheckVolumes(items.Where(p=>Marked(p.Value)).Select(p=>p.Key).ToArray()),true);
            V.Name(check,"act-check-disk",L.T("Проверить выбранные локальные диски без исправления"));V.At(top,check,1);
            body.Children.Add(top);
            var help=V.Text(L.T("Отметьте диски для проверки без записи. Исправление ошибок файловой системы запускается отдельно и требует прав администратора."),13,"Muted");help.Margin=V.M(1,10);body.Children.Add(help);
            var group=new StackPanel();
            Action update=()=>{
                selectedVolumes.Clear();
                foreach(var pair in items)if(Marked(pair.Value))selectedVolumes.Add(pair.Key.Id);
                check.IsEnabled=selectedVolumes.Count!=0;check.Content=check.IsEnabled?L.T("Проверить (")+selectedVolumes.Count+")":L.T("Проверить");
            };
            foreach(var d in drives){
                if(group.Children.Count>0)group.Children.Add(V.Rule());
                var row=V.Grid(-1,0);row.Margin=new Thickness(14,9,14,9);
                var title=d.Letter+"  "+(d.Label.Length>0?d.Label:(d.System?"Windows":L.T("Локальный диск")));
                var box=Choice("",selectedVolumes.Contains(d.Id));
                var labels=V.Stack(V.Text(title,14,"Ink",true),V.Text(d.Format+L.T("  ·  Свободно ")+Platform.Size(d.Free),12,"Muted"));
                string summary;if(volumeResults.TryGetValue(d.Id,out summary))labels.Children.Add(V.Text(summary,12,"Accent"));
                labels.Margin=new Thickness(9,0,10,0);box.Content=labels;box.Margin=V.M(0,0);
                box.ToolTip=L.T("Выбрать ")+d.Letter+L.T(" для проверки CHKDSK без исправления");V.Name(box,"volume-"+d.Letter[0],title);
                items.Add(d,box);V.OnCheck(box,update);V.At(row,box);
                var fix=V.Btn(L.T("Исправить…"),()=>RepairVolume(d));fix.ToolTip=L.T("Проверить и исправить ошибки на ")+d.Letter+L.T(" после подтверждения");
                V.Name(fix,"fix-"+d.Letter[0],L.T("Исправить ошибки на ")+d.Letter);V.At(row,fix,1);
                group.Children.Add(row);
            }
            update();
            if(items.Count==0)group.Children.Add(V.Box(V.Text(L.T("Нет доступных локальных дисков NTFS, FAT или exFAT."),13,"Muted"),"Card",8,14,false));
            var card=V.Box(group);card.Margin=V.M(0,16);body.Children.Add(card);
        }
        void CheckVolumes(DiskMaintenance.Volume[] drives){
            if(drives.Length==0)return;
            RunAction(L.T("Проверка локальных дисков"),async()=>{
                int ok=0;var report=new List<string>();
                foreach(var d in drives){
                    SetStatus("CHKDSK  ·  "+d.Letter+L.T("  ·  Проверка без записи…"),"Accent");
                    try{
                        string result=await Task.Run(()=>Worker.Elevated(d.Ticket("check")));
                        volumeResults[d.Id]=L.T("Ошибок не найдено");report.Add(result);ok++;
                    }catch(IOException e){volumeResults[d.Id]=L.T("Проверьте отчёт CHKDSK");report.Add(e.Message);}
                }
                return new Outcome(String.Join("\r\n\r\n",report),L.T("Без ошибок ")+ok+L.T(" из ")+drives.Length,true,true){Partial=ok!=drives.Length};
            });
        }
        void RepairVolume(DiskMaintenance.Volume d){
            var w=new Sheet(this,L.T("Исправить ошибки на диске ")+d.Letter+"?",
                L.T("CHKDSK сможет изменить файловую систему. Сохраните работу, закройте программы и сделайте резервную копию важных файлов. Принудительного отключения диска и автоматической перезагрузки не будет."),true);
            var later=Choice(L.T("Если диск занят, разрешить проверку при следующем запуске Windows"),false);
            V.Name(later,"allow-at-boot",L.T("Разрешить отложенную проверку диска"));w.Body.Children.Add(later);
            if(d.System)w.Body.Children.Add(V.Text(L.T("Системный диск обычно занят до перезагрузки."),13,"Muted"));
            var cancel=w.ActionButton(L.T("Отмена"),false,false);cancel.IsDefault=true;cancel.IsCancel=true;w.ActionButton(L.T("Проверить и исправить"),true,true);
            if(w.ShowDialog()!=true)return;
            string mode=Marked(later)?"schedule":"fix";
            RunAction(L.T("Исправление диска ")+d.Letter,async()=>{
                volumeResults.Remove(d.Id);
                var result=await Task.Run(()=>Worker.Elevated(d.Ticket(mode)));
                volumeResults[d.Id]=result;return new Outcome(result,result,true);
            });
        }
    }
}
