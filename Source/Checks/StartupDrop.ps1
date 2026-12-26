# No startup changes for the signed-in user. Only test shortcuts referencing inert files.
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic'
$list=$a.GetType('Clicknwin.StartupList')
$rows=[Array]::CreateInstance($a.GetType('Clicknwin.StartupRow'),0)
$id=[guid]::NewGuid().ToString('N')
$root=Join-Path ([IO.Path]::GetTempPath()) ('clicknwin-drop-'+$id)
$folder=Join-Path $root 'Test Login'
[void][IO.Directory]::CreateDirectory($folder)
$prefix='Software\clicknwin\Tests\'+$id
$hive=[Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($prefix)
$original=@{}
function Plan([string[]]$paths,$current){
    $notes=[Collections.Generic.List[string]]::new()
    $plan=$list.GetMethod('PlanDrop',$st).Invoke($null,[object[]]@($paths,$current,$notes))
    return ,$plan
}
function Approve($request,$inventory){
    [void]$list.GetMethod('ConfirmStartup',$st).Invoke($null,[object[]]@($request,'StartupFolder',$inventory))
}
function FolderRows {
    $container=[Collections.Generic.List[object]].Assembly.GetType('System.Collections.Generic.List' + [char]96 + '1').MakeGenericType($a.GetType('Clicknwin.StartupRow'))
    $found=[Activator]::CreateInstance($container)
    [void]$list.GetMethod('Shortcuts',$st).Invoke($null,@($found,$folder.PSObject.BaseObject,$hive))
    return ,$found.ToArray()
}
function ReadField($entry,[string]$name){return $entry.GetType().GetField($name,$ins).GetValue($entry)}
try{
    foreach($name in 'Folder','User'){
        $field=$list.GetField($name,$st);$original[$name]=$field.GetValue($null)
        if($name -eq 'Folder'){$field.SetValue($null,$folder)}else{$field.SetValue($null,$hive)}
    }
    if($list.GetField('Folder',$st).GetValue($null) -ne $folder -or $list.GetField('User',$st).GetValue($null).Name -ne $hive.Name){throw 'Startup not isolated'}
    $file=Join-Path $root 'Проверка 文字.exe';$bad=Join-Path $root 'note.txt'
    [IO.File]::WriteAllText($file,'inert test file');[IO.File]::WriteAllText($bad,'text')
    $flags=$hive.CreateSubKey('Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder')
    $disabled=[byte[]]::new(12);$disabled[0]=3
    $flags.SetValue('Проверка 文字.lnk',$disabled,[Microsoft.Win32.RegistryValueKind]::Binary)
    $batch=Plan @($file,$file,$bad) $rows
    if($batch.Count -ne 1 -or (FolderRows).Length -ne 0){throw 'Preview changed startup or invalid file accepted'}
    Approve $batch[0] $rows
    $active=FolderRows
    if($active.Length -ne 1 -or !(ReadField $active[0] 'On') -or (ReadField $active[0] 'Path') -ne $file){throw 'Disabled flag was not rechecked'}
    if((Plan @($file) $active).Count -ne 0){throw 'Duplicate'}
    [void]$list.GetMethod('Change',$st).Invoke($null,@($active[0],$false))
    $off=FolderRows
    $again=Plan @($file) $off
    if(!$again.Count -or !(ReadField $again[0] 'Resume')){throw 'Disabled item not offered'}
    Approve $again[0] $off
    $after=FolderRows
    if($after.Length -ne 1 -or !(ReadField $after[0] 'On') -or (ReadField $active[0] 'Identity') -ne (ReadField $after[0] 'Identity')){throw 'Unnecessary duplicate or replacement'}
    $target=Join-Path $root 'Demo.exe';[IO.File]::WriteAllText($target,'fixture')
    $lnk=Join-Path $root 'Demo link.lnk'
    $shell=New-Object -ComObject WScript.Shell
    $link=$shell.CreateShortcut($lnk);$link.TargetPath=$target;$link.Arguments='--open "test 1"';$link.Save()
    $pending=Plan @($lnk) $after
    $link.Arguments='--changed';$link.Save()
    $blocked=$false
    try{Approve $pending[0] $after}catch{$blocked=$true}
    if(!$blocked -or (FolderRows).Length -ne 1){throw 'Link changed after review'}
    $new=Plan @($lnk) $after;Approve $new[0] $after
    $saved=FolderRows
    if($saved.Length -ne 2 -or ![IO.File]::Exists($lnk) -or @($saved|Where-Object {(ReadField $_ 'ShortcutArguments') -eq '--changed'}).Count -ne 1){throw 'Shortcut arguments or original lost'}
    'PASS startup drop: preview, EXE, LNK, duplicate, stale approval, resume, changed target, arguments, original retained'
}finally{
    foreach($name in $original.Keys){$list.GetField($name,$st).SetValue($null,$original[$name])}
    if($link){[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($link)}
    if($shell){[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)}
    if($flags){$flags.Dispose()}
    $hive.Dispose()
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($prefix,$false)
    foreach($dir in @($folder,$root)){
        if([IO.Path]::GetDirectoryName($root) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($root) -eq ('clicknwin-drop-'+$id)){
            foreach($item in [IO.Directory]::GetFiles($dir)){[IO.File]::Delete($item)}
            [IO.Directory]::Delete($dir)
        }
    }
}
