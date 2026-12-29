# Run in a separate Windows PowerShell -STA process. The test only reads the
# program inventory. It never invokes an installer or applies a Windows change.
param([string]$Exe=(Join-Path $PSScriptRoot '..\..\cliknwin.exe'))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Xaml
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$static=[Reflection.BindingFlags]'Static,NonPublic'
$instance=[Reflection.BindingFlags]'Instance,NonPublic,DeclaredOnly'
$application=[Windows.Application]::new()
$application.ShutdownMode='OnExplicitShutdown'
$context=[Windows.Threading.DispatcherSynchronizationContext]::new($application.Dispatcher)
[Threading.SynchronizationContext]::SetSynchronizationContext($context)
$skin=$a.GetType('Clicknwin.Skin')
$skin.GetMethod('Apply',$static).Invoke($null,$null)
$theme=$a.GetManifestResourceStream('theme.xaml')
try{$application.Resources.MergedDictionaries.Add([Windows.Markup.XamlReader]::Load($theme))}finally{$theme.Dispose()}
$a.GetType('Clicknwin.Catalog').GetMethod('Init',$static).Invoke($null,$null)
$shell=$a.GetType('Clicknwin.Shell')
$window=$shell.GetConstructors($instance)[0].Invoke([object[]]@(,$null))
function Field([string]$key){$shell.GetField($key,$instance).GetValue($window)}
function Find-Control($root,$id){
    if($root -isnot [Windows.DependencyObject]){return}
    if([Windows.Automation.AutomationProperties]::GetAutomationId($root) -eq $id){return $root}
    foreach($child in [Windows.LogicalTreeHelper]::GetChildren($root)){
        $found=Find-Control $child $id
        if($found){return $found}
    }
}
function Wait-Layout{
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do{
        $frame=[Windows.Threading.DispatcherFrame]::new()
        [void]$window.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ContextIdle,[Action]{$frame.Continue=$false})
        [Windows.Threading.Dispatcher]::PushFrame($frame)
        $window.UpdateLayout()
        if($watch.Elapsed.TotalSeconds -gt 15){throw 'Program inventory did not finish'}
        if(!(Field 'readingPrograms') -and !(Field 'waitingForPrograms')){return}
        Start-Sleep -Milliseconds 10
    }while($true)
}
try{
    $window.ShowActivated=$false
    $window.ShowInTaskbar=$false
    $window.Opacity=0
    $window.Width=735
    $window.Height=520
    $window.Show()
    $search=Field 'search'
    $start=$a.GetType('Clicknwin.StartSearch')
    $hostPath=$start.GetMethod('SystemHost',$static)
    foreach($path in 'Microsoft.Windows.Search_cw5n1h2txyewy\SearchApp.exe','MicrosoftWindows.Client.CBS_cw5n1h2txyewy\SearchHost.exe','Microsoft.Windows.Cortana_cw5n1h2txyewy\SearchUI.exe'){
        if(!$hostPath.Invoke($null,@("$env:SystemRoot\SystemApps\$path")) -or $hostPath.Invoke($null,@("$env:TEMP\$path"))){throw 'Search process allowlist'}
    }
    $fieldCheck=$start.GetMethod('SearchField',$static)
    if(!$fieldCheck.Invoke($null,@('SearchTextBox','RichEditBox')) -or !$fieldCheck.Invoke($null,@('SearchTextBox','CortanaRichSearchBox')) -or
        $fieldCheck.Invoke($null,@('ExpandedFolderNameTextBox','TextBox')) -or $fieldCheck.Invoke($null,@('SearchTextBox','PasswordBox'))){throw 'Search field allowlist'}
    $search.Text='Пуск';Wait-Layout
    $startBox=Find-Control $window.Content 'start-search'
    if($startBox -isnot [Windows.Controls.CheckBox] -or !$startBox.HasContent -or
        ![Windows.Automation.AutomationProperties]::GetHelpText($startBox)){throw 'Missing Start opt-in checkbox or explanation'}
    if($startBox.IsChecked -ne $start.GetProperty('Enabled',$static).GetValue($null)){throw 'Start checkbox mismatch'}
    $store=$a.GetType('Clicknwin.Platform').GetField('UserStore',$static)
    $original=$store.GetValue($null)
    $fresh=[IO.Path]::Combine([IO.Path]::GetTempPath(),[Guid]::NewGuid().ToString('N'))
    try{
        $store.SetValue($null,$fresh)
        $freshBox=$shell.GetMethod('StartSearchOption',$instance).Invoke($window,$null)
        if($freshBox.IsChecked -ne $false -or [IO.Directory]::Exists($fresh)){throw 'Start redirect must be opt-in'}
    }finally{$store.SetValue($null,$original)}
    'PASS new profile leaves Windows Start search unchanged'
    'PASS Start search setting, Win10 and Win11 host paths, search field and negative checks'
    if((Find-Control $window.Content 'nav-find') -or (Field 'navButtons').ContainsKey('find')){throw 'Search must not be a sidebar page'}
    foreach($q in 'Search',"cliknwin Search","Click'n'Win Search",'ClickNWin Search','поиск файлов','file search','Dateisuche','buscar archivos','recherche de fichiers','文件搜索'){
        $search.Text=$q; Wait-Layout
        if(!(Find-Control $window.Content 'tray-find') -or (Find-Control $window.Content 'act-disk-space')){throw "Not routed to Search: $q"}
    }
    if(Field 'readingPrograms'){throw 'Known Search launcher depends on inventory'}
    $search.Text='FreeSpace';Wait-Layout
    if(Find-Control $window.Content 'tray-find'){throw 'FreeSpace showed separate Search'}
    $search.Clear();Wait-Layout
    'PASS Search stays in Programs, localized lookup, no sidebar and no FreeSpace alias'
    # Reload during the initial read, then change the query before it completes.
    $search.Text='п'
    $shell.GetMethod('Reload',$instance).Invoke($window,$null)
    $search.Text='Firefox'
    Wait-Layout
    $data=$shell.GetField('programSnapshot',$instance)
    $first=$data.GetValue($window)
    if(!$first){throw "No program inventory after reload. $(Field 'programReadError')"}
    if(!(Find-Control $window.Content 'program-info-firefox')){throw "Missing Firefox after reload with $($first.Length) programs"}
    foreach($q in 'п','пр','про','f','fi','firefox'){$search.Text=$q}
    Wait-Layout
    if(![object]::ReferenceEquals($first,$data.GetValue($window))){throw 'Typing repeated discovery'}
    if((Find-Control $window.Content 'selection-all') -or (Find-Control $window.Content 'program-info-beam')){throw 'Stale query results'}
    $search.Text='п'
    $search.Clear()
    Wait-Layout
    if(!(Find-Control $window.Content 'home-basic') -or (Find-Control $window.Content 'selection-all')){throw 'Results survived clear'}
    $shell.GetMethod('Reload',$instance).Invoke($window,$null)
    $search.Text='лампа'
    Wait-Layout
    if([object]::ReferenceEquals($first,$data.GetValue($window)) -or !(Find-Control $window.Content 'program-info-beam')){throw 'Refresh ignored'}
    foreach($q in 'OCR','скриншот','кликнтрайслейт','текст  с картинки','снимок экрана','распознование текста','распознавание текста','image to text','extract text','文字识别','截图','щск'){
        $search.Text=$q
        Wait-Layout
        if(!(Find-Control $window.Content 'program-info-translate') -or (Find-Control $window.Content 'act-clipboard-text')){throw "Not routed to Click n Translate: $q"}
        if($search.Text -cne $q){throw 'Input was replaced'}
        $matchesForQuery=(Field 'commands')
        $hits=$matchesForQuery.GetType().GetMethod('Find',$instance).Invoke($matchesForQuery,@($q))
        if($hits.GetType().GetProperty('Count',$instance).GetValue($hits,$null) -ne 1){throw "Unrelated OCR results: $q"}
    }
    foreach($q in 'папки синие','синие папки','icons folder','иконки папок','gфgrb' ){
        $search.Text=$q
        Wait-Layout
        $expect=$q -ne 'gфgrb'
        if([bool](Find-Control $window.Content 'act-blue') -ne $expect){throw "Wrong folder result: $q"}
    }
    $search.Text='ашкуащч'
    Wait-Layout
    if(!(Find-Control $window.Content 'program-info-firefox')){throw 'Wrong layout missed Firefox'}
    $search.Text='расширения файлов'
    Wait-Layout
    $toggle=Find-Control $window.Content 'act-extensions'
    $apply=Find-Control $window.Content 'selection-apply'
    if(!$toggle -or !$apply -or $apply.IsVisible -or (Find-Control $window.Content 'selection-all')){throw 'Redundant setting controls'}
    $toggle.IsChecked=!$toggle.IsChecked
    Wait-Layout
    if(!$apply.IsVisible -or !$apply.IsEnabled){throw 'Apply hidden after change'}
    $toggle.IsChecked=!$toggle.IsChecked
    Wait-Layout
    if($apply.IsVisible){throw 'Apply remains after reset'}
    $search.Text='переТаЩить ярлык'
    Wait-Layout
    if(!(Find-Control $window.Content 'act-startup-list')){throw 'Startup drag search'}
    $search.Text='форматирования без'
    Wait-Layout
    if(!(Find-Control $window.Content 'act-clipboard-text') -or (Find-Control $window.Content 'program-info-translate')){throw 'Plain text result'}
    'PASS OCR uses Click n Translate, plain text is separate, reordered words, layout correction, login aliases'
    # Stub availability only. The same test also works on a fully configured PC.
    $type=$a.GetType('Clicknwin.TrayInfo')
    $mock=[Array]::CreateInstance($type,$first.Length)
    for($i=0;$i -lt $first.Length;$i++){
        $row=[Activator]::CreateInstance($type,$true)
        $field=$type.GetField('App',$instance)
        $field.SetValue($row,$field.GetValue($first[$i]))
        $mock.SetValue($row,$i)
    }
    $data.SetValue($window,$mock)
    (Field 'programAge').Restart()
    $search.Text='OCR'
    Wait-Layout
    if(!(Find-Control $window.Content 'program-install-translate') -or (Find-Control $window.Content 'tray-translate')){throw 'Install not offered'}
    if((Find-Control $window.Content 'programs-all') -or (Find-Control $window.Content 'programs-install').IsVisible){throw 'Redundant bulk controls'}
    $pick=Find-Control $window.Content 'program-pick-translate'
    $pick.IsChecked=$true
    Wait-Layout
    if(!(Find-Control $window.Content 'programs-install').IsVisible){throw 'Hidden selection review'}
    $pick.IsChecked=$false
    $appId=$a.GetType('Clicknwin.TrayApp').GetField('Id',$instance)
    $translator=$mock |Where-Object {$appId.GetValue($field.GetValue($_)) -eq 'translate'}
    $type.GetField('Path',$instance).SetValue($translator,'mock.exe')
    $search.Text='текст с картинки'
    Wait-Layout
    if(!(Find-Control $window.Content 'tray-translate') -or (Find-Control $window.Content 'program-install-translate')){throw 'Open not offered'}
    'PASS missing or installed translator offers Install or Open'
    $search.Text='Cent Portable'
    Wait-Layout
    $pick=Find-Control $window.Content 'program-pick-cent'
    if(!$pick){throw 'Cent checkbox missing'}
    $pick.IsChecked=$true
    $search.Text='Firefox'
    Wait-Layout
    $note=Find-Control $window.Content 'programs-outside-search'
    if(!$note.IsVisible -or $note.ActualWidth -le 100 -or $note.Text -notlike '*Cent Portable*'){throw 'Hidden selection lost in compact view'}
    (Find-Control $window.Content 'program-pick-firefox').IsChecked=$true
    if((Find-Control $window.Content 'programs-install').Content -notlike '*2*'){throw 'Incorrect combined count'}
    $search.Text='браузер'
    Wait-Layout
    if((Find-Control $window.Content 'programs-outside-search').IsVisible){throw 'Obsolete warning'}
    if(!(Find-Control $window.Content 'program-pick-cent').IsChecked){throw 'Checkbox was reset'}
    'PASS search inventory, concurrent refresh, fast input, clear, cross-filter picks and compact labels'
}finally{
    $window.Close()
    $application.Shutdown()
}
