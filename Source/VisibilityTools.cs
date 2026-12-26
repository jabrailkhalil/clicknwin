using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace Clicknwin {
    internal static class VisibilityTools {
        const string Owner="clicknwin.Visibility";
        const string Value="NoOpenWith";
        const string Component="SystemComponent";
        internal const string Apps=@"Software\Classes\Applications";
        internal const string Programs=@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        internal static RegistryKey User=Registry.CurrentUser,Classes=Registry.ClassesRoot,Machine=Registry.LocalMachine;
        static bool Missing(RegistryKey k,string name){return k==null || !k.GetValueNames().Contains(name,StringComparer.OrdinalIgnoreCase);}
        static bool Owned(RegistryKey k,string value){
            if(k==null)return false;
            return value==Value?Object.Equals(k.GetValue(Owner),Value) && Object.Equals(k.GetValue(Value),""):
                (Object.Equals(k.GetValue(Owner),"absent")||Object.Equals(k.GetValue(Owner),"zero")) && Object.Equals(k.GetValue(Component),1);
        }
        internal static Dictionary<string,bool> Choices(){
            var result=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
            using(var apps=Classes.OpenSubKey("Applications")){
                if(apps==null)return result;
                foreach(string id in apps.GetSubKeyNames().OrderBy(x=>x,StringComparer.CurrentCultureIgnoreCase)){
                    if(!id.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))continue;
                    try{
                        using(var source=apps.OpenSubKey(id))
                        using(var key=User.OpenSubKey(Apps+"\\"+id))
                        using(var command=apps.OpenSubKey(id+@"\shell\open\command")){
                            if(Owned(key,Value))result[id]=true;
                            else if(command!=null && !String.IsNullOrWhiteSpace(command.GetValue("") as string) && Missing(source,Value) && Missing(key,Value) && Missing(key,Owner))result[id]=false;
                        }
                    }catch(UnauthorizedAccessException){}
                }
            }
            return result;
        }
        internal static void OpenWith(string id,bool hidden){
            if(id==null||id.IndexOfAny(new[]{'\\','/','\0'})>=0)throw new ArgumentException();
            bool was;
            if(!Choices().TryGetValue(id,out was))throw new IOException(L.T("Регистрация программы изменилась. Обновите список."));
            if(was==hidden)return;
            string path=Apps+"\\"+id;
            using(var key=User.CreateSubKey(path)){
                if(hidden){
                    if(!Missing(key,Value)||!Missing(key,Owner))throw new IOException(L.T("Эту программу уже скрыли."));
                    key.SetValue(Owner,Value);
                    try{key.SetValue(Value,"");}catch{key.DeleteValue(Owner,false);throw;}
                }else{
                    if(!Owned(key,Value))throw new IOException(L.T("Параметр изменён другой программой."));
                    key.DeleteValue(Value);key.DeleteValue(Owner);
                }
            }
            using(var key=User.OpenSubKey(path))if(Owned(key,Value)!=hidden)throw new IOException(L.T("Изменения не сохранились."));
            if(Classes==Registry.ClassesRoot){
                Platform.SHChangeNotify(0x08000000,0,null,IntPtr.Zero);
                using(var effective=Classes.OpenSubKey(@"Applications\"+id))
                    if(Missing(effective,Value)==hidden)throw new IOException(L.T("Проверьте системную регистрацию ")+id+L.T(". Windows вернула другое значение."));
            }
        }
        static bool Runtime(RegistryKey key){
            if(key==null || !Object.Equals(key.GetValue("Publisher"),"Microsoft Corporation"))return false;
            var name=key.GetValue("DisplayName","") as string;
            return name!=null && name.StartsWith("Microsoft Visual C++ ",StringComparison.OrdinalIgnoreCase) && name.IndexOf("Redistributable",StringComparison.OrdinalIgnoreCase)>=0;
        }
        static bool Editable(RegistryKey key){
            return Runtime(key) && (Owned(key,Component)||Missing(key,Owner)&&(Missing(key,Component)||Object.Equals(key.GetValue(Component),0)));
        }
        internal static Dictionary<string,bool> Runtimes(){
            var list=new Dictionary<string,bool>();
            foreach(string prefix in new[]{Programs,Programs.Replace(@"SOFTWARE\",@"SOFTWARE\WOW6432Node\")})
                using(var items=Machine.OpenSubKey(prefix)){
                    if(items==null)continue;
                    foreach(string part in items.GetSubKeyNames())using(var k=items.OpenSubKey(part)){
                        if(Editable(k))list[prefix+"\\"+part]=Owned(k,Component);
                    }
                }
            return list;
        }
        internal static string SetRuntimes(bool hide){
            var done=new List<string>();
            foreach(var pair in Runtimes().Where(p=>p.Value!=hide)){
                using(var k=Machine.OpenSubKey(pair.Key,true)){
                    if(!Editable(k) || Owned(k,Component)==hide)throw new IOException(L.T("Регистрация Visual C++ изменилась. Проверьте список ещё раз."));
                    if(hide){
                        k.SetValue(Owner,Missing(k,Component)?"absent":"zero");
                        try{k.SetValue(Component,1);}catch{k.DeleteValue(Owner,false);throw;}
                    }else{
                        if(Object.Equals(k.GetValue(Owner),"zero"))k.SetValue(Component,0);
                        else k.DeleteValue(Component);
                        k.DeleteValue(Owner);
                    }
                    if(!Editable(k)||Owned(k,Component)!=hide)throw new IOException(L.T("Не удалось подтвердить видимость библиотеки."));
                    done.Add((string)k.GetValue("DisplayName"));
                }
            }
            return (hide?L.T("Скрыто записей"):L.T("Возвращено записей"))+": "+done.Count+L.T(". Закройте и снова откройте «Установленные приложения».\r\n")+String.Join("\r\n",done);
        }
    }

    internal partial class Shell {
        void VisibilityPage(Feature f){
            RunAction(f.Title,async()=>{
                if(f.Id=="vc-visibility"){
                    var apps=await Task.Run(()=>VisibilityTools.Runtimes());
                    int hidden=apps.Values.Count(x=>x);
                    if(apps.Count==0)return new Outcome(L.T("Подходящие пакеты Visual C++ не найдены."),null,true);
                    var choices=new List<string>();
                    if(apps.Count>hidden)choices.Add(L.T("Скрыть видимые записи (")+(apps.Count-hidden)+")");
                    if(hidden!=0)choices.Add(L.T("Вернуть скрытые через Click’n’Win (")+hidden+")");
                    int pick=PickOne(f.Title,L.T("Это изменит список приложений для всех пользователей. Библиотеки останутся установленными. Внутренние компоненты Windows пропускаются."),choices.ToArray(),L.T("Применить"),-1);
                    if(pick<0)return null;
                    string result=await Task.Run(()=>Worker.Elevated(pick==0 && apps.Count>hidden?"vc-hide":"vc-show"));
                    return new Outcome(result,null,true);
                }
                var entries=await Task.Run(()=>VisibilityTools.Choices());
                if(entries.Count==0)return new Outcome(L.T("Подходящих классических программ не найдено."),null,true);
                var w=new Sheet(this,f.Title,L.T("Отметьте программы, которые хотите скрыть из общего списка. Снимите отметку, чтобы вернуть их. Рекомендации Windows для известных расширений могут сохраниться."),true);
                var boxes=entries.Select(p=>Choice(p.Key,p.Value)).ToArray();
                foreach(var b in boxes)w.Body.Children.Add(b);
                var ids=entries.Keys.ToArray();
                w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
                var apply=w.ActionButton(L.T("Применить"),true,true);apply.IsEnabled=false;
                foreach(var b in boxes)V.OnCheck(b,()=>apply.IsEnabled=boxes.Where((v,i)=>v.IsChecked!=entries[ids[i]]).Any());
                if(w.ShowDialog()!=true)return null;
                var edits=ids.Where((id,i)=>entries[id]!=boxes[i].IsChecked).ToArray();
                await Task.Run(()=>{foreach(var id in edits)VisibilityTools.OpenWith(id,!entries[id]);});
                return new Outcome(L.T("Изменено программ в «Открыть с помощью» — ")+edits.Length+".");
            });
        }
    }
}
