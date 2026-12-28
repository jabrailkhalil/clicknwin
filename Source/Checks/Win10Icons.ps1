# Test the Windows 10 path on either OS. Use only a temporary HKCU branch,
# disposable ICO files and a test shortcut. Never run the elevated worker.
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Xml.Linq,System.IO.Compression
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$folder=$a.GetType('Clicknwin.FolderIcons',$true)
$explorer=$a.GetType('Clicknwin.ExplorerIcons',$true)
# A valid ICO directory can still contain transparent images. Decode and
# sample all ten sizes, including the center stroke of the code emblem.
$marks=$a.GetType('Clicknwin.FolderMarks')
$matchesTone=$a.GetType('Clicknwin.IconPalette').GetMethod('MatchesTone',$st)
foreach($tone in 'blue','mint','violet','rose','amber','gray'){
    $bytes=$marks.GetMethod('Build',$st).Invoke($null,@($tone,'code'))
    $stream=[IO.MemoryStream]::new($bytes)
    try{
        $ico=[Windows.Media.Imaging.IconBitmapDecoder]::new($stream,0,1)
        if($ico.Frames.Count -ne 10){throw 'Missing emblem sizes'}
        foreach($frame in $ico.Frames){
            $size=$frame.PixelWidth
            $bitmap=[Windows.Media.Imaging.FormatConvertedBitmap]::new($frame,[Windows.Media.PixelFormats]::Bgra32,$null,0)
            $px=[byte[]]::new(4*$size*$size)
            $bitmap.CopyPixels($px,4*$size,0)
            $center=4*([int]($size*.55)*$size+[int]($size/2))
            $side=$center-4*[int]($size/4)
            if($px[3] -ne 0 -or $px[$side+3] -lt 240 -or $px[$center+3] -lt 240){throw "Blank or opaque frame $tone $size"}
            if($size -ge 64){
                if(!$matchesTone.Invoke($null,@($bitmap,$tone))){throw "Incorrect folder color $tone $size"}
                if($tone -eq 'violet' -and $matchesTone.Invoke($null,@($bitmap,'blue'))){throw 'Stale violet icon mistaken for blue'}
                if($px[$center]+$px[$center+1]+$px[$center+2] -ge $px[$side]+$px[$side+1]+$px[$side+2]){throw "Missing emblem $tone $size"}
            }
        }
    }finally{$stream.Dispose()}
}
'PASS rendered folder emblems, six colors at ten sizes, visible artwork and transparent corners'
$store=$a.GetType('Clicknwin.Platform',$true).GetField('MachineStore',$st)
$stateFile=$explorer.GetField('State',$st)
$previous=$store.GetValue($null)
$previousState=$stateFile.GetValue($null)
$name='cnw-icons-'+[guid]::NewGuid().ToString('N')
$root=[IO.Path]::Combine([IO.Path]::GetTempPath(),$name)
$branch='Software\clicknwin\Tests\'+$name
$user=[Microsoft.Win32.Registry]::CurrentUser
$hive=$user.CreateSubKey($branch)
$shell=$hive.CreateSubKey($folder.GetField('ShellKey',$st).GetRawConstantValue())
$archive=$hive.CreateSubKey('Software\Classes\CompressedFolder\DefaultIcon')
$journal=[IO.Path]::Combine($root,'folder-theme.xml')
$link=[IO.Path]::Combine($root,'test.lnk')
$slots=[Xml.Linq.XElement]::Parse('<theme/>')
$state=[Xml.Linq.XElement]::Parse('<icons/>')
function Set-TestTheme([string]$tone,[bool]$undo){
    $folder.GetMethod('ProcessSlots',$st).Invoke($null,@($hive,$slots,$journal,$null,$undo,$tone,$true))
    $file=$folder.GetMethod('ClassicIcon',$st)
    $lnkIcon=$file.Invoke($null,@('explorer',$tone))
    $zipIcon=$file.Invoke($null,@('archive',$tone))
    $explorer.GetMethod('SetLink',$st).Invoke($null,@($link,$state,$undo,$lnkIcon))
    $explorer.GetMethod('SetArchive',$st).Invoke($null,@($hive,'CompressedFolder',$state,$undo,$zipIcon))
    if($shell.GetValue('29') -ne 'arrows' -or $shell.GetValue('179') -ne 'thumbnails'){throw 'Unrelated icon changed'}
    if($undo){return}
    if($folder.GetMethod('ClassicTone',$st).Invoke($null,@($hive)) -ne $tone){throw 'Wrong active palette'}
    $target=$ws.CreateShortcut($link)
    if($target.Arguments -ne '/e' -or $target.IconLocation.Replace(', ',',') -ne $lnkIcon -or $archive.GetValue('') -ne $zipIcon){throw 'Incorrect shortcut or ZIP icon'}
    foreach($location in ($shell.GetValue('3'),$shell.GetValue('4'),$lnkIcon,$zipIcon)){
        $path=$location.Substring(0,$location.Length-2)
        if(!$path.StartsWith($root+'\') -or ![IO.File]::Exists($path)){throw 'Invalid icon location'}
        $stream=[IO.File]::OpenRead($path)
        try{
            $ico=[Windows.Media.Imaging.IconBitmapDecoder]::new($stream,0,1)
            if($ico.Frames.Count -lt 2){throw 'Missing icon sizes'}
        }finally{$stream.Dispose()}
    }
}
try{
    [void][IO.Directory]::CreateDirectory($root)
    $store.SetValue($null,$root)
    $stateFile.SetValue($null,[IO.Path]::Combine($root,'explorer-icons.xml'))
    if($store.GetValue($null) -ne $root -or [IO.Path]::GetDirectoryName($stateFile.GetValue($null)) -ne $root){throw 'Isolation failed'}
    $shell.SetValue('29','arrows')
    $shell.SetValue('179','thumbnails')
    $prior='%SystemRoot%\third-party.ico,2'
    $shell.SetValue('3',$prior,[Microsoft.Win32.RegistryValueKind]::ExpandString)
    $archive.SetValue('','original.zip,3')
    $ws=New-Object -ComObject WScript.Shell
    $shortcut=$ws.CreateShortcut($link)
    $shortcut.TargetPath=[IO.Path]::Combine($env:WINDIR,'explorer.exe')
    $shortcut.Arguments='/e'
    $shortcut.IconLocation=$env:WINDIR+'\explorer.exe,0'
    $shortcut.Save()
    $oldIcon=$ws.CreateShortcut($link).IconLocation
    foreach($tone in 'blue','mint','violet','rose','amber','gray','gray'){Set-TestTheme $tone $false}
    Set-TestTheme 'blue' $true
    if($slots.HasElements -or $state.HasElements -or $shell.GetValue('3',$null,'DoNotExpandEnvironmentNames') -ne $prior -or
        $shell.GetValueKind('3') -ne 'ExpandString' -or $null -ne $shell.GetValue('4') -or
        $archive.GetValue('') -ne 'original.zip,3' -or $ws.CreateShortcut($link).IconLocation -ne $oldIcon){throw 'Undo did not restore original values'}
    Set-TestTheme 'blue' $false
    $shell.SetValue('4','external.ico,0')
    $archive.SetValue('','external.ico,1')
    Set-TestTheme 'rose' $true
    if($shell.GetValue('4') -ne 'external.ico,0' -or $archive.GetValue('') -ne 'external.ico,1'){throw 'External changes overwritten'}
    $shell.SetValue('4',42,[Microsoft.Win32.RegistryValueKind]::DWord)
    try{Set-TestTheme 'mint' $false;throw 'Invalid slot accepted'}catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    if($shell.GetValue('4') -ne 42 -or $shell.GetValue('3',$null,'DoNotExpandEnvironmentNames') -ne $prior){throw 'Unexpected partial registration'}
    'PASS Windows 10 folder slots, Explorer shortcut and ZIP, six colors, repeat and restore, external changes preserved'
}finally{
    $store.SetValue($null,$previous)
    $stateFile.SetValue($null,$previousState)
    $shell.Dispose();$archive.Dispose();$hive.Dispose()
    $user.DeleteSubKeyTree($branch,$false)
    if([IO.Directory]::Exists($root)){
        $resolved=(Resolve-Path -LiteralPath $root).Path
        if($resolved -eq $root -and [IO.Path]::GetDirectoryName($resolved) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($resolved) -match '^cnw-icons-[0-9a-f]{32}$'){
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}
