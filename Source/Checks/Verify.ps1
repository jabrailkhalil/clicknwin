[CmdletBinding()]
param([string]$Exe)
$ErrorActionPreference='Stop'
if(!$Exe){$Exe=Join-Path $PSScriptRoot '..\..\clicknwin.exe'}
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore,System.IO.Compression
$exePath=(Resolve-Path -LiteralPath $Exe).Path
$assembly=[Reflection.Assembly]::LoadFrom($exePath)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$catalog=$assembly.GetType('Clicknwin.Catalog')
$catalog.GetMethod('Init',$flags).Invoke($null,$null)
$items=$catalog.GetField('All',$flags).GetValue($null)
if($items.Count -ne ($items.Id|Sort-Object -Unique).Count){throw 'Duplicate action id'}
if($items.Count -ne 202){throw "Check the number of registered actions ($($items.Count))"}
foreach($id in 'sys-autoruns','shutdown-timer','dupes'){
    if($items.Id -contains $id){throw "Unexpected duplicate utility $id"}
}
if(($items|Where-Object Id -eq 'security').Target -ne 'windowsdefender:'){throw 'Windows Security deep link'}
if(@($items|Where-Object {$_.Read -and !$_.Write}).Count){throw 'Incomplete switch'}
$items|Group-Object Section|ForEach-Object {
    $links=@($_.Group|Where-Object IsLink).Count
    $switches=@($_.Group|Where-Object {$_.Read -or $_.Id -eq 'pin'}).Count
    '{0}: {1} entries, {2} system links, {3} switches' -f $_.Name,$_.Count,$links,$switches
}
$apps=$assembly.GetType('Clicknwin.TrayApp').GetField('All',$flags).GetValue($null)
if($apps.Length -ne 8){throw 'Missing tray connector'}
$obj=$assembly.GetType('Clicknwin.BlueResources')
$order=$obj.GetMethod('CheckOrder',$flags)
$groups=[long[]]@(0..265)
$groups[165]=174
$groups[265]=5325
$order.Invoke($null,(,$groups))
foreach($i in 3,4,165,265){
    $bad=$groups.Clone()
    $bad[$i]=9000
    try{$order.Invoke($null,(,$bad));throw 'Accepted incompatible icon index'}
    catch{if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}}
}
$art=[IO.Compression.ZipArchive]::new($assembly.GetManifestResourceStream('BlueIcon.zip'))
try{
    $ids=$obj.GetField('Ids',$flags).GetValue($null)
    if($ids.Count -ne $art.Entries.Count){throw 'Unexpected icon pack contents'}
    foreach($id in $ids){if(!$art.GetEntry("$id.ico")){throw "Missing icon $id"}}
}finally{$art.Dispose()}
& (Join-Path $PSScriptRoot 'Settings.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Menu.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Files.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Desktop.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Overview.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Cleaner.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'SmartCache.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Nvidia.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Store.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'ProtectedPaths.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Space.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Programs.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'IconFile.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Win10Icons.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Compatibility.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'FolderLayers.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Personalization.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Presets.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Music.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'ShellFixes.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'ManagerLanguage.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'NativeDiagnostics.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Selection.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'LanguagesAndTools.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'StartupDrop.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Taskbar.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Uninstall.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'QuickTools.ps1') -Exe $exePath
& (Join-Path $PSScriptRoot 'Transfer.ps1') -Exe $exePath
$info=[Diagnostics.FileVersionInfo]::GetVersionInfo((Resolve-Path -LiteralPath $Exe).Path)
if($info.ProductName -cne "Click’n’Win" -or $info.FileDescription -cne "Click’n’Win"){throw 'Unexpected Windows product name'}
"PASS Click’n’Win"
