# Windows PowerShell 5.1. Release maintainer only. The private key stays in CurrentUser\My.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][ValidateSet('Build','Search','Manifest')][string]$Mode,
      [Parameter(Mandatory=$true)][string]$Directory,[string]$SignToolPath)
$ErrorActionPreference='Stop'
$thumb='96E78A481C6E02045FA558F8ABE280D9F09DDF75'
$cert=Get-Item -LiteralPath "Cert:\CurrentUser\My\$thumb"
if(!$cert.HasPrivateKey -or $cert.NotBefore -gt (Get-Date) -or $cert.NotAfter -le (Get-Date) -or
   $cert.Subject -ne $cert.Issuer -or $cert.EnhancedKeyUsageList.ObjectId -notcontains '1.3.6.1.5.5.7.3.3'){throw 'Missing or expired project code-signing key.'}
$folder=[IO.Path]::GetFullPath($Directory)
$productName=if($Mode -eq 'Search'){"Search"}else{"cliknwin"}
$binaryName=if($Mode -eq 'Search'){'cliknwin.Search.exe'}else{'cliknwin.exe'}
$exe=Join-Path $folder $binaryName
function Assert-CommunityBuild{
    $item=Get-Item -LiteralPath $exe
    $sig=Get-AuthenticodeSignature -LiteralPath $exe
    if($item.VersionInfo.ProductName -cne $productName -or $sig.SignerCertificate.Thumbprint -cne $thumb -or
       $sig.Status -notin 'NotTrusted','UnknownError','Valid'){throw 'Unexpected Authenticode signer or file.'}
    "Project Authenticode present. Windows status $($sig.Status)"
}
if($Mode -in 'Build','Search'){
    if(Test-Path -LiteralPath $exe){throw 'Use a fresh build directory.'}
    $tool=Get-Item -LiteralPath $SignToolPath
    $signature=Get-AuthenticodeSignature -LiteralPath $tool.FullName
    if($tool.Name -ine 'signtool.exe' -or $signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation(,|$)'){throw 'Microsoft SDK SignTool required.'}
    $builder=if($Mode -eq 'Search'){'Standalone\BuildSearch.ps1'}else{'build.ps1'}
    & (Join-Path $PSScriptRoot $builder) -Destination $folder
    if((Get-Item -LiteralPath $exe).VersionInfo.ProductName -cne $productName -or
        (Get-AuthenticodeSignature -LiteralPath $exe).Status -ne 'NotSigned'){throw 'Unexpected input build.'}
    & $tool.FullName sign /s My /sha1 $thumb /fd SHA256 /d $productName /du 'https://github.com/jabrailkhalil/clicknwin' $exe
    if($LASTEXITCODE){throw 'Project signing failed.'}
    Assert-CommunityBuild
    return
}
Assert-CommunityBuild
Add-Type -AssemblyName System.Security,System.IO.Compression.FileSystem
$files='cliknwin.exe','cliknwin.Search.exe','clicknwin.exe','ClickNWin.Search.exe','cliknwin-portable.zip','cliknwin-setup.msi','clicknwin-portable.zip','clicknwin-offline.zip','clicknwin-setup.msi','version.txt'
$hashes=foreach($name in $files){
    $path=Join-Path $folder $name
    if($name -like '*.zip'){
        $zip=[IO.Compression.ZipFile]::OpenRead($path)
        try{
            $entries=@($zip.Entries|Where-Object {$_.FullName -eq 'cliknwin.exe'})
            if($entries.Count -ne 1){throw "Missing or duplicate EXE in $name"}
            $stream=$entries[0].Open()
            try{$binaryHash=(Get-FileHash -InputStream $stream).Hash}finally{$stream.Dispose()}
            if($binaryHash -ne (Get-FileHash -LiteralPath $exe).Hash){throw "Wrong build in $name"}
        }finally{$zip.Dispose()}
    }
    (Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant()+'  '+$name
}
$content=[Text.Encoding]::ASCII.GetBytes(($hashes -join [char]10)+[char]10)
$cms=[Security.Cryptography.Pkcs.SignedCms]::new([Security.Cryptography.Pkcs.ContentInfo]::new($content),$true)
$signer=[Security.Cryptography.Pkcs.CmsSigner]::new($cert)
$signer.IncludeOption='EndCertOnly'
$signer.DigestAlgorithm=[Security.Cryptography.Oid]::new('2.16.840.1.101.3.4.2.1')
$cms.ComputeSignature($signer)
$manifest=Join-Path $folder 'SHA256SUMS.txt'
[IO.File]::WriteAllBytes($manifest,$content)
[IO.File]::WriteAllBytes($manifest+'.p7s',$cms.Encode())
foreach($name in $files){& (Join-Path $PSScriptRoot 'VerifyDownload.ps1') -File (Join-Path $folder $name)}
