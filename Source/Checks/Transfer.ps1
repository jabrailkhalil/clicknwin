param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,NonPublic'
$file=[IO.Path]::Combine([IO.Path]::GetTempPath(),('cnw-check-'+[guid]::NewGuid().ToString('N')+'.json'))
try{
    $type=$a.GetType('Clicknwin.Transfer')

    $tokens=[string[]]@('on:extensions','off:taskbar-left','package:Microsoft.PowerToys','app:Xynapse','remove:Microsoft.Copilot','key:1','color:2','on:index')
    $type.GetMethod('Save',$flags).Invoke($null,@($file,$tokens))
    if(($type.GetMethod('Load',$flags).Invoke($null,@($file)) -join '|') -ne ($tokens -join '|')){throw 'roundtrip'}
    foreach($bad in 'package:hello --source fake','app:cmd.exe','remove:Microsoft.WindowsStore','key:5','color:-1','on:unknown','on:extensions','off:extensions','package:https://example.com'){
        $ok=$false
        try{$type.GetMethod('Check',$flags).Invoke($null,(,[string[]]@('on:extensions',$bad)))}catch{$ok=$_.Exception.GetBaseException() -is [IO.InvalidDataException]}
        if(!$ok){throw ('accepted '+$bad)}
    }
    'PASS profile roundtrip and invalid IDs'
}finally{if([IO.File]::Exists($file)){[IO.File]::Delete($file)}}
$catalog=$a.GetType('Clicknwin.PackageShelf')
$all=$catalog.GetField('All',$flags).GetValue($null)
$ids=@(foreach($row in $all){$catalog.GetField('Id',$inst).GetValue($row)})
if($ids.Length -ne 249 -or ($ids|Sort-Object -Unique).Count -ne 249){throw 'catalog duplicates or missing'}
foreach($id in 'Xynapse','Microsoft.PowerToys','Ditto.Ditto','7zip.7zip','RandyRants.SharpKeys','Microsoft.Sysinternals.Autoruns'){
    if($ids -cnotcontains $id){throw $id}
}
if(@($ids|Where-Object {$_ -like 'msstore:*'}).Count -ne 2){throw 'store'}
'PASS package IDs, Store sources, PowerToys suite and Xynapse'
$art=$a.GetType('Clicknwin.PackageArt')
$readIcon=$art.GetMethod('Read',$flags)
$logos=0
foreach($id in $ids){
    $img=$readIcon.Invoke($null,@($id))
    if(!$img){
        if($id -notin 'Schniz.fnm','JesseDuffield.lazygit','Fleex255.PolicyPlus','BitSum.ProcessLasso'){throw "Missing package icon for $id"}
        continue
    }
    if(!$img.IsFrozen -or $img.PixelWidth -ne 56 -or $img.PixelHeight -ne 56){throw "Invalid dimensions for $id"}
    $logos++
}
if($logos -ne 245 -or $art.GetField('recent',$flags).GetValue($null).Count -gt 48){throw "Unexpected catalog icon count"}
'PASS offline package icons, HWiNFO, known fallback list and bounded WPF cache'
$updates=$a.GetType('Clicknwin.ProgramUpdateInfo')
$raw="Name            Id                  Version    Available
------------------------------------------------------------
Test utility    Vendor.Test         1.0        1.2
Broken          Vendor.Oth…         1.0        1.2"
$data=$updates.GetMethod('Parse',$flags).Invoke($null,@($raw))
if($data.Count -ne 1 -or $updates.GetField('Id',$inst).GetValue($data[0]) -cne 'Vendor.Test'){throw 'truncated update target'}
'PASS update list excludes truncated package IDs'
$clip=$a.GetType('Clicknwin.Shell').GetMethod('Clips',$flags)
if(($clip.Invoke($null,@([string[]]@('ab','cD','abcd'),'CD')) -join ',') -cne 'cD,abcd'){throw 'clipboard filter'}
'PASS case-independent text history search on synthetic entries'
$reg=[Microsoft.Win32.Registry]::CurrentUser
$prefix='Software\clicknwin\Tests\'+[guid]::NewGuid().ToString('N')
$tmp=$reg.CreateSubKey($prefix)
$c=$a.GetType('Clicknwin.SelectionColors')
$backend=$c.GetField('User',$flags)
$backend.SetValue($null,$tmp)
try{
    $key=$tmp.CreateSubKey('Control Panel\Colors')
    $key.SetValue('Hilight','23 46 69')
    foreach($i in 1,2,3,4,5,6,0){
        [void]$c.GetMethod('Apply',$flags).Invoke($null,@([int]$i))
        if($c.GetMethod('Current',$flags).Invoke($null,$null) -ne $i){throw 'selection mismatch'}
    }
    [void]$c.GetMethod('Apply',$flags).Invoke($null,@(-1))
    if($key.GetValue('Hilight') -cne '23 46 69' -or $key.GetValue('HotTrackingColor')){throw 'restore failed'}
    'PASS selection palette and exact restore of custom and absent values'
}finally{
    $backend.SetValue($null,$reg)
    if($key){$key.Dispose()};$tmp.Dispose()
    if($prefix -match '^Software\\clicknwin\\Tests\\[a-f0-9]{32}$'){$reg.DeleteSubKeyTree($prefix,$false)}
}
