# Windows PowerShell 5.1 -NoProfile -STA -WindowStyle Hidden -File Window.ps1
# Load the actual Shell and its resources, without running Program.Main,
# RunMain, startup integrations, tray services or the update checker.
param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [Parameter(Mandatory=$true)][string]$Output,
    [switch]$RequireChrome,
    [switch]$TestWindowState
)

$ErrorActionPreference='Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop' -or [Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') {
    throw 'Use a separate Windows PowerShell 5.1 process with -STA'
}
if ($TestWindowState -and ($env:GITHUB_ACTIONS -cne 'true' -or
    $env:RUNNER_ENVIRONMENT -cne 'github-hosted' -or $env:RUNNER_OS -cne 'Windows')) {
    Write-Warning 'Skipping window state changes outside GitHub-hosted Windows runners'
    $TestWindowState=$false
}
if ($TestWindowState) {
    $RequireChrome=$true
    Add-Type -AssemblyName UIAutomationProvider
}
if ($RequireChrome) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class WindowProbe {
    [StructLayout(LayoutKind.Sequential)] struct PointPx { public int X, Y; }
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd, ref PointPx point);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);
    static IntPtr Pack(int x, int y) {
        if (x != (short)x || y != (short)y) throw new ArgumentOutOfRangeException("coordinates");
        return new IntPtr((x & 65535) | (y << 16));
    }
    public static int Hit(IntPtr hwnd, int x, int y) {
        return SendMessage(hwnd, 0x84, IntPtr.Zero, Pack(x, y)).ToInt32();
    }
    public static void PressMaximize(IntPtr hwnd, int x, int y, int releaseX, int releaseY) {
        if (Hit(hwnd, x, y) != 9) throw new InvalidOperationException("Expected HTMAXBUTTON");
        var up = new PointPx { X = releaseX, Y = releaseY };
        if (!ScreenToClient(hwnd, ref up)) throw new InvalidOperationException("ScreenToClient failed");
        // Pack both points before the press. The captured mouse-up uses the
        // client origin, whereas the non-client mouse-down uses screen pixels.
        IntPtr release = Pack(up.X, up.Y);
        SendMessage(hwnd, 0xA1, new IntPtr(9), Pack(x, y)); // WM_NCLBUTTONDOWN
        SendMessage(hwnd, 0x202, IntPtr.Zero, release);     // WM_LBUTTONUP
    }
}
'@
}

Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Xaml,System.Windows.Forms
if ($null -ne [Windows.Application]::Current) { throw 'Expected an isolated WPF process' }
$binary=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Exe)
$folder=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if ($folder.StartsWith('\\') -or $binary.StartsWith('\\')) { throw 'Use local paths' }
if (![IO.File]::Exists($binary)) { throw "Missing application $binary" }
if ($folder -ne [IO.Path]::GetPathRoot($folder)) { $folder=$folder.TrimEnd('\','/') }
[void][IO.Directory]::CreateDirectory($folder)
if ([IO.File]::GetAttributes($folder) -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked output folder' }
$assembly=[Reflection.Assembly]::LoadFrom($binary)
$static=[Reflection.BindingFlags]'Static,NonPublic'
$instance=[Reflection.BindingFlags]'Instance,NonPublic,DeclaredOnly'
$platform=$assembly.GetType('Clicknwin.Platform',$true)
$profileField=$platform.GetField('UserStore',$static)
$windowsField=$platform.GetField('Windows',$static)
$originalWindows=$windowsField.GetValue($null)
$allowSnap=$originalWindows.GetType().GetProperty('IsWindows11',$instance).GetValue($originalWindows)
Write-Output "Native Windows profile uses Snap = $allowSnap"
$oldProfile=$profileField.GetValue($null)
$language=$assembly.GetType('Clicknwin.L',$true)
$skin=$assembly.GetType('Clicknwin.Skin',$true)
$shell=$assembly.GetType('Clicknwin.Shell',$true)
$tempName='.window-check-'+[Guid]::NewGuid().ToString('N')
$temp=[IO.Path]::Combine($folder,$tempName)
$screen=[Windows.Forms.SystemInformation]::VirtualScreen
$app=[Windows.Application]::new()
$app.ShutdownMode='OnExplicitShutdown'
$previousContext=[Threading.SynchronizationContext]::Current
[Threading.SynchronizationContext]::SetSynchronizationContext(
    [Windows.Threading.DispatcherSynchronizationContext]::new($app.Dispatcher))

function Get-WindowField([string]$Name) {
    $shell.GetField($Name,$instance).GetValue($window)
}

function Test-CleanupEscape {
    # Route a local WPF event through the window. No cache scan, deletion or
    # system keyboard input. Other operations must retain their busy guard.
    $cancel=[Threading.CancellationTokenSource]::new()
    $busy=$shell.GetField('busy',$instance)
    $field=$shell.GetField('cleanup',$instance)
    if ($busy.GetValue($window) -or $field.GetValue($window)) { throw 'Expected an idle window' }
    try {
        $busy.SetValue($window,$true)
        $source=[Windows.PresentationSource]::FromVisual($window)
        foreach ($active in $false,$true) {
            if ($active) { $field.SetValue($window,$cancel) }
            $key=[Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,
                $source,[Environment]::TickCount,[Windows.Input.Key]::Escape)
            $key.RoutedEvent=[Windows.Input.Keyboard]::PreviewKeyDownEvent
            $window.RaiseEvent($key)
            if ($key.Handled -ne $active -or $cancel.IsCancellationRequested -ne $active) {
                throw "Unexpected Escape handling during cleanup (active=$active)"
            }
        }
    } finally {
        $field.SetValue($window,$null)
        $busy.SetValue($window,$false)
        $cancel.Dispose()
    }
    'PASS Escape cancels only the active cleanup'
}

function Sync-WindowLayout {
    # TextChanged schedules a background render. Drain two complete turns to
    # include its deferred layout and the WindowChrome non-client adjustment.
    for ($turn=0; $turn -lt 2; $turn++) {
        $frame=[Windows.Threading.DispatcherFrame]::new()
        [void]$window.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ContextIdle,
            [Action]{$frame.Continue=$false})
        [Windows.Threading.Dispatcher]::PushFrame($frame)
        if ($window.IsLoaded) { $window.UpdateLayout() }
    }
    if ((Get-WindowField 'readingPrograms') -or (Get-WindowField 'waitingForPrograms') -or
        (Get-WindowField 'checkingRelease') -or (Get-WindowField 'updateTimer').IsEnabled -or
        $null -ne (Get-WindowField 'inspection')) {
        throw 'A preview unexpectedly started background work'
    }
}

function Wait-WindowLayout {
    Sync-WindowLayout
    if (!$window.IsLoaded -or !$window.IsVisible -or $window.IsActive) { throw 'Unexpected HWND visibility or activation' }
    $origin=$window.PointToScreen([Windows.Point]::new(0,0))
    $corner=$window.PointToScreen([Windows.Point]::new($window.ActualWidth,$window.ActualHeight))
    if ($corner.X -gt $screen.Left -and $corner.Y -gt $screen.Top -and
        $origin.X -lt $screen.Right -and $origin.Y -lt $screen.Bottom) {
        throw 'The render window must stay outside the virtual screen'
    }
}

function Get-WindowControls {
    $found=@{}
    $queue=[Collections.Generic.Queue[Windows.DependencyObject]]::new()
    $queue.Enqueue($window)
    while ($queue.Count) {
        $node=$queue.Dequeue()
        $id=[Windows.Automation.AutomationProperties]::GetAutomationId($node)
        if ($id -in 'title-minimize','title-maximize','title-close','Search','nav-home','home-basic','act-disk-space') {
            if ($found.ContainsKey($id)) { throw "Duplicate AutomationId $id" }
            $found[$id]=$node
        }
        $count=[Windows.Media.VisualTreeHelper]::GetChildrenCount($node)
        for ($i=0; $i -lt $count; $i++) {
            $queue.Enqueue([Windows.Media.VisualTreeHelper]::GetChild($node,$i))
        }
    }
    return $found
}

function Get-ControlCenter($Control,[string]$Id) {
    $center=$Control.TranslatePoint([Windows.Point]::new($Control.ActualWidth/2,$Control.ActualHeight/2),$window)
    $hit=$window.InputHitTest($center)
    if (!$hit -or ($hit -ne $Control -and !$Control.IsAncestorOf($hit))) {
        throw "Another element covers $Id"
    }
    return $center
}

function Test-NativeHit([Windows.Point]$Point,[int[]]$Expected,[string]$Target) {
    # WM_NCHITTEST takes signed, 16-bit screen pixels, including negative
    # coordinates for an offscreen HWND. No mouse or keyboard input is sent.
    $px=$window.PointToScreen($Point)
    if ([Math]::Abs($px.X) -gt 32767 -or [Math]::Abs($px.Y) -gt 32767) {
        Write-Warning "Skipping WM_NCHITTEST outside the signed coordinate range ($px)"
        return
    }
    $actual=[WindowProbe]::Hit($hwnd,[int]$px.X,[int]$px.Y)
    if ($Target -eq 'title-maximize') {
        Write-Output "WM_NCHITTEST title-maximize ($($window.WindowState)) = $actual"
    }
    if ($actual -notin $Expected) {
        throw "WM_NCHITTEST on $Target at $px returned $actual, expected $Expected"
    }
}

function Test-WindowControls([hashtable]$Controls,[string]$Query) {
    foreach ($id in 'Search','nav-home',$(if ($Query) {'act-disk-space'} else {'home-basic'})) {
        $control=$Controls[$id]
        if (!$control.IsVisible -or $control.ActualWidth -le 0 -or $control.ActualHeight -le 0) {
            throw "Missing or hidden control $id"
        }
        [void](Get-ControlCenter $control $id)
    }
    if ($Controls.Search.Text -cne $Query) { throw 'Search text changed during render' }
    if (!$RequireChrome) { return }
    $chrome=[Windows.Shell.WindowChrome]::GetWindowChrome($window)
    if (!$chrome -or $chrome.CaptionHeight -le 0) { throw 'No draggable WindowChrome caption' }
    $searchCenter=Get-ControlCenter $Controls.Search 'Search'
    Test-NativeHit $searchCenter 1 'search (HTCLIENT)'
    $box=(Get-WindowField 'searchBox').TranslatePoint([Windows.Point]::new(0,0),$window)
    Test-NativeHit ([Windows.Point]::new($box.X-16,$searchCenter.Y)) 2 'caption (HTCAPTION)'
    if ($window.WindowState -eq 'Normal') {
        $top=[Windows.Point]::new($window.ActualWidth/2,$chrome.ResizeBorderThickness.Top/2)
        Test-NativeHit $top 12 'resize grip (HTTOP)'
    }
    $right=0
    foreach ($id in 'title-minimize','title-maximize','title-close') {
        $control=$Controls[$id]
        if ($control -isnot [Windows.Controls.Primitives.ButtonBase] -or !$control.IsVisible -or
            !$control.IsEnabled -or !$control.IsHitTestVisible -or $control.ActualWidth -lt 20 -or
            $control.ActualHeight -lt 20 -or ![Windows.Shell.WindowChrome]::GetIsHitTestVisibleInChrome($control)) {
            throw "Missing or non-interactive caption button $id"
        }
        if ([string]::IsNullOrWhiteSpace([Windows.Automation.AutomationProperties]::GetName($control))) {
            throw "Missing accessible name for $id"
        }
        $pos=$control.TranslatePoint([Windows.Point]::new(0,0),$window)
        $center=Get-ControlCenter $control $id
        # Windows 11 can return HTMAXBUTTON for the native Snap flyout.
        if ($id -eq 'title-maximize' -and $allowSnap) {
            Test-NativeHit $center 9 $id
        } else {
            Test-NativeHit $center 1 $id
        }
        if ($pos.X -lt ($right-1) -or $pos.Y -lt -1 -or $center.Y -gt ($chrome.CaptionHeight+1) -or
            ($pos.X+$control.ActualWidth) -gt ($window.ActualWidth+1)) {
            throw "Overlapping or clipped caption button $id ($pos)"
        }
        $right=$pos.X+$control.ActualWidth
    }
}

function Invoke-CaptionButton([string]$Id) {
    $button=(Get-WindowControls)[$Id]
    $peer=[Windows.Automation.Peers.UIElementAutomationPeer]::CreatePeerForElement($button)
    $provider=$peer.GetPattern([Windows.Automation.Peers.PatternInterface]::Invoke)
    if (!$provider) { throw "No InvokePattern on $Id" }
    # ButtonAutomationPeer implements IInvokeProvider.Invoke explicitly.
    [Windows.Automation.Provider.IInvokeProvider].GetMethod('Invoke').Invoke($provider,$null)
}

function Wait-NativeState([string]$Expected) {
    # The peer queues the Click event, then SystemCommands posts WM_SYSCOMMAND.
    $timer=[Diagnostics.Stopwatch]::StartNew()
    do {
        Sync-WindowLayout
        $native=if (![WindowProbe]::IsWindow($hwnd)) { 'Closed' }
            elseif ([WindowProbe]::IsIconic($hwnd)) { 'Minimized' }
            elseif ([WindowProbe]::IsZoomed($hwnd)) { 'Maximized' }
            else { 'Normal' }
        if ($native -eq $Expected -and ($native -eq 'Closed' -or $window.WindowState -eq $Expected)) {
            Write-Output "PASS HWND $Expected"
            return
        }
        Start-Sleep -Milliseconds 20
    } while ($timer.ElapsedMilliseconds -lt 5000)
    throw "Expected $Expected, got HWND $native and WPF $($window.WindowState)"
}

function Test-MaximizedBounds([hashtable]$Controls) {
    # Compare visible content, not the invisible resize frame, to the actual
    # monitor work area. PointToScreen and Screen use the same pixel units.
    $work=[Windows.Forms.Screen]::FromHandle($hwnd).WorkingArea
    $scale=[Windows.PresentationSource]::FromVisual($window).CompositionTarget.TransformToDevice.M11
    $tolerance=[Math]::Ceiling(2*$scale)
    $content=$window.Content.Child
    $a=$content.PointToScreen([Windows.Point]::new(0,0))
    $b=$content.PointToScreen([Windows.Point]::new($content.ActualWidth,$content.ActualHeight))
    if ([Math]::Abs($a.X-$work.Left) -gt $tolerance -or [Math]::Abs($a.Y-$work.Top) -gt $tolerance -or
        [Math]::Abs($b.X-$work.Right) -gt $tolerance -or [Math]::Abs($b.Y-$work.Bottom) -gt $tolerance) {
        throw "Maximized content $a to $b does not fit work area $work, scale $scale"
    }
    foreach ($id in 'title-minimize','title-maximize','title-close') {
        $button=$Controls[$id]
        $a=$button.PointToScreen([Windows.Point]::new(0,0))
        $b=$button.PointToScreen([Windows.Point]::new($button.ActualWidth,$button.ActualHeight))
        if (!$work.Contains([int]$a.X,[int]$a.Y) -or $b.X -gt $work.Right+1 -or $b.Y -gt $work.Bottom+1 -or
            $a.Y-$work.Top -gt 16*$scale -or ($id -eq 'title-close' -and $work.Right-$b.X -gt 16*$scale)) {
            throw "$id clipped or incorrectly inset at $a to $b on $work, scale $scale"
        }
    }
    Write-Output "PASS maximized content and caption buttons on $work, scale $scale"
}

function Test-SnapPress {
    if (!$TestWindowState -or !$allowSnap) { return }
    # Target this test HWND directly. No global input or cursor movement.
    $controls=Get-WindowControls
    $down=$window.PointToScreen((Get-ControlCenter $controls['title-maximize'] 'title-maximize'))
    $away=$window.PointToScreen((Get-ControlCenter $controls.Search 'Search'))
    [WindowProbe]::PressMaximize($hwnd,[int]$down.X,[int]$down.Y,[int]$away.X,[int]$away.Y)
    Wait-NativeState 'Normal'
    Write-Output 'PASS HTMAXBUTTON release outside the button cancels the press'
    [WindowProbe]::PressMaximize($hwnd,[int]$down.X,[int]$down.Y,[int]$down.X,[int]$down.Y)
    Wait-NativeState 'Maximized'
    Invoke-CaptionButton 'title-maximize'
    Wait-NativeState 'Normal'
    Write-Output 'PASS HTMAXBUTTON release on the button maximizes and UI Automation restores'
}

function Test-LanguageChanges([string]$Query) {
    $originalFrame=$window.Content
    foreach ($lang in 'en','de','es','fr','zh','ru') {
        [IO.File]::WriteAllText([IO.Path]::Combine($temp,'language.txt'),$lang)
        $language.GetMethod('Initialize',$static).Invoke($null,$null)
        $shell.GetMethod('RefreshLanguage',$instance).Invoke($window,$null)
        Wait-WindowLayout
        Test-WindowControls (Get-WindowControls) $Query
        if ($window.Content -ne $originalFrame) { throw 'Duplicate or replaced window frame' }
    }
    Write-Output 'PASS all six language switches with query intact'
}

function Test-CaptionActions {
    if (!$TestWindowState) { throw 'Window state changes are disabled' }
    # This portion may activate the HWND. Only run on disposable CI desktops,
    # after all the offscreen previews have already been saved.
    (Get-WindowField 'search').Clear()
    $work=[Windows.SystemParameters]::WorkArea
    $window.Width=[Math]::Max($window.MinWidth,[Math]::Min(860.0,$work.Width-32))
    $window.Height=[Math]::Max($window.MinHeight,[Math]::Min(570.0,$work.Height-32))
    $window.Left=$work.Left+($work.Width-$window.Width)/2
    $window.Top=$work.Top+($work.Height-$window.Height)/2
    Wait-NativeState 'Normal'
    $size=[Windows.Size]::new($window.ActualWidth,$window.ActualHeight)
    $controls=Get-WindowControls
    Test-WindowControls $controls ''
    $label=[Windows.Automation.AutomationProperties]::GetName($controls['title-maximize'])
    Test-SnapPress
    Invoke-CaptionButton 'title-maximize'
    Wait-NativeState 'Maximized'
    $controls=Get-WindowControls
    Test-WindowControls $controls ''
    Test-MaximizedBounds $controls
    if ([Windows.Automation.AutomationProperties]::GetName($controls['title-maximize']) -eq $label) {
        throw 'Restore button still announces Maximize'
    }
    Invoke-CaptionButton 'title-maximize'
    Wait-NativeState 'Normal'
    $controls=Get-WindowControls
    Test-WindowControls $controls ''
    if ([Math]::Abs($window.ActualWidth-$size.Width) -gt 2 -or [Math]::Abs($window.ActualHeight-$size.Height) -gt 2 -or
        [Windows.Automation.AutomationProperties]::GetName($controls['title-maximize']) -ne $label) {
        throw 'Restore did not restore the normal size and button label'
    }
    Invoke-CaptionButton 'title-minimize'
    Wait-NativeState 'Minimized'
    # A minimized window has no caption. Restore through the system command.
    [Windows.SystemCommands]::RestoreWindow($window)
    Wait-NativeState 'Normal'
    Invoke-CaptionButton 'title-close'
    Wait-NativeState 'Closed'
}

function Save-WindowPng([string]$Name,[int]$Width,[int]$Height) {
    # Render WPF's own client visual at 96 dpi. Do not copy pixels from
    # the interactive desktop, which may contain unrelated user windows.
    $image=[Windows.Media.Imaging.RenderTargetBitmap]::new($Width,$Height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $image.Render($window.Content)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
    $target=[IO.Path]::Combine($folder,$Name+'.png')
    $staged=[IO.Path]::Combine($temp,'capture.png')
    $file=[IO.File]::Open($staged,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try { $encoder.Save($file) } finally { $file.Dispose() }
    if ([IO.FileInfo]::new($staged).Length -lt 6000) { throw "Empty image $Name" }
    if ([IO.File]::Exists($target)) {
        if ([IO.File]::GetAttributes($target) -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked output file' }
        [IO.File]::Replace($staged,$target,[NullString]::Value)
    } else {
        [IO.File]::Move($staged,$target)
    }
    Write-Output "PASS $Name.png $($Width)x$Height"
}

function Invoke-WindowCase([string]$Name,[string]$Locale,[string]$Mode,[int]$Width,[int]$Height,[string]$Query='') {
    [IO.File]::WriteAllText([IO.Path]::Combine($temp,'language.txt'),$Locale)
    $language.GetMethod('Initialize',$static).Invoke($null,$null)
    if ($language.GetProperty('Code',$static).GetValue($null) -cne $Locale) { throw 'Language fixture not loaded' }
    # Paint the process-local brushes without calling Skin.SetMode, which
    # persists a theme preference in the Windows registry.
    $skin.GetField('Mode',$static).SetValue($null,$Mode)
    $skin.GetField('Dark',$static).SetValue($null,($Mode -eq 'dark'))
    $skin.GetMethod('Paint',$static).Invoke($null,$null)
    $window=$shell.GetConstructors($instance)[0].Invoke([object[]]@(,$null))
    try {
        $shell.GetField('stoppingUpdates',$instance).SetValue($window,$true)
        $shell.GetField('exitTray',$instance).SetValue($window,$true)
        $window.ShowActivated=$false
        $window.ShowInTaskbar=$false
        $window.WindowStartupLocation='Manual'
        $window.Left=[Windows.SystemParameters]::VirtualScreenLeft-4096
        $window.Top=[Windows.SystemParameters]::VirtualScreenTop-4096
        $window.Width=$Width
        $window.Height=$Height
        $window.Opacity=0
        $hwnd=[Windows.Interop.WindowInteropHelper]::new($window).EnsureHandle()
        if ($hwnd -eq [IntPtr]::Zero) { throw 'No native window handle' }
        $window.Show()
        Wait-WindowLayout
        if (!$RequireChrome -and ![Windows.Shell.WindowChrome]::GetWindowChrome($window)) {
            # A baseline with the native Win32 caption excludes its frame
            # from WPF. Size that client to the same viewport without scaling.
            $window.Width+=$Width-$window.Content.ActualWidth
            $window.Height+=$Height-$window.Content.ActualHeight
            Wait-WindowLayout
        }
        if ($Query) {
            (Get-WindowField 'search').Text=$Query
            Wait-WindowLayout
        }
        Test-WindowControls (Get-WindowControls) $Query
        Save-WindowPng $Name $Width $Height
        if ($Name -eq 'home-ru-dark-compact') { Test-CleanupEscape }
        if ($RequireChrome -and $Name -eq 'search-ru-dark') {
            Test-LanguageChanges $Query
            if ($TestWindowState) { Test-CaptionActions }
        }
    } finally {
        (Get-WindowField 'updateTimer').Stop()
        (Get-WindowField 'noticeTimer').Stop()
        if ([Windows.Interop.WindowInteropHelper]::new($window).Handle -ne [IntPtr]::Zero) { $window.Close() }
    }
}

try {
    [void][IO.Directory]::CreateDirectory($temp)
    $profileField.SetValue($null,$temp)
    if ($profileField.GetValue($null) -cne $temp) { throw 'Could not isolate user preferences' }
    [IO.File]::WriteAllText([IO.Path]::Combine($temp,'update-check.txt'),'0')
    [IO.File]::WriteAllText([IO.Path]::Combine($temp,'page-tips.txt'),'off')
    $skin.GetField('Dark',$static).SetValue($null,$true)
    $skin.GetMethod('Paint',$static).Invoke($null,$null)
    $theme=$assembly.GetManifestResourceStream('theme.xaml')
    try { $app.Resources.MergedDictionaries.Add([Windows.Markup.XamlReader]::Load($theme)) }
    finally { $theme.Dispose() }
    $assembly.GetType('Clicknwin.Catalog',$true).GetMethod('Init',$static).Invoke($null,$null)
    # Probe the opposite Windows branch in this isolated process. Only the app's
    # compatibility object changes. Captures below use the original OS profile.
    if ($RequireChrome) {
        $otherBuild=if ($allowSnap) { 19045 } else { 26100 }
        $other=$originalWindows.GetType().GetConstructors($instance)[0].Invoke([object[]]@($otherBuild,0))
        $windowsField.SetValue($null,$other)
        $allowSnap=!$allowSnap
        try { Invoke-WindowCase "compat-$otherBuild" 'ru' 'dark' 980 690 }
        finally { $windowsField.SetValue($null,$originalWindows); $allowSnap=!$allowSnap }
    }
    Invoke-WindowCase 'home-ru-dark' 'ru' 'dark' 980 690
    Invoke-WindowCase 'home-ru-dark-compact' 'ru' 'dark' 735 480
    Invoke-WindowCase 'home-ru-light' 'ru' 'light' 980 690
    foreach ($lang in 'en','de','es','fr','zh') {
        Invoke-WindowCase "home-$lang-dark" $lang 'dark' 980 690
        Invoke-WindowCase "home-$lang-light" $lang 'light' 980 690
    }
    Invoke-WindowCase 'home-de-dark-compact' 'de' 'dark' 735 480
    Invoke-WindowCase 'search-ru-dark' 'ru' 'dark' 980 690 'FreeSpace'
} finally {
    $app.Shutdown()
    [Threading.SynchronizationContext]::SetSynchronizationContext($previousContext)
    $profileField.SetValue($null,$oldProfile)
    if ([IO.Directory]::Exists($temp) -and [IO.Path]::GetDirectoryName($temp) -eq $folder -and
        [IO.Path]::GetFileName($temp) -ceq $tempName -and
        !([IO.File]::GetAttributes($temp) -band [IO.FileAttributes]::ReparsePoint)) {
        foreach ($name in 'language.txt','page-tips.txt','update-check.txt','capture.png') {
            [IO.File]::Delete([IO.Path]::Combine($temp,$name))
        }
        [IO.Directory]::Delete($temp)
    }
}
