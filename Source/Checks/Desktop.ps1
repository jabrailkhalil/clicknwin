param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore,System.Xml.Linq
$a=[Reflection.Assembly]::LoadFrom($Exe)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic'
$guid=[Guid]::NewGuid().ToString('N')
$base='Software\clicknwin\Tests\'+$guid
$user=[Microsoft.Win32.Registry]::CurrentUser
$key=$user.CreateSubKey($base)
$classes=$key.CreateSubKey('Software\Classes')
$dir=[IO.Path]::Combine([IO.Path]::GetTempPath(),('clicknwin-desktop-'+$guid))
[void][IO.Directory]::CreateDirectory($dir)
$fields=@()
function RedirectTestField($type,$name,$value){
    $field=$type.GetField($name,$st)
    $script:fields+=@([pscustomobject]@{Field=$field;Old=$field.GetValue($null)})
    $field.SetValue($null,$value)
}
try{
    $path=$base+'\Toolbar'
    $end=$a.GetType('Clicknwin.Catalog').GetMethod('EndTask',$st).Invoke($null,@([string]$path))
    if(!$end.GetType().GetProperty('Available',$ins).GetValue($end,$null)){
        try{$end.Write.Invoke($true);throw 'Unsupported taskbar write'}
        catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
        if($null -ne $user.OpenSubKey($path)){throw 'Unsupported taskbar key created'}
        'PASS unsupported End Task blocked'
    }else{
        if($end.Read.Invoke()){throw 'Unexpected initial End Task setting'}
        foreach($wanted in $true,$false){
            $end.Write.Invoke($wanted)
            if($end.Read.Invoke() -ne $wanted -or [Microsoft.Win32.Registry]::GetValue("HKEY_CURRENT_USER\$path",'TaskbarEndTask',-1) -ne [int]$wanted){throw 'End Task mismatch'}
        }
        'PASS End Task on/off with isolated registry path'
    }
    [void]$a.GetType('Clicknwin.Catalog').GetField('All',$st).GetValue($null).Remove($end)
    $vis=$a.GetType('Clicknwin.VisibilityTools')
    RedirectTestField $vis 'User' $key
    RedirectTestField $vis 'Classes' $classes
    RedirectTestField $vis 'Machine' $key
    $path='Applications\sample.exe'
    $cmd=$classes.CreateSubKey($path+'\shell\open\command')
    $cmd.SetValue('','sample.exe "%1"');$cmd.Dispose()
    foreach($flag in $true,$true,$false){
        $vis.GetMethod('OpenWith',$st).Invoke($null,@('sample.exe',$flag))
        $values=$vis.GetMethod('Choices',$st).Invoke($null,$null)
        if(!$values.ContainsKey('sample.exe') -or $values['sample.exe'] -ne $flag){throw 'OpenWith'}
    }
    $link=$classes.OpenSubKey($path,$true)
    $link.SetValue('NoOpenWith','External')
    if($vis.GetMethod('Choices',$st).Invoke($null,$null).ContainsKey('sample.exe')){throw 'External value'}
    $link.Dispose()
    'PASS Open With, including pre-existing exclusion'
    $prefix='SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\'
    foreach($i in 1,2,3,4){
        $k=$key.CreateSubKey($prefix+$i)
        $k.SetValue('Publisher','Microsoft Corporation')
        $k.SetValue('DisplayName','Microsoft Visual C++ 2022 Redistributable (x64)')
        if($i -eq 2){$k.SetValue('SystemComponent',0)}
        if($i -eq 3){$k.SetValue('SystemComponent',1)}
        if($i -eq 4){$k.SetValue('Publisher','Other')}
        $k.Dispose()
    }
    foreach($flag in $true,$true,$false,$false){
        [void]$vis.GetMethod('SetRuntimes',$st).Invoke($null,@($flag))
        $states=$vis.GetMethod('Runtimes',$st).Invoke($null,$null)
        if($states.Count -ne 2 -or $states.ContainsKey($prefix+'3') -or $states.ContainsKey($prefix+'4') -or $states[$prefix+'1'] -ne $flag -or $states[$prefix+'2'] -ne $flag){throw 'VC visibility'}
    }
    foreach($i in 1,2,3,4){
        $k=$key.OpenSubKey($prefix+$i)
        if($k.GetValue('SystemComponent',-1) -ne @(-1,0,1,-1)[$i-1]){throw 'VC original'}
        $k.Dispose()
    }
    'PASS Visual C++ visibility and exact restore'
    $timer=$a.GetType('Clicknwin.PowerPlanTimer')
    foreach($restart in $true,$false){
        $plan=$timer.GetConstructors($ins)[0].Invoke(@(10,$restart))
        $due=$timer.GetMethod('Due',$ins)
        $at=$timer.GetField('Deadline',$ins).GetValue($plan)
        $expect=if($restart){'/r /t 0'}else{'/s /t 0'}
        if($null -ne $due.Invoke($plan,@($at.AddSeconds(-1),$false)) -or $due.Invoke($plan,@($at,$false)) -ne $expect -or $due.Invoke($plan,@($at,$true)) -ne '' -or $due.Invoke($plan,@($at.AddMinutes(2),$false)) -ne ''){throw 'Timer'}
    }
    'PASS shutdown/restart scheduling, busy and missed timers (no OS command)'
    $watch=$a.GetType('Clicknwin.DesktopWatch')
    $instance=$watch.GetConstructors($ins)[0].Invoke(@($dir))
    try{
        $part=[IO.Path]::Combine($dir,'download.part')
        [IO.File]::WriteAllText($part,'sample')
        Start-Sleep -Milliseconds 850
        $count=$watch.GetField('Sent',$ins)
        if($count.GetValue($instance) -ne 0){throw 'Temporary file'}
        [IO.File]::Move($part,[IO.Path]::Combine($dir,'sample.txt'))
        for($i=0;$i -lt 40 -and $count.GetValue($instance) -eq 0;$i++){Start-Sleep -Milliseconds 100}
        if($count.GetValue($instance) -lt 1){throw 'Notification'}
    }finally{$instance.Dispose()}
    'PASS desktop file notification after rename'
    $tray=$a.GetType('Clicknwin.TrayStartup')
    $apps=$a.GetType('Clicknwin.TrayApp')
    $profile=$a.GetType('Clicknwin.StartupProfile')
    RedirectTestField $tray 'Folder' $dir
    RedirectTestField ($a.GetType('Clicknwin.StartupList')) 'User' $key
    RedirectTestField ($a.GetType('Clicknwin.Platform')) 'UserStore' $dir
    RedirectTestField $apps 'Paths' ('HKEY_CURRENT_USER\'+$base+'\TrayPaths')
    $shared=$a.GetType('Clicknwin.ServiceLogin')
    if($shared.GetProperty('Folder',$st).GetValue($null) -cne $dir -or $a.GetType('Clicknwin.Platform').GetField('UserStore',$st).GetValue($null) -cne $dir){throw 'Isolated profile required'}
    if(!$shared.GetMethod('InitializeDefaults',$st).Invoke($null,$null) -or !$shared.GetProperty('Enabled',$st).GetValue($null)){throw 'Missing first-run login'}
    $startupFile=$shared.GetProperty('Link',$st).GetValue($null)
    $shortcuts=New-Object -ComObject WScript.Shell
    $testLink=$shortcuts.CreateShortcut($startupFile)
    if($testLink.Arguments -cne '--background' -or $testLink.TargetPath -ine $a.Location){throw 'Wrong MSI login target'}
    $testLink.TargetPath=[IO.Path]::Combine($dir,'other','cliknwin.exe')
    $testLink.Save()
    $shared.GetMethod('RemoveOwnLogin',$st).Invoke($null,$null)
    if(![IO.File]::Exists($startupFile) -or $shared.GetMethod('InitializeDefaults',$st).Invoke($null,$null)){throw 'Foreign login lost'}
    $testLink.TargetPath=$a.Location
    $testLink.Save()
    $shared.GetMethod('RemoveOwnLogin',$st).Invoke($null,$null)
    if([IO.File]::Exists($startupFile) -or $shared.GetMethod('InitializeDefaults',$st).Invoke($null,$null)){throw 'Login restored after removal'}
    # A previous release wrote the shared tray link under another name. Simulate
    # its removal by MSI, keeping both folder and StartupApproved in the test area.
    $platform=$a.GetType('Clicknwin.Platform')
    $appDirField=$platform.GetField('AppDir',$st);$exeField=$platform.GetField('Exe',$st)
    $originalDir=$appDirField.GetValue($null);$originalExe=$exeField.GetValue($null)
    $prior=[IO.Path]::Combine($dir,'ClickNWin.lnk')
    $priorExe=[IO.Path]::Combine($dir,'ClickNWin.exe')
    $newExe=[IO.Path]::Combine($dir,'cliknwin.exe')
    $state=$key.CreateSubKey('Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder')
    try{
        $appDirField.SetValue($null,$dir);$exeField.SetValue($null,$newExe)
        $upgrade=$shared.GetMethod('UpgradeLogin',$st)
        $upgrade.Invoke($null,$null)
        if([IO.File]::Exists($startupFile)){throw 'Removed login was recreated'}
        $early=$shortcuts.CreateShortcut($prior)
        $early.TargetPath=[IO.Path]::Combine($dir,'portable','ClickNWin.exe');$early.Arguments='--background';$early.Save()
        $before=(Get-FileHash -LiteralPath $prior).Hash
        $upgrade.Invoke($null,$null)
        if($before -ne (Get-FileHash -LiteralPath $prior).Hash -or [IO.File]::Exists($startupFile)){throw 'Adopted a portable copy'}
        $early.TargetPath=$priorExe;$early.Arguments='--find';$early.Save()
        $upgrade.Invoke($null,$null)
        if($shortcuts.CreateShortcut($prior).Arguments -ne '--find' -or [IO.File]::Exists($startupFile)){throw 'Changed a different command'}
        $early.Arguments='--background';$early.Save()
        $disabled=[byte[]]::new(12);$disabled[0]=3
        $state.SetValue('ClickNWin.lnk',$disabled,[Microsoft.Win32.RegistryValueKind]::Binary)
        $upgrade.Invoke($null,$null)
        if([IO.File]::Exists($startupFile) -or $shared.GetProperty('Enabled',$st).GetValue($null) -or
            $shortcuts.CreateShortcut($prior).TargetPath -ine $newExe){throw 'Disabled login did not stay disabled'}
        $state.DeleteValue('ClickNWin.lnk')
        $upgrade.Invoke($null,$null);$upgrade.Invoke($null,$null)
        if([IO.File]::Exists($prior) -or !$shared.GetProperty('Enabled',$st).GetValue($null) -or
            $shortcuts.CreateShortcut($startupFile).TargetPath -ine $newExe){throw 'Failed to upgrade old tray login'}
        $shared.GetMethod('RemoveOwnLogin',$st).Invoke($null,$null)
        'PASS renamed tray target, disabled login retained, portable and foreign commands untouched'
    }finally{
        $state.Dispose();$appDirField.SetValue($null,$originalDir);$exeField.SetValue($null,$originalExe)
        [IO.File]::Delete($prior)
    }
    $shared.GetMethod('Configure',$st).Invoke($null,@($true))
    'PASS installer login in tray, removal checks exact target and preserves other copies'
    $portable=$a.GetType('Clicknwin.Platform').GetField('Portable',$st).GetValue($null)
    if($a.GetType('Clicknwin.Shell').GetMethod('StayInTray',$st).Invoke($null,$null) -eq $portable){throw 'Tray default must match package mode'}
    $shared.GetMethod('Configure',$st).Invoke($null,@($false))
    if($shared.GetMethod('InitializeDefaults',$st).Invoke($null,$null) -or $shared.GetProperty('Enabled',$st).GetValue($null)){throw 'Reset opt out'}
    $shared.GetMethod('Configure',$st).Invoke($null,@($true))
    'PASS first launch startup and tray defaults, saved opt-out and explicit opt-in'
    try{$entries=$tray.GetMethod('Read',$st).Invoke($null,$null)}
    catch{throw "TrayStartup.Read failed. $($_.Exception.GetBaseException().ToString())"}
    if($entries.Length -ne $apps.GetField('All',$st).GetValue($null).Length){throw 'Incomplete startup inventory'}
    $path=[IO.Path]::Combine($dir,'test.xml')
    $profile.GetMethod('Save',$st).Invoke($null,@($path,$entries))
    $read=$profile.GetMethod('Read',$st)
    $states=$read.Invoke($null,@($path))
    if($states.Count -lt 1){throw 'Profile'}
    foreach($inputText in '<clicknwin version="1"><app id="unknown" enabled="1"/></clicknwin>','<clicknwin version="1"><app id="beam" enabled="1" path="other.exe"/></clicknwin>','<clicknwin version="1"><app id="bin" enabled="1"/><app id="bin" enabled="0"/></clicknwin>','<!DOCTYPE x><x/>'){
        [IO.File]::WriteAllText($path,$inputText)
        try{[void]$read.Invoke($null,@($path));throw 'Invalid profile accepted'}catch{if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException] -and $_.Exception.GetBaseException() -isnot [Xml.XmlException]){throw}}
    }
    'PASS profile export, validation and rejected unknown commands'
    $beam=$apps.GetMethod('ById',$st).Invoke($null,@('beam'))
    $info=$entries|Where-Object {$_.GetType().GetField('App',$ins).GetValue($_) -eq $beam}
    if($states.ContainsKey('beam') -and !$states['beam'] -and $tray.GetField('Folder',$st).GetValue($null) -eq $dir -and $info.GetType().GetProperty('Installed',$ins).GetValue($info)){
        $single=[Array]::CreateInstance($a.GetType('Clicknwin.TrayInfo'),1)
        $single.SetValue($info.PSObject.BaseObject,0)
        foreach($flag in $true,$false){
            $states['beam']=$flag
            [void]$profile.GetMethod('Apply',$st).Invoke($null,@($single,$states))
            if([IO.File]::Exists([IO.Path]::Combine($dir,'clicknwin-beam.lnk'))){throw 'Duplicate startup link'}
            $shared=$a.GetType('Clicknwin.ServiceLogin')
            if(!$shared.GetProperty('Enabled',$st).GetValue($null,$null) -or $shared.GetMethod('Has',$st).Invoke($null,@('beam')) -ne $flag){throw 'Shared startup setting'}
        }
        'PASS shared startup toggle and no extra Softbeam shortcut'
    }else{'SKIP standalone Softbeam missing or already set to start externally'}
    $adapter=$a.GetType('Clicknwin.SoftbeamAdapter')
    $target=[IO.Path]::Combine($dir,'Softbeam.exe')
    [void]$adapter.GetMethod('Extract',$st).Invoke($null,@($target))
    if(!$adapter.GetMethod('Valid',$st).Invoke($null,@($target))){throw 'Softbeam resource'}
    $duplicate=Join-Path $dir 'Softbeam (2).exe'
    try{
        [IO.File]::Copy($target,$duplicate)
        if(!$adapter.GetMethod('CopyName',$st).Invoke($null,@([string]$duplicate)) -or $adapter.GetMethod('Old',$st).Invoke($null,@([string]$duplicate))){throw 'Softbeam copy'}
        $ver=[Diagnostics.FileVersionInfo]::GetVersionInfo($duplicate)
        if($ver.ProductVersion -ne $adapter.GetField('Version',$st).GetRawConstantValue()){throw 'Softbeam embedded version'}
        [IO.File]::WriteAllText($duplicate,'text')
        if($adapter.GetMethod('CopyName',$st).Invoke($null,@([string]$duplicate))){throw 'False duplicate detection'}
        foreach($name in 'beam','find','translate','firefox'){
            if(!$a.GetType('Clicknwin.ShortcutArt').GetMethod('CanColor',$st).Invoke($null,@($name))){throw "Missing shortcut style: $name"}
        }
        if($adapter.GetMethod('Command',$st).GetParameters().Length -ne 2){throw 'Softbeam launch contract changed'}
        'PASS Softbeam version, duplicate file name, unrelated file, independent tray icon'
    }finally{[IO.File]::Delete($duplicate)}
    'PASS embedded Softbeam digest'
}finally{
    foreach($f in $fields){$f.Field.SetValue($null,$f.Old)}
    $classes.Dispose();$key.Dispose()
    $user.DeleteSubKeyTree($base,$false)
    foreach($name in 'test.xml','download.part','sample.txt','clicknwin-beam.lnk',"cliknwin.lnk",'background-services.txt','Softbeam.exe'){
        $p=[IO.Path]::Combine($dir,$name)
        if([IO.Path]::GetDirectoryName($p) -eq $dir -and [IO.File]::Exists($p)){[IO.File]::Delete($p)}
    }
    if([IO.Directory]::Exists($dir)){[IO.Directory]::Delete($dir,$false)}
}
