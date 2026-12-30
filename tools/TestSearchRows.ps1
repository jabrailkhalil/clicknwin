# Windows PowerShell 5.1 -STA. Render sample results without indexing real files.
# Pass the trusted cliknwin.Search.exe and an empty output folder.
param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [Parameter(Mandatory=$true)][string]$Output,
    [switch]$Dark
)
$ErrorActionPreference='Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop' -or [Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') {
    throw 'Use an isolated Windows PowerShell 5.1 process with -STA'
}
$binary=(Resolve-Path -LiteralPath $Exe).Path
$outPath=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if($binary.StartsWith('\\') -or $outPath.StartsWith('\\')) { throw 'Use local paths' }
[void][IO.Directory]::CreateDirectory($outPath)
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Xaml
$a=[Reflection.Assembly]::LoadFrom($binary)
$static=[Reflection.BindingFlags]'Static,NonPublic,Public'
$instance=[Reflection.BindingFlags]'Instance,NonPublic,Public,DeclaredOnly'
$app=[Windows.Application]::new()
$app.ShutdownMode='OnExplicitShutdown'
$a.GetType('Clicknwin.L').GetMethod('Initialize',$static).Invoke($null,$null)
$skin=$a.GetType('Clicknwin.Skin')
$skin.GetMethod('Apply',$static).Invoke($null,$null)
$darkMode=$Dark.IsPresent
$skin.GetField("Dark",$static).SetValue($null,$darkMode); $skin.GetMethod("Paint",$static).Invoke($null,$null); $theme=$a.GetManifestResourceStream('theme.xaml')
try{$app.Resources.MergedDictionaries.Add([Windows.Markup.XamlReader]::Load($theme))}finally{$theme.Dispose()}
$t=$a.GetType('Clicknwin.FindView')
$ht=$a.GetType('Clicknwin.FindIndex+Hit')
$view=$t.GetConstructors($instance)[0].Invoke([object[]]@(,$null))
function Get-Field([string]$key){$t.GetField($key,$instance).GetValue($view)}
function Set-Field([string]$key,$value){$t.GetField($key,$instance).SetValue($view,$value)}
function Update-Layout([int]$width,[int]$height) {
    $view.Width=$width
    $view.Height=$height
    $view.Measure([Windows.Size]::new($width,$height))
    $view.Arrange([Windows.Rect]::new(0,0,$width,$height))
    $view.UpdateLayout()
    $frame=[Windows.Threading.DispatcherFrame]::new()
    [void]$view.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ContextIdle,[Action]{$frame.Continue=$false})
    [Windows.Threading.Dispatcher]::PushFrame($frame)
    $view.UpdateLayout()
}
function Save-View([int]$width,[bool]$dark,[bool]$compact){
    $skin.GetField('Dark',$static).SetValue($null,$dark)
    $skin.GetMethod('Paint',$static).Invoke($null,$null)
    Set-Field compact $compact
    $t.GetMethod('SetMode',$instance).Invoke($view,$null)
    Update-Layout $width 510
    $height=90+[int]$t.GetProperty("PanelHeight",$instance).GetValue($view,$null)
    Update-Layout $width $height
    $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new($width,$height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($view)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $file=[IO.File]::Open((Join-Path $outPath "check-$width-$dark-$compact.png"),[IO.FileMode]::CreateNew)
    try{$encoder.Save($file)}finally{$file.Dispose()}
}
try{
    $query=Get-Field query
    $query.Text='Design'
    (Get-Field empty).Visibility='Collapsed'
    (Get-Field welcome).Visibility='Collapsed'
    (Get-Field notice).Text='Найдено 6'
    (Get-Field info).Text='В индексе · 103 291   ·   Автообновление'
    $list=Get-Field results
    $data=[Array]::CreateInstance($ht,6)
    $names=@('Design Workshop','Design','Design System.pdf','Design — описание проекта.docx','Design — цветовая палитра.png','Design 2026.zip')
    $folders=@('Apps','Документы\Проекты','Документы\Проекты\Design','Документы\Проекты\Design','Изображения\Макеты','Загрузки')
    for($i=0;$i -lt $data.Length;$i++){
        $row=[Activator]::CreateInstance($ht,$true)
        $vals=@{Name=$names[$i];Root='C:\';Path="C:\Example\$($folders[$i])\$($names[$i])";App=($i -eq 0);Folder=($i -eq 1);Tried=$true;Size=[long]@(0,0,2893481,38122,573202,19370923)[$i]}
        foreach($k in $vals.Keys){$ht.GetField($k,$instance).SetValue($row,$vals[$k])}
        $data[$i]=$row
    }
    $list.ItemsSource=$data
    $list.SelectedIndex=2
    $t.GetMethod('Expand',$instance).Invoke($view,@([double]386))
    Save-View 738 $darkMode $false
    Save-View 375 $darkMode $false
    Save-View 280 $darkMode $false
    Save-View 738 $darkMode $true
    function Test-RowActions($element) {
        if($element -is [Windows.Controls.Button]){
            $id=[Windows.Automation.AutomationProperties]::GetAutomationId($element)
            if($id -in @("find-row-copy","find-row-open")){
                $item=[Windows.Controls.ItemsControl]::ContainerFromElement($list,$element)
                if($item.IsSelected -ne ($element.Opacity -gt 0)){throw "Row actions mismatch: $id"}
                $script:count++
            }
        }
        for($i=0;$i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($element);$i++){
            Test-RowActions ([Windows.Media.VisualTreeHelper]::GetChild($element,$i))
        }
    }
    foreach($chosen in @(0,5,3)){
        $list.SelectedIndex=$chosen
        Update-Layout 738 526
        $script:count=0
        Test-RowActions $list
        if($script:count -ne 12){throw "Expected 12 buttons, got $script:count"}
        Write-Output "PASS row $chosen selected, only its buttons visible"
    }
}finally{
    $t.GetMethod('Stop',$instance).Invoke($view,$null)
    $app.Shutdown()
}
