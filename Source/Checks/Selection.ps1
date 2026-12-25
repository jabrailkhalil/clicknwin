param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,UIAutomationProvider,UIAutomationTypes
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$shell=$assembly.GetType('Clicknwin.Shell')
$catalog=$assembly.GetType('Clicknwin.Catalog')
$catalog.GetMethod('Init',$flags).Invoke($null,$null)
$items=$catalog.GetField('All',$flags).GetValue($null)
$stage=$shell.GetMethod('StagedSetting',$flags)
$bulk=$shell.GetMethod('BulkSafe',$flags)
foreach($id in 'extensions','taskbar-small','context-folder','hide-tips','auto-end','hide-arrows','icons-only','desktop-watch','vc-legacy','vs-install','net481'){
    $row=@($items|Where-Object {$_.Id -eq $id})
    if($row.Count -ne 1){throw "Missing feature $id"}
    $expected=$id -in 'extensions','taskbar-small','context-folder','hide-tips','auto-end'
    if($stage.Invoke($null,@($row[0].PSObject.BaseObject)) -ne $expected){throw "Wrong check box mode for $id"}
    if($id -in 'auto-end','vc-legacy','vs-install','extensions','net481'){
        $ok=$bulk.Invoke($null,@($row[0].PSObject.BaseObject,($row[0].Section -eq 'apps')))
        if($ok -ne ($id -in 'extensions','net481')){throw "Wrong bulk behavior for $id"}
    }
}
# Detached controls only. Never invoke Apply or a feature's Windows setter.
$rows=[Windows.Controls.CheckBox[]]@([Windows.Controls.CheckBox]::new(),[Windows.Controls.CheckBox]::new(),[Windows.Controls.CheckBox]::new())
$rows[0].IsChecked=$true
$rows[2].IsEnabled=$false
$tracker=@{Count=0}
$callback=[Action[bool]]{
    param([bool]$value)
    $tracker.Count++
    foreach($row in $rows){if($row.IsEnabled){$row.IsChecked=$value}}
}
$type=$assembly.GetType('Clicknwin.Shell+SelectionBox')
$master=$type.GetConstructors([Reflection.BindingFlags]'NonPublic,Instance')[0].Invoke(@($callback))
$sync=$shell.GetMethod('SetMaster',$flags)
$sync.Invoke($null,@($master,$rows))
if($null -ne $master.IsChecked -or $tracker.Count){throw 'Mixed state must not change rows'}
$peer=[Windows.Automation.Peers.CheckBoxAutomationPeer]::new($master)
$toggle=[Windows.Automation.Provider.IToggleProvider]$peer.GetPattern([Windows.Automation.Peers.PatternInterface]::Toggle)
$toggle.Toggle()
$sync.Invoke($null,@($master,$rows))
if($tracker.Count -ne 1 -or !$rows[1].IsChecked -or $rows[2].IsChecked -or !$master.IsChecked){throw 'UI Automation bulk select'}
$type.GetMethod('OnClick',[Reflection.BindingFlags]'NonPublic,Instance').Invoke($master,$null)
$sync.Invoke($null,@($master,$rows))
if($tracker.Count -ne 2 -or $rows[0].IsChecked -or $rows[1].IsChecked -or $master.IsChecked){throw 'Click bulk clear'}
foreach($row in $rows){$row.IsEnabled=$false}
$sync.Invoke($null,@($master,$rows))
if($master.IsEnabled -or $tracker.Count -ne 2){throw 'Unavailable master must stay disabled'}
'PASS selection: search, explicit-only choices, mixed state, UI Automation toggle, click, unavailable rows'
