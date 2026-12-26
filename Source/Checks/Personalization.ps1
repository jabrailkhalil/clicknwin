param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Xaml,System.IO.Compression
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,NonPublic,Public'
$base=Join-Path ([IO.Path]::GetTempPath()) ('cnw-test-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($base)
$platform=$asm.GetType('Clicknwin.Platform')
$engine=$asm.GetType('Clicknwin.TaskbarEngine')
$art=$asm.GetType('Clicknwin.ShortcutArt')
$type=$asm.GetType('Clicknwin.TrayApp')
$root=$platform.GetField('UserStore',$flags);$saved=$root.GetValue($null)
$startup=$engine.GetField('Startup',$flags);$originalStartup=$startup.GetValue($null)
$fakeStartup=Join-Path $base 'TestStartup'
$root.SetValue($null,$base);$startup.SetValue($null,$fakeStartup)
try{
    if($root.GetValue($null) -ne $base -or $engine.GetProperty('Link',$flags).GetValue($null,$null) -notlike ($base+'\*')){throw 'Isolation'}
    $engine.GetMethod('Prepare',$flags).Invoke($null,$null)
    $target=$engine.GetProperty('Target',$flags).GetValue($null,$null)
    if(!(Test-Path -LiteralPath $target)){throw 'Missing portable engine'}
    $file=$engine.GetProperty('Config',$flags).GetValue($null,$null)
    $config=Get-Content $file -Encoding UTF8 -Raw|ConvertFrom-Json
    foreach($state in 'desktop','visible_window','maximized_window','search_opened','start_opened','task_view_opened','battery_saver'){
        $rule=$config.($state+'_appearance')
        if($rule.accent -ne 'clear' -or $rule.color -ne '#00000000' -or ($state -ne 'desktop' -and !$rule.enabled)){throw $state}
    }
    $engine.GetMethod('Login',$flags).Invoke($null,@($true))
    if(!$engine.GetMethod('HasLink',$flags).Invoke($null,$null)){throw 'Login link missing'}
    $engine.GetMethod('Login',$flags).Invoke($null,@($false))
    if((Get-ChildItem $fakeStartup -File).Count){throw 'Login link left behind'}
    'PASS native portable bundle, 7 clear modes, isolated login link creation and removal'
    $dirs=[string[]]@("$base\Desktop","$base\Start","$base\Pins")
    foreach($dir in $dirs){[void][IO.Directory]::CreateDirectory($dir)}
    $roaming="$base\Everything";[void][IO.Directory]::CreateDirectory($roaming)
    $shell=New-Object -ComObject WScript.Shell
    foreach($id in 'everything','firefox'){
        $app=if($id -eq 'everything'){$type.GetMethod('ById',$flags).Invoke($null,@($id))}else{
            $asm.GetType('Clicknwin.DirectInstall').GetField('Browsers',$flags).GetValue($null)|Where-Object {$type.GetField('Id',$inst).GetValue($_) -eq 'firefox'}
        }
        $info=[Activator]::CreateInstance($asm.GetType('Clicknwin.TrayInfo'),$true)
        $info.GetType().GetField('App',$inst).SetValue($info,$app)
        $name=if($id -eq 'everything'){'Everything.exe'}else{'firefox.exe'}
        $source=if($id -eq 'everything'){"$env:ProgramFiles\Everything\Everything.exe"}else{"$env:ProgramFiles\Mozilla Firefox\firefox.exe"}
        if($id -eq 'firefox' -and !(Test-Path -LiteralPath $source)){$source="$env:LocalAppData\Mozilla Firefox\firefox.exe"}
        if(!(Test-Path -LiteralPath $source)){
            $source=Join-Path $base $name
            Copy-Item -LiteralPath $Exe -Destination $source
        }
        $info.GetType().GetField('Path',$inst).SetValue($info,$source)
        $lnk=Join-Path $dirs[2] "$id.lnk"
        $shortcut=$shell.CreateShortcut($lnk);$shortcut.TargetPath=$source;$shortcut.Arguments='--test-only';$shortcut.Save()
        $original=(Get-FileHash -LiteralPath $lnk).Hash
        $ini=Join-Path $roaming 'Everything.ico'
        if($id -eq 'everything'){[IO.File]::WriteAllBytes($ini,[byte[]]@(1,2,3))}
        foreach($tone in 'blue','mint','violet','rose','amber','gray','white'){
            $result=$art.GetMethod('ApplyAt',$flags).Invoke($null,@($info,$tone,$false,$dirs,[string]$ini))
            $link=$shell.CreateShortcut($lnk)
            if($link.TargetPath -ne $source -or $link.Arguments -ne '--test-only' -or $link.IconLocation -notlike "*$tone.ico,*"){throw "Link: $result"}
            $icon=($link.IconLocation -split ',')[0]
            $stream=[IO.File]::OpenRead($icon)
            try{
                $decoder=[Windows.Media.Imaging.IconBitmapDecoder]::new($stream,0,1)
                if($decoder.Frames.Count -ne 10){throw 'ICO sizes'}
            }finally{$stream.Dispose()}
        }
        [void]$art.GetMethod('ApplyAt',$flags).Invoke($null,@($info,'gray',$true,$dirs,[string]$ini))
        if((Get-FileHash -LiteralPath $lnk).Hash -ne $original){throw 'Incomplete link restore'}
        if($id -eq 'everything' -and ([IO.File]::ReadAllBytes($ini) -join ',') -ne '1,2,3'){throw 'Custom icon lost'}
        Remove-Item -LiteralPath $lnk
        [void]$art.GetMethod('ApplyAt',$flags).Invoke($null,@($info,'blue',$false,$dirs,[string]$ini))
        if(!(Get-ChildItem -LiteralPath "$base\Start\Click'n'Win" -Filter '*.lnk')){throw 'No Start shortcut'}
        [void]$art.GetMethod('ApplyAt',$flags).Invoke($null,@($info,'blue',$true,$dirs,[string]$ini))
        if(Get-ChildItem -LiteralPath "$base\Start\Click'n'Win" -Filter '*.lnk'){throw 'Start shortcut not removed'}
        "PASS $id, 6 colors and white outline, 10 ICO sizes, arguments preserved, exact restore and Start shortcut"
    }
    $dark=$asm.GetType('Clicknwin.EverythingDark')
    $dark.GetMethod('Prepare',$flags).Invoke($null,$null)
    $managed=$dark.GetProperty('Target',$flags).GetValue($null,$null)
    $folder=[IO.Path]::GetDirectoryName($managed)
    $pref=Join-Path $folder 'Everything-ClickAndWin.ini'
    $configuration=Get-Content -LiteralPath $pref -Encoding utf8
    if($managed -notlike ($base+'\*') -or !$dark.GetMethod('Valid',$flags).Invoke($null,@($managed)) -or
       $configuration -notcontains 'theme=2' -or $configuration -notcontains 'app_data=0' -or
       !(Test-Path -LiteralPath (Join-Path $folder 'License.txt'))){throw 'Portable dark search'}
    [IO.File]::AppendAllText($pref,"history_enabled=0")
    $dark.GetMethod('Prepare',$flags).Invoke($null,$null)
    if(![IO.File]::ReadAllText($pref).EndsWith('history_enabled=0')){throw 'Overwrote profile'}
    $oldExe=Join-Path $base 'old\Everything.exe'
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $oldExe))
    Copy-Item -LiteralPath $managed -Destination $oldExe
    $pin=Join-Path $dirs[2] 'Everything.lnk'
    $prior=$shell.CreateShortcut($pin);$prior.TargetPath=$oldExe;$prior.IconLocation=$oldExe+',0';$prior.Save()
    $savedHash=(Get-FileHash -LiteralPath $pin).Hash
    $replace=$dark.GetMethod('ReplacePin',$flags)
    $info=[Activator]::CreateInstance($asm.GetType('Clicknwin.TrayInfo'),$true)
    $info.GetType().GetField('App',$inst).SetValue($info,$type.GetMethod('ById',$flags).Invoke($null,@('everything')))
    $info.GetType().GetField('Path',$inst).SetValue($info,$managed)
    $ico=$art.GetMethod('EverythingIcon',$flags).Invoke($null,@($managed,$roaming))
    if($ico -ne (Join-Path $folder 'Everything-ClickAndWin.ico')){throw 'Wrong instance icon'}
    $generated=Join-Path $dirs[1] "Click'n'Win\Everything 1.5.lnk"
    $dark.GetMethod('Link',$flags).Invoke($null,@([string]$generated,$managed,$false))
    foreach($tone in 'blue','white'){
        $replace.Invoke($null,@([string]$pin,[string]$oldExe,$false))
        [void]$art.GetMethod('ApplyAt',$flags).Invoke($null,@($info,$tone,$false,$dirs,$ico))
        foreach($file in $pin,$generated){
            $link=$shell.CreateShortcut($file)
            if($link.TargetPath -ne $managed -or $link.Arguments -ne '-instance ClickAndWin' -or $link.IconLocation -notlike "*$tone.ico,*"){throw 'Versioned shortcut'}
        }
        if(!(Test-Path -LiteralPath $ico)){throw 'Missing named instance icon'}
        $replace.Invoke($null,@([string]$pin,[string]$oldExe,$true))
        if((Get-FileHash -LiteralPath $pin).Hash -ne $savedHash){throw 'Previous pin changed'}
    }
    $settingsBranch='Software\cnw-search-test-'+[Guid]::NewGuid().ToString('N')
    $rf=$type.GetField('Paths',$flags);$previousPath=$rf.GetValue($null)
    try{
        $rf.SetValue($null,('HKEY_CURRENT_USER\'+$settingsBranch))
        if($rf.GetValue($null) -ne ('HKEY_CURRENT_USER\'+$settingsBranch)){throw 'Must isolate settings'}
        $managedApp=$type.GetMethod('ById',$flags).Invoke($null,@('everything'))
        [void]$dark.GetMethod('InstallAt',$flags).Invoke($null,@([string]$oldExe,$true,$dirs))
        if($type.GetMethod('Locate',$inst).Invoke($managedApp,@([string]$oldExe)) -ne $managed){throw 'Did not select 1.5'}
        if($shell.CreateShortcut($pin).IconLocation -notlike '*white.ico,*'){throw 'Previous color was not transferred'}
        if($dark.GetProperty('Previous',$flags).GetValue($null,$null) -ne $oldExe){throw 'Missing previous version'}
        [void]$dark.GetMethod('RestoreAt',$flags).Invoke($null,@([string]$pin))
        if($type.GetMethod('Locate',$inst).Invoke($managedApp,@($managed)) -ne $oldExe){throw 'Wrong restored version'}
        if((Get-FileHash -LiteralPath $pin).Hash -ne $savedHash){throw 'Pin rollback'}
        $profileHash=(Get-FileHash -LiteralPath $pref).Hash
        $custom=Join-Path $folder 'my-settings.txt'
        [IO.File]::WriteAllText($custom,'preserve')
        [void]$dark.GetMethod('InstallAt',$flags).Invoke($null,@([string]$oldExe,$true,$dirs))
        [void]$dark.GetMethod('RemoveAt',$flags).Invoke($null,@($dirs,[string]$oldExe))
        if((Test-Path -LiteralPath $managed) -or (Test-Path -LiteralPath $generated) -or (Test-Path -LiteralPath (Join-Path $folder 'Everything.lng'))){throw 'Unexpected portable leftovers'}
        if(!(Test-Path -LiteralPath $oldExe) -or [IO.File]::ReadAllText($custom) -ne 'preserve' -or
            (Get-FileHash -LiteralPath $pin).Hash -ne $savedHash -or (Get-FileHash -LiteralPath $pref).Hash -ne $profileHash){throw 'Unrelated file changed'}
        [void]$dark.GetMethod('InstallAt',$flags).Invoke($null,@([string]$oldExe,$true,$dirs))
        if($shell.CreateShortcut($generated).IconLocation -notlike '*white.ico,*'){throw 'Reinstalled color'}
        [void]$dark.GetMethod('RestoreAt',$flags).Invoke($null,@([string]$pin))
        'PASS portable uninstall and reinstall with original settings, pin, color, unrelated files and previous EXE intact'
    }finally{
        $rf.SetValue($null,$previousPath)
        [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($settingsBranch,$false)
    }
    $prior=$shell.CreateShortcut($pin);$prior.Arguments='-search "keep"';$prior.Save()
    try{$replace.Invoke($null,@([string]$pin,[string]$oldExe,$false));throw 'Modified pin accepted'}
    catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    if($shell.CreateShortcut($pin).Arguments -ne '-search "keep"'){throw 'Custom arguments changed'}
    'PASS signed Everything 1.5, dark profile and preferences, isolated pin and Start links, blue/outline, exact rollback and argument safeguard'
    $options=$asm.GetType('Clicknwin.ExplorerOptions')
    $transparent=$options.GetMethod('Transparent',$flags).Invoke($null,$null)
    $stream=[IO.MemoryStream]::new($transparent)
    try{
        $frames=[Windows.Media.Imaging.IconBitmapDecoder]::new($stream,0,1).Frames
        if($frames.Count -ne 43){throw 'Overlay frames'}
        foreach($frame in $frames){
            $image=[Windows.Media.Imaging.FormatConvertedBitmap]::new($frame,[Windows.Media.PixelFormats]::Bgra32,$null,0)
            $stride=4*$image.PixelWidth
            $bytes=[byte[]]::new($stride*$image.PixelHeight)
            $image.CopyPixels($bytes,$stride,0)
            $center=[int]($image.PixelWidth/2)
            for($y=$center-2;$y -lt $center+2;$y++){
                for($x=$center-2;$x -lt $center+2;$x++){
                    $alpha=$y*$stride+$x*4+3
                    if($bytes[$alpha] -ne 2){throw 'Unexpected alpha marker'}
                    $bytes[$alpha]=0
                }
            }
            for($i=3;$i -lt $bytes.Length;$i+=4){if($bytes[$i] -ne 0){throw 'Visible overlay pixel'}}
        }
    }finally{$stream.Dispose()}
    $branch='Software\cnw-overlay-test-'+[Guid]::NewGuid().ToString('N')
    $key=[Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($branch+'\Shell')
    $backup=[Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($branch+'\Backup')
    $method=$options.GetMethod('Change',$flags)
    try{
        $method.Invoke($null,@($key,$backup,$ico,$true))
        if($key.GetValue('29') -ne $ico+',0'){throw 'No overlay'}
        $method.Invoke($null,@($key,$backup,$ico,$false))
        if($null -ne $key.GetValue('29')){throw 'Expected no value'}
        $old='%SystemRoot%\Some.dll,10'
        $key.SetValue('29',$old,[Microsoft.Win32.RegistryValueKind]::ExpandString)
        $method.Invoke($null,@($key,$backup,$ico,$true))
        $method.Invoke($null,@($key,$backup,$ico,$true))
        $method.Invoke($null,@($key,$backup,$ico,$false))
        if($key.GetValue('29',$null,1) -ne $old -or $key.GetValueKind('29') -ne 'ExpandString'){throw 'ExpandString lost'}
        $key.SetValue('29','external')
        try{$method.Invoke($null,@($key,$backup,$ico,$false));throw 'External value overwritten'}
        catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
        if($key.GetValue('29') -ne 'external'){throw 'External change'}
    }finally{
        $key.Dispose();$backup.Dispose()
        [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($branch)
    }
    'PASS transparent overlay, all 43 frames, registry absence, expandable previous value and conflict handling in isolated hive'
    $disk=$asm.GetType('Clicknwin.DiskMaintenance')
    $volumes=$disk.GetMethod('Ready',$flags).Invoke($null,$null)
    $validate=$disk.GetMethod('Validate',$flags)
    foreach($vol in $volumes){
        foreach($mode in 'check','fix','schedule'){
            $ticket=$vol.GetType().GetMethod('Ticket',$inst).Invoke($vol,@($mode))
            $request=[object[]]@($ticket,$null)
            $result=$validate.Invoke($null,$request)
            if($request[1] -ne $mode -or $result.GetType().GetField('Id',$inst).GetValue($result) -ne $vol.GetType().GetField('Id',$inst).GetValue($vol)){throw 'Disk mismatch'}
        }
    }
    foreach($bad in 'volume-check-C-this-is-invalid','volume-fix-C-00000000000000000000000000000000'){
        try{[void]$validate.Invoke($null,@($bad,$null));throw 'Invalid volume accepted'}
        catch{if($_.Exception.GetBaseException() -isnot [IO.IOException] -and $_.Exception.GetBaseException() -isnot [ArgumentException]){throw}}
    }
    $repair=$disk.GetMethod('RepairResult',$flags)
    if($repair.Invoke($null,@('Q:',1,$true)) -notlike '*следующей*'){throw 'Scheduled repair'}
    try{[void]$repair.Invoke($null,@('Q:',1,$false));throw 'Unexpected deferred repair'}catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    "PASS $($volumes.Length) volume identities, check/fix/schedule tickets and simulated repair results. No CHKDSK invoked."
    $portable=$asm.GetType('Clicknwin.PortableApps')
    $exeField=$platform.GetField('Exe',$flags);$previousFile=$exeField.GetValue($null)
    try{
        $exeField.SetValue($null,[string]($base+'\clicknwin.exe'))
        [void][IO.Directory]::CreateDirectory($base+'\Portable')
        $testExe=$base+'\Portable\Everything64.exe'
        [IO.File]::WriteAllBytes($testExe,[byte[]]@(1,2))
        $search=$type.GetMethod('ById',$flags).Invoke($null,@('everything'))
        $found=$portable.GetMethod('Find',$flags).Invoke($null,@($search))
        if($found -ne $testExe){throw 'Portable path'}
    }finally{$exeField.SetValue($null,$previousFile)}
    'PASS portable Everything64 location without running the executable'
    $ids=@('translate','beam','firefox','edge','chrome','cent','quicklook','everything','ttb')
    $recs=$ids|Where-Object {$asm.GetType('Clicknwin.Shell').GetMethod('SuggestedProgram',$flags).Invoke($null,@([string]$_))}
    if(($recs -join ',') -ne 'translate,beam,firefox'){throw 'Program recommendations'}
    'PASS preset includes both author apps and one browser'
}finally{
    $root.SetValue($null,$saved);$startup.SetValue($null,$originalStartup)
    $resolved=[IO.Path]::GetFullPath($base)
    if($resolved -eq $base -and [IO.Path]::GetDirectoryName($resolved) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($resolved) -match '^cnw-test-[a-f0-9]{32}$'){
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
