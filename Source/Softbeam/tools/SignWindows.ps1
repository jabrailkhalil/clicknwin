[CmdletBinding()]
param(
    [ValidateSet('Check','Sign','Verify')][string]$Mode = 'Check',
    [string]$File, [string]$Thumbprint,
    [ValidateSet('CurrentUser','LocalMachine')][string]$Store = 'CurrentUser',
    [string]$SignToolPath,
    [ValidateSet('Softbeam','ClickNWin')][string]$Product = 'Softbeam'
)
$ErrorActionPreference = 'Stop'
$Thumbprint = ([string]$Thumbprint -replace '\s','').ToUpperInvariant()
if ($Thumbprint -notmatch '^[A-F0-9]{40}$') {
    throw 'Specify the public thumbprint of a trusted Windows code-signing certificate. No files have been signed.'
}

if ($Mode -ne 'Verify') {
    $certPath = "Cert:\$Store\My\$Thumbprint"
    if (!(Test-Path -LiteralPath $certPath)) { throw "No signing identity at $certPath." }
    $cert = Get-Item -LiteralPath $certPath
    $usage = $cert.EnhancedKeyUsageList | Where-Object { $_.ObjectId -eq '1.3.6.1.5.5.7.3.3' }
    if (!$usage) { throw 'Expected an explicit code signing extended key usage.' }
    $now = Get-Date
    if (!$cert.HasPrivateKey -or $cert.NotBefore -gt $now -or $cert.NotAfter -le $now -or $cert.Subject -eq $cert.Issuer) {
        throw 'A currently valid, CA-issued code-signing certificate with an accessible private key is required.'
    }
    $chain = [System.Security.Cryptography.X509Certificates.X509Chain]::new()
    try {
        $null = $chain.ChainPolicy.ApplicationPolicy.Add([System.Security.Cryptography.Oid]::new('1.3.6.1.5.5.7.3.3'))
        if (!$chain.Build($cert)) { throw 'Windows could not verify the code-signing certificate chain.' }
    } finally { $chain.Dispose() }
}

if (!$SignToolPath) {
    $bin = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
    $SignToolPath = Get-ChildItem -LiteralPath $bin -Directory -ErrorAction SilentlyContinue |
        Where-Object Name -Match '^\d+\.\d+\.\d+\.\d+$' |
        Sort-Object { [Version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName 'x64\signtool.exe' } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
}
if (!$SignToolPath -or !(Test-Path -LiteralPath $SignToolPath -PathType Leaf)) {
    throw 'Install Windows SDK Signing Tools or provide -SignToolPath to the Microsoft SDK signtool.exe.'
}
$tool = Get-Item -LiteralPath $SignToolPath
$toolSig = Get-AuthenticodeSignature -LiteralPath $tool.FullName
if ($tool.Name -ne 'signtool.exe' -or $toolSig.Status -ne 'Valid' -or $toolSig.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation(,|$)') {
    throw 'A Microsoft-signed copy of Windows SDK SignTool is required.'
}
if ($Mode -eq 'Check') { return }

$target = Get-Item -LiteralPath $File
$name = if ($Product -eq 'ClickNWin') { 'clicknwin.exe' } else { 'Softbeam.exe' }
$project = if ($Product -eq 'ClickNWin') { 'https://github.com/jabrailkhalil/clicknwin' } else { 'https://softbeam.clickn.dev/' }
$displayName = if ($Product -eq 'ClickNWin') { "Click’n’Win" } else { $Product }
if ($target.Name -cne $name -or $target.VersionInfo.ProductName -cne $displayName -or
    ($target.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw "Expected the actual $name build."
}
if ($Mode -eq 'Sign') {
    if ((Get-AuthenticodeSignature -LiteralPath $target.FullName).Status -ne 'NotSigned') {
        throw "Expected a fresh, unsigned $Product build."
    }
    # /sha1 selects the certificate by thumbprint. Both cryptographic digests are SHA-256.
    $options = @('sign','/s','My','/sha1',$Thumbprint,'/fd','SHA256','/tr','http://timestamp.digicert.com',
        '/td','SHA256','/d',$displayName,'/du',$project)
    if ($Store -eq 'LocalMachine') { $options += '/sm' }
    & $tool.FullName @options $target.FullName
    if ($LASTEXITCODE -ne 0) { throw 'Signing or timestamping failed. Packaging stopped.' }
}
& $tool.FullName verify /pa /all /tw $target.FullName
if ($LASTEXITCODE -ne 0) { throw 'Authenticode verification failed. Packaging stopped.' }
$signature = Get-AuthenticodeSignature -LiteralPath $target.FullName
if ($signature.Status -ne 'Valid' -or $signature.SignatureType -ne 'Authenticode' -or
    $signature.SignerCertificate.Thumbprint -ne $Thumbprint -or !$signature.TimeStamperCertificate) {
    throw 'The signature is missing, untrusted, not timestamped or issued to the wrong publisher.'
}
Write-Output ("Verified $Product signature from {0}" -f $signature.SignerCertificate.Subject)
