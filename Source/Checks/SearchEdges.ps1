#requires -Version 5.1
# Exercise either compiled search host. No shell actions, MFT, or real indexes.
param(
    [Parameter(Mandatory)][string]$Exe,
    [string]$Work = [IO.Path]::GetTempPath()
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Xaml
$binary = (Resolve-Path -LiteralPath $Exe).ProviderPath
$assembly = [Reflection.Assembly]::LoadFrom($binary)
$static = [Reflection.BindingFlags]'Static,NonPublic,Public'
$instance = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$find = $assembly.GetType('Clicknwin.FindIndex',$true)
$shell = $assembly.GetType('Clicknwin.FindShell',$true)
$token = [Threading.CancellationToken]::None
$indexes = [Array]::CreateInstance($find,1)
$query = $find.GetMethod('Search',$static)
$session=$assembly.GetType('Clicknwin.FindLink+Session',$true)
$channel=$session.GetMethod('ChannelFor',$static)
$directory=[IO.Path]::GetDirectoryName($binary)
$current=$session.GetField('Channel',$static).GetValue($null)
if($current -cne $channel.Invoke($null,@($directory.ToLowerInvariant()+'\')) -or
   $current -ceq $channel.Invoke($null,@([IO.Path]::Combine($directory,'different')))){
    throw 'Search routed to wrong package'
}
'PASS search activation isolated by bundle, insensitive to path case and trailing separator'

if (!('SearchEdgeFixture' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

public static class SearchEdgeFixture {
    public static void Preview(object index) {}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    public static extern bool CreateDirectoryW(string path,IntPtr security);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    public static extern bool RemoveDirectoryW(string path);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    public static extern bool CopyFileW(string from,string to,bool failIfExists);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    public static extern bool DeleteFileW(string path);

    public static bool ResolveOnWorker(Type shell,string path) {
        return Task.Run(delegate {
            var resolve=shell.GetMethod("Resolve",BindingFlags.NonPublic|BindingFlags.Static);
            IntPtr id=(IntPtr)resolve.Invoke(null,new object[]{path});
            if(id==IntPtr.Zero)return false;
            Marshal.FreeCoTaskMem(id);
            return true;
        }).Result;
    }

    // Both directories have a pending change. Hold the merge lock so the
    // first poll cannot commit both of them before we cancel its token.
    public static void CancelAfterTake(object index,string first,string second) {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var feed=index.GetType().GetField("feed",flags).GetValue(index);
        var queue=feed.GetType().GetMethod("Queue",flags);
        var paths=(HashSet<string>)feed.GetType().GetField("paths",flags).GetValue(feed);
        queue.Invoke(feed,new object[]{first});
        queue.Invoke(feed,new object[]{second});
        var poll=index.GetType().GetMethod("Poll",flags);
        using(var stop=new CancellationTokenSource()) {
            Task<bool> task;
            lock(index) {
                task=Task.Run(delegate {
                    try { poll.Invoke(index,new object[]{stop.Token});return false; }
                    catch(TargetInvocationException ex) {
                        if(!(ex.InnerException is OperationCanceledException))throw;
                        return true;
                    }
                });
                if(!SpinWait.SpinUntil(delegate {lock(paths)return paths.Count==0;},5000))
                    throw new TimeoutException("Watcher snapshot was not taken.");
                stop.Cancel();
            }
            if(!task.Result)throw new Exception("Poll ignored cancellation.");
            if(!(bool)poll.Invoke(index,new object[]{CancellationToken.None}))
                throw new Exception("No live changes after cancellation.");
        }
    }
}
'@
}

function Assert-Search([string]$Text,[int]$Count,[string]$Name='') {
    $report = $query.Invoke($null,@($indexes,$Text,1,$token))
    $hits = $report.GetType().GetField('Results',$instance).GetValue($report)
    if ($hits.Count -ne $Count -or ($Name -and $hits[0].GetType().GetField('Name',$instance).GetValue($hits[0]) -cne $Name)) {
        throw "Query '$Text' expected $Count $Name, got $($hits.Count) results."
    }
}

$base = (Resolve-Path -LiteralPath $Work).ProviderPath
$root = [IO.Path]::Combine($base,'edge-'+[Guid]::NewGuid().ToString('N'))
$ship = [char]::ConvertFromUtf32(0x1f680)
$filename = "photo-$ship.jpg"
$sub = $root + '\Folder-' + $ship
$other = $root + '\My Files'
$first = $sub + '\new-one.log'
$second = $other + '\new-two.log'
$sample = $sub + '\' + $filename
$files = @($sample, ($sub+'\photo-ab.jpg'), ($other+'\!draft copy.txt'), ($other+'\final.txt'))
$deep = $root + '\' + ([string][char]0x672c)*240
$leaf = $deep + '\' + ([string][char]0x043a)*240
$longFile = $leaf + '\Notes !' + $ship + '.pdf'
$prefix = '\\?\'
$madeDeep = $madeLeaf = $madeFile = $false
if (![SearchEdgeFixture]::CreateDirectoryW($root,[IntPtr]::Zero)) { throw 'Could not reserve unique fixture.' }
try {
    [void][IO.Directory]::CreateDirectory($sub)
    [void][IO.Directory]::CreateDirectory($other)
    foreach ($path in $files) { [IO.File]::WriteAllText($path,'test') }
    $madeDeep = [SearchEdgeFixture]::CreateDirectoryW($prefix+$deep,[IntPtr]::Zero)
    if (!$madeDeep) { throw 'Could not create first long-path segment.' }
    $madeLeaf = [SearchEdgeFixture]::CreateDirectoryW($prefix+$leaf,[IntPtr]::Zero)
    if (!$madeLeaf) { throw 'Could not create second long-path segment.' }
    $madeFile = [SearchEdgeFixture]::CopyFileW($sample,$prefix+$longFile,$true)
    if (!$madeFile -or $longFile.Length -le 512) { throw 'Missing long path fixture.' }
    $indexes[0] = $find.GetMethod('Open',$static).Invoke($null,@($root,$null,$token,$true,$false))
    $originalCount=$find.GetProperty('Count',$instance).GetValue($indexes[0])
    $indexes[0].Dispose()
    $stream=$find.GetMethod('OpenProgress',$static)
    $callback=[Delegate]::CreateDelegate($stream.GetParameters()[5].ParameterType,[SearchEdgeFixture].GetMethod('Preview'))
    $indexes[0]=$stream.Invoke($null,@($root,$null,$token,$true,$false,$callback,$null))
    if($find.GetProperty('Count',$instance).GetValue($indexes[0]) -ne $originalCount){throw 'Streaming lost entries'}
    'PASS streaming directory index equals snapshot size'
    Assert-Search 'photo-?.jpg' 1 $filename
    Assert-Search 'photo-??.jpg' 1 'photo-ab.jpg'
    Assert-Search '*-?.jpg' 1 $filename
    Assert-Search '*-??.jpg' 1 'photo-ab.jpg'
    Assert-Search 'photo-*??*.jpg' 1 'photo-ab.jpg'
    Assert-Search '*?o-?*.jpg' 2
    Assert-Search 'Folder-?\photo-?.jpg' 1 $filename
    Assert-Search ('*'+$ship+'*.jpg') 1 $filename
    Assert-Search '"!draft copy.txt"' 1 '!draft copy.txt'
    Assert-Search '*.txt !"draft copy"' 1 'final.txt'
    Assert-Search '*.txt !"!draft copy"' 1 'final.txt'
    Assert-Search ($other+'\*.txt !"draft copy"') 1 'final.txt'
    Assert-Search ($other+'\*.txt "draft copy"') 1 '!draft copy.txt'
    Assert-Search ($prefix+$other+'\ ext:txt !"draft copy"') 1 'final.txt'
    Assert-Search ($other+'\!draft *.txt') 1 '!draft copy.txt'
    'PASS unquoted directories with spaces, quoted phrases and exclusions'
    Assert-Search ('"'+$longFile+'"') 1
    Assert-Search ('"'+$prefix+$longFile+'"') 1
    Assert-Search 'Notes*?.pdf' 1
    'PASS Unicode wildcards in filenames and folders, quoted ! and extended paths'

    foreach ($p in $sample,$longFile) {
        if (!$shell.GetMethod('Exists',$static).Invoke($null,@($p))) { throw 'Existing item was rejected.' }
        # Parse only. Do not invoke SHOpenFolderAndSelectItems or any shell action.
        if ([SearchEdgeFixture]::ResolveOnWorker($shell,$p)) {
            "PASS verified Shell item ID for $($p.Length) UTF-16 units"
        } elseif ($p.Length -lt 260) { throw 'Shell could not resolve the short fixture.' }
        else { 'SKIP Shell long-path PIDL unavailable on this volume, copy-path fallback applies' }
    }
    if ($shell.GetMethod('Exists',$static).Invoke($null,@($longFile+'.missing'))) { throw 'Missing path accepted.' }

    # Deliver a real change under a long, already indexed directory first.
    $late = $leaf + '\live-long.log'
    if (![SearchEdgeFixture]::CopyFileW($sample,$prefix+$late,$true)) { throw 'Could not add live file.' }
    try {
        $wait = [Diagnostics.Stopwatch]::StartNew()
        $poll = $find.GetMethod('Poll',$instance)
        while (!$poll.Invoke($indexes[0],@($token)) -and $wait.ElapsedMilliseconds -lt 5000) {
            Start-Sleep -Milliseconds 25
        }
        Assert-Search 'live-long.log' 1
        'PASS live creation inside a directory longer than MAX_PATH'
    } finally { [void][SearchEdgeFixture]::DeleteFileW($prefix+$late) }

    # Disable OS delivery so late duplicate events cannot hide a lost batch.
    $feed = $find.GetField('feed',$instance).GetValue($indexes[0])
    $feed.GetType().GetField('watch',$instance).GetValue($feed).EnableRaisingEvents = $false
    [IO.File]::WriteAllText($first,'one')
    [IO.File]::WriteAllText($second,'two')
    [SearchEdgeFixture]::CancelAfterTake($indexes[0],$first,$second)
    Assert-Search 'new-*.log' 2
    'PASS cancelled watcher refresh replayed both affected folders'
} finally {
    if ($indexes[0]) { $indexes[0].Dispose() }
    if ($madeFile) { [void][SearchEdgeFixture]::DeleteFileW($prefix+$longFile) }
    if ($madeLeaf) { [void][SearchEdgeFixture]::RemoveDirectoryW($prefix+$leaf) }
    if ($madeDeep) { [void][SearchEdgeFixture]::RemoveDirectoryW($prefix+$deep) }
    foreach ($path in $files + @($first,$second)) { [IO.File]::Delete($path) }
    foreach ($directory in $sub,$other,$root) {
        if ([IO.Directory]::Exists($directory)) { [IO.Directory]::Delete($directory) }
    }
}
