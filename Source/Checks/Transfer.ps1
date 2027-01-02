param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,NonPublic'
$file=[IO.Path]::Combine([IO.Path]::GetTempPath(),('cnw-check-'+[guid]::NewGuid().ToString('N')+'.json'))
try{
    $type=$a.GetType('Clicknwin.Transfer')

    $tokens=[string[]]@('on:extensions','off:taskbar-left','package:Microsoft.PowerToys','app:Xynapse','app:XynapseLight','msstore:9NBLGGH516XP','remove:Microsoft.Copilot','key:1','color:2','on:index')
    $type.GetMethod('Save',$flags).Invoke($null,@($file,$tokens))
    if(($type.GetMethod('Load',$flags).Invoke($null,@($file)) -join '|') -ne ($tokens -join '|')){throw 'roundtrip'}
    foreach($bad in 'msstore:ZZZZZZZZZZZZ','msstore:9NBLGGH516XP --silent','msstore:9NBLGGH516XP:other','package:hello --source fake','app:cmd.exe','remove:Microsoft.WindowsStore','key:5','color:-1','on:unknown','on:extensions','off:extensions','package:https://example.com'){
        $ok=$false
        try{$type.GetMethod('Check',$flags).Invoke($null,(,[string[]]@('on:extensions',$bad)))}catch{$ok=$_.Exception.GetBaseException() -is [IO.InvalidDataException]}
        if(!$ok){throw ('accepted '+$bad)}
    }
    'PASS profile roundtrip and invalid IDs'
}finally{if([IO.File]::Exists($file)){[IO.File]::Delete($file)}}
$catalog=$a.GetType('Clicknwin.PackageShelf')
$all=$catalog.GetField('All',$flags).GetValue($null)
$ids=@(foreach($row in $all){$catalog.GetField('Id',$inst).GetValue($row)})
if($ids.Length -ne 261 -or ($ids|Sort-Object -Unique).Count -ne 261){throw 'catalog duplicates or missing'}
foreach($id in 'app:shifrus','app:translate','app:beam','app:find','app:clicknwin','XynapseLight','Xynapse','Microsoft.PowerToys','Ditto.Ditto','7zip.7zip','RandyRants.SharpKeys','Microsoft.Sysinternals.Autoruns',
        'Anomaly.OpenCode.Desktop','Spotify.Spotify','OpenAI.ChatGPT','BluePointLilac.ContextMenuManager'){
    if($ids -cnotcontains $id){throw $id}
}
if(@($ids|Where-Object {$_ -like 'msstore:*'}).Count -ne 3){throw 'store'}
# Every selectable item on the site uses one of these symbolic IDs.
$fromSite=[string[]]@(foreach($id in $ids){
    # Bundled apps and portable-only downloads with a folder picker have no silent route.
    if($id -in 'app:find','app:clicknwin','app:shifrus'){continue}
    if($id -in 'Xynapse','XynapseLight'){"app:$id"}
    elseif($id.Contains(':')){$id}
    else{"package:$id"}
})
$roundTrip=$type.GetMethod('Check',$flags).Invoke($null,(,$fromSite))
if($roundTrip.Length -ne $ids.Length-3){throw 'Store transfer catalog'}
'PASS Store website profile, explicit Microsoft Store IDs and rejected unknown IDs'

'PASS package IDs, Store sources, PowerToys suite and Xynapse'
$art=$a.GetType('Clicknwin.PackageArt')
$readIcon=$art.GetMethod('Read',$flags)
$logos=0
foreach($id in $ids){
    # First-party entries with embedded ICOs or built-in vector art.
    if($id -in 'app:shifrus','app:translate','app:beam','app:find','app:clicknwin','XynapseLight'){continue}
    $img=$readIcon.Invoke($null,@($id))
    if(!$img){
        if($id -notin 'Schniz.fnm','JesseDuffield.lazygit','Fleex255.PolicyPlus','BitSum.ProcessLasso','Spotify.Spotify','BluePointLilac.ContextMenuManager'){throw "Missing package icon for $id"}
        continue
    }
    if(!$img.IsFrozen -or $img.PixelWidth -ne 56 -or $img.PixelHeight -ne 56){throw "Invalid dimensions for $id"}
    $logos++
}
if($logos -ne ($ids.Length - 12) -or $art.GetField('recent',$flags).GetValue($null).Count -gt 48){throw "Unexpected catalog icon count"}
'PASS offline package icons, HWiNFO, known fallback list and bounded WPF cache'
$updates=$a.GetType('Clicknwin.ProgramUpdateInfo')
$raw="Name            Id                  Version    Available
------------------------------------------------------------
Test utility    Vendor.Test         1.0        1.2
Broken          Vendor.Oth…         1.0        1.2"
$data=$updates.GetMethod('Parse',$flags).Invoke($null,@($raw))
if($data.Count -ne 1 -or $updates.GetField('Id',$inst).GetValue($data[0]) -cne 'Vendor.Test'){throw 'truncated update target'}
'PASS update list excludes truncated package IDs'
$key=$a.GetType('Clicknwin.Shell').GetMethod('UpdateKey',$flags)
$installed=$updates.GetMethod('Installed',$inst)
$sample=$data[0]
if(!$installed.Invoke($sample,@('Test utility    Vendor.Test     1.2    '))){throw 'Exact install not recognized'}
foreach($wrong in 'Vendor.Test 1.20','Vendor.Test 1.0  1.2','Other.Vendor.Test 1.2','Vendor.Test.Next 1.2'){
    if($installed.Invoke($sample,@($wrong))){throw "Wrong install recognized $wrong"}
}
$selected=$key.Invoke($null,@($sample))
foreach($field in 'Available','Current','Id'){
    $prop=$updates.GetField($field,$inst)
    $prev=$prop.GetValue($sample)
    $prop.SetValue($sample,$prev+'.1')
    if($key.Invoke($null,@($sample)) -ceq $selected){throw "Stale queue item $field"}
    $prop.SetValue($sample,$prev)
}
'PASS update queue requires unchanged versions and ID, verifies actual installed column'
$present=$updates.GetMethod('PackagePresent',$flags)
$desk="Name    ID              Version`n--------------------------------`nAnyDesk AnyDesk.AnyDesk ad 9.8.6"
if(!$present.Invoke($null,@($desk,'AnyDesk.AnyDesk','winget','9.8.6'))){throw 'AnyDesk ad prefix'}
foreach($wrong in '9.8','9.8.60','9.6.11'){
    if($present.Invoke($null,@($desk,'AnyDesk.AnyDesk','winget',$wrong))){throw 'Wrong AnyDesk version'}
}
if($present.Invoke($null,@($desk.Replace('AnyDesk.AnyDesk','Someone.AnyDesk'),'Someone.AnyDesk','winget','9.8.6'))){throw 'AnyDesk prefix applied to unrelated package'}
'PASS AnyDesk installed ad version, strict product and full version'
$parse=$updates.GetMethod('Parse',$flags)
$nl=[Environment]::NewLine
$dash='-'*56
foreach($head in 'Name|Id|Version|Available','Имя|ИД|Версия|Доступно','Name|ID|Version|Verfügbar','Nom|ID|Version|Disponible','Nombre|Id|Versión|Disponible'){
    $tokens=$head.Split('|')
    $hdr=$tokens[0].PadRight(16)+$tokens[1].PadRight(20)+$tokens[2]+' '+$tokens[3]
    $row='Éditeur'.PadRight(16)+'Vendor.Test'.PadRight(20)+'1.0'.PadRight($tokens[2].Length+1)+'1.2'
    $output=([char]27).ToString()+'[?25l'+$hdr+$nl+$dash+$nl+$row
    $items=$parse.Invoke($null,@($output))
    if($items.Count -ne 1 -or $updates.GetField('Available',$inst).GetValue($items[0]) -cne '1.2'){throw "Localized list failed $head"}
    if(!$installed.Invoke($sample,@($output.Replace('1.0','1.2')))){throw "Localized verification failed $head"}
    if($installed.Invoke($sample,@($output))){throw "Available version mistaken for installed $head"}
}
$chinese='名称'+' '*12+'ID'.PadRight(20)+'版本 可用'+$nl+$dash+$nl+'图像工具'+' '*8+'Vendor.Test'.PadRight(20)+'1.0  1.2'
$items=$parse.Invoke($null,@($chinese))
if($items.Count -ne 1 -or $updates.GetField('Name',$inst).GetValue($items[0]) -cne '图像工具'){throw 'CJK width changed the name or ID'}
$table='Name'.PadRight(22)+'Id'.PadRight(18)+'Version Available Source'+$nl+$dash+$nl
$first='Test tool'.PadRight(22)+'Vendor.Test'.PadRight(18)+'1.0     1.2       winget'
$second='Vendor.Test 1.2'.PadRight(22)+'Vendor.Other'.PadRight(18)+'1.1     1.4       winget'
if($installed.Invoke($sample,@($table+$second))){throw 'Display name mistaken for installed version'}
$out=$table+$first+$nl+$second.Replace('winget','msstore')+$nl+$nl+'Pinned'+$nl+$table+$second
$items=$parse.Invoke($null,@($out))
if($items.Count -ne 1 -or $updates.GetField('Id',$inst).GetValue($items[0]) -cne 'Vendor.Test'){throw 'Wrong source or blocked table included'}
$items=$parse.Invoke($null,@($table+$first+$nl+$first.Replace('1.2','1.…')+$nl+$second))
if($items.Count -ne 1 -or $updates.GetField('Id',$inst).GetValue($items[0]) -cne 'Vendor.Other'){throw 'Ambiguous package selected'}
foreach($empty in 'No packages need an update.','Доступные обновления не найдены.','找不到可用的升级。'){
    if($parse.Invoke($null,@($empty)).Count -ne 0){throw 'Empty upgrade list rejected'}
}
$badTable='Name'.PadRight(16)+'Id'.PadRight(20)+'Version Source'+$nl+$dash+$nl+'Test'.PadRight(16)+'Vendor.Test'.PadRight(20)+'1.0     winget'
foreach($invalid in 'An unexpected network error',$badTable){
    try{$null=$parse.Invoke($null,@($invalid));throw 'Unexpected output was accepted as an upgrade table'}
    catch{if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}}
}
$query=$a.GetType('Clicknwin.Packages').GetMethod('ReadWinget',$flags)
try{$null=$query.Invoke($null,@('','list --upgrade-available',[Threading.CancellationToken]::new($true)));throw 'Cancelled query started'}
catch{if($_.Exception.GetBaseException() -isnot [OperationCanceledException]){throw}}
try{$null=$query.Invoke($null,@('','upgrade --id Vendor.Test',[Threading.CancellationToken]::None));throw 'Installer accepted as a read-only query'}
catch{if($_.Exception.GetBaseException() -isnot [ArgumentException]){throw}}
$kind=$a.GetType('Clicknwin.Shell').GetMethod('ParseInstallerType',$flags)
foreach($msg in 'Installer Type:','Тип установщика:','Installertyp:',"Type du programme d’installation :",'Tipo de instalador:','安装程序类型：'){
    if($kind.Invoke($null,@('  '+$msg+' zip (portable)')) -cne 'zip (portable)'){throw "Localized installer type failed $msg"}
}
'PASS localized WinGet tables, wide text, approved sources, duplicates, installer types and empty results'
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
    foreach($i in 1,2,3,4,5,6,7,8,9,10,11,12,13,0){
        [void]$c.GetMethod('Apply',$flags).Invoke($null,@([int]$i))
        if($c.GetMethod('Current',$flags).Invoke($null,$null) -ne $i){throw 'selection mismatch'}
    }
    [void]$c.GetMethod('Custom',$flags).Invoke($null,@([byte]90,[byte]99,[byte]105))
    if($key.GetValue('Hilight') -cne '90 99 105' -or $key.GetValue('HotTrackingColor') -cne '90 99 105'){throw 'Custom highlight'}
    [void]$c.GetMethod('Apply',$flags).Invoke($null,@(-1))
    if($key.GetValue('Hilight') -cne '23 46 69' -or $key.GetValue('HotTrackingColor')){throw 'restore failed'}
    'PASS selection palette and exact restore of custom and absent values'
    $cursor=$a.GetType('Clicknwin.CursorTheme')
    $user=$cursor.GetField('User',$flags)
    $prevUser=$user.GetValue($null)
    $ck=$tmp.CreateSubKey('Control Panel\Cursors')
    try{
        $user.SetValue($null,$tmp)
        $ck.SetValue('CursorBaseSize',37)
        foreach($size in 32,48,64){
            [void]$cursor.GetMethod('Sized',$flags).Invoke($null,@('standard',$size))
            # Each option selects distinct Windows files. A separate accessibility
            # setting must survive this operation, including nonstandard sizes.
            if($ck.GetValue('CursorBaseSize') -ne 37){throw 'Windows pointer scale changed'}
            if($cursor.GetMethod('Size',$flags).Invoke($null,$null) -ne $size){throw 'Cursor size not detected'}
            $suffix=if($size -eq 64){'_xl'}elseif($size -eq 48){'_l'}else{''}
            if([IO.Path]::GetFileName($ck.GetValue('Arrow')) -ine ('aero_arrow'+$suffix+'.cur')){throw 'Wrong cursor file'}
        }
        [void]$cursor.GetMethod('Apply',$flags).Invoke($null,@('restore'))
        if($ck.GetValue('CursorBaseSize') -ne 37 -or $ck.GetValue('Arrow')){throw 'Cursor restore'}
    }finally{$ck.Dispose();$user.SetValue($null,$prevUser)}
    'PASS pointer size and rollback in an isolated registry key'
    $audio=$a.GetType('Clicknwin.TaskbarAudio')
    $match=$audio.GetMethod('Matches',$flags)
    if(!$match.Invoke($null,@('Spotify','Appid: SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify','Spotify')) -or
       $match.Invoke($null,@('Chrome','Appid: Chrome._crx_unrelated','chrome')) -or
       $match.Invoke($null,@('Player','Other','Player'))){throw 'taskbar identity'}
    if($audio.GetMethod('Adjust',$flags).Invoke($null,@([single]0.99,2)) -ne 1 -or
       $audio.GetMethod('Adjust',$flags).Invoke($null,@([single]0.01,-2)) -ne 0){throw 'volume bounds'}
    'PASS application matching and volume limits without changing system audio'
    $probe=$audio.GetMethod('ApplyAt',$flags)
    if($probe.Invoke($null,@([IntPtr]::Zero,5,5,0)) -ne 0){throw 'Invalid taskbar accepted'}
    if(!$match.Invoke($null,@('Firefox','Appid: A0AE3D7A22234E36','firefox')) -or
        $match.Invoke($null,@('Firefox','Appid: A0AE3D7A22234E36','Steam'))){throw 'Opaque Firefox button ID'}
    'PASS opaque app ID and missing taskbar'
    $set=$a.GetType('Clicknwin.Choices')
    $store=$a.GetType('Clicknwin.Platform').GetField('UserStore',$flags)
    $original=$store.GetValue($null)
    $folder=Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($folder)
    try{
        $store.SetValue($null,$folder)
        foreach($file in 'ignored-updates.txt','clean-selection.txt'){
            $ids=$set.GetMethod('Load',$flags).Invoke($null,@($file))
            [void]$ids.Add('Vendor.Test')
            $set.GetMethod('Save',$flags).Invoke($null,@($file,$ids))
            $again=$set.GetMethod('Load',$flags).Invoke($null,@($file))
            if(!$again.Contains('vendor.TEST') -or $again.Contains('Vendor.TestPlus')){throw 'ID scope'}
            $again.Clear()
            $set.GetMethod('Save',$flags).Invoke($null,@($file,$again))
            if($set.GetMethod('Load',$flags).Invoke($null,@($file)).Count){throw 'Restore choice'}
            [IO.File]::Delete([IO.Path]::Combine($folder,$file))
        }
        'PASS exact package IDs, clear selection and persisted choices'
    }finally{
        $store.SetValue($null,$original)
        if([IO.Directory]::GetFileSystemEntries($folder).Count -eq 0){[IO.Directory]::Delete($folder,$false)}
    }
}finally{
    $backend.SetValue($null,$reg)
    if($key){$key.Dispose()};$tmp.Dispose()
    if($prefix -match '^Software\\clicknwin\\Tests\\[a-f0-9]{32}$'){$reg.DeleteSubKeyTree($prefix,$false)}
}
