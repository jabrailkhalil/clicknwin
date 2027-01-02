# Windows PowerShell. Offline fixtures only. Release.ps1 covers a published
# signed bundle when one is available. These tests never access a private key.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Web.Extensions,System.Security
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$internal=[Reflection.BindingFlags]'Static,NonPublic'
$release=$assembly.GetType('Clicknwin.AppRelease')
$tag=$release.GetMethod('StableTag',$internal)
$pick=$release.GetMethod('WindowsRelease',$internal)
$parse=$release.GetMethod('ParseIndex',$internal)
$package=$release.GetMethod('WindowsPackage',$internal)
$verifyBytes=$release.GetMethod('VerifyFile',$internal)
$verify=$release.GetMethod('Verify',$internal)
$root='https://github.com/jabrailkhalil/clicknwin/releases/'
function Assert-InvalidUpdate([scriptblock]$Test){
    try {& $Test | Out-Null} catch {
        $cause=$_.Exception.GetBaseException()
        if($cause -is [IO.InvalidDataException] -or $cause -is [Security.Cryptography.CryptographicException]){return}
        throw
    }
    throw 'An invalid update was accepted'
}
function New-ReleaseRow([string]$Tag,[string[]]$Names){
    return @{tag_name=$Tag;html_url=$root+'tag/'+$Tag;draft=$false;prerelease=$false;
        assets=@(foreach($name in $Names){@{name=$name;state='uploaded';browser_download_url=$root+'download/'+$Tag+'/'+$name}})}
}
function Read-WindowsRelease([object[]]$Rows,[bool]$Installed){
    $json=ConvertTo-Json -InputObject $Rows -Depth 8 -Compress
    return $pick.Invoke($null,@([string]$json,$Installed))
}
$version=[version]'2.10.3.0'
if($tag.Invoke($null,@('v2.10.3')) -ne $version){throw 'Stable Windows tag missed'}
foreach($name in 'v2.10.3-macos','v2.10.3-preview','v2.10.3.1','macos-v2.10.3','v02.10.3','v2.10','2.10.3','v2.10.3/extra','v2.10.3?x'){
    if($null -ne $tag.Invoke($null,@($name))){throw "Unexpected tag $name"}
}
$mac='cliknwin-macOS-arm64.zip'
$zip='clicknwin-portable.zip'
$msi='clicknwin-setup.msi'
$renamedZip='cliknwin-portable.zip'
$renamedMsi='cliknwin-setup.msi'
$macOnly=New-ReleaseRow 'v10.0.0' @($mac,'cliknwin-macOS-x86_64.zip')
$mixed=New-ReleaseRow 'v2.10.3' @($zip,$msi,$mac)
$draft=New-ReleaseRow 'v9.0.0' @($zip,$msi)
$draft.draft=$true
$preview=New-ReleaseRow 'v8.0.0' @($zip,$msi)
$preview.prerelease=$true
$old=New-ReleaseRow 'v2.9.9' @($zip,$msi)
$portable=New-ReleaseRow 'v3.0.1' @($renamedZip)
$setup=New-ReleaseRow 'v3.0.2' @($renamedMsi)
$wrongTag=New-ReleaseRow 'macos-v99.0.0' @($zip,$msi)
$rows=@($macOnly,$draft,$wrongTag,$old,$mixed,$preview)
foreach($installed in $false,$true){
    if((Read-WindowsRelease $rows $installed) -ne $version){throw 'Failed to select mixed release'}
    Assert-InvalidUpdate {Read-WindowsRelease @($macOnly,$draft,$wrongTag,$preview) $installed}
    Assert-InvalidUpdate {Read-WindowsRelease @($mixed,$mixed) $installed}
}
if((Read-WindowsRelease @($portable,$setup) $false) -ne [version]'3.0.1.0'){throw 'Portable selection'}
if((Read-WindowsRelease @($portable,$setup) $true) -ne [version]'3.0.2.0'){throw 'Installer selection'}
$mixed.html_url='https://example.invalid/tag/v2.10.3'
Assert-InvalidUpdate {Read-WindowsRelease @($mixed) $true}
'PASS stable tags, Mac-only, mixed, renamed, preview, draft and foreign releases'

function Get-FixtureDigest([byte[]]$Bytes){
    $sha=[Security.Cryptography.SHA256]::Create()
    try{return [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-','').ToLowerInvariant()}
    finally{$sha.Dispose()}
}
$payload=[byte[]](17,18,19)
$digest=Get-FixtureDigest $payload
$versionDigest=Get-FixtureDigest ([Text.Encoding]::ASCII.GetBytes("2.10.3"+[char]10))
$macIndex="$versionDigest  version.txt"+[char]10+"$digest  $mac"+[char]10
$macBytes=[Text.Encoding]::ASCII.GetBytes($macIndex)
$index=$parse.Invoke($null,@($macBytes,$version))
foreach($installed in $false,$true){
    if($null -ne $package.Invoke($null,@($index,$installed))){throw 'Mac-only index accepted'}
}
Assert-InvalidUpdate {$verifyBytes.Invoke($null,@($index,$payload,$mac))}
Assert-InvalidUpdate {$parse.Invoke($null,@($macBytes,[version]'2.10.4.0'))}
Assert-InvalidUpdate {$parse.Invoke($null,@([Text.Encoding]::ASCII.GetBytes($macIndex+$macIndex),$version))}
foreach($name in $zip,$msi,$renamedZip,$renamedMsi){
    $manifest=[Text.Encoding]::ASCII.GetBytes($macIndex+"$digest  $name"+[char]10)
    $index=$parse.Invoke($null,@($manifest,$version))
    $installed=$name.EndsWith('.msi')
    if($package.Invoke($null,@($index,$installed)) -cne $name){throw "Missing $name"}
    if($null -ne $package.Invoke($null,@($index,(!$installed)))){throw 'Wrong installation format'}
    $verifyBytes.Invoke($null,@($index,$payload,$name))
    Assert-InvalidUpdate {$verifyBytes.Invoke($null,@($index,[byte[]](17,18,20),$name))}
    Assert-InvalidUpdate {$verify.Invoke($null,@($manifest,[byte[]](0,1,2),$payload,$name,$version))}
}
'PASS Windows index, package names, digest mismatch, malformed signature, wrong version and duplicate entries'
