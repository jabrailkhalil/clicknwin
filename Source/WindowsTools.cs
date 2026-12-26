using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal static class WindowsTools {
        // Only fixed script bodies go here. Names taken from Windows are matched to a strict
        // allow-list or parsed into GUIDs before selecting any operation.
        static string Read(string code){
            if(code.Contains("\""))throw new ArgumentException();
            var si=new ProcessStartInfo(Platform.SystemExe(@"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -Command \"$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); "+code+"\""){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Platform.SystemDir,RedirectStandardError=true,RedirectStandardOutput=true,
                StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
            using(var p=Process.Start(si)){
                var o=p.StandardOutput.ReadToEndAsync();var e=p.StandardError.ReadToEndAsync();
                p.WaitForExit();Task.WaitAll(o,e);
                if(p.ExitCode!=0)throw new IOException(e.Result.Trim()+"\r\n"+o.Result.Trim());
                return o.Result.Trim();
            }
        }
        internal static readonly Dictionary<string,string> Builtins=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {"Microsoft.549981C3F5F10","Cortana"},{"Clipchamp.Clipchamp","Clipchamp"},{"Microsoft.BingNews","Новости"},
            {"Microsoft.BingWeather","Погода"},{"Microsoft.YourPhone","Связь с телефоном"},{"Microsoft.PowerAutomateDesktop","Power Automate"},
            {"Microsoft.Todos","Microsoft To Do"},{"Microsoft.WindowsTerminal","Терминал Windows"},{"Microsoft.GamingApp","Xbox"},
            {"Microsoft.Windows.DevHome","Dev Home"},{"Microsoft.GetHelp","Техническая поддержка"},{"Microsoft.Getstarted","Советы"},
            {"Microsoft.MicrosoftOfficeHub","Microsoft 365"},{"Microsoft.MicrosoftSolitaireCollection","Пасьянсы Microsoft"},
            {"Microsoft.People","Люди"},{"Microsoft.WindowsFeedbackHub","Центр отзывов"},{"Microsoft.MicrosoftStickyNotes","Записки"},
            {"MSTeams","Microsoft Teams"},{"MicrosoftTeams","Teams · личная версия"},{"Microsoft.OutlookForWindows","Outlook"},
            {"Microsoft.ZuneVideo","Кино и ТВ"},{"Microsoft.ZuneMusic","Медиапроигрыватель"},{"Microsoft.WindowsMaps","Карты"},
            {"Microsoft.WindowsSoundRecorder","Звукозапись"},{"Microsoft.MixedReality.Portal","Портал смешанной реальности"},
            {"Microsoft.WindowsAlarms","Часы"},{"Microsoft.BingSearch","Поиск Bing"},{"Microsoft.Copilot","Copilot"}
        };
        internal static string[] PackagesForUser(){
            var installed=Read("Get-AppxPackage -PackageTypeFilter Main | Where-Object { !$_.NonRemovable -and !$_.IsFramework } | Select-Object -ExpandProperty Name")
                .Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            return Builtins.Keys.Where(key=>installed.Contains(key,StringComparer.OrdinalIgnoreCase)).OrderBy(key=>Builtins[key]).ToArray();
        }
        internal static string Remove(string name){
            if(!Builtins.ContainsKey(name))throw new ArgumentException("Приложение не входит в перечень.");
            string select="Get-AppxPackage -PackageTypeFilter Main -Name '"+name+"' | Where-Object { !$_.NonRemovable -and !$_.IsFramework }";
            return Read("$pkg=@("+select+"); if(!$pkg.Count){throw 'Приложение отсутствует или защищено Windows.'}; "+
                "$pkg | ForEach-Object {Remove-AppxPackage -Package $_.PackageFullName}; if(@("+select+").Count){throw 'Приложение всё ещё установлено.'}; 'Удалено: "+Builtins[name]+"'");
        }
        internal static string Drivers(){
            // Older versions in the same INF/class/provider family. Never delete on age alone.
            string rows=Read("$used=@(Get-CimInstance Win32_PnPSignedDriver | Select-Object -ExpandProperty InfName); "+
                "$drivers=@(Get-WindowsDriver -Online | Where-Object { !$_.BootCritical -and $_.Driver -match '^oem\\d+\\.inf$' }); "+
                "$drivers | Group-Object -Property { $_.ProviderName+'|'+$_.ClassName+'|'+[IO.Path]::GetFileName($_.OriginalFileName) } | Where-Object {$_.Count -gt 1} | ForEach-Object { "+
                "$sorted=@($_.Group | Sort-Object -Property @{Expression={[version]$_.Version};Descending=$true},@{Expression={$_.Date};Descending=$true}); "+
                "$new=$sorted[0]; foreach($d in $sorted){if($d.Driver -notin $used -and [version]$d.Version -lt [version]$new.Version){"+
                "$d.Driver+'   '+$d.ProviderName+'   '+$d.ClassName+'   '+[string]$d.Version+' → '+[string]$new.Version }}}");
            return rows;
        }
        internal static string Ethernet(){
            return Read("Get-NetAdapter -Physical | Where-Object {$_.InterfaceType -eq 6 -and $_.Status -in 'Up','Disabled','Disconnected'} | ForEach-Object {"+
                "([guid]$_.InterfaceGuid).ToString('N')+'|'+$_.Status+'|'+$_.Name}");
        }
        internal static string ChangeEthernet(string id){
            var parts=id.Split('.');
            Guid guid;
            if(parts.Length!=3||parts[0]!="ether"||!Guid.TryParseExact(parts[1],"N",out guid)||!(parts[2]=="on"||parts[2]=="off"))throw new ArgumentException(L.T("Неизвестный адаптер."));
            bool on=parts[2]=="on";
            string find="Get-NetAdapter -Physical | Where-Object { $_.InterfaceType -eq 6 -and [guid]$_.InterfaceGuid -eq [guid]'"+guid.ToString("D")+"' }";
            return Read("$item=@("+find+"); if($item.Count -ne 1){throw 'Адаптер не найден.'}; $item | "+(on?"Enable":"Disable")+"-NetAdapter -Confirm:$false; "+
                "foreach($i in 1..30){ Start-Sleep -Milliseconds 400; $nic="+find+"; if($nic -and $nic.Status -in "+(on?"@('Up','Disconnected')":"@('Disabled')")+
                "){$nic.Name+' · '+$nic.Status; exit 0}}; throw 'Windows не подтвердила состояние сетевой карты.'");
        }
        internal static string DelayedServices(){
            return Read("Get-CimInstance Win32_Service | Where-Object {$_.StartMode -eq 'Auto' -and $_.Name -in 'EventSystem','NlaSvc'} | "+
                "ForEach-Object { $_.Name+'|'+[int]$_.DelayedAutoStart+'|'+$_.DisplayName }");
        }
        internal static string Delay(string key){
            if(!Regex.IsMatch(key,@"\Adelay\.(EventSystem|NlaSvc)\.(0|1)\z"))throw new ArgumentException();
            string[] parts=key.Split('.');
            string name=parts[1];bool on=parts[2]=="1";
            if(!DelayedServices().Split('\n').Any(t=>t.StartsWith(name+"|")))throw new IOException(L.T("Служба не находится в режиме автоматического запуска."));
            Platform.Command("sc.exe","config "+name+" start= "+(on?"delayed-auto":"auto")).Checked();
            if(!DelayedServices().Split('\n').Any(t=>t.StartsWith(name+"|"+parts[2]+"|")))throw new IOException(L.T("Windows не подтвердила тип запуска ")+name+".");
            return L.T("Проверен запуск службы ")+name+".";
        }
        internal static string DiskProfile(bool run){
            if(run){
                var root=@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches";
                using(var k=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(root.Substring(root.IndexOf('\\')+1))){
                    if(k==null || !k.GetSubKeyNames().Any(n=>Object.Equals(Microsoft.Win32.Registry.GetValue(root+"\\"+n,"StateFlags0651",0),2)))
                        throw new IOException("Сначала выберите категории в пункте «Параметры расширенной очистки».");
                }
            }
            using(var child=Process.Start(new ProcessStartInfo(Platform.SystemExe("cleanmgr.exe"),run?"/sagerun:651":"/sageset:651"){UseShellExecute=true})){
                child.WaitForExit();
                if(child.ExitCode!=0)throw new IOException(L.T("Очистка диска вернула код ")+child.ExitCode+".");
            }
            return run?L.T("Мастер очистки завершил работу."):L.T("Окно выбора категорий закрыто.");
        }
    }

    internal partial class Shell {
        static readonly string[] MaintenanceIds={"old-drivers","ethernet","delayed","clean-settings","clean-profile","firmware","recovery-boot"};
        void Maintenance(Feature f){
            RunAction(f.Title,async()=>{
                if(f.Id=="old-drivers"){
                    string report=await Task.Run(()=>Worker.Elevated("driver-candidates"));
                    if(String.IsNullOrWhiteSpace(report))return new Outcome(L.T("Старые пакеты без привязки к устройствам не найдены."),null,true);
                    var options=report.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
                    int choice=PickOne(f.Title,L.T("Показаны более старые версии, у которых нет привязки к обнаруженным устройствам. Отсоединённому оборудованию может потребоваться переустановка."),options,L.T("Далее"),-1);
                    if(choice<0)return null;
                    var code=Regex.Match(options[choice],@"^oem[0-9]+\.inf\b").Value;
                    if(code==""||!Sheet.Confirm(this,L.T("Удалить один пакет?"),options[choice]+L.T("\r\nПринудительное удаление отключено."),L.T("Удалить")))return null;
                    return new Outcome(await Task.Run(()=>Worker.Elevated("stale-"+code)),L.T("Пакет проверен."),true);
                }
                if(f.Id=="delayed"||f.Id=="ethernet"){
                    bool net=f.Id=="ethernet";
                    string data=await Task.Run(()=>net?WindowsTools.Ethernet():WindowsTools.DelayedServices());
                    var items=data.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries).Select(t=>t.Trim().Split(new[]{'|'},3)).Where(p=>p.Length==3).ToArray();
                    if(items.Length==0)return new Outcome(net?L.T("Нет доступных физических адаптеров Ethernet."):L.T("Нет подходящих автоматических служб."),null,true);
                    Func<string[],bool> on=item=>item[1]==(net?"Disabled":"0");
                    Func<string[],string> verb=item=>net?(on(item)?L.T("Включить"):L.T("Отключить")):(on(item)?L.T("Включить отложенный запуск"):L.T("Вернуть обычный запуск"));
                    int pick=PickOne(f.Title,net?L.T("Только физические проводные адаптеры. Отключение прервёт соединение."):L.T("Проверяются EventSystem и NlaSvc. Службы с ручным запуском пропускаются."),
                        items.Select(item=>item[2]+"   ·   "+verb(item)).ToArray(),L.T("Далее"),-1);
                    if(pick<0)return null;
                    var it=items[pick];
                    if(!Sheet.Confirm(this,verb(it)+"?",it[2]+(net&&!on(it)?L.T("\r\nТекущее подключение и удалённый доступ могут прерваться."):""),L.T("Применить")))return null;
                    string request=(net?"ether.":"delay.")+it[0]+"."+(on(it)?(net?"on":"1"):(net?"off":"0"));
                    return new Outcome(await Task.Run(()=>Worker.Elevated(request)));
                }
                if(f.Id=="clean-settings" || f.Id=="clean-profile"){
                    if(f.Id=="clean-profile" && !Sheet.Confirm(this,"Запустить расширенную очистку?","Мастер Windows обработает все диски по сохранённому списку категорий. Проверьте его перед запуском.","Запустить"))return null;
                    return new Outcome(await Task.Run(()=>Worker.Elevated(f.Id)));
                }
                bool fw=f.Id=="firmware";
                if(!Sheet.Confirm(this,f.Title,(fw?L.T("После перезагрузки откроется меню UEFI."):L.T("В среде восстановления выберите «Поиск и устранение неисправностей → Дополнительные параметры → Параметры загрузки → Перезагрузить → 4»."))+
                    L.T(" Сохраните работу. Компьютер будет перезагружен сейчас."),L.T("Перезагрузить")))return null;
                return new Outcome(await Task.Run(()=>Worker.Elevated(f.Id)));
            });
        }
    }
}
