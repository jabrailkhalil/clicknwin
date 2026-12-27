using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml;
using Microsoft.Win32.SafeHandles;

namespace Clicknwin {
    internal sealed partial class CacheSweep {
        internal NvidiaCleanup Nvidia;
        // A locked package is a status row only. Never transfer an incomplete
        // file list into the cleanup queue or count it as reclaimable space.
        internal bool DriverWaiting {get{return Id==NvidiaCleanup.Id&&Busy&&Nvidia==null;}}
        internal static CacheSweep DriverInUse(){
            return new CacheSweep(NvidiaCleanup.Id,
                L.S("Установочные файлы NVIDIA","NVIDIA installation files","NVIDIA 安装文件"),
                L.S("Файлы заняты. Дождитесь окончания установки или проверки и нажмите F5.",
                    "Files are in use. Wait for installation or verification to finish, then press F5.",
                    "文件正被占用。请等待安装或验证完成后按 F5。"),"\uE7F4"){Busy=true,Manual=true};
        }
        internal static CacheSweep DriverCopies(NvidiaCleanup package){
            var item=new CacheSweep(NvidiaCleanup.Id,L.S("Распакованный драйвер NVIDIA","Extracted NVIDIA driver","已解压的 NVIDIA 驱动程序")+" "+package.Version,
                L.T("После установки остались распакованные файлы. Сам драйвер и установщик сохранятся. Чтобы вернуть старую версию, может понадобиться интернет."),
                    "\uE7F4",NvidiaCleanup.Processes){Manual=true,Nvidia=package};
            item.Files.AddRange(package.Payload.Files);
            item.Size=package.Payload.Bytes;item.Busy=item.Running();
            return item;
        }
    }

    // Only the unpacked duplicate of a current, fully downloaded Game Ready driver.
    // The original SFX, NVIDIA App updates, previous drivers, Installer2, DriverStore
    // and NVIDIA's status records are never deletion targets.
    internal sealed partial class NvidiaCleanup {
        internal const string Id="nvidia-extracted";
        internal const string Processes="NVIDIA App,NVIDIA GeForce Experience,setup,setuphost,nvsetup,NVNetworkService,msiexec";
        internal readonly TempScan Payload=new TempScan();
        readonly List<string> directories=new List<string>();
        readonly List<TempFile> guards=new List<TempFile>();
        internal string Version,Root;
        internal TempFile Archive;
        static readonly string Tar=Path.Combine(Platform.SystemDir,"tar.exe");
        static string Changed {get{return L.S("Пакет NVIDIA изменился или занят. Обновите список.","NVIDIA package changed or is in use. Refresh the list.","NVIDIA 安装包已更改或正在使用，请刷新列表。");}}
        static string Mismatch {get{return L.S("Установщик NVIDIA не удалось сверить с распакованными файлами. Они сохранены.","Could not match the extracted files to the NVIDIA installer. The files were kept.","无法确认解压文件与 NVIDIA 安装程序一致，已保留文件。");}}
        sealed class Download {
            public int state{get;set;} public double percentComplete{get;set;}
            public long totalBytes{get;set;} public long downloadedBytes{get;set;} public int? errorCode{get;set;}
            public string taskId{get;set;} public string fileLocation{get;set;} public string version{get;set;}
            public Component downloadTypeInfo{get;set;} public string ufApiCallSessionId{get;set;}
        }
        sealed class Component {public string componentName{get;set;}}
        sealed class Extract {
            public string componentName{get;set;} public string taskId{get;set;}
            public string ufApiCallSessionId{get;set;}
            public string postProcessingInput{get;set;} public string taskOutput{get;set;}
            public int status{get;set;} public Step[] actions{get;set;}
        }
        sealed class Step {public string output{get;set;} public int status{get;set;} public StepConfig postProcessingActionConfig{get;set;}}
        sealed class StepConfig {public string name{get;set;}}
        static string ActiveVersion(){
            var options=new EnumerationOptions{Timeout=TimeSpan.FromSeconds(3),Rewindable=false};
            using(var query=new ManagementObjectSearcher("root\\cimv2","SELECT DriverVersion,PNPDeviceID,ConfigManagerErrorCode FROM Win32_VideoController WHERE PNPDeviceID LIKE 'PCI%VEN_10DE%'",options))
            using(var adapters=query.Get()){
                string active=null;
                foreach(ManagementObject device in adapters)using(device){
                    System.Version version;
                    if(!Convert.ToString(device["PNPDeviceID"]).StartsWith(@"PCI\VEN_10DE&",StringComparison.OrdinalIgnoreCase)||
                        device["ConfigManagerErrorCode"]==null||Convert.ToInt32(device["ConfigManagerErrorCode"])!=0||
                        !System.Version.TryParse(Convert.ToString(device["DriverVersion"]),out version)||version.Revision<0||version.Revision>9999)return null;
                    string digits=(version.Build%10).ToString()+version.Revision.ToString("D4");
                    string result=digits.Insert(3,".");
                    if(active!=null&&active!=result)return null;
                    active=result;
                }
                return active;
            }
        }
        internal static CacheSweep Current(CancellationToken ct){return ScanCurrent(ct,false);}
        internal static CacheSweep ScanCurrent(CancellationToken ct,bool showBusy){
            try{
                string data=Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                if(String.IsNullOrEmpty(data)||!File.Exists(Tar))return null;
                string framework=Path.Combine(data,@"NVIDIA Corporation\NVIDIA App\UpdateFramework");
                if(!File.Exists(Path.Combine(framework,@"status\grd\postprocessing.json")))return null;
                ct.ThrowIfCancellationRequested();
                var result=ReadPackage(framework,ActiveVersion(),ct,showBusy);
                if(result!=null&&result.Nvidia!=null){
                    string sys=Path.Combine(result.Nvidia.Root,@"Display.Driver\nvlddmkm.sys");
                    var v=FileVersionInfo.GetVersionInfo(sys);
                    string digits=(v.FileBuildPart%10).ToString()+v.FilePrivatePart.ToString("D4");
                    if(digits.Insert(3,".")!=result.Nvidia.Version)return null;
                }
                return result;
            }catch(OperationCanceledException){throw;}
            catch(Exception){return null;} // An optional driver probe must not block other categories.
        }
        static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        static void Require(bool ok){if(!ok)throw new IOException(Changed);}
        sealed class PackageLockedException:IOException {}
        static TempFile Sample(FileInfo f,DateTime cutoff){
            var sample=new TempFile();
            Require(f.Exists&&f.CreationTimeUtc<cutoff&&f.LastWriteTimeUtc<cutoff&&
                (f.Attributes&(TempFile.Unsafe|FileAttributes.Hidden))==0);
            var outcome=sample.Capture(f,false);
            if(outcome==TempFile.Probe.Locked)throw new PackageLockedException();
            Require(outcome==TempFile.Probe.Ready);
            return sample;
        }
        T Status<T>(string dir,string name,DateTime cutoff) where T:class{
            var file=Sample(new FileInfo(Path.Combine(dir,name)),cutoff);
            Require(file.Length>0&&file.Length<65536);
            guards.Add(file);
            using(var h=file.Hold(false))
            using(var stream=new FileStream(h,FileAccess.Read))
            using(var reader=new StreamReader(stream,Encoding.UTF8,true)){
                var json=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=16};
                var items=json.Deserialize<T[]>(reader.ReadToEnd());
                Require(items!=null&&items.Length==1&&items[0]!=null);
                return items[0];
            }
        }
        // Separate parser so tests can supply an isolated profile. No path is accepted
        // from the command line, and no path from JSON is used without reconstruction.
        internal static CacheSweep Inspect(string framework,string installed,CancellationToken ct){
            return ReadPackage(framework,installed,ct,false);
        }
        static CacheSweep ReadPackage(string framework,string installed,CancellationToken ct,bool showBusy){
            ct.ThrowIfCancellationRequested();
            try{
                if(!Regex.IsMatch(installed??"",@"\A[0-9]{3}\.[0-9]{2}\z"))return null;
                framework=Path.GetFullPath(framework);
                if(framework.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(framework)).DriveType!=DriveType.Fixed)return null;
                string status=Path.Combine(framework,@"status\grd");
                Platform.EnsureNormal(status);
                Require(TempFile.DirectoryMatches(status));
                var pack=new NvidiaCleanup{Version=installed};
                var cutoff=DateTime.UtcNow.AddDays(-14);
                var d=pack.Status<Download>(status,"download.json",cutoff);
                var x=pack.Status<Extract>(status,"postprocessing.json",cutoff);
                Require(d.state==8&&d.percentComplete==100&&d.errorCode==0&&d.downloadedBytes==d.totalBytes&&d.totalBytes>0&&
                    d.version==installed&&Regex.IsMatch(d.taskId??"",@"\A[0-9a-fA-F]{32}\z")&&d.downloadTypeInfo!=null&&d.downloadTypeInfo.componentName=="grd");
                Require(x.componentName=="grd"&&x.taskId==d.taskId&&x.ufApiCallSessionId==d.ufApiCallSessionId&&x.status==1&&x.actions!=null&&x.actions.Length==1&&
                    x.actions[0]!=null&&x.actions[0].status==2&&x.actions[0].postProcessingActionConfig!=null&&
                    x.actions[0].postProcessingActionConfig.name=="extract");
                string grd=Path.Combine(framework,@"ota-artifacts\grd");
                string archiveDir=Path.Combine(grd,d.taskId);
                pack.Root=Path.Combine(grd,"post-processing",d.taskId);
                Require(!CacheExclusions.Current().Intersects(pack.Root));
                Platform.EnsureNormal(archiveDir);Platform.EnsureNormal(pack.Root);
                Require(TempFile.DirectoryMatches(archiveDir)&&TempFile.DirectoryMatches(pack.Root));
                var name=Path.GetFileName(d.fileLocation);
                Require(Regex.IsMatch(name??"",@"\A"+Regex.Escape(installed)+@"-[a-zA-Z0-9_-]+\.exe\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant));
                string source=Path.Combine(archiveDir,name);
                Require(Same(d.fileLocation,source)&&Same(x.postProcessingInput,source)&&Same(x.taskOutput,Path.Combine(pack.Root,"setup.exe"))&&Same(x.actions[0].output,x.taskOutput));
                pack.Archive=Sample(new FileInfo(source),cutoff);
                Require(pack.Archive.Length==d.totalBytes);pack.guards.Add(pack.Archive);
                pack.Collect(cutoff,ct);
                return CacheSweep.DriverCopies(pack);
            }catch(OperationCanceledException){throw;}
            catch(IOException e){
                if(showBusy&&(e is PackageLockedException||e.HResult==unchecked((int)0x80070020)||e.HResult==unchecked((int)0x80070021)))
                    return CacheSweep.DriverInUse();
            }
            catch(UnauthorizedAccessException){}catch(ArgumentException){}
            catch(InvalidOperationException){}catch(FormatException){}catch(OverflowException){}
            catch(XmlException){}catch(NotSupportedException){}
            return null;
        }
        void Collect(DateTime cutoff,CancellationToken ct){
            var queue=new Stack<string>();queue.Push(Root);
            while(queue.Count>0){
                ct.ThrowIfCancellationRequested();
                string path=queue.Pop();
                Require(TempFile.DirectoryMatches(path)&&directories.Count<512);
                directories.Add(path);
                bool hasEntries=false;
                foreach(var entry in new DirectoryInfo(path).EnumerateFileSystemInfos()){
                    ct.ThrowIfCancellationRequested();
                    hasEntries=true;
                    Require((entry.Attributes&(TempFile.Protected|FileAttributes.Hidden))==0);
                    if(entry is DirectoryInfo){
                        Require(queue.Count<512);
                        queue.Push(entry.FullName);continue;
                    }
                    if(Same(path,Root))Require(new[]{"EULA.txt","ListDevices.txt","setup.cfg","setup.exe"}.Contains(entry.Name,StringComparer.OrdinalIgnoreCase));
                    Require(Payload.Files.Count<4096);
                    Payload.Files.Add(Sample((FileInfo)entry,cutoff));
                }
                Require(hasEntries); // Never remove an unrelated empty directory.
            }
            foreach(string relative in new[]{"setup.exe","setup.cfg",@"Display.Driver\nvlddmkm.sys"})
                Require(Payload.Files.Any(f=>Same(f.Path,Path.Combine(Root,relative))&&f.Length>0));
            using(var xml=XmlReader.Create(Path.Combine(Root,"setup.cfg"),new XmlReaderSettings{
                    XmlResolver=null,DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=512*1024})){
                Require(xml.MoveToContent()==XmlNodeType.Element&&xml.Name=="setup"&&xml.GetAttribute("version")==Version);
                while(xml.Read())ct.ThrowIfCancellationRequested();
            }
        }
    }
}
