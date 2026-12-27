param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Xaml,System.IO.Compression
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,NonPublic,Public'
$base=Join-Path ([IO.Path]::GetTempPath()) ('cnw-test-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($base)
$platform=$asm.GetType('Clicknwin.Platform')
$art=$asm.GetType('Clicknwin.ShortcutArt')
$type=$asm.GetType('Clicknwin.TrayApp')
$root=$platform.GetField('UserStore',$flags);$saved=$root.GetValue($null)
$root.SetValue($null,$base)
try{
    if($root.GetValue($null) -ne $base){throw 'Isolation'}
    if($asm.GetManifestResourceNames() -match 'TranslucentTB'){throw 'Unexpected third-party taskbar payload'}
    'PASS no external taskbar installer or executable'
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
        foreach($tone in 'blue','mint','violet','rose','amber','gray','white','mono'){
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
        if(!(Get-ChildItem -LiteralPath "$base\Start\Click’n’Win" -Filter '*.lnk')){throw 'No Start shortcut'}
        [void]$art.GetMethod('ApplyAt',$flags).Invoke($null,@($info,'blue',$true,$dirs,[string]$ini))
        if(Get-ChildItem -LiteralPath "$base\Start\Click’n’Win" -Filter '*.lnk'){throw 'Start shortcut not removed'}
        "PASS $id, 6 colors, white outline and filled monochrome, 10 ICO sizes, arguments preserved, exact restore and Start shortcut"
    }
    if($asm.GetManifestResourceNames() -contains 'Everything.zip'){throw 'Legacy search still embedded'}
    $catalog=$asm.GetType('Clicknwin.ProgramProfiles').GetMethod('CatalogApps',$flags).Invoke($null,$null)
    $names=@($catalog | ForEach-Object {$type.GetField('Id',$inst).GetValue($_)})
    if('find' -notin $names -or 'everything' -in $names){throw 'Search catalog'}
    'PASS integrated search replaces the installer without bundling Everything'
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
            for($i=3;$i -lt $bytes.Length;$i+=4){if($bytes[$i] -ne 1){throw 'Invalid overlay alpha'}}
        }
    }finally{$stream.Dispose()}
    $branch='Software\cnw-overlay-test-'+[Guid]::NewGuid().ToString('N')
    $key=[Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($branch+'\Shell')
    $backup=[Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($branch+'\Backup')
    $ico="$base\overlay.ico"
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
        $caseRoot=Join-Path $base 'LocationTest'
        $exeField.SetValue($null,[string]($caseRoot+'\clicknwin.exe'))
        [void][IO.Directory]::CreateDirectory($caseRoot+'\Portable')
        $testExe=$caseRoot+'\Portable\Everything64.exe'
        [IO.File]::WriteAllBytes($testExe,[byte[]]@(1,2))
        $search=$type.GetMethod('ById',$flags).Invoke($null,@('everything'))
        $found=$portable.GetMethod('Find',$flags).Invoke($null,@($search))
        if($found -ne $testExe){throw 'Portable path'}
    }finally{$exeField.SetValue($null,$previousFile)}
    'PASS portable Everything64 location without running the executable'
    $ids=@('translate','beam','firefox','edge','chrome','cent','quicklook','everything','find')
    $recs=$ids|Where-Object {$asm.GetType('Clicknwin.Shell').GetMethod('SuggestedProgram',$flags).Invoke($null,@([string]$_))}
    if(($recs -join ',') -ne 'translate,beam,firefox,find'){throw 'Program recommendations'}
    'PASS preset includes both author apps and one browser'
}finally{
    $root.SetValue($null,$saved);
    $resolved=[IO.Path]::GetFullPath($base)
    if($resolved -eq $base -and [IO.Path]::GetDirectoryName($resolved) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($resolved) -match '^cnw-test-[a-f0-9]{32}$'){
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
