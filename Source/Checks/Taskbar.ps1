param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic'
$adapter=$asm.GetType('Clicknwin.TaskbarGlass')
$module=$adapter.GetMethod('VerifiedLibrary',$flags).Invoke($null,$null)
try{
    # Bind the DLL export locally without calling it or connecting to Explorer.
    [Runtime.InteropServices.Marshal]::Prelink($adapter.GetMethod('ConnectTaskbar',$flags))
    if([IO.File]::Exists((Join-Path ([IO.Path]::GetDirectoryName($module.Name)) 'TranslucentTB.exe'))){throw 'External taskbar EXE was bundled'}
    $contract=$adapter.GetNestedType('ITaskbarAppearanceService',[Reflection.BindingFlags]'NonPublic')
    if(!$contract.IsImport -or $contract.GUID -ne [guid]'5bcf9150-c28a-4ef2-913c-4c3ea2f5ead0'){throw 'Taskbar service interface'}
    'PASS signed renderer digest, native export binding and taskbar interface, no live shell connection'
}finally{$module.Dispose()}
$engine=$asm.GetType('Clicknwin.TaskbarWindows')
$apply=$engine.GetMethod('ApplyOpacity',$flags)
$reset=$engine.GetMethod('ResetOpacity',$flags)
$check=$engine.GetMethod('Ours',$flags)
$style=$engine.GetMethod('Style',$flags)
$w=[System.Windows.Forms.Form]::new()
$w.ShowInTaskbar=$false
try{
    $handle=$w.Handle
    $initial=$style.Invoke($null,@($handle,-20))
    foreach($i in 1..3){
        if(!$apply.Invoke($null,@($handle)) -or !$check.Invoke($null,@($handle))){throw 'Opacity did not apply'}
        if($apply.Invoke($null,@($handle))){throw 'Clobbered another layered window'}
        $reset.Invoke($null,@($handle))
        if($style.Invoke($null,@($handle,-20)) -ne $initial){throw 'Window attributes not restored'}
    }
    'PASS Windows opacity and restore on temporary native form, layered conflict protected'
}finally{$w.Dispose()}
$login=$asm.GetType('Clicknwin.LoginComponent')
$temp=[IO.Path]::Combine([IO.Path]::GetTempPath(),('cnw-check-'+[guid]::NewGuid().ToString('N')))
[void][IO.Directory]::CreateDirectory($temp)
$path=[IO.Path]::Combine($temp,'Panel.lnk')
try{
    $component=$login.GetConstructors($ins)[0].Invoke(@($path,'--clear-taskbar','Test'))
    $set=$login.GetMethod('SetLink',$ins)
    $set.Invoke($component,@($path,$true))
    if(!$login.GetMethod('Linked',$ins).Invoke($component,@($path,$true))){throw 'Bad taskbar link'}
    $set.Invoke($component,@($path,$false))
    if([IO.File]::Exists($path)){throw 'Login link left behind'}
    $link=$asm.GetType('Clicknwin.FindLink')
    $target=$link.GetProperty('Target',$flags).GetValue($null,$null)
    $sibling=Join-Path ([IO.Path]::GetDirectoryName($asm.Location)) 'cliknwin.Search.exe'
    $expected=$asm.Location
    if([IO.File]::Exists($sibling)){
        $other=[Reflection.AssemblyName]::GetAssemblyName($sibling)
        if($other.Name -eq 'cliknwin.Search' -and $other.Version -eq $asm.GetName().Version){$expected=$sibling}
    }
    if($target -ne $expected){throw 'Search launcher mismatch'}
    $search=$link.GetMethod('Create',$flags).Invoke($null,@($temp,$target,$temp))
    $search2=$link.GetMethod('Create',$flags).Invoke($null,@($temp,$target,$temp))
    $short=(New-Object -ComObject WScript.Shell).CreateShortcut($search)
    $known=$link.GetMethod('OurShortcut',$flags)
    if($short.Arguments -ne '--find' -or $short.TargetPath -ne $target -or $search -ne $search2 -or !$known.Invoke($null,@($search,'--find','ClicknWin.Search.Desktop'))){throw 'Search identity'}
    if($target -eq $sibling -and $short.IconLocation -ne ($target+',0')){throw 'The Search shortcut must use the launcher icon'}
    # Recreate an earlier owned link with an identical executable and icon.
    # It must migrate in place, even when only the shell identity changed.
    $rawLink=[Activator]::CreateInstance($asm.GetType('Clicknwin.StartupList+ShellLink'))
    $persist=[Runtime.InteropServices.ComTypes.IPersistFile]
    try{
        $persist.GetMethod('Load').Invoke($rawLink,@($search,2))
        $link.GetMethod('SetIdentity',$flags).Invoke($null,@($rawLink,'ClicknWin.Tools.FileSearch'))
        $persist.GetMethod('Save').Invoke($rawLink,@($search,$true))
    }finally{[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($rawLink)}
    if(!$known.Invoke($null,@($search,'--find','ClicknWin.Tools.FileSearch'))){throw 'No legacy fixture'}
    $current=$link.GetMethod('Create',$flags).Invoke($null,@($temp,$target,$temp))
    if($current -ne $search -or !$known.Invoke($null,@($search,'--find','ClicknWin.Search.Desktop')) -or
       $known.Invoke($null,@($search,'--find','ClicknWin.Tools.FileSearch'))){throw 'Search identity migration'}
    'PASS previous Search identity migrated in place'
    $prior=[IO.Path]::Combine($temp,'ClickNWin Search.lnk')
    [IO.File]::Move($search,$prior)
    if($link.GetMethod('Create',$flags).Invoke($null,@($temp,$target,$temp)) -ne $search -or
       [IO.File]::Exists($prior) -or !$known.Invoke($null,@($search,'--find','ClicknWin.Search.Desktop'))){throw 'Search shortcut rename'}
    foreach($name in 'cliknwin.Search.exe','ClickNWin.Search.exe','ClickNSearch.exe'){
        $launcher=[IO.Path]::Combine($temp,$name)
        $locked=[IO.File]::Open($launcher,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
        try{
            $asm.GetType('Clicknwin.AppRelease').GetMethod('CheckSearchClosed',$flags).Invoke($null,@($temp))
            throw "Update ignored locked launcher $name"
        }catch{
            if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}
        }finally{$locked.Dispose();[IO.File]::Delete($launcher)}
    }
    'PASS previous Search filename and locked current and previous launchers'
    [IO.File]::Delete($search)
    $foreign=(New-Object -ComObject WScript.Shell).CreateShortcut($search)
    $foreign.TargetPath=$asm.Location;$foreign.Arguments='--uninstall';$foreign.Save()
    $original=(Get-FileHash -LiteralPath $search).Hash
    $alternate=$link.GetMethod('Create',$flags).Invoke($null,@($temp,$asm.Location,$temp))
    if($alternate -eq $search -or $original -ne (Get-FileHash -LiteralPath $search).Hash){throw 'Unrelated shortcut overwritten'}
    [IO.File]::Delete($alternate);[IO.File]::Delete($search)
    [IO.File]::Delete((Join-Path $temp 'Icons\FileSearch-v3.ico'))
    'PASS Search shortcut identity, repeat creation, unrelated shortcut preserved'
    $file=$link.GetMethod('CreateTool',$flags).Invoke($null,@($temp,$asm.Location,$temp,$true))
    $oldTool=[IO.Path]::Combine($temp,'ClickNWin Uninstaller.lnk')
    [IO.File]::Move($file,$oldTool)
    $copy=$link.GetMethod('CreateTool',$flags).Invoke($null,@($temp,$asm.Location,$temp,$true))
    if([IO.File]::Exists($oldTool)){throw 'Duplicate Uninstaller shortcut after rename'}
    $shortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($file)
    if($file -ne $copy -or $shortcut.Arguments -ne '--uninstall' -or $shortcut.TargetPath -ne $asm.Location -or $shortcut.IconLocation -notmatch 'Uninstaller.ico'){throw 'Bad Uninstaller link'}
    if($file -eq (Join-Path $temp "cliknwin Uninstaller.lnk")){[IO.File]::Delete($file)}
    [IO.File]::Delete((Join-Path $temp 'Icons\Uninstaller.ico'))
    [IO.Directory]::Delete((Join-Path $temp 'Icons'))
    'PASS temporary taskbar startup link and dedicated Uninstaller shortcut, no duplicate'
}finally{
    if([IO.File]::Exists($path)){[IO.File]::Delete($path)}
    if([IO.Directory]::GetFileSystemEntries($temp).Count -eq 0){[IO.Directory]::Delete($temp)}
}
