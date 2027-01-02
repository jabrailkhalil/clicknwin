param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Xml.Linq
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$flags=[Reflection.BindingFlags]'NonPublic,Static'
$icons=$a.GetType('Clicknwin.FolderIcons',$true)
$platform=$a.GetType('Clicknwin.Platform',$true)
$target=$a.GetType('Clicknwin.FolderTarget',$true)
$rows=[Activator]::CreateInstance([Collections.Generic.List[int]].GetGenericTypeDefinition().MakeGenericType($target))
$name='ClickNWin-icon-test-'+[guid]::NewGuid().ToString('N')
$temp=Join-Path ([IO.Path]::GetTempPath()) $name
$profileDir=Join-Path $temp 'Profile'
$mobile=Join-Path $temp 'Portable\Data'
$branch='Software\Clicknwin\Tests\'+$name
$user=[Microsoft.Win32.Registry]::CurrentUser
$reg=$user.CreateSubKey($branch)
$classes=$a.GetType('Clicknwin.KnownFolderIcons').GetField('Classes',$flags).GetValue($null)
function Invoke-Repair {
    $icons.GetMethod('RepairAt',$flags).Invoke($null,@($rows,$reg))
}
try {
    $icons.GetField('Profile',$flags).SetValue($null,$profileDir)
    $platform.GetField('UserStore',$flags).SetValue($null,$mobile)
    $platform.GetField('Portable',$flags).SetValue($null,$true)
    if($icons.GetField('Profile',$flags).GetValue($null) -ne $profileDir){throw 'profile override'}
    $dirs=@{}
    foreach($id in 'desktop','documents','downloads','pictures','music','videos'){
        $dir=[IO.Directory]::CreateDirectory((Join-Path $temp $id)).FullName
        $dirs[$id]=$dir
        $rows.Add([Activator]::CreateInstance($target,@($id,$id,$dir)))
    }
    Invoke-Repair
    if(Test-Path $profileDir){throw 'clean profile written'}
    foreach($id in $dirs.Keys){
        $src="$mobile\BlueIcon\v3\$id.ico,0"
        if($id -eq 'music'){$src="$mobile\MintIcon\v4\Marks-v2\music-star.ico,0"}
        if($id -eq 'videos'){$src="$temp\Other\BlueIcon\v3\videos.ico,0"}
        $ini=Join-Path $dirs[$id] 'desktop.ini'
        [IO.File]::WriteAllLines($ini,@('[.ShellClassInfo]','LocalizedResourceName=keep',"IconResource=$src"),[Text.Encoding]::Unicode)
        foreach($cls in $classes[$id]){
            $k=$reg.CreateSubKey("Software\Classes\CLSID\$cls\DefaultIcon")
            $k.SetValue('',$src);$k.Dispose()
        }
    }
    [void][IO.Directory]::CreateDirectory($mobile)
    [IO.File]::WriteAllText("$mobile\folder-theme.xml",('<theme><folder path="'+$dirs.desktop+'" dirFlags="16"><value>original</value></folder></theme>'))
    Invoke-Repair
    [IO.Directory]::Move($mobile,"$temp\removed")
    $restore=$icons.GetMethod('RestoredIcon',$flags)
    if($restore.Invoke($null,@("$mobile\BlueIcon\v3\desktop.ico,0",'desktop')) -ne "$profileDir\BlueIcon\v4\desktop.ico,0"){throw 'stale undo'}
    $windows='%SystemRoot%\system32\imageres.dll,-183'
    if($restore.Invoke($null,@($windows,'desktop')) -ne $windows){throw 'Windows baseline changed'}
    $journal="$profileDir\folder-theme.xml"
    if(!(Get-Content $journal -Raw).Contains('<value>original</value>')){throw 'undo lost'}
    foreach($id in $dirs.Keys){
        $ini=Join-Path $dirs[$id] 'desktop.ini'
        $v=$platform.GetMethod('IniGet',$flags).Invoke($null,@($ini.ToString(),'IconResource'))
        $expected="$profileDir\BlueIcon\v4\$id.ico,0"
        if($id -eq 'music'){$expected="$profileDir\MintIcon\v4\Marks-v2\music-star.ico,0"}
        if($id -eq 'videos'){$expected="$temp\Other\BlueIcon\v3\videos.ico,0"}
        if($v -ne $expected){throw "$id $v"}
        if($id -ne 'videos' -and !(Test-Path -LiteralPath $v.Split(',')[0])){throw 'missing file'}
        if(!(Get-Content $ini -Raw -Force).Contains('LocalizedResourceName=keep')){throw 'metadata lost'}
        foreach($cls in $classes[$id]){
            $k=$reg.OpenSubKey("Software\Classes\CLSID\$cls\DefaultIcon")
            if($k.GetValue('') -ne $expected){throw "class $id"}
            $k.Dispose()
        }
    }
    $file="$profileDir\BlueIcon\v4\desktop.ico"
    $hash=(Get-FileHash $file).Hash
    [IO.File]::WriteAllText($file,'broken')
    Invoke-Repair
    if((Get-FileHash $file).Hash -ne $hash){throw 'damaged asset'}
    $timestamp=[IO.File]::GetLastWriteTimeUtc($journal)
    Invoke-Repair
    if([IO.File]::GetLastWriteTimeUtc($journal) -ne $timestamp){throw 'not idempotent'}
    'PASS clean profile, portable removal, registry, marks, metadata, undo, third-party, corruption, repeat'
} finally {
    $reg.Dispose()
    $user.DeleteSubKeyTree($branch,$false)
    $resolved=[IO.Path]::GetFullPath($temp)
    if($resolved -eq (Join-Path ([IO.Path]::GetTempPath()) $name) -and (Test-Path -LiteralPath $resolved)){
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
