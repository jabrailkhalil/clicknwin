# ClickNWin • Мелкие значки на панели задач. Запустите один раз. Для возврата прежнего вида добавьте -Undo.
[CmdletBinding(SupportsShouldProcess=$true)]
param([switch]$Undo)
$ErrorActionPreference='Stop'
$version=Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$build=[int]$version.CurrentBuildNumber
if($build -lt 26100 -or ($build -eq 26100 -and $version.UBR -lt 4484)){
    throw 'Требуется Windows 11 со сборкой 26100.4484 или новее.'
}
$path='Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
$backup='Software\clicknwin\TaskbarOptions'
$name='IconSizePreference'
$on=0
$user=[Microsoft.Win32.Registry]::CurrentUser
function Read-ButtonPreference([string]$subkey) {
    $k=$user.OpenSubKey($subkey)
    if($null -eq $k){return}
    try {
        $v=$k.GetValue($name,$null,'DoNotExpandEnvironmentNames')
        if($null -ne $v){
            if($v -isnot [int] -or $v -lt -1 -or $v -gt 2){throw "Нестандартное значение $name. Изменение отменено."}
            return $v
        }
    } finally {$k.Dispose()}
}
$current=Read-ButtonPreference $path
if($current -eq -1){throw "Нестандартное значение $name. Изменение отменено."}
$wanted=$on
if($Undo){
    $wanted=Read-ButtonPreference $backup
    if($null -eq $wanted){return 'Нет сохранённых изменений.'}
    if($current -ne $on -or $wanted -eq $on){throw 'Параметр изменился. Настройки Windows сохранены без изменений.'}
} elseif($current -eq $on){return 'Уже включено.'}
$action=if($Undo){'Вернуть прежний вид'}else{'Включить'}
if(!$PSCmdlet.ShouldProcess('Мелкие значки на панели задач',$action)){return}
$key=$user.CreateSubKey($path)
try {
    $store=$user.CreateSubKey($backup)
    try {
        if((Read-ButtonPreference $path) -ne $current){throw 'Настройка изменилась во время применения.'}
        if(!$Undo){
            if($null -eq $current){$current=-1}
            $store.SetValue($name,$current,'DWord')
        }
        if($wanted -eq -1){$key.DeleteValue($name,$false);$wanted=$null}
        else {$key.SetValue($name,$wanted,'DWord')}
        if((Read-ButtonPreference $path) -ne $wanted){throw 'Windows не подтвердила настройку.'}
        if($Undo){$store.DeleteValue($name,$false)}
    } finally {$store.Dispose()}
} finally {$key.Dispose()}
'Сохранено. Если вид панели пока не изменился, выйдите из учётной записи Windows и войдите снова.'
