using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Clicknwin {
    internal static partial class RemovalTraces {
        // Record names only, never unrelated commands or registry value data.
        internal static HashSet<string> ExistingLocations(){
            var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(bool machine in new[]{false,true}){
                using(var root=UninstallCatalog.Hive(machine,false)){
                    foreach(string parent in Registrations){
                        if(!machine&&parent.Contains("WOW6432Node"))continue;
                        foreach(var leaf in Owners(root,parent))result.Add(new RemovalTrace(machine,parent+"\\"+leaf).Location);
                    }
                    foreach(string branch in new[]{@"SOFTWARE",@"SOFTWARE\WOW6432Node"}){
                        foreach(string owner in Owners(root,branch)){
                            if(!Segment(owner)||SystemRoots.Contains(Fold(owner)))continue;
                            string parent=branch+"\\"+owner;
                            result.Add(new RemovalTrace(machine,parent).Location);
                            try{
                                foreach(var leaf in Owners(root,parent))result.Add(new RemovalTrace(machine,parent+"\\"+leaf).Location);
                            }catch(UnauthorizedAccessException){result.Add(new RemovalTrace(machine,parent).Location+@"\*");}
                             catch(System.Security.SecurityException){result.Add(new RemovalTrace(machine,parent).Location+@"\*");}
                        }
                    }
                }
            }
            using(var run=StartupList.User.OpenSubKey(PersonalRunPath)){
                if(run!=null)foreach(string n in run.GetValueNames())result.Add(new RemovalTrace(false,PersonalRunPath,new StartupRow{Entry=n}).Location);
            }
            return result;
        }
    }

    // One scoped comparison around a confirmed install. Journal data never supplies
    // a registry path. Only freshly proven RemovalTraces can become candidates.
    internal sealed class InstallationLedger {
        readonly HashSet<string> before,existing;
        readonly string requested;
        static string Fold(string name){return Regex.Replace(RemovalTraces.Product(name),@"[^\p{L}\d]","").ToLowerInvariant();}
        InstallationLedger(string package){
            requested=package;
            existing=RemovalTraces.ExistingLocations();
            before=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(bool machine in new[]{false,true})foreach(bool x86 in new[]{false,true}){
                if(!machine&&x86)continue;
                using(var root=UninstallCatalog.Hive(machine,x86))
                using(var parent=root.OpenSubKey(UninstallCatalog.Branch)){
                    if(parent!=null)foreach(string id in parent.GetSubKeyNames())before.Add(new InstalledApp{Machine=machine,X86=x86,Id=id}.Key);
                }
            }
        }
        internal static InstallationLedger Begin(string package){
            try{return new InstallationLedger(package);}catch(Exception){return null;}
        }
        static string Hash(params string[] values){
            using(var data=new MemoryStream())using(var w=new BinaryWriter(data,Encoding.UTF8))using(var sha=SHA256.Create()){
                foreach(var value in values)w.Write(value??"");w.Flush();
                return BitConverter.ToString(sha.ComputeHash(data.ToArray())).Replace("-","");
            }
        }
        static string FileName(InstalledApp app){
            return Path.Combine(Platform.UserStore,"Install records",Hash(app.Key)+".txt");
        }
        static string Identity(InstalledApp a){return Hash("v1",a.Key,a.Name,a.Vendor,a.Version,a.Folder,a.Command,a.Icon);}
        static Dictionary<string,string> Evidence(InstalledApp app){
            var proofs=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            if(app.Bindings!=null)foreach(var b in app.Bindings)
                proofs[b.Trace.Location]=Hash(b.Trace.Location,b.Target,b.Command,b.Extra);
            if(app.Profiles!=null)foreach(var p in app.Profiles)
                proofs[p.Trace.Location]=Hash(p.Trace.Location,p.Target,Hash(p.Evidence));
            if(app.RunBefore!=null)foreach(var r in app.RunBefore){
                string key=new RemovalTrace(false,RemovalTraces.PersonalRunPath,r).Location;
                proofs[key]=Hash(key,r.Path,r.Identity,r.On.ToString());
            }
            return proofs;
        }
        bool Matches(InstalledApp app){
            string slug=Fold(app.Name);
            if(slug.Length<4)return false;
            if(slug==Fold(requested)||slug==Fold(requested.Split('.').Last()))return true;
            return PackageShelf.All.Any(p=>p.Id.Equals(requested,StringComparison.OrdinalIgnoreCase)&&Fold(p.Name)==slug);
        }
        internal void Finish(){
            try{
                var current=UninstallCatalog.Desktop(CancellationToken.None);if(current.Partial)return;
                var added=current.Apps.Where(a=>!before.Contains(a.Key)&&Matches(a)).ToArray();
                if(added.Length!=1)return;
                var app=added[0];
                RemovalTraces.Capture(app);
                var proofs=Evidence(app).Where(p=>!existing.Contains(p.Key)&&!existing.Contains(Path.GetDirectoryName(p.Key)+@"\*"))
                    .Select(p=>p.Value).Distinct().Take(256).ToArray();
                if(!app.Same(UninstallCatalog.Lookup(app)))return;
                var lines=new[]{Identity(app)}.Concat(proofs);
                Platform.AtomicWrite(FileName(app),Encoding.UTF8.GetBytes(String.Join("\n",lines)));
            }catch(Exception){/* A failed comparison must not turn a successful install into an error. */}
        }
        internal static int Count(InstalledApp app){var entries=Read(app);return entries==null?-1:entries.Count;}
        static HashSet<string> Read(InstalledApp app){
            if(app==null||app.Store||app.History)return null;
            try{
                string file=FileName(app);if(!File.Exists(file)||new FileInfo(file).Length>18000)return null;
                Platform.EnsureNormal(file);
                var lines=File.ReadAllLines(file);
                if(lines.Length==0||lines[0]!=Identity(app)||lines.Any(s=>!Regex.IsMatch(s,@"\A[0-9A-F]{64}\z")))return null;
                return new HashSet<string>(lines.Skip(1));
            }catch(Exception){return null;}
        }
        internal static RemovalTrace[] Candidates(InstalledApp app){
            var record=Read(app);
            if(record==null||record.Count==0)return new RemovalTrace[0];
            var current=Evidence(app);
            return RemovalTraces.Scan(app).Where(t=>(!t.Machine||Platform.Admin)&&current.ContainsKey(t.Location)
                &&record.Contains(current[t.Location])).ToArray();
        }
    }
}
