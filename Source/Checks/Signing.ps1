# Run separately under Windows PowerShell. No signing key is needed for these checks.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SignToolPath)
$ErrorActionPreference='Stop'
$tool=(Get-Item -LiteralPath $SignToolPath).FullName
$source=Split-Path -Parent $PSScriptRoot
$release=Join-Path $source 'SignRelease.ps1'
$sign=Join-Path $source 'Softbeam\tools\SignWindows.ps1'
$temp=New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('cnw-test-'+[guid]::NewGuid().ToString('N')))
$build=Join-Path $temp.FullName 'clicknwin.exe'
$failedRelease=Join-Path $temp.FullName 'release'
$none='0'*40
function Assert-SigningFailure([scriptblock]$Run,[string]$Reason) {
    try { & $Run | Out-Null }
    catch {
        if ($_.Exception.Message -notlike $Reason) { throw }
        return
    }
    throw "Expected a rejection matching $Reason"
}
try {
    $sig=Get-AuthenticodeSignature -LiteralPath $tool
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation(,|$)' -or
        $tool -notlike '*\signtool.exe') { throw 'Expected Microsoft SignTool.' }
    & $tool verify /pa /all $tool
    if ($LASTEXITCODE) { throw 'SignTool self-verification failed.' }
    & (Join-Path $source 'build.ps1') -Destination $temp.FullName | Out-Null
    $initial=(Get-FileHash -LiteralPath $build).Hash
    Assert-SigningFailure { & $release -Mode Check -SignToolPath $tool } 'Specify the public thumbprint*'
    Assert-SigningFailure {
        & $release -Mode Build -Thumbprint $none -SignToolPath $tool -Destination $failedRelease
    } 'No signing identity*'
    if (Test-Path -LiteralPath $failedRelease) { throw 'Signing without a certificate produced output.' }
    Assert-SigningFailure {
        & $sign -Mode Verify -Thumbprint $none -File $build -SignToolPath $tool
    } 'Expected the actual Softbeam.exe*'
    Assert-SigningFailure {
        & $release -Mode Verify -Thumbprint $none -SignToolPath $build -Destination $temp.FullName
    } 'A Microsoft-signed copy*'
    Assert-SigningFailure {
        & $release -Mode Verify -Thumbprint $none -SignToolPath $tool -Destination $temp.FullName
    } 'Authenticode verification failed*'
    if ((Get-FileHash -LiteralPath $build).Hash -cne $initial) { throw 'Verification changed the input.' }
    'PASS rejects missing identity, wrong product, invalid tool and unsigned release'
} finally {
    # The build also copies the taskbar module, its sources and license notices.
    # Only remove the known build outputs under this run's private directory.
    if ($temp.Name -cmatch '^cnw-test-[a-f0-9]{32}$' -and
        $temp.Parent.FullName -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
        [IO.Directory]::Exists($temp.FullName) -and
        !([IO.File]::GetAttributes($temp.FullName) -band [IO.FileAttributes]::ReparsePoint)) {
        foreach ($name in 'clicknwin.exe','ExplorerTAP.dll','ExplorerTAP-LICENSE.md','ExplorerTAP-2026.4-source.zip','Jepri-Cursors-LICENSE.txt') {
            [IO.File]::Delete([IO.Path]::Combine($temp.FullName,$name))
        }
        [IO.Directory]::Delete($temp.FullName)
    }
}
