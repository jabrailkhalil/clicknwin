param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore
$a=[Reflection.Assembly]::LoadFrom($Exe)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$type=$a.GetType('Clicknwin.FileMaintenance')
$dir=[IO.Path]::Combine([IO.Path]::GetTempPath(),('clicknwin-test-'+[guid]::NewGuid().ToString('N')))
[void][IO.Directory]::CreateDirectory($dir)
$ct=[Threading.CancellationToken]::None
$first=[IO.Path]::Combine($dir,'01 test.bin')
$second=[IO.Path]::Combine($dir,'02 & file.bin')
$different=[IO.Path]::Combine($dir,'03.bin')
try{
    $bytes=[byte[]]::new(1048576)
    [IO.File]::WriteAllBytes($first,$bytes)
    [IO.File]::WriteAllBytes($second,$bytes)
    $bytes[0]=6
    [IO.File]::WriteAllBytes($different,$bytes)
    $found=$type.GetMethod('Find',$st).Invoke($null,@($dir,$ct))
    if($found.Count -ne 1){throw 'duplicate count'}
    $check=$type.GetMethod('Check',$st)
    $check.Invoke($null,@($found[0]))
    [IO.File]::WriteAllBytes($second,$bytes)
    try{$check.Invoke($null,@($found[0]));throw 'Missed file change'}catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    'PASS duplicates and changed copy'
    $lock=[IO.File]::Open($different,'Open','Read','None')
    try{
       $owners=$a.GetType('Clicknwin.LockOwners').GetMethod('Find',$st).Invoke($null,@($different))
       if($owners -notmatch "PID $PID\b"){throw 'Missing lock owner'}
       'PASS lock owner'
    }finally{$lock.Dispose()}
    $before=(Get-FileHash -LiteralPath $first).Hash
    $compact=$type.GetMethod('Compact',$st)
    foreach($index in 0,3,1,3,2,3,4){
        $status=$compact.Invoke($null,@($first,$index,$ct))
        if($type.GetMethod('Compressed',$st).Invoke($null,@($first)) -ne ($index -lt 3)){throw "No WOF transition $index $status"}
        if(!$status -or (Get-FileHash -LiteralPath $first).Hash -ne $before){throw 'compact data changed'}
        "PASS compact $index"
    }
    $media=$a.GetType('Clicknwin.Media')
    foreach($bad in 'https://youtube.com.example.org/watch?v=5NBqbUUB1Pk','https://youtube.com/playlist?list=a','file:///c:/test',''){
        try{$media.GetMethod('WatchUrl',$st).Invoke($null,@($bad));throw 'bad input accepted'}catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    }
    'PASS invalid links'
}finally{
    foreach($p in $first,$second,$different){if([IO.Path]::GetDirectoryName($p) -eq $dir -and [IO.File]::Exists($p)){[IO.File]::Delete($p)}}
    if([IO.Directory]::Exists($dir)){[IO.Directory]::Delete($dir,$false)}
}
