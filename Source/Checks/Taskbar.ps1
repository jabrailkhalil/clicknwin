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
    $file=$link.GetMethod('CreateTool',$flags).Invoke($null,@($temp,$asm.Location,$temp,$true))
    $copy=$link.GetMethod('CreateTool',$flags).Invoke($null,@($temp,$asm.Location,$temp,$true))
    $shortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($file)
    if($file -ne $copy -or $shortcut.Arguments -ne '--uninstall' -or $shortcut.TargetPath -ne $asm.Location -or $shortcut.IconLocation -notmatch 'Uninstaller.ico'){throw 'Bad Uninstaller link'}
    if($file -eq (Join-Path $temp "Click’n’Win Uninstaller.lnk")){[IO.File]::Delete($file)}
    [IO.File]::Delete((Join-Path $temp 'Icons\Uninstaller.ico'))
    [IO.Directory]::Delete((Join-Path $temp 'Icons'))
    'PASS temporary taskbar startup link and dedicated Uninstaller shortcut, no duplicate'
}finally{
    if([IO.File]::Exists($path)){[IO.File]::Delete($path)}
    if([IO.Directory]::GetFileSystemEntries($temp).Count -eq 0){[IO.Directory]::Delete($temp)}
}