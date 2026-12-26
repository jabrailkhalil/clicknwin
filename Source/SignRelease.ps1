# Windows PowerShell 5.1. Build releases in a new directory, without modifying the developer EXE.
[CmdletBinding()]
param(
    [ValidateSet('Check','Build','Verify')][string]$Mode = 'Check',
    [string]$Thumbprint,
    [ValidateSet('CurrentUser','LocalMachine')][string]$Store = 'CurrentUser',
    [string]$SignToolPath,
    [string]$Destination
)
$ErrorActionPreference = 'Stop'
if (!$Destination) { $Destination = Join-Path $PSScriptRoot '..\dist\signed' }
if ($PSVersionTable.PSEdition -ne 'Desktop') { throw 'Run this script with Windows PowerShell (powershell.exe).' }
$sign = Join-Path $PSScriptRoot 'Softbeam\tools\SignWindows.ps1'
$options = @{ Store=$Store; Thumbprint=$Thumbprint; SignToolPath=$SignToolPath }
$destinationPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$output = Join-Path $destinationPath 'clicknwin.exe'
if ($Mode -ne 'Verify') {
    & $sign -Mode Check @options
    if ($Mode -eq 'Check') { 'Signing identity and Microsoft SignTool ready.'; return }
    if (Test-Path -LiteralPath $destinationPath) { throw 'Select a new release directory. Existing files are never replaced.' }
}

# Read back the embedded copy from the final signed file without executing either application.
function Test-ClickNWinRelease([string]$Exe,[string]$WorkingDirectory) {
    $guard = [IO.File]::OpenRead($Exe)
    try {
        & $sign -Mode Verify -Product ClickNWin -File $Exe @options
        $assembly = [Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($Exe))
        $resource = $assembly.GetManifestResourceStream('Softbeam.exe')
        if (!$resource) { throw 'Softbeam resource missing.' }
        $inner = Join-Path $WorkingDirectory 'Softbeam.exe'
        try {
            $stream = [IO.File]::Open($inner,'CreateNew','Write','None')
            try { $resource.CopyTo($stream) } finally { $stream.Dispose() }
        } finally { $resource.Dispose() }
        & $sign -Mode Verify -Product Softbeam -File $inner @options
        $pin = $assembly.GetType('Clicknwin.SoftbeamAdapter',$true).GetField('Digest','Static,NonPublic').GetRawConstantValue()
        if ((Get-FileHash -LiteralPath $inner -Algorithm SHA256).Hash -cne $pin) { throw 'Softbeam resource digest mismatch.' }
    } finally { $guard.Dispose() }
}

# Keep the unsigned source pin intact. Only the private build copy receives the
# digest of the timestamped, signed Softbeam bytes.
$work = Join-Path ([IO.Path]::GetTempPath()) ('clicknwin-sign-'+[guid]::NewGuid().ToString('N'))
$scratch = New-Item -ItemType Directory -Path $work
try {
    if ($Mode -eq 'Verify') {
        Test-ClickNWinRelease $output $work
        return
    }
    $source = Join-Path $work 'Source'
    [void][IO.Directory]::CreateDirectory($source)
    foreach ($name in 'Assets','Libraries','Theme.xaml','messages.json','app.manifest','build.ps1') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $source -Recurse
    }
    Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.cs' | Copy-Item -Destination $source
    $beam = Join-Path $source 'Libraries\Softbeam.exe'
    $adapter = Join-Path $source 'SoftbeamAdapter.cs'
    $code = [IO.File]::ReadAllText($adapter)
    $original = (Get-FileHash -LiteralPath $beam -Algorithm SHA256).Hash
    if (!$code.Contains('const string Digest="'+$original+'";')) { throw 'Softbeam does not match the reviewed input digest.' }
    & $sign -Mode Sign -Product Softbeam -File $beam @options
    $signed = (Get-FileHash -LiteralPath $beam -Algorithm SHA256).Hash
    if ($signed -ceq $original) { throw 'Signing left Softbeam unchanged.' }
    [IO.File]::WriteAllText($adapter,$code.Replace($original,$signed),[Text.UTF8Encoding]::new($false))

    $release = Join-Path $work 'release'
    & (Join-Path $source 'build.ps1') -Destination $release
    $exe = Join-Path $release 'clicknwin.exe'
    # Tests load the EXE, so keep them in a separate process to release its file lock.
    $powershell = Join-Path $PSHOME 'powershell.exe'
    & $powershell -NoProfile -NonInteractive -STA -File (Join-Path $PSScriptRoot 'Checks\Verify.ps1') -Exe $exe
    if ($LASTEXITCODE -ne 0) { throw 'Build verification failed.' }
    & $sign -Mode Sign -Product ClickNWin -File $exe @options
    Test-ClickNWinRelease $exe $work
    $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $release 'SHA256SUMS.txt'),$hash+"  clicknwin.exe"+[Environment]::NewLine,[Text.Encoding]::ASCII)
    # Copy to the destination volume first, then expose the completed release atomically.
    $parent = Split-Path -Parent $destinationPath
    [void][IO.Directory]::CreateDirectory($parent)
    $stage = Join-Path $parent ('clicknwin-stage-'+[guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $stage
    try {
        Copy-Item -LiteralPath $exe,(Join-Path $release 'SHA256SUMS.txt') -Destination $stage
        if ((Get-FileHash -LiteralPath (Join-Path $stage 'clicknwin.exe')).Hash -ne $hash) { throw 'Copy mismatch.' }
        [IO.Directory]::Move($stage,$destinationPath)
    } finally {
        if ([IO.Directory]::Exists($stage)) {
            foreach ($name in 'clicknwin.exe','SHA256SUMS.txt') { [IO.File]::Delete((Join-Path $stage $name)) }
            [IO.Directory]::Delete($stage)
        }
    }
    Get-Item -LiteralPath $output
} finally {
    $temp = Get-Item -LiteralPath ([IO.Path]::GetTempPath())
    $owned = Get-Item -LiteralPath $work
    if ($owned.FullName -ne $scratch.FullName -or $owned.Parent.FullName -ne $temp.FullName.TrimEnd('\') -or
        $owned.Name -notmatch '^clicknwin-sign-[0-9a-f]{32}$' -or ($owned.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Unexpected temporary directory. Cleanup cancelled.'
    }
    Remove-Item -LiteralPath $owned.FullName -Recurse -Force
}
