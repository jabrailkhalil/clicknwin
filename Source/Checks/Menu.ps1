param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore
$a=[Reflection.Assembly]::LoadFrom($Exe)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$type=$a.GetType('Clicknwin.ShellCommands')
$prefix='Software\clicknwin\Tests\'+[Guid]::NewGuid().ToString('N')
$key=[Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($prefix)
try{
   $type.GetField('User',$flags).SetValue($null,$key)
   $read=$type.GetMethod('Active',$flags);$write=$type.GetMethod('Set',$flags)
   foreach($verb in $type.GetField('Titles',$flags).GetValue($null).Keys){
      foreach($enabled in $true,$true,$false,$false){
         $write.Invoke($null,@($verb,$enabled))
         if($read.Invoke($null,@($verb)) -ne $enabled){throw $verb}
      }
      "$verb passed"
   }
   $ctx=$a.GetType('Clicknwin.ContextMenu')
   $setting=$type.GetMethod('SetOption',$flags)
   $ctx.GetMethod('Set',$flags).Invoke($null,@($true,$true))
   $write.Invoke($null,@('ico',$true))
   foreach($enabled in $true,$false){
      foreach($style in 'ShiftOnly','AtTop'){$setting.Invoke($null,@($style,$enabled))}
      $write.Invoke($null,@('cmd',$true))
      foreach($id in 'AllFilesystemObjects\shell\clicknwin.copy','Directory\Background\shell\clicknwin.cmd','SystemFileAssociations\.png\shell\clicknwin.ico'){
        $sub=$key.OpenSubKey('Software\Classes\'+$id)
        try{if(($null -ne $sub.GetValue('Extended')) -ne $enabled -or ($sub.GetValue('Position') -eq 'Top') -ne $enabled){throw $id}}finally{$sub.Dispose()}
      }
   }
   # Exercise exact previous command matching in the isolated registry tree.
   $platform=$a.GetType('Clicknwin.Platform')
   $dir=$platform.GetField('AppDir',$flags);$exePath=$platform.GetField('Exe',$flags)
   $originalDir=$dir.GetValue($null);$originalExe=$exePath.GetValue($null)
   $testDir=[IO.Path]::Combine([IO.Path]::GetTempPath(),[Guid]::NewGuid().ToString('N'))
   $copy=$key.OpenSubKey('Software\Classes\AllFilesystemObjects\shell\clicknwin.copy',$true)
   $cmd=$copy.OpenSubKey('command',$true)
   try{
       $dir.SetValue($null,$testDir);$exePath.SetValue($null,[IO.Path]::Combine($testDir,'cliknwin.exe'))
       $old='"'+[IO.Path]::Combine($testDir,'ClickNWin.exe')+'"'
       $cmd.SetValue('',$old+' --copy-path "%1"');$copy.SetValue('Icon',$old+',0')
       $upgrade=$type.GetMethod('UpgradePaths',$flags)
       $upgrade.Invoke($null,$null)
       if(!$ctx.GetMethod('Active',$flags).Invoke($null,@($true)) -or
           $copy.GetValue('Icon') -ine ('"'+$exePath.GetValue($null)+'",0')){throw 'Explorer migration'}
       $other=$old+' --copy-path "%1" --extra'
       $cmd.SetValue('',$other);$copy.SetValue('Icon','custom.ico,0')
       $upgrade.Invoke($null,$null)
       if($cmd.GetValue('') -cne $other -or $copy.GetValue('Icon') -cne 'custom.ico,0'){throw 'Custom command overwritten'}
   }finally{
       $copy.Dispose();$cmd.Dispose()
       $dir.SetValue($null,$originalDir);$exePath.SetValue($null,$originalExe)
   }
   $ctx.GetMethod('Set',$flags).Invoke($null,@($true,$true))
   $ctx.GetMethod('Set',$flags).Invoke($null,@($true,$false))
   if($ctx.GetMethod('Active',$flags).Invoke($null,@($true))){throw 'copy'}
   'Shift, position, previous and new commands ok'
}finally{
    $key.Dispose()
    if($prefix -match '^Software\\clicknwin\\Tests\\[a-f0-9]{32}$'){[Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($prefix,$false)}
}
