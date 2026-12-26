using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Clicknwin {
    internal sealed class PackageShelf {
        internal string Id,Group,Name;
        internal const string Ide="Xynapse";
        internal const string Setup="https://github.com/jabrailkhalil/xynapse/releases/download/v1.108.1/XynapseSetup-x64-1.108.1.exe";
        internal const string Digest="4901860A979233B5E5042B4440CEB9DBBBCE446513107DE272D0620A14043E0A";
        internal static string Title{get{return L.S("Каталог","Catalog","目录");}}
        internal static string GroupName(string id){
            switch(id){
                case "Extensions":return L.S("Дополнения","More tools","扩展工具");
                case "Utilities":return L.T("Утилиты");
                case "Development":return L.S("Разработка","Development","开发");
                case "Pro Tools":return L.S("Профессиональные","Pro tools","专业工具");
                case "Document":return L.S("Документы","Documents","文档");
                case "Games":return L.S("Игры","Games","游戏");
                case "Browsers":return L.S("Браузеры","Browsers","浏览器");
                case "Communications":return L.S("Общение","Communication","通讯");
                case "Multimedia Tools":return L.S("Мультимедиа","Multimedia","多媒体");
                case "Microsoft Tools":return "Microsoft";
                case "Selfhosted Tools":return L.S("Серверы","Self-hosted","自托管");
                default:return L.S("Все категории","All categories","全部类别");
            }
        }
        internal static readonly PackageShelf[] All=Read();
        static PackageShelf[] Read(){
            var list=new List<PackageShelf>{new PackageShelf{Id=Ide,Name=Ide,Group="Development"}};
            // Static, MIT-licensed catalog snapshot. No remote scripts or installer arguments.
            foreach(var ln in Encoding.UTF8.GetString(Platform.Resource("WinUtilApps.tsv")).Split('\n')){
                var t=ln.Trim().Split('\t');
                if(t.Length!=3||!Regex.IsMatch(t[0],@"\A(?:[a-zA-Z0-9][a-zA-Z0-9_+.\-]{1,179}|msstore:[A-Za-z0-9]{12})\z"))continue;
                list.Add(new PackageShelf{Id=t[0],Group=t[1],Name=t[2]});
            }
            Action<string,string> extra=(id,title)=>list.Add(new PackageShelf{Id=id,Name=title,Group="Extensions"});
            extra("Ditto.Ditto","Ditto · "+L.S("История буфера","Clipboard history","剪贴板历史"));
            extra("RandyRants.SharpKeys","SharpKeys · "+L.S("Переназначение клавиш","Key remapping","键位重映射"));
            extra("CrystalRich.LockHunter","LockHunter · "+L.S("Занятые файлы","Locked files","被占用的文件"));
            extra("NirSoft.Volumouse","Volumouse · "+L.S("Громкость колёсиком","Volume by scrolling","滚轮音量"));
            extra("Brio.FolderSize","Folder Size · "+L.S("Размеры папок","Folder sizes","文件夹大小"));
            extra("winaero.tweaker","Winaero Tweaker");
            return list.ToArray();
        }
        internal static IEnumerable<PackageShelf> Filter(string query,string group){
            var words=query.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            return All.Where(p=>(group==null||p.Group==group)&&words.All(w=>(p.Id+" "+p.Name+" "+p.Hint+" "+p.Group+" "+GroupName(p.Group)).IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0));
        }
        internal string Hint{
            get{
                if(Id=="Microsoft.PowerToys")return L.S("Набор утилит · клавиши, окна, переименование","Utility suite · keys, windows and rename","实用工具集 · 按键、窗口、重命名");
                if(Id==Ide)return L.S("Среда разработки с ИИ · открытый код","Open-source IDE with AI assistance","开源 AI 开发环境");
                return null;
            }
        }
        internal static string FindIde(){
            foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)}){
                if(String.IsNullOrEmpty(root))continue;
                foreach(string relative in new[]{@"Programs\Xynapse\Xynapse.exe",@"Xynapse\Xynapse.exe"}){
                    var exe=Path.Combine(root,relative);
                    if(File.Exists(exe))return exe;
                }
            }
            try{
                foreach(var app in UninstallCatalog.Desktop(System.Threading.CancellationToken.None).Apps){
                    if(!Regex.IsMatch(app.Name,@"^Xynapse(?:$|\s)",RegexOptions.IgnoreCase)||!UninstallCatalog.ValidLocal(app.Folder))continue;
                    var exe=Path.Combine(app.Folder,"Xynapse.exe");
                    if(File.Exists(exe))return exe;
                }
            }catch(Exception){}
            return null;
        }
        internal static bool Verified(Stream file){
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")==Digest;
        }
        internal static void InstallIde(){
            if(FindIde()!=null)return;
            if(!Environment.Is64BitOperatingSystem)throw new PlatformNotSupportedException("Windows x64");
            string dir=Path.Combine(Platform.UserStore,"Downloads");
            Platform.EnsureNormal(dir);Directory.CreateDirectory(dir);
            string file=Path.Combine(dir,"XynapseSetup-"+Guid.NewGuid().ToString("N")+".exe");
            try{
                DirectInstall.Download(Setup,file);
                var watch=InstallationLedger.Begin(Ide);
                using(var guard=File.OpenRead(file)){
                    if(!Verified(guard))throw new IOException(L.T("Контрольная сумма файла не совпала. Установка остановлена."));
                    using(var process=Process.Start(new ProcessStartInfo(file){UseShellExecute=true,WorkingDirectory=dir})){
                        if(process==null)throw new IOException(Ide);
                        process.WaitForExit();if(process.ExitCode!=0)throw new IOException(Ide+" · "+process.ExitCode);
                    }
                }
                if(FindIde()==null)throw new IOException(L.S("Не удалось подтвердить установку Xynapse. Проверьте путь.","Could not confirm Xynapse installation. Check its location.","无法确认安装，请检查 Xynapse 的路径。"));
                if(watch!=null)watch.Finish();
            }finally{try{File.Delete(file);}catch(IOException){}}
        }
    }
}
