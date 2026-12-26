[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Directory)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore,System.IO.Compression,System.Security
$root=(Resolve-Path -LiteralPath $Directory).Path
$asm=[Reflection.Assembly]::LoadFrom((Join-Path $root 'clicknwin.exe'))
$internal=[Reflection.BindingFlags]'Static,NonPublic'
$type=$asm.GetType('Clicknwin.AppRelease')
$verify=$type.GetMethod('Verify',$internal)
$version=$asm.GetName().Version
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
foreach($name in 'clicknwin-setup.msi','clicknwin-portable.zip'){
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
$test=Join-Path ([IO.Path]::GetTempPath()) ('cnw-update-'+[guid]::NewGuid().ToString('N'))
$binary=Join-Path $test 'clicknwin.exe'
$marker=Join-Path $test 'portable.txt'
$profile=Join-Path $test 'Data'
$file=Join-Path $profile 'settings.txt'
try{
    [void][IO.Directory]::CreateDirectory($profile)
    [IO.File]::WriteAllText($file,'retain me')
    [IO.File]::WriteAllText($binary,'previous build')
    [IO.File]::WriteAllText($marker,'portable')
    $replace=$type.GetMethod('ReplacePortable',$internal)
    Assert-Invalid {$replace.Invoke($null,@([string]$test,$data,[version]'0.0.1.0'))}
    if([IO.File]::ReadAllText($binary) -ne 'previous build'){throw 'Failed rollback'}
    $replace.Invoke($null,@([string]$test,$data,$version))
    if((Get-FileHash $binary).Hash -ne (Get-FileHash (Join-Path $root 'clicknwin.exe')).Hash -or [IO.File]::ReadAllText($file) -ne 'retain me' -or [IO.File]::ReadAllText($marker) -ne 'portable'){throw 'Portable update'}
    'PASS portable swap, rollback, profile and mode retention.'
}finally{
    if([IO.Path]::GetDirectoryName($test) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($test) -cmatch '^cnw-update-[a-f0-9]{32}$'){
        foreach($p in $type.GetField('Files',$internal).GetValue($null)){[IO.File]::Delete((Join-Path $test $p))}
        [IO.File]::Delete($marker)
        [IO.File]::Delete($file)
        [IO.Directory]::Delete($profile)
        [IO.Directory]::Delete($test)
    }
}