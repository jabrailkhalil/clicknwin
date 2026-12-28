param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Drawing
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,NonPublic,Public'
$space=$asm.GetType('Clicknwin.MusicSpace')
$pick=$space.GetMethod('Choose',$flags)
$cover=$space.GetMethod('CoversMonitor',$flags)
$screen=[Drawing.Rectangle]::new(-1920,0,1920,1080)
if(!$cover.Invoke($null,@($screen,$screen,'GameWindow')) -or
   !$cover.Invoke($null,@([Drawing.Rectangle]::new(-1920,0,1920,1079),$screen,'GameWindow')) -or
   $cover.Invoke($null,@([Drawing.Rectangle]::new(-1920,0,1920,1032),$screen,'Browser')) -or
   $cover.Invoke($null,@([Drawing.Rectangle]::new(0,0,1920,1080),$screen,'GameWindow')) -or
   $cover.Invoke($null,@($screen,$screen,'WorkerW')) -or $cover.Invoke($null,@($screen,$screen,'Progman'))){
    throw 'Wrong full screen detection'
}
'PASS fullscreen, borderless, maximized, desktop and adjacent monitor'
function Get-Slot([Drawing.Rectangle]$bounds,[Drawing.Rectangle[]]$buttons,[double]$dpi){
    $pick.Invoke($null,@($bounds,$buttons,$dpi))
}
foreach($dpi in 1.0,1.25,1.5,1.75,2.0){
    $size=[int](48*$dpi)
    $band=[Drawing.Rectangle]::new(-1920,970,1920,$size)
    [Drawing.Rectangle[]]$taken=@([Drawing.Rectangle]::new(-1920,970,120,$size),[Drawing.Rectangle]::new(-1000,970,765,$size),[Drawing.Rectangle]::new(-235,970,235,$size))
    $slot=Get-Slot $band $taken $dpi
    if(!$band.Contains($slot) -or $slot.Width -lt 235*$dpi -or @($taken|Where-Object {$_.IntersectsWith($slot)}).Count){throw "DPI $dpi"}
    $fallback=Get-Slot $band @($band) $dpi
    if(!$fallback.IsEmpty){throw "Full $dpi"}
    $edge=Get-Slot $band @([Drawing.Rectangle]::new(-1850,970,1850,$size)) $dpi
    if($edge.Width -gt 70){throw 'Compact space'}
    $left=Get-Slot $band @([Drawing.Rectangle]::new(-1920,970,1200,$size),[Drawing.Rectangle]::new(-260,970,260,$size)) $dpi
    if($left.X -le -720 -or $left.Right -ge -260){throw 'Left aligned'}
    [Drawing.Rectangle[]]$buttons=@([Drawing.Rectangle]::new(-1150,970,415,$size),[Drawing.Rectangle]::new(-105,970,105,$size))
    $lanes=$space.GetMethod('Slots',$flags).Invoke($null,@($band,$buttons,[double]$dpi))
    $at=$lanes.GetType().GetMethod('At',$inst)
    $nearest=$lanes.GetType().GetMethod('Nearest',$inst)
    $last=$band.Left
    for([int]$percent=0;$percent -le 100;$percent++){
        $box=$at.Invoke($lanes,@([int]$percent))
        if($box.IsEmpty -or $box.Left -lt $last -or !$band.Contains($box) -or $box.IntersectsWith($buttons[0]) -or $box.IntersectsWith($buttons[1])){throw "Slide $dpi $percent"}
        $pos=$nearest.Invoke($lanes,@([int]$box.Left))
        if($at.Invoke($lanes,@([int]$pos)).Left -ne $box.Left){throw 'Drag mapping'}
        $last=$box.Left
    }
    if($last -le -735){throw 'No position on the right'}
}
$track=$asm.GetType('Clicknwin.MusicTrack')
$music=$asm.GetType('Clicknwin.MusicSessions')
$select=$music.GetMethod('Pick',$flags)
$sessions=[Array]::CreateInstance($track,2)
foreach($n in 0,1){
    $item=[Activator]::CreateInstance($track,$true)
    $track.GetField('Key',$inst).SetValue($item,$n.ToString())
    $track.GetField('Playing',$inst).SetValue($item,($n -eq 1))
    $sessions[$n]=$item
}
if($select.Invoke($null,@($sessions,'0','1',$null)) -ne $sessions[0]){throw 'Manual choice'}
if($select.Invoke($null,@($sessions,$null,'0',$null)) -ne $sessions[1]){throw 'Playing source'}
$track.GetField('Playing',$inst).SetValue($sessions[1],$false)
if($select.Invoke($null,@($sessions,$null,'0','1')) -ne $sessions[1]){throw 'Paused source'}
if($music.GetMethod('Clean',$flags).Invoke($null,@("a`r`nb")) -ne 'ab'){throw 'Metadata'}
$hostType=$asm.GetType('Clicknwin.MusicHost')
$linkMethod=$hostType.GetMethod('SetLink',$flags)
$path=Join-Path ([IO.Path]::GetTempPath()) ('cnw-music-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($path)
try{
    $profile=$asm.GetType('Clicknwin.Platform').GetField('UserStore',$flags)
    $original=$profile.GetValue($null)
    $profile.SetValue($null,[string]$path)
    try{
        $launcher=$asm.GetType('Clicknwin.MusicLaunch')
        $choice=$launcher.GetMethod('Preferred',$flags)
        foreach($on in $true,$false){
            $launcher.GetMethod('Save',$flags).Invoke($null,@($on))
            if($choice.Invoke($null,$null) -ne $on){throw 'Player preference'}
        }
        [IO.File]::WriteAllText((Join-Path $path 'music-launch.txt'),'unknown.exe')
        if($choice.Invoke($null,$null)){throw 'Invalid preference'}
        'PASS music launcher preference and unknown value fallback'
        $track.GetField('SourceId',$inst).SetValue($sessions[0],'Browser.Test')
        $track.GetField('SourceId',$inst).SetValue($sessions[1],'Player.Test')
        $track.GetField('Key',$inst).SetValue($sessions[0],'Browser.Test#2')
        $track.GetField('Playing',$inst).SetValue($sessions[0],$true)
        $excluded=$music.GetMethod('Excluded',$flags).Invoke($null,$null)
        $save=$asm.GetType('Clicknwin.Choices').GetMethod('Save',$flags)
        $excludeFile=$music.GetField('Exclusions',$flags).GetRawConstantValue()
        $allowed=$music.GetMethod('Allowed',$flags)
        [void]$excluded.Add('browser.test')
        $save.Invoke($null,@($excludeFile,$excluded))
        $again=$music.GetMethod('Excluded',$flags).Invoke($null,$null)
        $keep=$allowed.Invoke($null,@($sessions,$again))
        if($keep.Length -ne 1 -or $select.Invoke($null,@($keep,'Browser.Test#2','Browser.Test#2',$null)) -ne $sessions[1]){throw 'Ignored preferred session'}
        [void]$again.Add('Player.Test')
        if($allowed.Invoke($null,@($sessions,$again)).Length -ne 0){throw 'All sources blocked'}
        $again.Clear();$save.Invoke($null,@($excludeFile,$again))
        if($allowed.Invoke($null,@($sessions,$music.GetMethod('Excluded',$flags).Invoke($null,$null))).Length -ne 2){throw 'Sources not restored'}
        'PASS per-app media exclusions, multiple session IDs, preferred fallback, persistence and restore'
        if(!('ClickNWinTransportFixture' -as [type])){
            Add-Type -TypeDefinition @"
using System;
using System.Threading.Tasks;
public static class ClickNWinTransportFixture {
    static TaskCompletionSource<bool> slow = new TaskCompletionSource<bool>();
    public static Func<Task<bool>> Stalled = () => slow.Task;
    public static Func<Task<bool>> Ready = () => Task.FromResult(true);
    public static void Finish() { slow.TrySetResult(true); slow = new TaskCompletionSource<bool>(); }
}
"@
        }
        $command=$asm.GetType('Clicknwin.MusicStrip').GetMethod('SendWithTimeout',$flags)
        try{
            $slow=$command.Invoke($null,@([ClickNWinTransportFixture]::Stalled))
            if(!$slow.Wait(6000) -or $slow.Result){throw 'Stalled transport did not time out'}
            $again=$command.Invoke($null,@([ClickNWinTransportFixture]::Ready))
            if(!$again.Wait(2000) -or !$again.Result){throw 'Player did not accept next command'}
        }finally{[ClickNWinTransportFixture]::Finish()}
        'PASS stalled transport times out and next command succeeds'
        $look=$asm.GetType('Clicknwin.MusicLook')
        $look.GetMethod('Move',$flags).Invoke($null,@(120))
        $look.GetMethod('Fade',$flags).Invoke($null,@(-10))
        $look.GetMethod('Flush',$flags).Invoke($null,$null)
        $sample=Join-Path $path 'music-layout.txt'
        if([IO.File]::ReadAllText($sample) -ne '0 100'){throw 'Clamped layout'}
        [IO.File]::WriteAllText($sample,'100 35')
        [IO.File]::SetLastWriteTimeUtc($sample,[DateTime]::UtcNow.AddSeconds(-5))
        $look.GetMethod('Read',$flags).Invoke($null,$null)
        if($look.GetProperty('Position',$flags).GetValue($null) -ne 35 -or $look.GetProperty('Transparency',$flags).GetValue($null) -ne 100){throw 'Reload layout'}
        $look.GetMethod('Reset',$flags).Invoke($null,$null)
        $look.GetMethod('Flush',$flags).Invoke($null,$null)
        if([IO.File]::ReadAllText($sample) -ne '68 0'){throw 'Reset layout'}
    }finally{$profile.SetValue($null,$original)}
    $file=[string](Join-Path $path 'Music test.lnk')
    $linkMethod.Invoke($null,@($file,$true))
    if(!$hostType.GetMethod('Linked',$flags).Invoke($null,@($file,$true))){throw 'Shortcut readback'}
    $linkMethod.Invoke($null,@($file,$false))
    if([IO.File]::Exists($file)){throw 'Shortcut left behind'}
    $shell=New-Object -ComObject WScript.Shell
    try{
        $foreign=$shell.CreateShortcut($file)
        try{$foreign.TargetPath=[Environment]::SystemDirectory+'\notepad.exe';$foreign.Save()}
        finally{[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($foreign)}
    }finally{[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)}
    $linkMethod.Invoke($null,@($file,$false))
    if(![IO.File]::Exists($file)){throw 'Foreign shortcut removed'}
    'PASS music: 505 placements and drag round trips, transparency, persistence, reset, source selection, compact and full band, isolated startup'
}finally{
    $resolved=[IO.Path]::GetFullPath($path)
    if($resolved -eq $path -and [IO.Path]::GetDirectoryName($resolved) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($resolved) -match '^cnw-music-[a-f0-9]{32}$'){
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
