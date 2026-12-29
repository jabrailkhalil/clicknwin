[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Directory,[string]$Candidate,[switch]$VerifyOnly)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore,System.IO.Compression,System.Security
$root=(Resolve-Path -LiteralPath $Directory).Path
$source=Join-Path $root 'cliknwin.exe'
if(!$Candidate){$Candidate=$source}
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Candidate).Path)
$internal=[Reflection.BindingFlags]'Static,NonPublic'
$type=$asm.GetType('Clicknwin.AppRelease')
$verify=$type.GetMethod('Verify',$internal)
if($VerifyOnly){
    # Older releases contain clicknwin.exe. The signed version.txt digest
    # lets a current candidate check those packages without extracting them.
    $number=[IO.File]::ReadAllText((Join-Path $root 'version.txt')).Trim()
    $version=$type.GetMethod('StableTag',$internal).Invoke($null,@('v'+$number))
    if(!$version){throw 'Missing release version'}
}else{$version=[Reflection.AssemblyName]::GetAssemblyName($source).Version}
$index=[IO.File]::ReadAllBytes((Join-Path $root 'SHA256SUMS.txt'))
$signature=[IO.File]::ReadAllBytes((Join-Path $root 'SHA256SUMS.txt.p7s'))
function Assert-Invalid([scriptblock]$Test){
    try{& $Test}catch{
        $cause=$_.Exception.GetBaseException()
        if($cause -is [IO.InvalidDataException] -or $cause -is [Security.Cryptography.CryptographicException]){return}
        throw
    }
    throw 'An invalid package was accepted.'
}
$verifiedIndex=$type.GetMethod('VerifyIndex',$internal).Invoke($null,@($index,$signature,$version))
foreach($installed in $true,$false){
    $name=$type.GetMethod('WindowsPackage',$internal).Invoke($null,@($verifiedIndex,$installed))
    if(!$name){throw 'No signed Windows package for this installation type.'}
    $data=[IO.File]::ReadAllBytes((Join-Path $root $name))
    $verify.Invoke($null,@($index,$signature,$data,$name,$version))
    Assert-Invalid {$verify.Invoke($null,@($index,$signature,$data,$name,[version]'0.0.1.0'))}
    $data[191]=$data[191] -bxor 1
    Assert-Invalid {$verify.Invoke($null,@($index,$signature,$data,$name,$version))}
    $data[191]=$data[191] -bxor 1
    $signature[-1]=$signature[-1] -bxor 1
    Assert-Invalid {$verify.Invoke($null,@($index,$signature,$data,$name,$version))}
    $signature[-1]=$signature[-1] -bxor 1
    "PASS $name verified. Modified payload, signature and wrong version rejected."
}
if(!$VerifyOnly){& (Join-Path $PSScriptRoot 'PortableSwap.ps1') -Exe $Candidate -Directory $Directory -Bundle $data}
