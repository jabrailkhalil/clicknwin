# Run in a fresh Windows PowerShell -STA process. No network or real user profile.
[CmdletBinding()]
param([string]$Exe=(Join-Path $PSScriptRoot '..\..\cliknwin.exe'))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Xaml
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,NonPublic,DeclaredOnly'
$store=$a.GetType('Clicknwin.Platform').GetField('UserStore',$flags)
$temp=Join-Path ([IO.Path]::GetTempPath()) ('cnw-modes-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($temp)
$store.SetValue($null,$temp)
try{
    $app=[Windows.Application]::new()
    $app.ShutdownMode='OnExplicitShutdown'
    [void]$a.GetType('Clicknwin.Skin').GetMethod('Apply',$flags).Invoke($null,$null)
    $resource=$a.GetManifestResourceStream('theme.xaml')
    $app.Resources.MergedDictionaries.Add([Windows.Markup.XamlReader]::Load($resource))
    $resource.Dispose()
    [void]$a.GetType('Clicknwin.Catalog').GetMethod('Init',$flags).Invoke($null,$null)
    $shell=$a.GetType('Clicknwin.Shell')
    $w=$shell.GetConstructors($inst)[0].Invoke([object[]]@(,$null))
    $resident=$shell.GetField('Resident',$flags)
    $resident.SetValue($null,$w)
    $v=[version]'999.0.0.0'
    $shell.GetField('availableRelease',$inst).SetValue($w,$v)
    function Check-Mode([bool]$expected){
        if($shell.GetMethod('CanInstallHidden',$inst).Invoke($w,@($v)) -ne $expected){throw "Unexpected auto install eligibility, expected $expected"}
    }
    function Assert-UpdatePreference([string]$mode,[bool]$chosen){
        if($shell.GetMethod('UpdateMode',$flags).Invoke($null,$null) -cne $mode){throw "Unexpected update mode, expected $mode"}
        $preference=$shell.GetMethod('UpdatePreference',$flags).Invoke($null,$null)
        if(($null -ne $preference) -ne $chosen){throw 'Explicit update preference confused with fallback'}
        if($chosen -and $preference -cne $mode){throw 'Saved update preference was not honored'}
        if($mode -eq '0'){
            # A pending fixture intercepts any attempted query without contacting GitHub.
            $query=$shell.GetField('releaseQuery',$inst)
            $pending=[Threading.Tasks.TaskCompletionSource[version]]::new()
            $query.SetValue($w,$pending.Task)
            try{
                $shell.GetMethod('CheckForNewVersion',$inst).Invoke($w,$null)
                if($shell.GetField('checkingRelease',$inst).GetValue($w)){throw 'Manual mode attempted a background query'}
            }finally{$query.SetValue($w,$null)}
        }
    }
    Assert-UpdatePreference '1' $false
    if(!$shell.GetMethod('StayInTray',$flags).Invoke($null,$null)){throw 'Tray should be on by default'}
    [IO.File]::WriteAllText("$temp\keep-in-tray.txt",'0')
    if($shell.GetMethod('StayInTray',$flags).Invoke($null,$null)){throw 'Tray opt-out ignored'}
    [IO.File]::Delete("$temp\keep-in-tray.txt")
    if(Test-Path -LiteralPath "$temp\update-check.txt"){throw 'Startup must not persist a choice for the user'}
    Check-Mode $false
    foreach($value in '1','0','invalid','','AUTO',('1'*100),'auto'){
        [IO.File]::WriteAllText("$temp\update-check.txt",$value)
        if($value -cin '1','0','auto'){Assert-UpdatePreference $value $true}
        else{Assert-UpdatePreference '0' $false}
        Check-Mode ($value -ceq 'auto')
    }
    'PASS first launch notifies and stays in tray, invalid settings stay manual, explicit update preferences preserved'
    foreach($key in 'busy','exitTray','updateSheet','stoppingUpdates'){
        $field=$shell.GetField($key,$inst)
        $field.SetValue($w,$true)
        Check-Mode $false
        $field.SetValue($w,$false)
    }
    [IO.File]::WriteAllText("$temp\skip-release.txt",$v.ToString(3))
    Check-Mode $false
    [IO.File]::WriteAllText("$temp\skip-release.txt",'0.0.1')
    Check-Mode $true
    [IO.File]::WriteAllText("$temp\download-only-release.txt",$v.ToString(3))
    Check-Mode $false
    [IO.File]::WriteAllText("$temp\download-only-release.txt",'0.0.1')
    Check-Mode $true
    $skip=$shell.GetMethod('SetReleaseIgnored',$inst)
    foreach($version in '998.0.0','999.0.0'){
        if(!$skip.Invoke($w,@($version,$true))){throw 'Ignore failed'}
    }
    Check-Mode $false
    if(!$skip.Invoke($w,@('999.0.0',$false))){throw 'Restore failed'}
    Check-Mode $true
    if([IO.File]::ReadAllText("$temp\skip-release.txt") -ne '998.0.0'){throw 'Did not retain the other ignored release'}
    $save=$a.GetType('Clicknwin.AppRelease').GetMethod('SaveDownload',$flags)
    [IO.File]::WriteAllText("$temp\package.zip",'keep')
    $saved=$save.Invoke($null,@([string]$temp,'package','.zip',[byte[]](17,18,19)))
    if($saved -ne "$temp\package (1).zip" -or [IO.File]::ReadAllText("$temp\package.zip") -ne 'keep'){throw 'Download collision'}
    if($save.Invoke($null,@([string]$temp,'package','.zip',[byte[]](17,18,19))) -ne $saved){throw 'Duplicate download'}
    'PASS download-only protection, multiple releases, restore, file collisions'
    $due=$shell.GetMethod('NoticeDue',$inst)
    $remember=$shell.GetMethod('RememberNotice',$inst)
    $dismiss=$shell.GetField('dismissedRelease',$inst)
    $now=[datetime]::new(2026,1,1,23,59,59,[DateTimeKind]::Utc)
    function Assert-Reminder([version]$Release,[datetime]$Time,[bool]$Expected){
        if($due.Invoke($w,@($Release,$Time)) -ne $Expected){throw "Unexpected reminder for $Release at $Time"}
    }
    Assert-Reminder $v $now $false
    $dismiss.SetValue($w,$v)
    Check-Mode $false
    [IO.File]::WriteAllText("$temp\update-check.txt",'1')
    Assert-Reminder $v $now $false
    $dismiss.SetValue($w,$null)
    # Older versions recorded a poll date, never evidence of a notification.
    [IO.File]::WriteAllText("$temp\update-day.txt",'20260101')
    [IO.File]::WriteAllText("$temp\latest-release.txt",$v.ToString())
    Assert-Reminder $v $now $true
    $remember.Invoke($w,@($v,$now))
    Assert-Reminder $v ($now.AddSeconds(1)) $false
    Assert-Reminder $v ($now.AddHours(24)) $true
    Assert-Reminder ([version]'999.0.1.0') $now $true
    Assert-Reminder ([version]'998.0.0.0') ($now.AddDays(2)) $false
    $shell.GetField('notifiedRelease',$inst).SetValue($w,$null)
    Assert-Reminder $v ($now.AddHours(23)) $false
    Assert-Reminder $v ($now.AddHours(24)) $true
    [IO.File]::WriteAllText("$temp\download-only-release.txt",$v.ToString(3))
    Assert-Reminder $v ($now.AddDays(3)) $false
    [IO.File]::WriteAllText("$temp\update-check.txt",'0')
    Assert-Reminder ([version]'999.0.1.0') ($now.AddDays(3)) $false
    'PASS daily reminders, restart, dismissal, ignored and manual versions'
    [IO.File]::WriteAllText("$temp\download-only-release.txt",'0.0.1')
    [IO.File]::WriteAllText("$temp\update-check.txt",'auto')
    Check-Mode $true
    $resident.SetValue($null,$null)
    Check-Mode $false
    $w.Close()
    'PASS update preferences, legacy flags, busy state, skipped version, resident window'
}finally{
    if([IO.Path]::GetDirectoryName($temp) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($temp) -match '^cnw-modes-[a-f0-9]{32}$'){
        Remove-Item -LiteralPath $temp -Force -Recurse
    }
}
