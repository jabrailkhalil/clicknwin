# Exercises the portable file replacement logic only, in a disposable folder.
# The separate Release.ps1 check authenticates published release packages first.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Exe,[string]$Directory,[byte[]]$Bundle)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore,System.IO.Compression,System.IO.Compression.FileSystem
$exePath=(Resolve-Path -LiteralPath $Exe).Path
$asm=[Reflection.Assembly]::LoadFrom($exePath)
$internal=[Reflection.BindingFlags]'Static,NonPublic'
$type=$asm.GetType('Clicknwin.AppRelease')
if(!$Directory){$Directory=[IO.Path]::GetDirectoryName($exePath)}
$root=(Resolve-Path -LiteralPath $Directory).Path
$version=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $root 'cliknwin.exe')).Version
$data=$Bundle
if(!$data){
    $archive=Join-Path ([IO.Path]::GetDirectoryName($root)) 'cliknwin-portable.zip'
    if(Test-Path -LiteralPath $archive -PathType Leaf){
        $data=[IO.File]::ReadAllBytes($archive)
    }else{
        $stream=[IO.MemoryStream]::new()
        try{
            $zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create,$true)
            try{
                foreach($name in $type.GetField('Files',$internal).GetValue($null)){
                    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $root $name),$name)
                }
            }finally{$zip.Dispose()}
            $data=$stream.ToArray()
        }finally{$stream.Dispose()}
    }
}
function Assert-Invalid([scriptblock]$Test){
    try{& $Test}catch{
        $cause=$_.Exception.GetBaseException()
        if($cause -is [IO.InvalidDataException] -or $cause -is [Security.Cryptography.CryptographicException]){return}
        throw
    }
    throw 'An invalid package was accepted.'
}
$test=Join-Path ([IO.Path]::GetTempPath()) ('cnw-update-'+[guid]::NewGuid().ToString('N'))
$binary=Join-Path $test 'cliknwin.exe'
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
    if((Get-FileHash $binary).Hash -ne (Get-FileHash (Join-Path $root 'cliknwin.exe')).Hash -or [IO.File]::ReadAllText($file) -ne 'retain me' -or [IO.File]::ReadAllText($marker) -ne 'portable'){throw 'Portable update'}
    $search=Join-Path $test 'cliknwin.Search.exe'
    if((Get-FileHash $search).Hash -ne (Get-FileHash (Join-Path $root 'cliknwin.Search.exe')).Hash){throw 'Search not updated'}
    $check=$type.GetMethod('CheckSearchClosed',$internal)
    $lock=[IO.File]::Open($search,'Open','Read','None')
    try{
        try{$check.Invoke($null,@([string]$test));throw 'Lock ignored'}
        catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    }finally{$lock.Dispose()}
    $check.Invoke($null,@([string]$test))
    [IO.File]::WriteAllText($search,'invalid version')
    Assert-Invalid {$type.GetMethod('ValidateSet',$internal).Invoke($null,@([string]$test,$version))}
    $replace.Invoke($null,@([string]$test,$data,$version))
    'PASS portable swap, rollback, profile, Search lock, wrong component rejection and repair.'
}finally{
    if([IO.Path]::GetDirectoryName($test) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($test) -cmatch '^cnw-update-[a-f0-9]{32}$'){
        foreach($p in $type.GetField('Files',$internal).GetValue($null)){[IO.File]::Delete((Join-Path $test $p))}
        [IO.File]::Delete($marker)
        [IO.File]::Delete($file)
        [IO.Directory]::Delete($profile)
        [IO.Directory]::Delete($test)
    }
}