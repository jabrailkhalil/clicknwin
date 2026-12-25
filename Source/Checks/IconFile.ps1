param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
# Use a private test directory and a copy of the app as a PE image. No system
# paths, admin worker, registry or Windows resources are modified by this test.
$a=[Reflection.Assembly]::LoadFrom($Exe)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$resources=$a.GetType('Clicknwin.BlueResources')
$icons=$a.GetType('Clicknwin.WindowsIconFile')
$swap=$icons.GetMethod('Swap',$st)
$clean=$icons.GetMethod('ReleaseOldImages',$st)
$root=[IO.Path]::Combine([IO.Path]::GetTempPath(),('clicknwin-icons-'+[Guid]::NewGuid().ToString('N')))
$dir=[IO.Path]::Combine($root,'store')
$live=[IO.Path]::Combine($root,'test.mun')
$stage=[IO.Path]::Combine($dir,'stage.mun')
$decoy=[IO.Path]::Combine($dir,('imageres-'+[Guid]::NewGuid().ToString('N')+'-'+('0'*64)+'.inuse'))
[void][IO.Directory]::CreateDirectory($dir)
try{
    [IO.File]::Copy($Exe,$live)
    [IO.File]::WriteAllText($stage,'verified test image')
    [IO.File]::WriteAllText($decoy,'keep')
    $old=(Get-FileHash -LiteralPath $live).Hash
    $new=(Get-FileHash -LiteralPath $stage).Hash
    foreach($pair in @(@($old,$old),@($new,$new))){
        $failed=$false
        try{[void]$swap.Invoke($null,@($stage,$live,$pair[0],$pair[1],$true))}
        catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw};$failed=$true}
        if(!$failed -or (Get-FileHash -LiteralPath $live).Hash -ne $old){throw 'Changed file accepted'}
    }
    $reader=[IO.File]::OpenRead($live)
    try{
        $failed=$false
        try{[void]$swap.Invoke($null,@($stage,$live,$old,$new,$true))}
        catch{if($_.Exception.GetBaseException().Message -notmatch '\b(32|33)\b'){throw};$failed=$true}
        if(!$failed -or (Get-FileHash -LiteralPath $live).Hash -ne $old){throw 'Reader lock ignored'}
    }finally{$reader.Dispose()}
    $module=$resources.GetMethod('Open',$st).Invoke($null,@($live))
    try{
        [void]$swap.Invoke($null,@($stage,$live,$old,$new,$true))
        if([IO.File]::Exists($stage) -or (Get-FileHash -LiteralPath $live).Hash -ne $new){throw 'Mapped image not replaced'}
        $names=@([IO.Directory]::GetFiles($dir,'imageres-*.inuse')|Where-Object {$_ -ne $decoy})
        if($names.Count -gt 1){throw 'Multiple links for a single change'}
        foreach($file in $names){if((Get-FileHash -LiteralPath $file).Hash -ne $old){throw 'Wrong held image'}}
    }finally{[void]$resources.GetMethod('FreeLibrary',$st).Invoke($null,@($module))}
    [void]$clean.Invoke($null,@($dir))
    if([IO.File]::ReadAllText($decoy) -ne 'keep' -or [IO.Directory]::GetFiles($dir).Length -ne 1){throw 'Incorrect link cleanup'}
    'PASS mapped icon replacement, stale files, reader lock, cleanup after release'
}finally{
    foreach($file in $live,$stage,$decoy){if([IO.File]::Exists($file)){[IO.File]::Delete($file)}}
    if(![IO.Directory]::GetFileSystemEntries($dir).Length){[IO.Directory]::Delete($dir)}
    if(![IO.Directory]::GetFileSystemEntries($root).Length){[IO.Directory]::Delete($root)}
}
