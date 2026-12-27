# Synthetic OTA tree only. This test never invokes the elevated worker or an installer.
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe))
$t=$a.GetType('Clicknwin.NvidiaCleanup',$true)
$sf=[reflection.bindingflags]'Static,NonPublic'
$ins=[reflection.bindingflags]'Instance,NonPublic'
$ct=[Threading.CancellationToken]::None
$dir=[IO.Path]::Combine([IO.Path]::GetTempPath(),('cnw-nv-'+[guid]::NewGuid().ToString('N')))
$old=[datetime]::UtcNow.AddDays(-20)
$task='b'*32
$driver='617.42'
$grd=[IO.Path]::Combine($dir,'ota-artifacts\grd')
$folder=[IO.Path]::Combine($grd,'post-processing',$task)
$archive=[IO.Path]::Combine($grd,$task,'617.42-win11-dch-whql.exe')
$st=[IO.Path]::Combine($dir,'status\grd')
$setup=[IO.Path]::Combine($folder,'setup.exe')
$cfg=[IO.Path]::Combine($folder,'setup.cfg')
$sys=[IO.Path]::Combine($folder,'Display.Driver\nvlddmkm.sys')
$pending=[IO.Path]::Combine($dir,'ota-artifacts\nvapp\post-processing',$task,'setup.exe')
$next=[IO.Path]::Combine($grd,'post-processing',('c'*32),'setup.exe')
$dl=[IO.Path]::Combine($st,'download.json')
$pp=[IO.Path]::Combine($st,'postprocessing.json')
$files=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
function New-FixtureFile([string]$path,[string]$data) {
    if(![IO.Path]::GetFullPath($path).StartsWith($dir+'\')){throw 'Wrong root'}
    [void]$files.Add($path)
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    [IO.File]::WriteAllText($path,$data)
    [IO.File]::SetCreationTimeUtc($path,$old)
    [IO.File]::SetLastWriteTimeUtc($path,$old)
}
function Inspect-Package([string]$v='617.42'){
    $item=$t.GetMethod('Inspect',$sf).Invoke($null,@($dir,$v,$ct))
    if(!$item){return}
    $list=$item.GetType().GetField('Files',$ins).GetValue($item)
    if($list.Count -ne 3 -or !$item.GetType().GetField('Manual',$ins).GetValue($item)){throw 'Invalid manual category'}
    foreach($entry in $list){if($entry.Path -notin @($setup,$cfg,$sys)){throw 'Unexpected file'}}
    $item.GetType().GetField('Nvidia',$ins).GetValue($item)
}
function Expect-Rejection([scriptblock]$body){
    $refused=$false
    try{& $body}catch{$refused=$true}
    if(!$refused){throw 'Expected rejection'}
    foreach($f in $setup,$cfg,$sys,$dl,$pp,$next,$pending,$archive){if(![IO.File]::Exists($f)){throw 'Partial removal'}}
}
try{
    New-FixtureFile $setup 'setup'
    New-FixtureFile $cfg '<setup version="617.42"/>'
    New-FixtureFile $sys 'sys'
    New-FixtureFile $pending 'preserve app update'
    New-FixtureFile $next 'preserve other driver'
    New-FixtureFile $archive 'data'
    $download=@{version=$driver;taskId=$task;fileLocation=$archive;downloadTypeInfo=@{componentName='grd'};percentComplete=100;state=8;errorCode=0;totalBytes=4;downloadedBytes=4}
    $post=@{taskId=$task;componentName='grd';status=1;postProcessingInput=$archive;taskOutput=$setup;actions=@(@{output=$setup;status=2;postProcessingActionConfig=@{name='extract'}})}
    New-FixtureFile $dl (ConvertTo-Json -InputObject @($download) -Depth 6)
    New-FixtureFile $pp (ConvertTo-Json -InputObject @($post) -Depth 6)
    if(Inspect-Package '615.00'){throw 'Not installed'}
    $x=Inspect-Package
    if(!$x){throw 'No candidates'}
    if($a.GetType('Clicknwin.Shell').GetMethod('CachePreference',$sf).Invoke($null,@('nvidia-extracted'))){throw 'NVIDIA opt-in must not persist'}
    $compare=$t.GetMethod('Compare',$ins)
    Expect-Rejection { $compare.Invoke($x,@($ct,$null)) } # no valid signature
    $post.actions[0].output=$pending
    New-FixtureFile $pp (ConvertTo-Json -InputObject @($post) -Depth 6)
    if(Inspect-Package){throw 'Cross-package status'}
    $post.actions[0].output=$setup
    New-FixtureFile $pp (ConvertTo-Json -InputObject @($post) -Depth 6)
    [IO.File]::SetCreationTimeUtc($sys,[datetime]::UtcNow)
    if(Inspect-Package){throw 'Freshly copied file'}
    [IO.File]::SetCreationTimeUtc($sys,$old)
    $x=Inspect-Package
    $remove=$t.GetMethod('RemoveCopies',$ins)
    $held=[IO.File]::Open($sys,'Open','Read','None')
    try{
        if(Inspect-Package){throw 'Locked file'}
        $locked=$t.GetMethod('ReadPackage',$sf).Invoke($null,@($dir,$driver,$ct,$true))
        if(!$locked -or !$locked.GetType().GetProperty('DriverWaiting',$ins).GetValue($locked,$null) -or
            $locked.GetType().GetProperty('Available',$ins).GetValue($locked,$null) -or
            $locked.GetType().GetField('Files',$ins).GetValue($locked).Count -ne 0 -or
            $locked.GetType().GetField('Size',$ins).GetValue($locked) -ne 0){throw 'Locked NVIDIA package must be informative only'}
        Expect-Rejection { $remove.Invoke($x,$null) }
    }finally{$held.Dispose()}
    if(!(Inspect-Package)){throw 'Released NVIDIA files must be discoverable again'}
    'PASS locked NVIDIA package shown read-only, strict scanner refuses it, unlocked rescan succeeds'
    $before=[IO.Path]::Combine($folder,'Display.Driver\new.log')
    New-FixtureFile $before 'added during verification'
    Expect-Rejection { $remove.Invoke($x,$null) }
    if(![IO.File]::Exists($before)){throw 'Removed an unreviewed item'}
    [IO.File]::Delete($before)
    [IO.File]::WriteAllText($sys,'new')
    [IO.File]::SetLastWriteTimeUtc($sys,$old)
    Expect-Rejection { $remove.Invoke($x,$null) }
    'PASS NVIDIA current-version gate, one-time selection, unsigned file, cross-package status, age, locked and changed contents'
    # Test the low-level batch operation only on the reviewed synthetic tree.
    $x=Inspect-Package
    if(!$x -or $t.GetField('Root',$ins).GetValue($x) -ne $folder){throw 'Unsafe fixture'}
    $row=$a.GetType('Clicknwin.CacheSweep').GetMethod('DriverCopies',$sf).Invoke($null,@($x))
    if(!$row.GetType().GetField('Busy',$ins).GetValue($row)){
        [void]$remove.Invoke($x,$null)
        if([IO.Directory]::Exists($folder) -or (Inspect-Package)){throw 'Payload remained'}
        foreach($f in $archive,$pending,$next,$dl,$pp){if(![IO.File]::Exists($f)){throw 'Removed a protected file'}}
        'PASS NVIDIA batch removes only reviewed copies, keeps installer, status, app update and other driver'
    }else{'SKIP active installation'}
}finally{
    if([IO.Path]::GetDirectoryName($dir) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($dir) -match '^cnw-nv-[a-f0-9]{32}$'){
        foreach($f in $files){if([IO.File]::Exists($f)){[IO.File]::Delete($f)}}
        foreach($d in ([IO.Directory]::GetDirectories($dir,'*','AllDirectories')|Sort-Object Length -Descending)){[IO.Directory]::Delete($d)}
        [IO.Directory]::Delete($dir)
    }
}
