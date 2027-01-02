[CmdletBinding()]
param([string]$Destination)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
if(!$Destination){$Destination=Split-Path $root -Parent}
$framework=Join-Path ([Environment]::GetFolderPath('Windows')) 'Microsoft.NET\Framework64\v4.0.30319'
$compiler=Join-Path $framework 'csc.exe'
[void][IO.Directory]::CreateDirectory($Destination)
$output=[IO.Path]::GetFullPath((Join-Path $Destination 'cliknwin.Search.exe'))
$argsCsc=@('/nologo','/target:winexe','/platform:x64','/optimize+','/warn:4','/codepage:65001',"/out:$output",
    "/resource:$root\messages.json,messages.json","/resource:$root\europe.json,europe.json","/resource:$root\Theme.xaml,theme.xaml",
    "/win32manifest:$root\app.manifest","/win32icon:$PSScriptRoot\Search.ico")
foreach($dll in 'System.Runtime.dll','System.Runtime.InteropServices.WindowsRuntime.dll','Microsoft.CSharp.dll','System.dll','System.Core.dll','System.Xaml.dll','System.Xml.dll','System.Web.Extensions.dll','System.Drawing.dll','System.Windows.Forms.dll',
    'WPF\WindowsBase.dll','WPF\PresentationFramework.dll','WPF\PresentationCore.dll','WPF\UIAutomationTypes.dll'){
    $argsCsc+='/reference:'+(Join-Path $framework $dll)
}
foreach($name in 'Foundation','UI'){$argsCsc+='/reference:'+(Join-Path $env:SystemRoot "System32\WinMetadata\Windows.$name.winmd")}
# Deliberate allowlist. No installers, settings worker or tray components.
foreach($file in 'WinOperation','Brand','Language','Pick','Platform','Skin','WindowFrame','Views','ShellLink','SpaceArt','SpaceShared',
    'SpaceScan','SpaceNative','SpaceMft','NtfsVolume','FindIndex','FindLive','FindLink','FindWindow','FindApps','FindAppIcon'){
    $argsCsc+=Join-Path $root ($file+'.cs')
}
$argsCsc+=Join-Path $PSScriptRoot 'Search.cs'
& $compiler @argsCsc
if($LASTEXITCODE){throw 'Search build failed.'}
Get-Item $output | Select-Object FullName,Length
