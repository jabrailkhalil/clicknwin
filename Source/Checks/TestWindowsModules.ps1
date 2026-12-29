# Additional checks only. Verify.ps1 already runs the catalog, settings, file,
# store, search edge, removal, migration and desktop integration fixtures.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -ne 'Desktop' -or ![Environment]::Is64BitProcess){
    throw 'Run in 64-bit Windows PowerShell.'
}
$hosted=$env:GITHUB_ACTIONS -ceq 'true' -and $env:RUNNER_ENVIRONMENT -ceq 'github-hosted' -and $env:RUNNER_OS -ceq 'Windows'
$source=(Get-Item -LiteralPath $Exe).DirectoryName
if([IO.Path]::GetFileName($Exe) -ine 'cliknwin.exe'){throw 'Expected cliknwin.exe'}
$parent=(Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\')
$id='cnw-modules-'+[Guid]::NewGuid().ToString('N')
$sandbox=Join-Path $parent $id
$watch=[Diagnostics.Stopwatch]::StartNew()
$failed=[Collections.Generic.List[string]]::new()
$tests=@(
    @{Name='WindowsRelease';Seconds=15}
    @{Name='UpdateModes';Seconds=22}
    @{Name='PortableSwap';Seconds=25}
    @{Name='SearchBenchmark';Seconds=45;Options='-LocalOnly'}
)
if($hosted){
    # These use the disposable runner's own read-only inventories and desktop.
    # A local invocation never enumerates the user's apps or opens a window.
    $tests+=@(
        @{Name='AppCatalogMemory';Seconds=25;Options='-Rounds 4'}
        @{Name='StoreConcurrency';Seconds=35;Options='-Rounds 2'}
    )
    if([Environment]::UserInteractive){
        $tests+=@{Name='MusicInteraction';Seconds=30}
    }else{'SKIP MusicInteraction requires an interactive desktop'}
    if(Get-Command Get-AppxPackage -ErrorAction SilentlyContinue){
        $snapshot=Get-AppxPackage -Name Microsoft.Winget.Source -ErrorAction SilentlyContinue |
            Where-Object {$_.PackageFamilyName -ceq 'Microsoft.Winget.Source_8wekyb3d8bbwe'} |
            Sort-Object Version -Descending | Select-Object -First 1
    }
    if($snapshot.InstallLocation -and [IO.File]::Exists((Join-Path $snapshot.InstallLocation 'Public\index.db'))){
        $tests+=@{Name='StoreIndex';Seconds=15}
    }else{'SKIP StoreIndex has no local WinGet source snapshot'}
}else{
    'SKIP runner-only inventory, music window and WinGet diagnostics'
}

# Give each module a new STA, working directory and portable data directory.
# Only copy build inputs. Never copy a profile, launch the app or run an MSI.
$files='cliknwin.exe','cliknwin.Search.exe','ExplorerTAP.dll','ExplorerTAP-LICENSE.md','ExplorerTAP-2026.4-source.zip','Jepri-Cursors-LICENSE.txt'
$null=New-Item -ItemType Directory -Path $sandbox
try{
    foreach($test in $tests){
        $name=$test.Name
        $limit=[Math]::Min([int]$test.Seconds*1000,[int](205000-$watch.ElapsedMilliseconds))
        if($limit -le 0){throw 'Module check time budget exhausted.'}
        $root=Join-Path $sandbox $name
        $app=Join-Path $root 'dist'
        $data=Join-Path $app 'Data'
        $null=[IO.Directory]::CreateDirectory($data)
        foreach($file in $files){
            [IO.File]::Copy((Join-Path $source $file),(Join-Path $app $file))
        }
        [IO.File]::WriteAllText((Join-Path $app 'portable.txt'),'portable')
        [IO.File]::WriteAllText((Join-Path $data 'update-check.txt'),'0')
        if($hosted -and $name -eq 'PortableSwap'){
            $archive=Join-Path $env:GITHUB_WORKSPACE 'cliknwin-portable.zip'
            [IO.File]::Copy($archive,(Join-Path $root 'cliknwin-portable.zip'))
        }
        $scriptPath=Join-Path $PSScriptRoot ($name+'.ps1')
        $psi=[Diagnostics.ProcessStartInfo]::new()
        $psi.FileName=Join-Path $PSHOME 'powershell.exe'
        $psi.Arguments='-STA -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "'+$scriptPath+'"'
        if($name -ne 'StoreIndex'){$psi.Arguments+=' -Exe "'+(Join-Path $app 'cliknwin.exe')+'"'}
        if($test.Options){$psi.Arguments+=' '+$test.Options}
        $psi.WorkingDirectory=$root
        $psi.UseShellExecute=$false
        $psi.CreateNoWindow=$true
        $psi.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
        $psi.RedirectStandardOutput=$true
        $psi.RedirectStandardError=$true
        foreach($var in 'GH_TOKEN','GITHUB_TOKEN','ACTIONS_RUNTIME_TOKEN','ACTIONS_ID_TOKEN_REQUEST_TOKEN'){
            $psi.EnvironmentVariables.Remove($var)
        }
        foreach($var in 'USERPROFILE','APPDATA','LOCALAPPDATA','TEMP','TMP'){
            $dir=Join-Path $root $var
            $null=[IO.Directory]::CreateDirectory($dir)
            $psi.EnvironmentVariables[$var]=$dir
        }
        "Running $name"
        $child=[Diagnostics.Process]::Start($psi)
        try{
            $output=$child.StandardOutput.ReadToEndAsync()
            $errors=$child.StandardError.ReadToEndAsync()
            if(!$child.WaitForExit($limit)){
                $child.Kill()
                if(!$child.WaitForExit(5000)){throw "Unable to stop $name"}
                $failed.Add("$name (timeout)")
                continue
            }
            if($output.Result){$output.Result.TrimEnd()}
            if($child.ExitCode -ne 0){
                $failed.Add($name)
                $errors.Result.TrimEnd()
            }
        }finally{$child.Dispose()}
    }
    if($failed.Count){throw "Failed Windows modules: $($failed -join ', ')"}
    "PASS $($tests.Count) Windows modules in $([Math]::Round($watch.Elapsed.TotalSeconds,1)) seconds"
}finally{
    $actual=(Resolve-Path -LiteralPath $sandbox).Path
    if($actual -eq $sandbox -and [IO.Path]::GetDirectoryName($actual) -eq $parent -and
        [IO.Path]::GetFileName($actual) -cmatch '^cnw-modules-[a-f0-9]{32}$' -and
        !([IO.File]::GetAttributes($actual) -band [IO.FileAttributes]::ReparsePoint)){
        Remove-Item -LiteralPath $actual -Recurse -Force
    }
}
