# Run in Windows PowerShell, in the test process only. Registry writes below
# use a unique test key and never target Explorer's live preferences.
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic,Public'
$profile=$a.GetType('Clicknwin.WindowsProfile',$true)
$windows=$a.GetType('Clicknwin.Platform',$true).GetField('Windows',$st)
$original=$windows.GetValue($null)
$catalog=$a.GetType('Clicknwin.Catalog',$true)
$catalog.GetMethod('Init',$st).Invoke($null,$null)
$features=$catalog.GetField('All',$st).GetValue($null)
$available=$a.GetType('Clicknwin.Feature').GetProperty('Available',$ins)
$compatible=$a.GetType('Clicknwin.Transfer').GetMethod('Compatible',$st)
$search=$a.GetType('Clicknwin.CommandSearch')
$transfer=$a.GetType('Clicknwin.Transfer').GetField('Tweaks',$st).GetValue($null)
$classic=$a.GetType('Clicknwin.FolderIcons').GetProperty('Classic',$st)
$modern=$a.GetType('Clicknwin.TaskbarWindows').GetProperty('Modern',$st)
function ProfileFor([int]$build,[int]$revision){
    [Activator]::CreateInstance($profile,$ins,$null,[object[]]@($build,$revision),$null)
}
function TestChoiceSet([int]$build,[int]$revision,[bool]$xaml,[string[]]$yes,[string[]]$no){
    $os=ProfileFor $build $revision
    $windows.SetValue($null,$os)
    $v="$build.$revision"
    if($classic.GetValue($null,$null) -ne ($build -lt 22000)){throw "Folder icon backend $v"}
    if($modern.GetValue($null,$null) -ne $xaml){throw "Wrong taskbar $v"}
    if($profile.GetMethod('UseGlass',$ins).Invoke($os,@($true)) -ne $xaml -or $profile.GetMethod('UseGlass',$ins).Invoke($os,@($false))){throw "Login renderer $v"}
    $index=[Activator]::CreateInstance($search,$true)
    $names=@($search.GetField('features',$ins).GetValue($index).Keys | ForEach-Object {$_.Id})
    foreach($id in ($yes+$no)){
        $expected=$yes -contains $id
        $f=@($features | Where-Object Id -eq $id)
        if($f.Count -ne 1 -or $available.GetValue($f[0],$null) -ne $expected){throw "Availability $v $id"}
        if(($names -contains $id) -ne $expected){throw "Search result $v $id"}
        if($transfer -contains $id){
            foreach($verb in 'on','off'){
                if($compatible.Invoke($null,@($verb+':'+$id)) -ne $expected){throw "Import $v $id $verb"}
            }
        }
    }
    if(!$xaml){
        $table=$a.GetType('Clicknwin.TaskbarWindows')
        $bar=[Activator]::CreateInstance($table,$ins,$null,@($true),$null)
        try{if($null -ne $table.GetField('glass',$ins).GetValue($bar)){throw "XAML renderer created $v"}}
        finally{$bar.Dispose()}
    }
    "PASS Windows $v Explorer, taskbar, command search and portable profile"
}
$user=[Microsoft.Win32.Registry]::CurrentUser
$branch='Software\clicknwin\Tests\'+[guid]::NewGuid().ToString('N')
try{
    $win11='taskbar-left','hide-widgets','classic-menu','classic-bar','settings-icon','storage'
    $modernOnly='endtask','hide-gallery','hide-home','hide-recommended','copilot-legacy','start-suggestions'
    $new='recall-off','resume-off'
    $common='extensions','taskbar-small','taskbar-separate','seconds','optional-updates','clip-history'
    TestChoiceSet 10240 0 $false @('extensions','taskbar-small','taskbar-separate') ($win11+$modernOnly+$new+@('seconds','optional-updates','clip-history','storage-auto','autorun'))
    TestChoiceSet 14393 0 $false @('seconds','taskbar-small','taskbar-separate') $win11
    TestChoiceSet 19045 5608 $false $common ($win11+$modernOnly+$new)
    TestChoiceSet 22000 2538 $false $win11 ($modernOnly+$new+@('taskbar-small','taskbar-separate','seconds'))
    TestChoiceSet 22621 1777 $true $win11 @('seconds','taskbar-small','taskbar-separate','endtask')
    TestChoiceSet 22621 1778 $true @('seconds') @('taskbar-small','taskbar-separate','endtask')
    TestChoiceSet 22621 2360 $true @('seconds') @('taskbar-small','taskbar-separate','endtask')
    TestChoiceSet 22621 2361 $true ($win11+$modernOnly+@('seconds','taskbar-separate')) ($new+@('taskbar-small'))
    TestChoiceSet 26100 4483 $true ($win11+$modernOnly+$new) @('taskbar-small')
    TestChoiceSet 26100 4484 $true ($win11+$modernOnly+$new+$common) @()
    TestChoiceSet 26300 0 $true ($win11+$modernOnly+$new+$common) @()

    # Both the UI delegates and the elevated handler must independently refuse
    # foreign settings before any write. Redirect both hives before testing.
    $windows.SetValue($null,(ProfileFor 19045 5608))
    $hive=$user.CreateSubKey($branch+'\Settings')
    $settings=$a.GetType('Clicknwin.WinCleanSettings')
    $userField=$settings.GetField('User',$st)
    $machineField=$settings.GetField('Machine',$st)
    $oldUser=$userField.GetValue($null)
    $oldMachine=$machineField.GetValue($null)
    try{
        $userField.SetValue($null,$hive)
        $machineField.SetValue($null,$hive)
        $widgets=$features|Where-Object Id -eq 'hide-widgets'
        try{$widgets.Write.Invoke($true);throw 'UI accepted widgets on Windows 10'}
        catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
        $worker=$a.GetType('Clicknwin.Worker').GetMethod('Run',$st)
        try{$worker.Invoke($null,@('enable-hide-widgets'));throw 'Worker accepted widgets on Windows 10'}
        catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
        if($hive.SubKeyCount -or $hive.ValueCount){throw 'Incompatible policy written'}
        'PASS Windows 10 incompatible writes rejected by UI and worker'
    }finally{
        $userField.SetValue($null,$oldUser)
        $machineField.SetValue($null,$oldMachine)
        $hive.Dispose()
    }

    $key=$user.CreateSubKey($branch+'\Explorer')
    $store=$user.CreateSubKey($branch+'\Backup')
    $change=$a.GetType('Clicknwin.TaskbarChoices').GetMethod('Change',$st)
    $win10=ProfileFor 19045 5608
    $old11=ProfileFor 22000 194
    $key.SetValue('IconSizePreference',2,'DWord')
    foreach($small in $true,$false){
        $name=if($small){'TaskbarSmallIcons'}else{'TaskbarGlomLevel'}
        $on=if($small){1}else{2}
        foreach($before in -1,0,1){
            if($before -eq $on){continue}
            if($before -lt 0){$key.DeleteValue($name,$false)}else{$key.SetValue($name,$before,'DWord')}
            $change.Invoke($null,@($win10,$key,$store,$small,$true))
            $change.Invoke($null,@($win10,$key,$store,$small,$true))
            if($key.GetValue($name) -ne $on -or $store.GetValue($name) -ne $before){throw "Backup $name"}
            $change.Invoke($null,@($win10,$key,$store,$small,$false))
            if($key.GetValue($name,-1) -ne $before -or $store.ValueCount){throw "Restore $name"}
        }
        try{$change.Invoke($null,@($old11,$key,$store,$small,$true));throw 'Unsupported taskbar write'}
        catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    }
    $key.SetValue('TaskbarSmallIcons',2,'DWord')
    try{$change.Invoke($null,@($win10,$key,$store,$true,$true));throw 'Unsupported custom value'}
    catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    if($key.GetValue('IconSizePreference') -ne 2 -or $key.GetValue('TaskbarSmallIcons') -ne 2 -or $store.ValueCount){throw 'Cross-version write'}
    'PASS classic taskbar backups, repeated enable, rollback and out-of-range values'
}finally{
    $windows.SetValue($null,$original)
    if($key){$key.Dispose()}
    if($store){$store.Dispose()}
    $user.DeleteSubKeyTree($branch,$false)
}
