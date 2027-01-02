param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic'
$catalog=$asm.GetType('Clicknwin.UninstallCatalog')
$traces=$asm.GetType('Clicknwin.RemovalTraces')
$product=$traces.GetMethod('Product',$flags)
foreach($label in 'Orchid Notes, версия 6.1.2','Orchid Notes 1.4.1.1032 (x64)','Orchid Notes version 5.2','Orchid Notes (64-bit)'){
    if($product.Invoke($null,@($label)) -cne 'Orchid Notes'){throw 'Version handling'}
}
if($product.Invoke($null,@('PowerToys (Preview) x64')) -cne 'PowerToys'){throw 'Known product identity'}
if($product.Invoke($null,@('Orchid Notes (Preview) x64')) -cne 'Orchid Notes (Preview) x64'){throw 'Unknown edition stripped'}
if($product.Invoke($null,@('Orchid Notes 2025')) -cne 'Orchid Notes 2025'){throw 'Edition stripped'}
'PASS localized installer suffixes and edition guard'
$folders=$asm.GetType('Clicknwin.OrphanData')
$isEditor=$folders.GetMethod('IsXynapse',$flags)
if(!$isEditor.Invoke($null,@('Xynapse IDE (User)')) -or $isEditor.Invoke($null,@('Xynapse Light')) -or $isEditor.Invoke($null,@('Xynapse IDE Pro'))){throw 'Profile alias is too broad'}
$fixture=[Activator]::CreateInstance($asm.GetType('Clicknwin.InstalledApp'),$true)
$dir=Join-Path ([IO.Path]::GetTempPath()) ('cache-evidence-'+[guid]::NewGuid().ToString('N'))
try{
    [void][IO.Directory]::CreateDirectory($dir)
    $fixture.GetType().GetField('CacheBefore',$ins).SetValue($fixture,[string[]]@($dir,"$dir\missing"))
    $changes=$folders.GetMethod('CacheChanges',$flags).Invoke($null,@($fixture))
    if(!$changes.Contains("$dir\missing") -or $changes.Split([char]10).Count -ne 3){throw 'Inaccurate cache report'}
}finally{if([IO.Directory]::Exists($dir)){[IO.Directory]::Delete($dir)}}
'PASS Xynapse user profile, edition isolation and before/after cache report'
$platform=$asm.GetType('Clicknwin.Platform')
$root=$platform.GetField('UserStore',$flags);$saved=$root.GetValue($null)
$name='CnwDemo'+[Guid]::NewGuid().ToString('N')
$company="CnwTest$name"
$base=Join-Path ([IO.Path]::GetTempPath()) $name
$branch="SOFTWARE\$company"
$profile="$branch\$name"
$sibling="$branch\Other"
$h=[Microsoft.Win32.Registry]::CurrentUser
if($h.OpenSubKey($branch) -or [IO.Directory]::Exists($base)){throw 'Test collision'}
try{
    $root.SetValue($null,$base)
    $app=[Activator]::CreateInstance($asm.GetType('Clicknwin.InstalledApp'),$true)
    foreach($kv in @{Id=$name;Name=$name;Vendor=$company;Folder=$base;Command="invalid"}.GetEnumerator()){
        $app.GetType().GetField($kv.Key,$ins).SetValue($app,$kv.Value)
    }
    if($catalog.GetMethod('Plan',$flags).Invoke($null,@($app))){throw 'Unsafe command'}
    $peer=[Activator]::CreateInstance($app.GetType(),$true)
    foreach($kv in @{Id="$name-manager";Name="$name Manager";Vendor=$company;Folder="$base-manager"}.GetEnumerator()){
        $app.GetType().GetField($kv.Key,$ins).SetValue($peer,$kv.Value)
    }
    $inventory=[Array]::CreateInstance($app.GetType(),1)
    $inventory.SetValue($app,0)
    $eligible=$traces.GetMethod('Eligible',$flags)
    if(!$eligible.Invoke($null,@($peer,$inventory))){throw 'Distinct manager and original app blocked'}
    foreach($dir in $base,"$base\Manager",'',"$base|invalid"){
        $app.GetType().GetField('Folder',$ins).SetValue($peer,$dir)
        if($eligible.Invoke($null,@($peer,$inventory))){throw 'Shared or ambiguous path accepted'}
    }
    'PASS same-prefix apps require independent installation directories'
    foreach($key in $profile,$sibling){
        $test=$h.CreateSubKey($key);$test.SetValue('InstallPath',$base);$test.SetValue('Test','Sample 123');$test.Dispose()
    }
    $scan=$traces.GetMethod('Scan',$flags)
    $found=$scan.Invoke($null,@($app))
    if($found.Count -ne 1 -or $found[0].GetType().GetField('Path',$ins).GetValue($found[0]) -cne $profile){throw 'Unexpected traces'}
    $set=[Array]::CreateInstance($found[0].GetType(),1);$set.SetValue($found[0],0)
    # Private, randomly named fixture. Neither a matching product label nor one
    # correct path authorizes a key that also points at a different installation.
    $different=$base+'-other'
    $settings=$h.OpenSubKey($profile,$true)
    try{
        $settings.DeleteValue('InstallPath')
        if($scan.Invoke($null,@($app)).Count){throw 'Named non-empty profile without proof was selected'}
        $settings.SetValue('ProductName',$name)
        if($scan.Invoke($null,@($app)).Count){throw 'Display name alone accepted as ownership'}
        $settings.SetValue('InstallLocation',$different)
        if($scan.Invoke($null,@($app)).Count){throw 'Conflicting install location was selected'}
        $settings.SetValue('InstallPath',$base)
        if($scan.Invoke($null,@($app)).Count){throw 'A matching path overrode a conflicting install location'}
        $blocked=$false
        try{[void]$traces.GetMethod('Clean',$flags).Invoke($null,@($app,$set))}catch{$blocked=$true}
        if(!$blocked -or $settings.GetValue('InstallLocation') -cne $different -or $settings.GetValue('Test') -cne 'Sample 123'){
            throw 'A stale preview deleted or changed a conflicting key'
        }
        $settings.DeleteValue('InstallLocation')
        $nested=$settings.CreateSubKey('Settings')
        try{$nested.SetValue('ExePath',($different+'\helper.exe'))}finally{$nested.Dispose()}
        if($scan.Invoke($null,@($app)).Count){throw 'Conflicting nested executable was ignored'}
        $settings.DeleteSubKey('Settings')
        $settings.DeleteValue('ProductName')
        if($scan.Invoke($null,@($app)).Count -ne 1){throw 'Verified profile not restored'}
    }finally{$settings.Dispose()}
    'PASS missing path, conflicting product paths, shared subtree, stale confirmation and exact install path'
    $app.GetType().GetField('Vendor',$ins).SetValue($app,'NotThisPublisher')
    $blocked=$false
    try{[void]$traces.GetMethod('Clean',$flags).Invoke($null,@($app,$set))}catch{$blocked=$true}
    if(!$blocked -or !$h.OpenSubKey($profile)){throw 'Stale trace not protected'}
    $app.GetType().GetField('Vendor',$ins).SetValue($app,$company)
    $folder=$traces.GetMethod('Clean',$flags).Invoke($null,@($app,$set))
    if($h.OpenSubKey($profile) -or !$h.OpenSubKey($sibling)){throw 'Wrong key removed'}
    $backup=Join-Path $folder '01.reg'
    $content=[IO.File]::ReadAllText($backup)
    if(!$content.Contains("HKEY_CURRENT_USER\$profile") -or !$content.Contains('Sample 123') -or $content.Contains($sibling)){throw 'Invalid export'}
    'PASS scoped cleanup and REG backup on sample app profile, stale preview and sibling protection'
}finally{
    $root.SetValue($null,$saved)
    if($branch -cmatch '^SOFTWARE\\CnwTestCnwDemo[a-f0-9]{32}$'){
        $h.DeleteSubKey($profile+'\Settings',$false)
        $h.DeleteSubKey($sibling,$false)
        $h.DeleteSubKey($profile,$false)
        $h.DeleteSubKey($branch,$false)
    }
    if($backup -and [IO.Path]::GetFullPath($backup).StartsWith($base+'\') -and [IO.File]::Exists($backup)){
        [IO.File]::Delete($backup)
        [IO.Directory]::Delete($folder)
        [IO.Directory]::Delete((Split-Path $folder -Parent))
        [IO.Directory]::Delete($base)
    }
}

$icons=$asm.GetType('Clicknwin.UninstallIcons')
$parse=$icons.GetMethod('Parse',$flags)
$arguments=@(('"'+$env:windir+'\test, with commas.dll", -114'),0)
if($parse.Invoke($null,$arguments) -cne ($env:windir+'\test, with commas.dll') -or $arguments[1] -ne -114){throw 'Resource index or quoted path lost'}
foreach($bad in '\\remote\test\icon.dll','http://example.test/a.ico','C:\Windows\..\any.ico'){
    if($parse.Invoke($null,@($bad,0))){throw 'Unsafe icon source'}
}
'PASS local-only icon paths, commas, negative indexes'
$startup=$asm.GetType('Clicknwin.StartupList').GetField('User',$flags)
$originalUser=$startup.GetValue($null)
$mock=$null
$backupFolder=$null
$name='CnwDemo'+[Guid]::NewGuid().ToString('N')
$alias="alias-$name.exe"
$leaf="helper-$name.exe"
$base=Join-Path ([IO.Path]::GetTempPath()) $name
$exePath=Join-Path $base $leaf
$arp="SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$name"
$ap="SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\$alias"
$open="SOFTWARE\Classes\Applications\$leaf"
$command=$open+'\shell\open\command'
$fixture="SOFTWARE\$name"
$run='SOFTWARE\Microsoft\Windows\CurrentVersion\Run'
if($h.OpenSubKey($fixture) -or $h.OpenSubKey($arp) -or $h.OpenSubKey($ap) -or $h.OpenSubKey($open) -or [IO.Directory]::Exists($base)){throw 'Demo collision'}
try{
    $root.SetValue($null,$base)
    [void][IO.Directory]::CreateDirectory($base)
    [IO.File]::WriteAllText($exePath,'test')
    # StartupList points to a nested test hive, never the active login branch.
    $mock=$h.CreateSubKey($fixture);$startup.SetValue($null,$mock)
    $profile="$name 1.7.2\Settings"
    $k=$mock.CreateSubKey($profile);$k.SetValue('Executable',$exePath);$k.Dispose()
    $k=$mock.CreateSubKey("$name Pro\Settings");$k.SetValue('Executable',$exePath);$k.Dispose()
    $k=$mock.CreateSubKey($run)
    $line='"'+$exePath+'" --demo'
    $k.SetValue('Demo entry',$line,[Microsoft.Win32.RegistryValueKind]::ExpandString)
    $k.SetValue('Test sibling','not-an-app')
    $k.Dispose()
    $ledger=$asm.GetType('Clicknwin.InstallationLedger')
    $watch=$ledger.GetMethod('Begin',$flags).Invoke($null,@($name))
    if(!$watch){throw 'Missing before snapshot'}
    $k=$h.CreateSubKey($arp)
    $k.SetValue('DisplayName',$name);$k.SetValue('Publisher',"Vendor$name")
    $k.SetValue('UninstallString','invalid');$k.SetValue('InstallLocation',$base);$k.Dispose()
    $k=$h.CreateSubKey($ap);$k.SetValue('',$exePath);$k.Dispose()
    $k=$h.CreateSubKey($command);$k.SetValue('','"'+$exePath+'" "%1"');$k.Dispose()
    $sample=[Activator]::CreateInstance($asm.GetType('Clicknwin.InstalledApp'),$true)
    $sample.GetType().GetField('Id',$ins).SetValue($sample,$name)
    $sample=$catalog.GetMethod('Lookup',$flags).Invoke($null,@($sample))
    $ledger.GetMethod('Finish',$ins).Invoke($watch,$null)
    $count=$ledger.GetMethod('Count',$flags)
    $candidates=$ledger.GetMethod('Candidates',$flags)
    if($count.Invoke($null,@($sample)) -ne 2){throw 'Expected two new bindings, excluding old Run and product profile'}
    $traces.GetMethod('Capture',$flags).Invoke($null,@($sample))
    if($candidates.Invoke($null,@($sample)).Length){throw 'Active program was eligible for cleanup'}
    if($sample.GetType().GetField('Bindings',$ins).GetValue($sample).Count -ne 2){throw 'Missed valid registrations'}
    if($scan.Invoke($null,@($sample)).Count){throw 'Active program selected'}
    $h.DeleteSubKey($arp)
    if($scan.Invoke($null,@($sample)).Count){throw 'Existing target selected'}
    [IO.File]::Delete($exePath)
    $found=$scan.Invoke($null,@($sample))
    if($candidates.Invoke($null,@($sample)).Length -ne 2){throw 'Missing verified install entries'}
    $ver=$sample.GetType().GetField('Version',$ins)
    $ver.SetValue($sample,'9.0.0')
    if($candidates.Invoke($null,@($sample)).Length){throw 'Manifest reused after update'}
    $ver.SetValue($sample,'')
    if($found.Count -ne 4){throw ('Missing aliases or startup entry: '+$found.Count)}
    $auto=$traces.GetMethod('Automatic',$flags)
    if($auto.Invoke($null,@($sample,$found)).Length -ne 4){throw 'Missing pre-uninstall evidence for non-ledger entries'}
    $k=$mock.OpenSubKey($profile,$true);$k.SetValue('Executable',$exePath+'.another.exe');$k.Dispose()
    $k=$mock.OpenSubKey($run,$true);$k.SetValue('Demo entry',$line+' new');$k.Dispose()
    $k=$h.OpenSubKey($ap,$true);$k.SetValue('',$exePath+'.another.exe');$k.Dispose()
    $k=$h.CreateSubKey($open+'\Other');$k.Dispose()
    if($scan.Invoke($null,@($sample)).Count){throw 'Changed or shared entry selected'}
    if($candidates.Invoke($null,@($sample)).Length){throw 'Changed target or extra subkey permitted'}
    $h.DeleteSubKey($open+'\Other')
    $selected=$scan.Invoke($null,@($sample))
    if($selected.Count -ne 1 -or $selected[0].GetType().GetField('Path',$ins).GetValue($selected[0]) -cne $open){throw 'Wrong selection'}
    $k=$mock.OpenSubKey($run,$true);$k.SetValue('Demo entry',$line,[Microsoft.Win32.RegistryValueKind]::ExpandString);$k.Dispose()
    $selected=$scan.Invoke($null,@($sample))
    if($selected.Count -ne 2){throw 'No startup entry'}
    $k=$mock.OpenSubKey($profile,$true);$k.SetValue('Executable',$exePath);$k.Dispose()
    $selected=$scan.Invoke($null,@($sample))
    $verified=$candidates.Invoke($null,@($sample))
    if($verified.Length -ne 1 -or $verified[0].GetType().GetField('Path',$ins).GetValue($verified[0]) -cne $open){throw 'Unsafe install-based cleanup'}
    'PASS installation journal, stale version, pre-existing, modified and shared keys excluded'
    if($selected.Count -ne 3){throw 'Missed verified versioned profile'}
    $backupFolder=$traces.GetMethod('Clean',$flags).Invoke($null,@($sample,$selected.ToArray()))
    if($mock.OpenSubKey($profile) -or !$mock.OpenSubKey("$name Pro\Settings") -or !(Test-Path -LiteralPath (Join-Path $backupFolder '03.reg'))){throw 'Wrong product scope'}
    'PASS versioned product settings removed, changed executable and Pro sibling protected'
    if($h.OpenSubKey($open) -or !$h.OpenSubKey($ap) -or !(Test-Path -LiteralPath (Join-Path $backupFolder '01.reg'))){throw 'Bad cleanup scope'}
    $k=$mock.OpenSubKey($run)
    if($k.GetValue('Demo entry') -or $k.GetValue('Test sibling') -ne 'not-an-app'){throw 'Shared branch altered'}
    $k.Dispose()
    $reg=[IO.File]::ReadAllText((Join-Path $backupFolder '02.reg'))
    if($reg.Contains('Test sibling') -or !$reg.Contains('"Demo entry"=hex(2):')){throw 'Wrong value exported'}
    $hex=($reg.Split(':')[-1] -replace '[^a-fA-F0-9]','')
    if($hex -ine ([BitConverter]::ToString([Text.Encoding]::Unicode.GetBytes($line+[char]0))).Replace('-','')){throw 'Wrong value bytes'}
    'PASS isolated Run value, backup, selection, unrelated entries preserved'
    'PASS before/after alias evidence, redirected + shared keys retained, selected registration backed up and removed'
    # Simulate another version inside the same synthetic publisher. Both
    # branches are new, but only one has a consistent owner throughout.
    $watch=$ledger.GetMethod('Begin',$flags).Invoke($null,@($name))
    if(!$watch){throw 'Missing second before snapshot'}
    [IO.File]::WriteAllText($exePath,'test')
    $k=$h.CreateSubKey($arp)
    try{
        $k.SetValue('DisplayName',$name);$k.SetValue('Publisher',"Vendor$name")
        $k.SetValue('UninstallString','invalid');$k.SetValue('InstallLocation',$base);$k.SetValue('DisplayVersion','2.4.0')
    }finally{$k.Dispose()}
    $logged="$name 2.4.0"
    foreach($productKey in $logged,"$name 2.4.1"){
        $k=$mock.CreateSubKey("$productKey\Settings")
        try{
            $k.SetValue('Executable',$exePath)
            if($productKey -ne $logged){$k.SetValue('Directory',$base+'-other')}
        }finally{$k.Dispose()}
    }
    $sample=$catalog.GetMethod('Lookup',$flags).Invoke($null,@($sample))
    $ledger.GetMethod('Finish',$ins).Invoke($watch,$null)
    $traces.GetMethod('Capture',$flags).Invoke($null,@($sample))
    $h.DeleteSubKey($arp)
    [IO.File]::Delete($exePath)
    $verified=$candidates.Invoke($null,@($sample))
    if($verified.Length -ne 1 -or $verified[0].GetType().GetField('Path',$ins).GetValue($verified[0]) -cne "$fixture\$logged"){
        throw 'Missing verified installation profile or shared profile accepted'
    }
    'PASS install-recorded nested executable retained as evidence, conflicting sibling excluded'
    $scheme="SOFTWARE\Classes\$name"
    if($h.OpenSubKey($scheme)){throw 'Demo protocol collision'}
    [IO.File]::WriteAllText($exePath,'test')
    $k=$h.CreateSubKey($arp)
    try{
        $k.SetValue('DisplayName',$name);$k.SetValue('Publisher',"Vendor$name")
        $k.SetValue('UninstallString','invalid');$k.SetValue('InstallLocation',$base)
    }finally{$k.Dispose()}
    $protocolCmd=$scheme+'\shell\open\command'
    $k=$h.CreateSubKey($scheme)
    try{$k.SetValue('URL Protocol','');$k.SetValue('',"URL:$name")}finally{$k.Dispose()}
    try{
        $k=$h.CreateSubKey($protocolCmd)
        try{$k.SetValue('','"'+$exePath+'" "%1"')}finally{$k.Dispose()}
        $sample=$catalog.GetMethod('Lookup',$flags).Invoke($null,@($sample))
        $traces.GetMethod('Capture',$flags).Invoke($null,@($sample))
        $h.DeleteSubKey($arp);[IO.File]::Delete($exePath)
        $found=$scan.Invoke($null,@($sample))
        $matches=$auto.Invoke($null,@($sample,$found))
        if($scheme -notin @($matches|ForEach-Object {$_.GetType().GetField('Path',$ins).GetValue($_)})){throw 'Owned URL handler missed'}
        $k=$h.OpenSubKey($protocolCmd,$true)
        try{$k.SetValue('','"'+$exePath+'.another.exe" "%1"')}finally{$k.Dispose()}
        $found=$scan.Invoke($null,@($sample))
        if($scheme -in @($found|ForEach-Object {$_.GetType().GetField('Path',$ins).GetValue($_)})){throw 'Changed handler selected'}
        'PASS automatic cleanup uses pre-uninstall evidence and leaves redirected URL handlers alone'
    }finally{
        foreach($key in $protocolCmd,($scheme+'\shell\open'),($scheme+'\shell'),$scheme){$h.DeleteSubKey($key,$false)}
    }
}finally{
    $root.SetValue($null,$saved)
    $startup.SetValue($null,$originalUser)
    if($mock){$mock.Dispose()}
    if($name -cmatch '^CnwDemo[a-f0-9]{32}$' -and [IO.Path]::GetFullPath($base) -ceq (Join-Path ([IO.Path]::GetTempPath()) $name)){
        if($fixture -ceq "SOFTWARE\$name"){$h.DeleteSubKeyTree($fixture,$false)}
        foreach($key in $arp,$ap,($open+'\Other'),$command,($open+'\shell\open'),($open+'\shell'),$open){$h.DeleteSubKey($key,$false)}
        if([IO.File]::Exists($exePath)){[IO.File]::Delete($exePath)}
        $records=Join-Path $base 'Install records'
        if([IO.Directory]::Exists($records)){
            foreach($file in [IO.Directory]::GetFiles($records)){if([IO.Path]::GetFileName($file) -cmatch '^[0-9A-F]{64}\.txt$'){[IO.File]::Delete($file)}}
            [IO.Directory]::Delete($records)
        }
        if($backupFolder -and [IO.Path]::GetFullPath($backupFolder).StartsWith($base+'\Registry backups\')){
            [IO.File]::Delete((Join-Path $backupFolder '01.reg'))
            [IO.File]::Delete((Join-Path $backupFolder '02.reg'))
            [IO.File]::Delete((Join-Path $backupFolder '03.reg'))
            [IO.Directory]::Delete($backupFolder)
            [IO.Directory]::Delete((Join-Path $base 'Registry backups'))
        }
        if([IO.Directory]::Exists($base)){[IO.Directory]::Delete($base)}
    }
}
