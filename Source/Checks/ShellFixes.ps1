param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$shell=$a.GetType('Clicknwin.ExplorerOptions')
$inspect=$a.GetType('Clicknwin.ArrowCheck').GetMethod('Inspect',$flags)
$set=$shell.GetMethod('SetOverlay',$flags)
$buttons=$a.GetType('Clicknwin.TaskbarChoices').GetMethod('Change',$flags)
$test='cnw-shell-test-'+[Guid]::NewGuid().ToString('N')
$file=Join-Path ([IO.Path]::GetTempPath()) ($test+'.ico')
$bad=$file+'.invalid.ico'
$branch='Software\'+$test
$user=[Microsoft.Win32.Registry]::CurrentUser
$key=$store=$null
try{
    $data=$shell.GetMethod('Transparent',$flags).Invoke($null,$null)
    [IO.File]::WriteAllBytes($file,$data)
    $inspect.Invoke($null,@([string]$file))
    $n=[BitConverter]::ToUInt16($data,4)
    $found=@()
    for($i=0;$i -lt $n;$i++){
        $entry=6+16*$i
        $size=[int]$data[$entry]
        if(!$size){$size=256}
        $offset=[BitConverter]::ToInt32($data,$entry+12)
        $start=$offset+40+$size*$size*4
        $found+=$size
        $pos=$offset+40+4*([int]($size/2)*($size+1))+3
        if($data[$pos] -ne 1 -or $data[$offset+43] -ne 1 -or $data[$start-1] -ne 1){throw "Missing alpha plane at $size px"}
        [Array]::Clear($data,$start,[int]([Math]::Ceiling($size/32)*4*$size))
    }
    foreach($base in 16,32,48){
        foreach($step in 4..20){
            if($found -notcontains ($step*$base/4)){throw "Missing size for $base px at $($step*25)%"}
        }
    }
    if($found -notcontains 256){throw 'Missing jumbo overlay'}
    [IO.File]::WriteAllBytes($bad,$data)
    try{$inspect.Invoke($null,@($bad));throw 'Accepted opaque overlay'}
    catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    "PASS overlay DIB, $n sizes on two backgrounds, 100-500% scale coverage, corrupted AND mask rejected"
    $key=$user.CreateSubKey($branch+'\Settings')
    $store=$user.CreateSubKey($branch+'\Backup')
    $old=$shell.GetProperty('PreviousFile',$flags).GetValue($null,$null)
    $v2=$shell.GetProperty('V2File',$flags).GetValue($null,$null)
    $v3=$shell.GetProperty('V3File',$flags).GetValue($null,$null)
    $icon=$shell.GetProperty('FileName',$flags).GetValue($null,$null)
    $other='%SystemRoot%\AnotherTool\Icon.ico,0'
    $key.SetValue('3','custom-folder')
    $key.SetValue('4','custom-open')
    foreach($mode in 'absent','other','legacy','v2','v2-empty','v3','v3-empty','standard'){
        $key.DeleteValue('29',$false)
        if($mode -notin 'absent','v2-empty','v3-empty'){$key.SetValue('29',$other,'ExpandString')}
        if($mode -eq 'legacy'){$shell.GetMethod('Change',$flags).Invoke($null,@($key,$store,$old,$true))}
        if($mode -in 'v2','v2-empty'){$shell.GetMethod('Change',$flags).Invoke($null,@($key,$store,$v2,$true))}
        if($mode -in 'v3','v3-empty'){$shell.GetMethod('Change',$flags).Invoke($null,@($key,$store,$v3,$true))}
        foreach($i in 1,2){$set.Invoke($null,@($key,$store,$true,$false))}
        if($key.GetValue('29') -ne ($icon+',0')){throw 'Wrong overlay'}
        $set.Invoke($null,@($key,$store,$false,($mode -eq 'standard')))
        if($mode -in 'other','legacy','v2','v3'){
            if($key.GetValue('29',$null,'DoNotExpandEnvironmentNames') -ne $other -or $key.GetValueKind('29') -ne 'ExpandString'){throw $mode}
        }elseif($null -ne $key.GetValue('29')){throw $mode}
        if($key.GetValue('3') -ne 'custom-folder' -or $key.GetValue('4') -ne 'custom-open' -or $store.ValueCount){throw 'Stray changes'}
    }
    $key.SetValue('29',1,'DWord')
    try{$set.Invoke($null,@($key,$store,$true,$false));throw 'Unexpected overlay type overwritten'}
    catch{if($_.Exception.GetBaseException() -isnot [IO.IOException] -or $key.GetValue('29') -ne 1){throw}}
    'PASS third-party REG_EXPAND_SZ, prior build, idempotent install, standard reset, folder icons preserved'
    $modern=[Activator]::CreateInstance($a.GetType('Clicknwin.WindowsProfile'),[Reflection.BindingFlags]'Instance,NonPublic,Public',$null,[object[]]@(26100,4484),$null)
    foreach($small in $true,$false){
        $name=if($small){'IconSizePreference'}else{'TaskbarGlomLevel'}
        $on=if($small){0}else{2}
        foreach($value in -1,0,1,2){
            if($value -eq $on){continue}
            if($value -eq -1){$key.DeleteValue($name,$false)}else{$key.SetValue($name,$value,'DWord')}
            foreach($i in 1,2){$buttons.Invoke($null,@($modern,$key,$store,$small,$true))}
            if($key.GetValue($name) -ne $on -or $store.GetValue($name) -ne $value){throw 'Preference backup'}
            $buttons.Invoke($null,@($modern,$key,$store,$small,$false))
            if($key.GetValue($name,-1) -ne $value -or $null -ne $store.GetValue($name)){throw 'Preference restore'}
        }
        $key.SetValue($name,'custom','String')
        try{$buttons.Invoke($null,@($modern,$key,$store,$small,$true));throw 'Invalid preference overwritten'}
        catch{if($_.Exception.GetBaseException() -isnot [IO.IOException] -or $key.GetValue($name) -ne 'custom'){throw}}
    }
    'PASS taskbar buttons, previous values and absence restored, unexpected types untouched'
}finally{
    if($key){$key.Dispose()}
    if($store){$store.Dispose()}
    $user.DeleteSubKeyTree($branch,$false)
    [IO.File]::Delete($file)
    [IO.File]::Delete($bad)
}
