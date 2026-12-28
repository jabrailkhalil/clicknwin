using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Clicknwin {
    internal static partial class RemovalTraces {
        internal sealed class ProductProfile {
            internal RemovalTrace Trace;
            internal string Target;
            internal string[] Evidence;
        }
        // Settings stored under a different brand are common. Only accept the exact product
        // (optionally with a version), with an unchanged, exclusive link to its executable.
        static ProductProfile InspectProfile(RegistryKey root,RemovalTrace trace,InstalledApp app){
            var evidence=new List<string>();
            string exe=null;bool exactDirectory=false;
            using(var key=root.OpenSubKey(trace.Path)){
                if(key==null||key.GetSubKeyNames().Any(x=>!new[]{"Settings","Paths","Install","Configuration"}.Contains(x,StringComparer.OrdinalIgnoreCase)))return null;
                foreach(string child in new[]{""}.Concat(key.GetSubKeyNames().OrderBy(x=>x))){
                    using(var part=root.OpenSubKey(trace.Path+(child==""?"":"\\"+child))){
                        if(part==null||child!=""&&part.SubKeyCount!=0||part.ValueCount>100)return null;
                        evidence.Add(child);
                        foreach(var n in part.GetValueNames().OrderBy(x=>x)){
                            var value=part.GetValue(n,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                            if(!(value is string||value is int||value is long)||Convert.ToString(value).Length>4096)return null;
                            evidence.Add(n);evidence.Add(part.GetValueKind(n).ToString());evidence.Add(Convert.ToString(value));
                            if(Same(n,"ProductName")||Same(n,"DisplayName")){
                                if(Fold(Product(value as string))!=Fold(Product(app.Name)))return null;
                            }
                            if(!new[]{"Path","ExePath","Executable","ApplicationPath","AppPath","InstallDir","InstallPath","InstallLocation","ExecutablePath"}.Contains(n,StringComparer.OrdinalIgnoreCase))continue;
                            var file=Convert.ToString(part.GetValue(n)).Trim().Trim('"').TrimEnd('\\');
                            if(!UninstallCatalog.ValidLocal(file)||!Within(file,app.Folder))return null;
                            if(Same(file,app.Folder))exactDirectory=true;
                            if(!file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))continue;
                            if(exe!=null&&!Same(file,exe))return null;
                            Platform.EnsureNormal(file);
                            exe=file;
                        }
                    }
                }
            }
            if(exe==null&&exactDirectory)exe=app.Folder;
            return exe==null?null:new ProductProfile{Trace=trace,Target=exe,Evidence=evidence.ToArray()};
        }
        static List<ProductProfile> CaptureProfiles(InstalledApp app){
            var result=new List<ProductProfile>();
            string slug=Fold(Product(app.Name));
            foreach(bool machine in new[]{false,true}){
                if(machine&&!app.Machine)continue;
                using(var root=UninstallCatalog.Hive(machine,false)){
                    foreach(string parent in new[]{@"SOFTWARE",@"SOFTWARE\WOW6432Node"}){
                        try{
                            foreach(string owner in Owners(root,parent)){
                                if(!Segment(owner)||SystemRoots.Contains(Fold(owner)))continue;
                                try{
                                    string path=parent+"\\"+owner;
                                    var paths=Owners(root,path).Where(n=>Segment(n)&&Fold(Product(n))==slug).Select(n=>path+"\\"+n);
                                    if(Fold(Product(owner))==slug&&Fold(app.Vendor)!=slug)paths=paths.Concat(new[]{path});
                                    foreach(string candidate in paths){
                                        var entry=InspectProfile(root,new RemovalTrace(machine,candidate),app);
                                        if(entry!=null&&(Same(entry.Target,app.Folder)?Directory.Exists(entry.Target):File.Exists(entry.Target)))result.Add(entry);
                                    }
                                }catch(Exception){/* Inaccessible or ambiguous vendor. */}
                            }
                        }catch(Exception){/* No positive evidence. */}
                    }
                }
            }
            return result;
        }
        static void ResidualProfiles(InstalledApp app,List<RemovalTrace> approved){
            if(app.Profiles==null)return;
            foreach(var before in app.Profiles){
                var trace=before.Trace;
                // Older direct checks must not downgrade a previously proven ownership check.
                approved.RemoveAll(t=>Same(t.Location,trace.Location));
                try{
                    using(var root=UninstallCatalog.Hive(trace.Machine,false)){
                        var now=InspectProfile(root,trace,app);
                        if(now==null||now.Target!=before.Target||!now.Evidence.SequenceEqual(before.Evidence))continue;
                        try{File.GetAttributes(now.Target);continue;}
                        catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
                        approved.Add(trace);
                    }
                }catch(Exception){/* Keep on error. */}
            }
        }
    }
}
