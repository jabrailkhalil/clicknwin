param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$instance=[Reflection.BindingFlags]'Instance,NonPublic'
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$catalog=$a.GetType('Clicknwin.Catalog')
$catalog.GetMethod('Init',$flags).Invoke($null,$null)
$items=$catalog.GetField('All',$flags).GetValue($null)
$rows=@{}
foreach($item in $items){
    if($item.Id -notin 'device-issues','reliability','update-history'){continue}
    if($item.Section -ne 'tools' -or $item.Admin -or $item.Group -ne 'Диагностика'){throw "Unexpected diagnostics route $($item.Id)"}
    $rows[$item.Id]=$item
}
if($rows.Count -ne 3){throw 'Missing Windows diagnostics'}
$rel=$rows['reliability']
if($rel.Target -ne (Join-Path ([Environment]::SystemDirectory) 'perfmon.exe') -or $rel.Args -ne '/rel'){throw 'Reliability Monitor command'}
if($rows['update-history'].Target -ne 'ms-settings:windowsupdate-history' -or $rows['update-history'].Args){throw 'Update history URI'}
if($rows['device-issues'].IsLink -or !$rows['device-issues'].Report -or !$a.GetType('Clicknwin.Worker').GetMethod('IsCommand',$flags).Invoke($null,@('device-issues'))){throw 'Device report route'}

$t=$a.GetType('Clicknwin.DeviceIssues')
$add=$t.GetMethod('Add',$instance)
$summary=$t.GetMethod('Summary',$instance)
$d=[Activator]::CreateInstance($t,$true)
try{$summary.Invoke($d,$null);throw 'Empty WMI result reported as healthy'}
catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
$add.Invoke($d,@('online',$true,[uint32]0))
if($summary.Invoke($d,$null) -notmatch 'С ошибками — 0'){throw 'Healthy device reported as an error'}
$add.Invoke($d,@('skip-disabled',$true,[uint32]22))
$add.Invoke($d,@('skip-missing',$false,[uint32]31))
$add.Invoke($d,@('skip-phantom',$true,[uint32]45))
$add.Invoke($d,@('skip-ambiguous',$true,[uint32]24))
$add.Invoke($d,@('skip-null-code',$true,$null))
$add.Invoke($d,@('skip-null-present',$null,[uint32]28))
$add.Invoke($d,@('USB-контроллер',$true,[uint32]31))
$add.Invoke($d,@(('Карта'+[char]10+'захвата'),$true,[uint32]28))
$add.Invoke($d,@($null,$true,[uint32]99))
$text=$summary.Invoke($d,$null)
foreach($s in 'Проверено устройств — 4. С ошибками — 3','USB-контроллер','Код 31','Карта захвата','Код 28','Без названия','Код 99','Отключены в Windows — 1','Нет подключения — 2','Не удалось подтвердить состояние — 3'){
    if(!$text.Contains($s)){throw "Missing report entry $s"}
}
if($text.Contains('skip-') -or $text.Contains('online')){throw 'Non-fault device listed'}
$unknown=[Activator]::CreateInstance($t,$true)
$add.Invoke($unknown,@('unavailable',$null,$null))
if($summary.Invoke($unknown,$null) -notmatch 'Нет подключённых устройств с подтверждённым состоянием'){throw 'Missing status reported as healthy'}
'PASS 3 native diagnostics routes, status codes, missing and disabled devices, unknown and empty results'
