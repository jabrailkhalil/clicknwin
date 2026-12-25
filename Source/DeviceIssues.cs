using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace Clicknwin {
    // Read PnP status locally. Device instance paths and serial numbers are not requested.
    internal sealed class DeviceIssues {
        readonly List<string> errors=new List<string>();
        int checkedCount,disabled,absent,unknown;
        static string Explain(uint code){
            switch(code){
                case 1:return "Устройство настроено неправильно.";
                case 10:return "Устройство не удалось запустить.";
                case 12:return "Недостаточно свободных ресурсов.";
                case 14:return "Для завершения настройки нужна перезагрузка.";
                case 18:return "Windows сообщает, что драйвер нужно переустановить.";
                case 28:return "Драйвер не установлен.";
                case 31:return "Windows не удалось загрузить нужные драйверы.";
                case 43:return "Устройство сообщило об ошибке, и Windows остановила его.";
                case 52:return "Windows не удалось проверить цифровую подпись драйвера.";
                default:return "Подробности доступны в свойствах устройства.";
            }
        }
        internal void Add(string name,bool? present,uint? code){
            if(present==false||code==45){absent++;return;}
            if(code==22){disabled++;return;}
            // Code 24 can also mean missing drivers. Never infer an active fault from it alone.
            if(!present.HasValue||!code.HasValue||code==24){unknown++;return;}
            checkedCount++;
            if(code==0)return;
            string label=String.IsNullOrWhiteSpace(name)?"Без названия":name.Trim().Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
            errors.Add(label+"  ·  Код "+code.Value+"  ·  "+Explain(code.Value));
        }
        internal string Summary(){
            if(checkedCount+disabled+absent+unknown==0)
                throw new IOException("Windows не вернула список устройств. Проверьте Диспетчер устройств в разделе «Драйверы».");
            var text=new StringBuilder();
            if(checkedCount==0)text.AppendLine("Нет подключённых устройств с подтверждённым состоянием.");
            else text.AppendLine("Проверено устройств — "+checkedCount+". С ошибками — "+errors.Count+".");
            if(errors.Count!=0){
                text.AppendLine();
                errors.Sort(StringComparer.CurrentCultureIgnoreCase);
                foreach(var line in errors)text.AppendLine(line);
                text.AppendLine();
                text.AppendLine("Чтобы узнать подробности, откройте «Драйверы» → «Диспетчер устройств» и дважды нажмите на устройство.");
            }
            if(disabled+absent+unknown>0){
                text.AppendLine();
                text.AppendLine("В проверку не вошли");
                if(disabled>0)text.AppendLine("Отключены в Windows — "+disabled+".");
                if(absent>0)text.AppendLine("Нет подключения — "+absent+".");
                if(unknown>0)text.AppendLine("Не удалось подтвердить состояние — "+unknown+".");
            }
            return text.ToString().TrimEnd();
        }
        internal static string Report(){
            var result=new DeviceIssues();
            try{
                using(var query=new ManagementObjectSearcher("SELECT Name, Present, ConfigManagerErrorCode FROM Win32_PnPEntity")){
                    query.Options.Timeout=TimeSpan.FromSeconds(10);
                    query.Options.Rewindable=false;
                    using(var devices=query.Get())foreach(ManagementBaseObject item in devices)using(item){
                        result.Add(item["Name"] as string,item["Present"] as bool?,item["ConfigManagerErrorCode"] as uint?);
                    }
                }
            }catch(Exception e){
                if(!(e is ManagementException||e is COMException||e is UnauthorizedAccessException||e is TimeoutException))throw;
                throw new IOException("Не удалось прочитать состояние устройств в Windows. Откройте «Драйверы» → «Диспетчер устройств». "+e.Message,e);
            }
            return result.Summary();
        }
    }
}
