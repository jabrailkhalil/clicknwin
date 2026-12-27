[CmdletBinding()]
param([string]$Destination)
$ErrorActionPreference='Stop'
if(!$Destination){$Destination=Split-Path $PSScriptRoot -Parent}
$framework=Join-Path ([Environment]::GetFolderPath('Windows')) 'Microsoft.NET\Framework64\v4.0.30319'
$compiler=Join-Path $framework 'csc.exe'
if(-not (Test-Path -LiteralPath $compiler)){throw 'Install .NET Framework 4.8 for Windows x64.'}
[void][IO.Directory]::CreateDirectory($Destination)
$output=[IO.Path]::GetFullPath((Join-Path $Destination 'clicknwin.exe'))
$argsCsc=@('/nologo','/target:winexe','/platform:x64','/optimize+','/warn:4','/codepage:65001',"/out:$output",
    "/resource:$PSScriptRoot\Assets\CatalogIcons.zip,CatalogIcons.zip",
    "/resource:$PSScriptRoot\messages.json,messages.json","/resource:$PSScriptRoot\europe.json,europe.json",
    "/win32manifest:$PSScriptRoot\app.manifest","/win32icon:$PSScriptRoot\Assets\brand.ico",
    "/resource:$PSScriptRoot\Libraries\Softbeam.exe,Softbeam.exe","/resource:$PSScriptRoot\Theme.xaml,theme.xaml","/resource:$PSScriptRoot\Assets\BlueIcon.zip,BlueIcon.zip")
foreach($companion in 'click','bubu','mochi','orbit','welcome'){
    $argsCsc+="/resource:$PSScriptRoot\Assets\Companions\$companion.png,pet-$companion.png"
}
foreach($dll in 'netstandard.dll','System.dll','System.Security.dll','System.Core.dll','System.Xml.dll','System.Xml.Linq.dll','System.Management.dll','System.Xaml.dll','System.Runtime.Serialization.dll','System.IO.Compression.dll','Microsoft.CSharp.dll','Microsoft.VisualBasic.dll',
    'WPF\WindowsBase.dll','WPF\PresentationFramework.dll','WPF\PresentationCore.dll'){
    $argsCsc+='/reference:'+(Join-Path $framework $dll)
}
foreach($dll in 'System.Drawing.dll','System.Windows.Forms.dll','System.Web.Extensions.dll','WPF\UIAutomationClient.dll','WPF\UIAutomationTypes.dll'){$argsCsc+='/reference:'+(Join-Path $framework $dll)}
foreach($dll in 'System.Runtime.dll','System.Runtime.InteropServices.WindowsRuntime.dll'){$argsCsc+='/reference:'+(Join-Path $framework $dll)}
$meta=Join-Path ([Environment]::GetFolderPath('Windows')) 'System32\WinMetadata'
foreach($name in 'Foundation','UI','Media','Storage','ApplicationModel','Management','System','Security'){$argsCsc+='/reference:'+(Join-Path $meta "Windows.$name.winmd")}
$argsCsc+="/resource:$PSScriptRoot\Libraries\TaskbarPlayer-LICENSE.txt,TaskbarPlayer-LICENSE.txt"
foreach($name in 'ContextMenuManager-ru-RU.ini','ContextMenuManager-LICENSE.txt','WinUtilApps.tsv','WinUtil-LICENSE.txt','Devicon-LICENSE.txt'){
    $argsCsc+="/resource:$PSScriptRoot\Libraries\$name,$name"
}
foreach($name in 'AsmResolver.dll','AsmResolver.PE.File.dll','AsmResolver.PE.dll'){
    $argsCsc+="/reference:$PSScriptRoot\Libraries\$name"
    $argsCsc+="/resource:$PSScriptRoot\Libraries\$name,$name"
}
foreach($icon in Get-ChildItem (Join-Path $PSScriptRoot 'Assets') -Filter '*.ico'){
    $argsCsc+='/resource:'+$icon.FullName+','+$icon.Name
}
foreach($icon in Get-ChildItem (Join-Path $PSScriptRoot 'Assets\Fluent') -Filter '*.png'){
    $argsCsc+='/resource:'+$icon.FullName+',fluent.'+$icon.Name
}
foreach($file in Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs'){$argsCsc+=$file.FullName}
& $compiler @argsCsc
if($LASTEXITCODE -ne 0){throw 'Build failed.'}
# Keep the signed, opt-in taskbar renderer visible next to the executable.
$renderer=Join-Path $PSScriptRoot 'Libraries\ExplorerTAP.dll'
if((Get-FileHash -LiteralPath $renderer -Algorithm SHA256).Hash -ne 'EE4051D9E1805DC9B940CAA77816423F9CBA31A9F9B5EA51DB840405D365D19C'){throw 'Unexpected ExplorerTAP binary.'}
foreach($file in 'ExplorerTAP.dll','ExplorerTAP-LICENSE.md','ExplorerTAP-2026.4-source.zip'){
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('Libraries\'+$file)) -Destination $Destination -Force
}
# The previous updater still requires the license file in portable bundles. No legacy cursor pack is embedded.
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Assets\Jepri-Cursors-LICENSE.txt') -Destination $Destination -Force
Get-Item $output | Select-Object FullName,Length

