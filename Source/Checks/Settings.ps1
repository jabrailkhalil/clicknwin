param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore
$a=[Reflection.Assembly]::LoadFrom($Exe)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$type=$a.GetType('Clicknwin.WinCleanSettings')
$prefix='Software\clicknwin\Tests\'+[Guid]::NewGuid().ToString('N')
$key=[Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($prefix)
try{
    foreach($field in 'User','Machine'){$type.GetField($field,$flags).SetValue($null,$key)}
    $read=$type.GetMethod('Read',$flags);$write=$type.GetMethod('Write',$flags)
    function SetTest([string]$path,[string]$name,$value){$k=$key.CreateSubKey($path);try{$k.SetValue($name,$value)}finally{$k.Dispose()}}
    function GetTest([string]$path,[string]$name){$k=$key.OpenSubKey($path);try{if($k){$k.GetValue($name)}}finally{if($k){$k.Dispose()}}}
    $format='yyyy/MM/dd'
    $start='Software\Microsoft\Windows\CurrentVersion\Start'
    $places=[Guid]::NewGuid().ToByteArray()
    SetTest 'Control Panel\International' 'sShortDate' $format
    SetTest 'Software\Microsoft\Windows\CurrentVersion\Search' 'SearchboxTaskbarMode' 2
    SetTest 'Control Panel\Accessibility\StickyKeys' 'Flags' '294'
    SetTest $start 'VisiblePlaces' $places
    $list=@($type.GetField('Tweaks',$flags).GetValue($null).Keys)+@('settings-icon','sticky-hotkey')
    foreach($name in $list){
        if($read.Invoke($null,@($name))){throw ($name+' unexpectedly enabled')}
        foreach($on in $true,$true,$false,$false){
            $write.Invoke($null,@($name,$on))
            if($read.Invoke($null,@($name)) -ne $on){throw ('failed '+$name)}
        }
        "$name ok"
    }
    if((GetTest 'Control Panel\International' 'sShortDate') -ne $format){throw 'date'}
    if((GetTest 'Software\Microsoft\Windows\CurrentVersion\Search' 'SearchboxTaskbarMode') -ne 2){throw 'search'}
    if((GetTest 'Control Panel\Accessibility\StickyKeys' 'Flags') -ne '294'){throw 'hotkey'}
    if([Convert]::ToBase64String((GetTest $start 'VisiblePlaces')) -ne [Convert]::ToBase64String($places)){throw 'places'}
    $class='Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32'
    SetTest $class '' 'DO-NOT-CHANGE'
    try{$write.Invoke($null,@('classic-menu',$true));throw 'Unexpected write'}catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    if((GetTest $class '') -ne 'DO-NOT-CHANGE'){throw 'Overwrote other app'}
    "PASS, $($list.Count) reversible settings"
}finally{
    $key.Dispose()
    if($prefix -match '^Software\\clicknwin\\Tests\\[a-f0-9]{32}$'){[Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($prefix,$false)}
}
