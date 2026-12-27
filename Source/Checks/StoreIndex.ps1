# Optional pre-release check. Uses a read-only snapshot already installed by
# App Installer. The application and normal offline tests never depend on this DB.
[CmdletBinding()]
param([string]$Catalog)
if(!$Catalog){$Catalog=Join-Path $PSScriptRoot '..\Libraries\WinUtilApps.tsv'}
$ErrorActionPreference='Stop'
$source=Get-AppxPackage -Name 'Microsoft.Winget.Source' |
    Where-Object {$_.PackageFamilyName -ceq 'Microsoft.Winget.Source_8wekyb3d8bbwe'} |
    Sort-Object Version -Descending | Select-Object -First 1
if(!$source -or !$source.InstallLocation){throw 'No local Microsoft.Winget.Source snapshot for this user.'}
$path=Join-Path $source.InstallLocation 'Public\index.db'
if(!(Test-Path -LiteralPath $path -PathType Leaf)){throw 'WinGet snapshot has no public index.db.'}
if(!('ClicknwinChecks.SourceSnapshot' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
[assembly:DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace ClicknwinChecks {
    public static class SourceSnapshot {
        const string Sqlite="winsqlite3.dll";
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int length,out IntPtr statement,IntPtr tail);
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr statement);
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr statement,int column);
        [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr statement);
        public static HashSet<string> Read(string path){
            var ids=new HashSet<string>(StringComparer.Ordinal);
            const int READONLY=1, ROW=100, DONE=101;
            IntPtr db=IntPtr.Zero, stmt=IntPtr.Zero;
            try{
                if(sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,READONLY,IntPtr.Zero)!=0)
                    throw new IOException("Unable to read WinGet snapshot.");
                var sql=Encoding.UTF8.GetBytes("SELECT id FROM packages WHERE length(trim(latest_version))>0\0");
                if(sqlite3_prepare_v2(db,sql,-1,out stmt,IntPtr.Zero)!=0)
                    throw new InvalidDataException("Unrecognized WinGet snapshot schema. Check the index format.");
                int result;
                while((result=sqlite3_step(stmt))==ROW)ids.Add(Marshal.PtrToStringUni(sqlite3_column_text16(stmt,0)));
                if(result!=DONE||ids.Count==0)throw new InvalidDataException("WinGet snapshot incomplete.");
                return ids;
            }finally{
                if(stmt!=IntPtr.Zero)sqlite3_finalize(stmt);
                if(db!=IntPtr.Zero)sqlite3_close(db);
            }
        }
    }
}
'@
}
$known=[ClicknwinChecks.SourceSnapshot]::Read($path)
$asked=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$missing=[Collections.Generic.List[string]]::new()
$other=0
foreach($line in [IO.File]::ReadAllLines((Resolve-Path -LiteralPath $Catalog).Path)){
    $id=$line.Split([char]9)[0]
    if($id -cmatch '^msstore:[A-Za-z0-9]{12}$'){$other++;continue}
    if(!$id -or !$asked.Add($id)){throw "Empty or duplicate identifier in the catalog ($id)."}
    if(!$known.Contains($id)){$missing.Add($id)}
}
if(!$asked.Count){throw 'The catalog has no WinGet packages.'}
if($missing.Count){throw "Missing from the local WinGet index, incorrect case or no version available ($($source.Version)) — $($missing -join ', ')"}
"PASS WinGet snapshot $($source.Version) · $($asked.Count) exact IDs with versions out of $($known.Count) indexed. Excluded $other Microsoft Store IDs. First-party entries are defined separately."
