# Windows PowerShell -STA. Use a disposable interactive desktop. No playback, installation or registry changes.
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class ClickTest {
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr window,int message,IntPtr wp,IntPtr lp);
    public static void Right(IntPtr h,int x){
        IntPtr pos=new IntPtr((18<<16)|x);
        SendMessage(h,0x204,new IntPtr(2),pos);
        SendMessage(h,0x205,IntPtr.Zero,pos);
    }
}
"@
function Pump {
    $frame=[Windows.Threading.DispatcherFrame]::new()
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds(125)
    $timer.add_Tick({$frame.Continue=$false;$timer.Stop()}.GetNewClosure())
    $timer.Start();[Windows.Threading.Dispatcher]::PushFrame($frame)
}
$static=[Reflection.BindingFlags]'Static,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,NonPublic'
function Field($o,$f){$o.GetType().GetField($f,$inst).GetValue($o)}
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$app=[Windows.Application]::new()
$app.ShutdownMode=[Windows.ShutdownMode]::OnExplicitShutdown
[Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Threading.DispatcherSynchronizationContext]::new($app.Dispatcher))
$store=Join-Path ([IO.Path]::GetTempPath()) ('cnw-music-qa-'+[guid]::NewGuid().ToString('N'))
$a.GetType('Clicknwin.Platform').GetField('UserStore',$static).SetValue($null,$store)
$a.GetType('Clicknwin.Skin').GetMethod('Apply',$static).Invoke($null,$null)
$bytes=$a.GetManifestResourceStream('theme.xaml')
$app.Resources.MergedDictionaries.Add([Windows.Markup.XamlReader]::Load($bytes));$bytes.Dispose()
$mt=$a.GetType('Clicknwin.MusicWindow')
$track=$a.GetType('Clicknwin.MusicTrack')
$mw=[Activator]::CreateInstance($mt,$true)
try{
    $handle=[Windows.Interop.WindowInteropHelper]::new($mw).EnsureHandle()
    $bar=Field $mw 'bar'
    $slot=[Drawing.Rectangle]::new(120,250,425,57)
    $mt.GetMethod('Place',$inst).Invoke($mw,@($slot));Pump
    $empty=[Array]::CreateInstance($track,0)
    $playing=[Array]::CreateInstance($track,1)
    $tr=[Activator]::CreateInstance($track,$true)
    foreach($prop in 'Key','App'){$track.GetField($prop,$inst).SetValue($tr,'Spotify')}
    foreach($prop in 'CanBack','CanNext','CanPlay','Playing'){$track.GetField($prop,$inst).SetValue($tr,$true)}
    $track.GetField('Title',$inst).SetValue($tr,'Test transport session')
    $playing[0]=$tr
    $update=$bar.GetType().GetMethod('Update',$inst)
    foreach($test in 'plain','card','deferred','menu','double','context','disabled'){
        $update.Invoke($bar,@($playing,$null));Pump
        if($test -eq 'card'){
            $bar.GetType().GetMethod('ShowCard',$inst).Invoke($bar,$null);Pump
            if(!(Field $bar 'flyout').IsOpen){throw 'Expected active card'}
        }
        if($test -in 'menu','deferred'){
            [ClickTest]::Right($handle,30)
            if($test -eq 'menu'){Pump}
        }
        $update.Invoke($bar,@($empty,$null))
        if($test -eq 'context'){
            [void][ClickTest]::SendMessage($handle,0x7B,$handle,[IntPtr](-1))
        }elseif($test -eq 'disabled'){
            [ClickTest]::Right($handle,388)
        }elseif($test -ne 'deferred'){
            [ClickTest]::Right($handle,30)
            if($test -eq 'double'){[ClickTest]::Right($handle,30)}
        }
        Pump;Pump
        $popup=Field $bar 'menu'
        if(!$popup.IsOpen -or !$popup.IsVisible){throw "No menu after exit ($test)"}
        $choices=@($popup.Items|Where-Object {$_ -is [Windows.Controls.MenuItem] -and $_.IsVisible -and $_.IsEnabled})
        if($choices.Count -ne 3){throw "Incorrect actions ($test)"}
        $choices[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent,$choices[0]))
        Pump
        $picker=Field $bar 'menu'
        if(!$picker.IsVisible -or $picker -eq $popup){throw "Player picker failed ($test)"}
        $hwnd=[Windows.PresentationSource]::FromVisual($picker).Handle
        [void][ClickTest]::SendMessage($hwnd,0x100,[IntPtr]27,[IntPtr]1);Pump
        if($picker.IsOpen){throw 'Esc failed'}
        "PASS music session exit ($test), menu, picker and Esc"
    }
    # Reproduce a taskbar window moving over an unchanged slot. Use a
    # stand-in window so Explorer and the actual playback widget are untouched.
    $cover=[Windows.Window]::new()
    try{
        $cover.WindowStyle='None';$cover.ResizeMode='NoResize';$cover.Topmost=$true
        $cover.ShowActivated=$false;$cover.Left=10;$cover.Top=10;$cover.Width=750;$cover.Height=550
        $cover.Show();Pump
        $taskbar=[Windows.Interop.WindowInteropHelper]::new($cover).Handle
        $covered=$a.GetType('Clicknwin.MusicSpace').GetMethod('CoveredByTaskbar',$static)
        if(!$covered.Invoke($null,@($taskbar,$slot))){throw 'Hit-test fixture did not cover music window'}
        $restore=$mt.GetMethod('RestoreInput',$inst)
        $restore.Invoke($mw,@([IntPtr]::Zero,$slot));Pump
        if(!$covered.Invoke($null,@($taskbar,$slot))){throw 'Unrelated window displaced'}
        $restore.Invoke($mw,@($taskbar,$slot));Pump
        if($covered.Invoke($null,@($taskbar,$slot))){throw 'Taskbar still covers music window'}
        'PASS taskbar hit testing and input recovery'
    }finally{$cover.Close()}
}finally{$mw.Dispose()}
