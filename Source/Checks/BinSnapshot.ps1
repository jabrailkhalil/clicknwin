# No live Recycle Bin reads, confirmations or deletes. The real Shell enumerator
# sees only a disposable local folder. The reviewed IDs and totals are synthetic.
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
if(!('CnwBinChecks' -as [type])){
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

public static class CnwBinChecks {
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Static;
    static MethodInfo read,match,children;
    static int checks;
    static void Check(bool value,string label){
        if(!value)throw new Exception(label);
        checks++;
    }
    static object Snapshot(Func<Tuple<long,long>> totals,Func<IEnumerable<byte[]>> ids,
                           int ms=3000,CancellationToken cancel=default(CancellationToken)){
        return read.Invoke(null,new object[]{totals,ids,ms,cancel});
    }
    static byte[] Id(byte n){return new byte[]{3,0,n,0,0};}
    static object Sample(long count,long size,params byte[][] ids){
        return Snapshot(()=>Tuple.Create(count,size),()=>ids);
    }
    static bool Same(object a,object b){return (bool)match.Invoke(a,new object[]{b});}
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SHParseDisplayName(string name,IntPtr context,out IntPtr pidl,uint attrIn,out uint attrOut);
    static IEnumerable<byte[]> FromFolder(string folder){
        IntPtr pidl;uint attrs;
        if(SHParseDisplayName(folder,IntPtr.Zero,out pidl,0,out attrs)!=0||pidl==IntPtr.Zero)throw new IOException();
        try{
            foreach(var id in (IEnumerable<byte[]>)children.Invoke(null,new object[]{pidl}))yield return id;
        }finally{Marshal.FreeCoTaskMem(pidl);}
    }
    static void ShellFixture(){
        string temp=Path.GetFullPath(Path.GetTempPath());
        if(new DriveInfo(Path.GetPathRoot(temp)).DriveType!=DriveType.Fixed)throw new IOException("Use a local TEMP folder.");
        string folder=Path.Combine(temp,"cnw-bin-"+Guid.NewGuid().ToString("N"));
        string file=Path.Combine(folder,"a.tmp"),hidden=Path.Combine(folder,"hidden.tmp"),sub=Path.Combine(folder,"sub");
        string renamed=Path.Combine(folder,"b.tmp");
        Directory.CreateDirectory(folder);
        try{
            Directory.CreateDirectory(sub);
            File.WriteAllBytes(file,new byte[]{1,2});
            File.WriteAllBytes(hidden,new byte[]{3,4});
            File.SetAttributes(hidden,FileAttributes.Hidden);
            Func<object> capture=()=>Snapshot(()=>Tuple.Create(3L,4L),()=>FromFolder(folder));
            object first=capture(),second=capture();
            Check(first!=null&&second!=null,"Shell enumerated a file, a hidden file and a folder");
            Check(Same(first,second),"Stable Shell identifiers");
            File.Move(file,renamed);
            object changed=capture();
            Check(changed!=null&&!Same(first,changed),"Rename with unchanged totals");
        }finally{
            File.Delete(file);File.Delete(renamed);File.Delete(hidden);
            if(Directory.Exists(sub))Directory.Delete(sub);
            Directory.Delete(folder);
        }
    }
    public static int Run(string exe){
        var type=Assembly.LoadFrom(exe).GetType("Clicknwin.BinSnapshot",true);
        read=type.GetMethod("ReadBounded",Hidden);
        children=type.GetMethod("ChildIds",Hidden);
        match=type.GetMethod("Matches",BindingFlags.NonPublic|BindingFlags.Instance);
        checks=0;
        var a=Id(1);var b=Id(2);var c=Id(3);
        var original=Sample(2,4096,a,b);
        Check(original!=null&&Same(original,Sample(2,4096,b,a)),"Enumeration order");
        Check(!Same(original,Sample(2,4096,a,c)),"Same-size substitution");
        Check(!Same(original,Sample(2,4097,a,b)),"Changed size");
        Check(!Same(original,Sample(1,4096,a)),"Changed count");
        Check(!Same(original,null),"Unreadable second snapshot");
        Check(Sample(2,4096,a,a)==null,"Duplicate ID");
        Check(Sample(2,4096,a)==null,"Incomplete enumeration");
        Check(Sample(1,4096,a,b)==null,"Excess entries");
        Check(Sample(1,0,new byte[]{4,0,1,0,0})==null,"Malformed item length");
        Check(Sample(1,0,new byte[]{3,0,1,0,1})==null,"Malformed terminator");
        Check(Sample(1,0,(byte[])null)==null,"Missing ID");
        var empty=Sample(0,0);
        Check(empty!=null&&!Same(empty,empty),"Empty bin cannot authorize cleanup");
        Check(Sample(0,1)==null&&Sample(-1,0)==null&&Sample(1,-1,a)==null,"Invalid totals");
        Check(Sample(1,0,a)!=null,"Zero-byte item");
        int calls=0;
        Check(Snapshot(()=>Tuple.Create(50001L,0L),()=>{calls++;return new byte[0][];})==null&&calls==0,"Item cap");
        Check(Snapshot(()=>Tuple.Create(1L,(long)++calls),()=>new[]{a})==null&&calls==2,"Changed during enumeration");
        Check(Snapshot(()=>null,()=>new[]{a})==null,"Missing totals");
        Check(Snapshot(()=>Tuple.Create(1L,1L),()=>{throw new UnauthorizedAccessException();})==null,"Access denied");
        bool cancelled=false;
        try{Snapshot(()=>Tuple.Create(1L,1L),()=>new[]{a},3000,new CancellationToken(true));}
        catch(TargetInvocationException ex){cancelled=ex.InnerException is OperationCanceledException;}
        Check(cancelled,"Cancellation");
        using(var gate=new ManualResetEventSlim(false)){
            try{
                var clock=Stopwatch.StartNew();
                Check(Snapshot(()=>{gate.Wait(5000);return Tuple.Create(1L,1L);},()=>new[]{a},120)==null
                    &&clock.ElapsedMilliseconds<2500,"Bounded timeout");
            }finally{gate.Set();}
            Check(Same(original,Sample(2,4096,a,b)),"Reader recovers after a timed-out call");
        }
        ShellFixture();
        return checks;
    }
}
'@
}
$checks=[CnwBinChecks]::Run((Resolve-Path -LiteralPath $Exe).Path)
"PASS $checks synthetic Recycle Bin checks including native Shell enumeration in a fixture folder"
