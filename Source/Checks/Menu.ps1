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
   $ctx.GetMethod('Set',$flags).Invoke($null,@($true,$false))
   if($ctx.GetMethod('Active',$flags).Invoke($null,@($true))){throw 'copy'}
   'Shift, position, previous and new commands ok'
}finally{
    $key.Dispose()
    if($prefix -match '^Software\\clicknwin\\Tests\\[a-f0-9]{32}$'){[Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($prefix,$false)}
}
