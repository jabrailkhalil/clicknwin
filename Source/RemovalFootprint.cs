using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Clicknwin {
    // Capture associations while the executable still exists. Display names alone
    // are not evidence of ownership. This record survives only the current wizard.
    internal static partial class RemovalTraces {
        internal sealed class Binding {
            internal RemovalTrace Trace;
            internal string Target,Command,Extra;
            internal bool OpenWith;
        }
        static readonly string[] Registrations={
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths",
            @"SOFTWARE\Classes\Applications",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths",
            @"SOFTWARE\Classes"
        };
        static bool SingleChild(RegistryKey key,string child){
            return key!=null&&key.ValueCount==0&&key.SubKeyCount==1&&Same(key.GetSubKeyNames()[0],child);
        }
        static Binding InspectBinding(RegistryKey root,RemovalTrace trace,bool openWith,string folder){
            string raw,target,extra="";
            using(var key=root.OpenSubKey(trace.Path)){
                if(key==null)return null;
                if(openWith){
                    bool protocol=Same(Path.GetDirectoryName(trace.Path),Registrations[3]);
                    if(protocol){
                        if(key.SubKeyCount!=1||!Same(key.GetSubKeyNames()[0],"shell")||
                           key.ValueCount!=2||!Object.Equals(key.GetValue("URL Protocol"),""))return null;
                        extra=key.GetValue("") as string;
                        if(!Same(extra,"URL:"+Path.GetFileName(trace.Path)))return null;
                    }else if(!SingleChild(key,"shell"))return null;
                    using(var shell=key.OpenSubKey("shell"))if(!SingleChild(shell,"open"))return null;
                    using(var open=key.OpenSubKey(@"shell\open"))if(!SingleChild(open,"command"))return null;
                    using(var cmd=key.OpenSubKey(@"shell\open\command")){
                        if(cmd==null||cmd.ValueCount!=1||cmd.SubKeyCount!=0)return null;
                        raw=cmd.GetValue("") as string;
                    }
                    if(String.IsNullOrEmpty(raw)||raw[0]!='"')return null;
                    int stop=raw.IndexOf('"',1);
                    if(stop<2||(stop+1<raw.Length&&raw[stop+1]!=' '))return null;
                    target=raw.Substring(1,stop-1);
                    if(!protocol&&!Same(Path.GetFileName(trace.Path),Path.GetFileName(target)))return null;
                }else{
                    if(key.SubKeyCount!=0||key.GetValueNames().Any(n=>n!=""&&!Same(n,"Path")))return null;
                    raw=key.GetValue("") as string;
                    if(String.IsNullOrEmpty(raw))return null;
                    target=raw.Trim('"');
                    if(key.ValueCount>1){
                        extra=key.GetValue("Path") as string;
                        if(String.IsNullOrWhiteSpace(extra)||extra.Contains(";")||!Within(extra.TrimEnd('\\'),folder)||
                           !UninstallCatalog.ValidLocal(extra.TrimEnd('\\')))return null;
                    }
                }
            }
            if(!target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||!Within(target,folder)||
               !UninstallCatalog.ValidLocal(target))return null;
            Platform.EnsureNormal(target);
            return new Binding{Trace=trace,Target=target,Command=raw,Extra=extra,OpenWith=openWith};
        }
        internal static void Capture(InstalledApp app){
            app.Bindings=null;app.RunBefore=null;app.Profiles=null;
            app.CacheBefore=OrphanData.Observe(app);
            if(app.Store||app.History||String.IsNullOrEmpty(app.Folder))return;
            try{
                var all=UninstallCatalog.Desktop(CancellationToken.None);
                if(all.Partial||!all.Apps.Any(p=>p.Same(app))||!Eligible(app,all.Apps)||!OwnFolder(app,all.Apps))return;
                Platform.EnsureNormal(app.Folder);
                app.RunBefore=CaptureRun(app.Folder);
                app.Profiles=CaptureProfiles(app);
                var captured=new List<Binding>();
                foreach(bool machine in new[]{false,true}){
                    if(machine&&!app.Machine)continue;
                    using(var root=UninstallCatalog.Hive(machine,false)){
                        foreach(string parent in Registrations){
                            if(!machine&&parent.Contains("WOW6432Node"))continue;
                            using(var group=root.OpenSubKey(parent)){
                                if(group==null)continue;
                                foreach(string leaf in group.GetSubKeyNames()){
                                    bool protocol=parent==Registrations[3];
                                    if(!Segment(leaf))continue;
                                    if(protocol){
                                        if(leaf.StartsWith(".")||Fold(leaf)!=Fold(Product(app.Name)))continue;
                                    }else if(!leaf.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))continue;
                                    try{
                                        var trace=new RemovalTrace(machine,parent+"\\"+leaf);
                                        var b=InspectBinding(root,trace,protocol||parent==Registrations[1],app.Folder);
                                        if(b!=null&&File.Exists(b.Target))captured.Add(b);
                                    }catch(Exception){/* No positive evidence for this entry. */}
                                }
                            }
                        }
                    }
                }
                app.Bindings=captured;
            }catch(Exception){/* A failed inventory must never block the original uninstaller. */}
        }
        static void ResidualBindings(InstalledApp app,List<RemovalTrace> approved){
            if(app.Bindings==null)return;
            foreach(var before in app.Bindings){
                var trace=before.Trace;
                if(approved.Any(t=>Same(t.Location,trace.Location)))continue;
                try{
                    using(var root=UninstallCatalog.Hive(trace.Machine,false)){
                        var now=InspectBinding(root,trace,before.OpenWith,app.Folder);
                        if(now==null||now.Target!=before.Target||now.Command!=before.Command||now.Extra!=before.Extra)continue;
                        // Access denied or a sharing error is not proof of absence.
                        try{File.GetAttributes(now.Target);continue;}
                        catch(FileNotFoundException){}
                        catch(DirectoryNotFoundException){}
                        approved.Add(trace);
                    }
                }catch(Exception){/* Changed, inaccessible or shared: retain the entry. */}
            }
        }
    }
}
