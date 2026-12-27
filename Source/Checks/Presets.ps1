param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Xaml,System.IO.Compression
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,NonPublic,Public'
$setup=$asm.GetType('Clicknwin.SetupSet')
$parse=$setup.GetMethod('Parse',$flags)
$raw=$setup.GetMethod('Raw',$flags)
$path=Join-Path ([IO.Path]::GetTempPath()) ('cnw-presets-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($path)
try{
    $file=Join-Path $path 'setup.json'
    foreach($name in 'Basic','Night','Work','Author'){
        $set=$setup.GetField($name,$flags).GetValue($null)
        $setup.GetMethod('Save',$inst).Invoke($set,@([string]$file))
        $result=$setup.GetMethod('Load',$flags).Invoke($null,@([string]$file))
        foreach($key in 'Settings','Programs'){
            $field=$setup.GetField($key,$inst)
            if(($field.GetValue($result) -join ',') -ne ($field.GetValue($set) -join ',')){throw $name}
        }
        if($name -eq 'Author' -and ($setup.GetField('Programs',$inst).GetValue($result) -join ',') -ne 'translate,beam'){throw 'Author set'}
    }
    foreach($bad in '{"clicknwin":2,"settings":["service-split"],"programs":[]}','{"clicknwin":2,"settings":[],"programs":["D:\\test.exe"]}','{"clicknwin":2,"programs":[],"settings":[]}','{"clicknwin":77,"programs":["beam"]}','not JSON',('x'*65537)){
        $failed=$false;try{[void]$parse.Invoke($null,@([string]$bad))}catch{$failed=$true}
        if(!$failed){throw 'Invalid preset accepted'}
    }
    foreach($link in 'https://github.com/test/a/blob/main/desktop.json','https://raw.githubusercontent.com/test/a/main/desktop.json'){
        if($raw.Invoke($null,@($link)).AbsoluteUri -ne 'https://raw.githubusercontent.com/test/a/main/desktop.json'){throw 'URL'}
    }
    foreach($bad in 'http://github.com/test/a/blob/main/profile.json','https://example.com/a/b/blob/main/file.json','https://github.com:1234/test/a/blob/main/desktop.json','https://github.com/one/two/blob/main/tool.exe','https://github.com/test/a/blob/main/desktop.json?token=invalid'){
        $failed=$false;try{[void]$raw.Invoke($null,@($bad))}catch{$failed=$true}
        if(!$failed){throw 'Unexpected remote URL'}
    }
    'PASS 4 presets, export, reimport and rejection of invalid options, packages, URLs and oversized JSON'
    $local=Join-Path $path 'Local'
    $gpu=Join-Path $local 'NVIDIA\DXCache';[void][IO.Directory]::CreateDirectory($gpu)
    $open=Join-Path $gpu 'in-use.bin';$free=Join-Path $gpu 'free.bin';$fresh=Join-Path $gpu 'new.bin'
    foreach($item in $open,$free,$fresh){[IO.File]::WriteAllBytes($item,[byte[]]@(1,2,3,4))}
    foreach($item in $open,$free){[IO.File]::SetCreationTimeUtc($item,[DateTime]::UtcNow.AddDays(-2));[IO.File]::SetLastWriteTimeUtc($item,[DateTime]::UtcNow.AddDays(-2))}
    $cache=$asm.GetType('Clicknwin.CacheSweep')
    $guard=[IO.File]::Open($open,'Open','Read','None')
    try{
        $list=$cache.GetMethod('Inspect',$flags).Invoke($null,@([string]$local,[string]($path+'\Roaming'),[Threading.CancellationToken]::None))
        $item=@($list|Where-Object {$cache.GetField('Id',$inst).GetValue($_) -eq 'shader'})[0]
        if($cache.GetField('Locked',$inst).GetValue($item).Count -ne 1 -or $cache.GetField('Size',$inst).GetValue($item) -ne 4){throw 'Incorrect free space'}
        $files=$cache.GetField('Files',$inst).GetValue($item)
        if($files.Count -ne 1 -or $files[0].Path -ne $free){throw 'Unexpected file'}
        [void]$cache.GetMethod('Clean',$inst).Invoke($item,@([Threading.CancellationToken]::None))
        if((Test-Path -LiteralPath $free) -or !(Test-Path -LiteralPath $fresh) -or !(Test-Path -LiteralPath $open)){throw 'Snapshot handling'}
        $rescan=$cache.GetMethod('Recheck',$inst).Invoke($item,$null)
        if($cache.GetProperty('Available',$inst).GetValue($rescan,$null)){throw 'Locked cache offered again'}
    }finally{$guard.Dispose()}
    $rescan=$cache.GetMethod('Recheck',$inst).Invoke($item,$null)
    if($cache.GetField('Size',$inst).GetValue($rescan) -ne 4){throw 'Recheck after unlock'}
    'PASS NVIDIA cache fixture: no locked or fresh bytes offered, unlocked shader offered after refresh'
}finally{
    $resolved=[IO.Path]::GetFullPath($path)
    if($resolved -eq $path -and [IO.Path]::GetDirectoryName($resolved) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($resolved) -match '^cnw-presets-[a-f0-9]{32}$'){
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}