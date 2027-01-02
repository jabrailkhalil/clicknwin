# No access to live cache roots, update handlers, the shell bin or personal downloads.
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'BinSnapshot.ps1') -Exe $Exe
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,NonPublic'
$ct=[Threading.CancellationToken]::None
$cache=$a.GetType('Clicknwin.CacheSweep',$true)
$temp=$a.GetType('Clicknwin.TempScan',$true)
# Regression: previously "12 of 14" made it unclear whether downloads
# had been deleted, recycled or skipped. No access to the actual bin.
$summary=$a.GetType('Clicknwin.Shell').GetMethod('CleanupSummary',$flags)
$result=$a.GetType('Clicknwin.SweepResult')
$parts=[array]::CreateInstance($result,2)
foreach($i in 0,1){$parts[$i]=[Activator]::CreateInstance($result,$true)}
$result.GetField('Downloads',$inst).SetValue($parts[0],$true)
$result.GetField('Moved',$inst).SetValue($parts[0],152)
$only=$summary.Invoke($null,@($parts,2,$false))
if(!$only.Contains('152') -or $only.Contains('0 ')){throw 'Downloads-only report showed zero deleted files'}
$result.GetField('Removed',$inst).SetValue($parts[1],4275)
$result.GetField('Locked',$inst).SetValue($parts[1],3)
$result.GetField('Excluded',$inst).SetValue($parts[1],11)
$combined=$summary.Invoke($null,@($parts,2,$false))
foreach($number in '152','4275','14'){
    if(!$combined.Contains($number)){throw 'Missing count in cleanup summary'}
}
'PASS separate recycled, deleted and locked file counts'
$tree=[IO.Path]::Combine([IO.Path]::GetTempPath(),('cnw-clean-'+[guid]::NewGuid().ToString('N')))
$local=[IO.Path]::Combine($tree,'Local')
$roaming=[IO.Path]::Combine($tree,'Roaming')
$old=[DateTime]::UtcNow.AddDays(-12)
$files=[Collections.Generic.List[string]]::new()
function Field($item,[string]$name){$item.GetType().GetField($name,$inst).GetValue($item)}
function Fixture([string]$rel,[switch]$Recent){
    $p=[IO.Path]::GetFullPath([IO.Path]::Combine($tree,$rel))
    if(!$p.StartsWith($tree+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Invalid test root'}
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($p))
    [IO.File]::WriteAllText($p,'01234567')
    $files.Add($p)
    if(!$Recent){[IO.File]::SetCreationTimeUtc($p,$old)}
    [IO.File]::SetLastWriteTimeUtc($p,$old)
    return $p
}
function Replace-Entry([string]$file){
    $saved=[IO.Path]::Combine($tree,[guid]::NewGuid().ToString('N'))
    [IO.File]::Move($file,$saved)
    $files.Add($saved)
    [IO.File]::WriteAllText($file,'76543210')
    [IO.File]::SetCreationTimeUtc($file,$old)
    [IO.File]::SetLastWriteTimeUtc($file,$old)
}
function Expect-Files($item,[string[]]$paths){
    $actual=$cache.GetField('Files',$inst).GetValue($item)
    if($actual.Count -ne $paths.Count -or (Field $item Size) -ne 8*$paths.Count){throw ('Incorrect total for '+(Field $item Id))}
    foreach($path in $paths){if($actual.Path -notcontains $path){throw ('Missing file '+$path)}}
}
try{
    $ready=Fixture 'Local\Temp\ok.tmp'
    $stale=Fixture 'Local\Temp\stale.tmp'
    $edited=Fixture 'Local\Temp\edited.tmp'
    $held=Fixture 'Local\Temp\open.tmp'
    $afterLink=Fixture 'Local\Temp\later.tmp'
    [void](Fixture 'Local\Temp\just-copied.tmp' -Recent)
    $keep=Fixture 'Kept\data.txt'
    $hard=[IO.Path]::Combine($local,'Temp','hard.tmp')
    [void](New-Item -ItemType HardLink -Path $hard -Target $keep)
    $files.Add($hard)
    $d1=Fixture 'Local\NVIDIA\PerDriverVersion\DXCache\GLCache\nested.bin'
    $d2=Fixture 'Local\NVIDIA\PerDriverVersion\555\DXCache\driver.bin'
    $nvidia=Fixture 'LocalLow\NVIDIA\DXCache\one.nvph'
    [void](Fixture 'LocalLow\NVIDIA\DXCache\keep.bin')
    [void](Fixture 'LocalLow\NVIDIA\DXCache\sub\other.nvph')
    $amd=Fixture 'LocalLow\AMD\DxCache\one.parc'
    $chrome=Fixture 'Local\Google\Chrome\User Data\default\Code Cache\entry'
    $root='Local\Google\Chrome\User Data\component_crx_cache\'
    $blob=Fixture ($root+('aB01'*16))
    $crx=Fixture 'Local\Google\Chrome\User Data\extensions_crx_cache\old.crx'
    foreach($junk in @('metadata.json',('G'*64),('f'*63),'sub\a.crx','note.zip')){[void](Fixture ($root+$junk))}
    [void](Fixture ($root+('a'*64)) -Recent)
    [void](Fixture 'Local\Google\Chrome\User Data\Default\IndexedDB\keep')
    $ff=Fixture 'Local\Mozilla\Firefox\Profiles\channel\startupCache\scriptCache-current.bin'
    [void](Fixture 'Local\Mozilla\Firefox\Profiles\channel\startupCache\note.docx')
    [void](Fixture 'Local\Mozilla\Firefox\Profiles\channel\cache2\keep.zip')
    $index=Fixture 'Local\Mozilla\Firefox\Profiles\channel\cache2\index'
    [void](Fixture 'Local\Mozilla\Firefox\Profiles\channel\storage\default\data')
    $metadata=Fixture 'Local\pnpm-cache\v11\metadata-full\registry.npmjs.org\@scope\package.jsonl'
    foreach($junk in 'dlx\state.jsonl','metadata-private\settings.jsonl','metadata\notes.txt','metadata\notes.jsonl','metadata\deep\path\not-a-package.jsonl','store\contents.jsonl'){[void](Fixture ('Local\pnpm-cache\v11\'+$junk))}
    $editor=Fixture 'Roaming\Code\Cache\a'
    $downloads=Fixture 'Downloads\file.bin'
    $op=$cache.GetMethod('ScanDownloads',$flags).Invoke($null,@([IO.Path]::Combine($tree,'Downloads'),$ct))
    Expect-Files $op @($downloads)
    Replace-Entry $downloads
    if($cache.GetMethod('CanRecycle',$inst).Invoke($op,(,$cache.GetField('Files',$inst).GetValue($op)[0]))){throw 'Replacement in Downloads'}
    $update=Fixture 'Updates\package.bin'
    $dir=[IO.Path]::GetDirectoryName($update)
    $inspect=$temp.GetMethod('Inspect',$flags)
    $first=$inspect.Invoke($null,@($dir,$true))
    $digest=$temp.GetMethod('Digest',$inst)
    $repeat=$inspect.Invoke($null,@($dir,$true))
    if($first.Files.Count -ne 1 -or $digest.Invoke($first,$null) -ne $digest.Invoke($repeat,$null)){throw 'Unstable update digest'}
    Replace-Entry $update
    $second=$inspect.Invoke($null,@($dir,$true))
    if($digest.Invoke($first,$null) -eq $digest.Invoke($second,$null)){throw 'Stale update digest'}
    [void]$temp.GetMethod('Clean',$inst).Invoke($first,(,$dir))
    if(![IO.File]::Exists($update)){throw 'Deleted replacement'}
    'PASS identity checks for Downloads and update cache'
    $lock=[IO.File]::Open($held,'Open','Read','None')
    try{
        $map=@{}
        $items=$cache.GetMethod('Inspect',$flags).Invoke($null,@($local,$roaming,$ct))
        foreach($item in $items){
            foreach($file in $cache.GetField('Files',$inst).GetValue($item)){
                if($file.Path -notin $files){throw 'Unrelated file surfaced'}
            }
            $map[(Field $item Id)]=$item
        }
        Expect-Files $map['gpu'] @($d1,$d2)
        Expect-Files $map['shader-low-nvidia'] @($nvidia)
        Expect-Files $map['shader-low-amd'] @($amd)
        Expect-Files $map['packages-crx'] @($crx,$blob)
        Expect-Files $map['packages-pnpm'] @($metadata)
        Expect-Files $map['chrome'] @($chrome)
        Expect-Files $map['firefox'] @($ff,$index)
        foreach($key in 'packages-pnpm','packages-crx'){if(!(Field $map[$key] Manual)){throw 'Must be opt-in'}}
        Expect-Files $map['temp'] @($stale,$edited,$ready,$afterLink)
        if($cache.GetField('Locked',$inst).GetValue($map['temp']).Count -ne 1){throw 'Open file not separated'}
        'PASS exact new cache scopes, no duplicates, linked, locked and newly created files excluded'
        $other=Fixture 'Roaming\Code\GPUCache\b'
        $recheck=$cache.GetMethod('Recheck',$inst)
        Expect-Files ($recheck.Invoke($map['code'],$null)) @($other,$editor)
        Replace-Entry $stale
        [IO.File]::WriteAllText($edited,'modified')
        [IO.File]::SetLastWriteTimeUtc($edited,$old)
        $lateHard=[IO.Path]::Combine($tree,'Kept','late.bin')
        [void](New-Item -ItemType HardLink -Path $lateHard -Target $afterLink)
        $files.Add($lateHard)
        $new=Fixture 'Local\Temp\new.tmp'
        $result=$cache.GetMethod('Execute',$inst).Invoke($map['temp'],@($ct,$null))
        if((Field $result Removed) -ne 1 -or (Field $result Bytes) -ne 8 -or (Field $result Left) -ne 3){throw 'Removal counters'}
        foreach($file in $files){if([IO.File]::Exists($file) -eq ($file -eq $ready)){throw ('Wrong result '+$file)}}
        $status=[Activator]::CreateInstance($a.GetType('Clicknwin.SweepResult'),$true)
        $status.GetType().GetMethod('Verify',$inst).Invoke($status,(,$recheck.Invoke($map['temp'],$null)))
        if(!(Field $status Fresh) -or $status.GetType().GetProperty('Done',$inst).GetValue($status)){throw 'False complete'}
        'PASS only original unmodified candidates removed, post-scan new roots and files reported'
    }finally{$lock.Dispose()}
    $result.GetType().GetMethod('Verify',$inst).Invoke($result,(,$recheck.Invoke($map['temp'],$null)))
    if((Field $result Excluded) -or (Field $result Locked) -or ![IO.File]::Exists($held)){throw 'Stale lock reported after refresh'}
    $empty=[Array]::CreateInstance($cache,0)
    if($cache.GetMethod('Refresh',$flags).Invoke($null,(,$empty)).Length){throw 'Empty refresh escaped its scope'}
    'PASS released files stay on disk and no longer count as locked, empty snapshots stay empty'
    # Hold a single real file until the timed progress callback cancels the run.
    # Duplicate only the in-memory reference to reach the 180 ms reporting interval.
    $row=$recheck.Invoke($map['temp'],$null)
    $samples=$cache.GetField('Files',$inst).GetValue($row)
    $entry=$samples | Where-Object {$_.Path -eq $held}
    if(!$entry){throw 'Missing cancellation fixture'}
    $samples.Clear();$samples.Add($entry)
    for($i=0;$i -lt 19;$i++){$samples.AddRange($samples)}
    $stop=[Threading.CancellationTokenSource]::new()
    $guard=[IO.File]::Open($held,'Open','Read','None')
    try{
        $cancel=[Action[int]]{param($count) $stop.Cancel();$guard.Dispose()}
        $r=$cache.GetMethod('Execute',$inst).Invoke($row,@($stop.Token,$cancel))
        if(!$stop.IsCancellationRequested -or !(Field $r Cancelled) -or (Field $r Removed) -or (Field $r Bytes) -or ![IO.File]::Exists($held)){throw 'Progress cancellation did not protect the newly unlocked file'}
        'PASS cancellation from progress leaves the newly unlocked file intact'
    }finally{$guard.Dispose();$stop.Dispose()}
    # One wide subtree exercises the shared Temp traversal. Check the first
    # published snapshot, not only the final state of the returned objects.
    $wide=[IO.Path]::Combine($tree,'Wide','Local')
    $regular=@()
    $extra=@()
    foreach($n in 1..40){
        $regular+=Fixture "Wide\Local\Temp\parent\$n\old.temp"
        $extra+=Fixture "Wide\Local\Temp\parent\$n\setup-old.log"
        [void](Fixture "Wide\Local\Temp\parent\$n\keep.log")
    }
    [void](Fixture 'Wide\Local\Temp\new.tmp' -Recent)
    [void](Fixture 'Wide\Local\Temp\new.cache' -Recent)
    $flat=@(foreach($n in 1..315){Fixture "Wide\Local\D3DSCache\item-$n.bin"})
    [void](Fixture 'Wide\Local\D3DSCache\recent.bin' -Recent)
    $seen=[Collections.Generic.List[string]]::new()
    $collect=$cache.GetMethod('Collect',$flags)
    $onReady=$collect.GetParameters()[4].ParameterType
    $publish={
        param($item)
        $id=Field $item Id
        if($seen.Contains($id)){throw 'Category published twice'}
        $seen.Add($id)
        if($id -in 'temp','temp-extra'){
            if((Field $item TooRecent) -ne 8){throw 'Recent bytes crossed categories'}
            if($id -eq 'temp'){Expect-Files $item $regular}else{Expect-Files $item $extra}
        }
    } -as $onReady
    $scanning=[Collections.Generic.List[string]]::new()
    $starting=[Action[string]]{param($title) $scanning.Add($title)}
    $found=$collect.Invoke($null,@($wide,$roaming,$ct,$null,$publish,$starting))
    if($seen.Count -ne $found.Length -or !$seen.Contains('temp-extra') -or !$seen.Contains('temp') -or $seen[0] -ne 'shader'){throw 'Partial scan order or missing results'}
    if($scanning.Count -ne ($found.Length-1) -or [string]::IsNullOrWhiteSpace($scanning[0])){throw 'Missing current category'}
    foreach($item in $found){
        $id=Field $item Id
        if($id -eq 'shader'){Expect-Files $item $flat}
        if($id -eq 'temp'){Expect-Files ($recheck.Invoke($item,$null)) $regular}
        if($id -eq 'temp-extra'){Expect-Files ($recheck.Invoke($item,$null)) $extra}
    }
    $stop=[Threading.CancellationTokenSource]::new()
    try{
        $seen.Clear()
        $cancelScan={param($item) $seen.Add((Field $item Id));$stop.Cancel()} -as $onReady
        try{[void]$collect.Invoke($null,@($wide,$roaming,$stop.Token,$null,$cancelScan,$null));throw 'Scan ignored cancellation'}
        catch{if($_.Exception.GetBaseException() -isnot [OperationCanceledException]){throw}}
        if($seen.Count -ne 1){throw 'Published a stale category'}
    }finally{$stop.Dispose()}
    $stop=[Threading.CancellationTokenSource]::new()
    try{
        $seen.Clear()
        $cancelPair={param($item) $id=Field $item Id;$seen.Add($id);if($id -eq 'temp'){$stop.Cancel()}} -as $onReady
        try{[void]$collect.Invoke($null,@($wide,$roaming,$stop.Token,$null,$cancelPair,$null));throw 'Paired scan ignored cancellation'}
        catch{if($_.Exception.GetBaseException() -isnot [OperationCanceledException]){throw}}
        if(!$seen.Contains('temp') -or $seen.Contains('temp-extra')){throw 'Published the second Temp category after cancellation'}
    }finally{$stop.Dispose()}
    'PASS incremental cache results, cancellation, flat file batches, wide Temp tree with disjoint categories and single-category recheck'
}finally{
    if([IO.Path]::GetDirectoryName($tree) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($tree) -match '^cnw-clean-[a-f0-9]{32}$'){
        foreach($p in $files){if($p.StartsWith($tree+'\',[StringComparison]::OrdinalIgnoreCase)){[IO.File]::Delete($p)}}
        foreach($d in ([IO.Directory]::GetDirectories($tree,'*','AllDirectories')|Sort-Object Length -Descending)){[IO.Directory]::Delete($d)}
        [IO.Directory]::Delete($tree)
    }
}
