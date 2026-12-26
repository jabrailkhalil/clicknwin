using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Clicknwin {
    internal static partial class StartupList {
        internal static List<StartupRow> PersonalRun(){
            var rows=new List<StartupRow>();
            RegistryItems(rows,User,false);
            return rows;
        }
    }

    internal static partial class RemovalTraces {
        internal const string PersonalRunPath=@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        static List<StartupRow> CaptureRun(string folder){
            var rows=new List<StartupRow>();
            try{
                foreach(var r in StartupList.PersonalRun()){
                    if(!r.Editable||!Segment(r.Entry)||r.Identity.Any(Char.IsControl)||r.Identity.Length>4096||
                       !UninstallCatalog.ValidLocal(r.Path)||!Within(r.Path,folder))continue;
                    string cmd=Environment.ExpandEnvironmentVariables(r.Identity.Trim());
                    // Reject ambiguous unquoted paths and prefixes such as app.exe.other.
                    string exe=cmd[0]=='"'?Platform.Quote(r.Path):r.Path;
                    if(cmd[0]!='"'&&exe.Contains(" "))continue;
                    if(!Same(cmd,exe)&&!cmd.StartsWith(exe+" ",StringComparison.OrdinalIgnoreCase))continue;
                    Platform.EnsureNormal(r.Path);
                    if(File.Exists(r.Path))rows.Add(r);
                }
            }catch(Exception){}
            return rows;
        }
        static void ResidualRun(InstalledApp app,List<RemovalTrace> approved){
            if(app.RunBefore==null||app.RunBefore.Count==0)return;
            try{
                foreach(var row in StartupList.PersonalRun()){
                    if(!row.Missing||!row.Personal||row.Group!="Run"||!Within(row.Path,app.Folder))continue;
                    if(!app.RunBefore.Any(old=>old.Entry==row.Entry&&old.Path==row.Path&&old.Identity==row.Identity&&old.On==row.On))continue;
                    Platform.EnsureNormal(row.Path);
                    try{File.GetAttributes(row.Path);continue;}
                    catch(FileNotFoundException){}
                    catch(DirectoryNotFoundException){}
                    approved.Add(new RemovalTrace(false,PersonalRunPath,row));
                }
            }catch(Exception){/* A read failure is not proof of removal. */}
        }
        // Never export or delete the shared Run branch. Preserve just the raw value
        // and its original registry type, including unexpanded environment variables.
        static byte[] RunBackup(RegistryKey key,StartupRow row){
            if(key==null||!row.Personal||row.Group!="Run"||!row.Missing||!Segment(row.Entry)||
               !Object.Equals(key.GetValue(row.Entry,null,RegistryValueOptions.DoNotExpandEnvironmentNames),row.Identity))
                throw UninstallCatalog.Changed();
            var kind=key.GetValueKind(row.Entry);
            if(kind!=RegistryValueKind.String&&kind!=RegistryValueKind.ExpandString)throw UninstallCatalog.Changed();
            var text=new StringBuilder("Windows Registry Editor Version 5.00\r\n\r\n[HKEY_CURRENT_USER\\");
            text.Append(PersonalRunPath).Append("]\r\n\"").Append(row.Entry).Append("\"=hex(").Append((int)kind).Append("):");
            byte[] raw=Encoding.Unicode.GetBytes(row.Identity+"\0");
            for(int i=0;i<raw.Length;i++){
                if(i!=0)text.Append(i%20==0?",\\\r\n  ":",");
                text.Append(raw[i].ToString("x2"));
            }
            return Encoding.Unicode.GetBytes("\uFEFF"+text+"\r\n\r\n");
        }
        static byte[] SaveRun(RemovalTrace trace,string file){
            using(var key=StartupList.User.OpenSubKey(PersonalRunPath,true)){
                var backup=RunBackup(key,trace.Startup);
                Platform.AtomicWrite(file,backup);
                if(!File.ReadAllBytes(file).SequenceEqual(backup))throw UninstallCatalog.Changed();
                return backup;
            }
        }
        static void DeleteRun(RemovalTrace trace,byte[] backup){
            using(var key=StartupList.User.OpenSubKey(PersonalRunPath,true)){
                if(!RunBackup(key,trace.Startup).SequenceEqual(backup)||File.Exists(trace.Startup.Path))throw UninstallCatalog.Changed();
                key.DeleteValue(trace.Startup.Entry,true);
                if(key.GetValueNames().Contains(trace.Startup.Entry,StringComparer.OrdinalIgnoreCase))throw UninstallCatalog.Changed();
            }
        }
    }
}
