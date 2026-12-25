param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$set=$a.GetType('Clicknwin.ManagerLanguage').GetMethod('Configure',$flags)
$dir=Join-Path ([IO.Path]::GetTempPath()) ('cnw-language-'+[Guid]::NewGuid().ToString('N'))
$folder="$dir\program"
$roam="$dir\roaming"
$root="$roam\ContextMenuManager\Config"
$file="$root\Config.ini"
$lang="$root\Languages\ru-RU.ini"
try{
    $set.Invoke($null,@($folder,$roam))
    if([IO.File]::ReadAllText($file) -notmatch 'Language=ru-RU' -or [IO.File]::ReadAllText($lang) -notmatch 'Home = Основные'){throw 'First run'}
    $custom=[IO.File]::ReadAllText($lang).Replace('Home = Основные','Home = Главная')
    [IO.File]::WriteAllText($lang,$custom,[Text.Encoding]::Unicode)
    $before="[General]#Language=#LastCheckUpdateTime=53##[Window]#MainFormSize=1297,971#".Replace('#',[Environment]::NewLine)
    [IO.File]::WriteAllText($file,$before,[Text.Encoding]::Unicode)
    foreach($n in 1,2){$set.Invoke($null,@($folder,$roam))}
    if([IO.File]::ReadAllText($file) -ne $before.Replace('Language=','Language=ru-RU') -or [IO.File]::ReadAllText($lang) -ne $custom){throw 'Existing settings'}
    $alt=$before.Replace('Language=','Language=pl-PL')
    [IO.File]::WriteAllText($file,$alt,[Text.Encoding]::Unicode)
    $set.Invoke($null,@($folder,$roam))
    if([IO.File]::ReadAllText($file) -ne $alt){throw 'Foreign language changed'}
    [void][IO.Directory]::CreateDirectory("$folder\Config")
    $set.Invoke($null,@($folder,$roam))
    if([IO.File]::ReadAllText("$folder\Config\Config.ini") -notmatch 'Language=ru-RU' -or !(Test-Path -LiteralPath "$folder\Config\Languages\ru-RU.ini") -or [IO.File]::ReadAllText($file) -ne $alt){throw 'Portable mode'}
    [IO.File]::WriteAllText("$folder\Config\Languages\ru-RU.ini",'custom')
    try{$set.Invoke($null,@($folder,$roam));throw 'Unreadable translation accepted'}
    catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    if([IO.File]::ReadAllText("$folder\Config\Languages\ru-RU.ini") -ne 'custom'){throw 'Overwrote invalid file'}
    'PASS ContextMenuManager Russian first run, re-open, custom dictionary, explicit other locale, portable mode, invalid dictionary'
}finally{
    if([IO.Path]::GetDirectoryName($dir) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($dir) -match '^cnw-language-[0-9a-f]{32}$' -and [IO.Directory]::Exists($dir)){[IO.Directory]::Delete($dir,$true)}
}
