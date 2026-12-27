param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore,System.Management
$a=[Reflection.Assembly]::LoadFrom($Exe)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic'
$ct=[Threading.CancellationToken]::None
$g=[Guid]::NewGuid().ToString('N')
$root=[IO.Path]::Combine([IO.Path]::GetTempPath(),('clicknwin-case-'+$g))
$local=[IO.Path]::Combine($root,'Local')
$roaming=[IO.Path]::Combine($root,'Roaming')
$startup=[IO.Path]::Combine($root,'Startup')
$prefix='Software\clicknwin\Tests\'+$g
$key=[Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($prefix)
$type=$a.GetType('Clicknwin.StartupList')
$user=$type.GetField('User',$st)
$folder=$type.GetField('Folder',$st)
$oldUser=$user.GetValue($null);$oldPath=$folder.GetValue($null)
$cache=$a.GetType('Clicknwin.CacheSweep')
$guard=[IO.Path]::Combine($root,'outside')
$junction=[IO.Path]::Combine($local,'D3DSCache','link')
$paths=[Collections.Generic.List[string]]::new()
function SeedTestFile($name,$age=9){
    $path=[IO.Path]::Combine($root,$name)
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    [IO.File]::WriteAllText($path,'test')
    [IO.File]::SetLastWriteTimeUtc($path,[DateTime]::UtcNow.AddDays(-$age))
    [IO.File]::SetCreationTimeUtc($path,[DateTime]::UtcNow.AddDays(-$age))
    $paths.Add($path)
    return $path
}
function TestField($item,$name){$item.GetType().GetField($name,$ins).GetValue($item)}
try{
    $eligible=SeedTestFile 'Local\Temp\old.tmp'
    $recent=SeedTestFile 'Local\Temp\recent.tmp' 1
    $document=SeedTestFile 'Local\Temp\notes.txt'
    $changed=SeedTestFile 'Local\Temp\changed.temp'
    $locked=SeedTestFile 'Local\Temp\locked.tmp'
    $shader=SeedTestFile 'Local\D3DSCache\shader.bin'
    $other=SeedTestFile 'outside\do-not-remove.bin'
    $history=SeedTestFile 'Local\Google\Chrome\User Data\Default\History'
    $secret=SeedTestFile 'Local\Google\Chrome\User Data\Default\Network\Cookies'
    $chromium=SeedTestFile 'Local\Google\Chrome\User Data\Default\Cache\Cache_Data\entry'
    $firefox=SeedTestFile 'Local\Mozilla\Firefox\Profiles\unique\cache2\entries\0001'
    $prefs=SeedTestFile 'Roaming\discord\Local Storage\leveldb\test.log'
    $image=SeedTestFile 'Roaming\discord\Cache\image'
    [void](New-Item -ItemType Junction -Path $junction -Target $guard)
    $epic=SeedTestFile 'Local\EpicGamesLauncher\Saved\webcache_4391\Cache\Cache_Data\entry'
    $keepEpic=SeedTestFile 'Local\EpicGamesLauncher\Saved\webcache_4391\Local Storage\leveldb\account'
    $save=SeedTestFile 'Local\EpicGamesLauncher\Saved\SaveGames\slot.game'
    $steam=SeedTestFile 'Local\Steam\htmlcache\Default\GPUCache\data_1'
    $report=SeedTestFile 'Local\Microsoft\Windows\WER\ReportArchive\app\Report.wer'
    $pending=SeedTestFile 'Local\Microsoft\Windows\WER\ReportQueue\app\Report.wer'
    $dump=SeedTestFile 'Local\CrashDumps\sample.dmp'
    $clip=SeedTestFile 'Roaming\Adobe\Common\Media Cache Files\preview.pek'
    $clipOriginal=SeedTestFile 'Roaming\Adobe\Common\Media Cache Files\film.mp4'
    $extra=SeedTestFile 'Local\Temp\dd_setup.log'
    $arch=SeedTestFile 'Local\Temp\user.zip'
    $state=SeedTestFile 'Local\Packages\Test\TempState\old.cache'
    $doc=SeedTestFile 'Local\Packages\Test\TempState\letter.docx'
    $miro=SeedTestFile 'Roaming\RealtimeBoard\Cache\Cache_Data\image'
    $miroDB=SeedTestFile 'Roaming\RealtimeBoard\IndexedDB\session'
    $editor=SeedTestFile 'Roaming\Windsurf\Code Cache\js\entry'
    $editorPrefs=SeedTestFile 'Roaming\Windsurf\User\settings.json'
    $thunder=SeedTestFile 'Local\Thunderbird\Profiles\p\cache2\entries\0001'
    $mail=SeedTestFile 'Local\Thunderbird\Profiles\p\Mail\Inbox'
    $outlook=SeedTestFile 'Local\Microsoft\Olk\EBWebView\Profile 8\GPUCache\data_1'
    $outlookData=SeedTestFile 'Local\Microsoft\Olk\EBWebView\Profile 8\Service Worker\CacheStorage\offline'
    $github=SeedTestFile 'Roaming\GitHub Desktop\DawnWebGPUCache\one'
    $browser=SeedTestFile 'Local\Spotify\Browser\Cache\Cache_Data\dummy'
    $music=SeedTestFile 'Local\Spotify\Data\offline'
    $cookies=SeedTestFile 'Local\Spotify\Browser\Network\Cookies'
    $ani=SeedTestFile 'Roaming\anilibrix\GPUPersistentCache\data'
    $notes=SeedTestFile 'Roaming\Logseq\IndexedDB\graph'
    $logCache=SeedTestFile 'Roaming\Logseq\GPUCache\data'
    $otherApp=SeedTestFile 'Roaming\Unknown App\Cache\Cache_Data\private'
    $beta=SeedTestFile 'Local\Google\Chrome Beta\User Data\Default\Cache\Cache_Data\a'
    $items=$cache.GetMethod('Inspect',$st).Invoke($null,@($local,$roaming,$ct))
    $map=@{}
    foreach($entry in $items){$map[(TestField $entry 'Id')]=$entry}
    foreach($id in 'firefox','chrome','discord','shader','temp'){
        $files=TestField $map[$id] 'Files'
        $count=if($id -eq 'temp'){3}else{1}
        if($files.Count -ne $count){throw ('Unexpected files: '+$id)}
        foreach($file in $files){if(!$file.Path.StartsWith($root+'\') -or $file.Path -notin $eligible,$changed,$locked,$shader,$chromium,$firefox,$image){throw 'Scope'}}
    }
    $expectedExtra=@{'spotify'=$browser;'ani'=$ani;'logseq'=$logCache;'miro'=$miro;'windsurf'=$editor;'github'=$github;'thunderbird'=$thunder;'outlook'=$outlook;'chromebeta'=$beta;'epic'=$epic;'steam'=$steam;'reports'=$report;'dumps'=$dump;'adobe'=$clip;'temp-extra'=$extra;'app-temp'=$state}
    foreach($id in $expectedExtra.Keys){
        $files=TestField $map[$id] 'Files'
        if($files.Count -ne 1 -or $files[0].Path -ne $expectedExtra[$id]){throw ('Extra scope '+$id)}
    }
    foreach($item in $items){foreach($file in (TestField $item 'Files')){if(!$file.Path.StartsWith($root+'\')){throw 'Wrong test root'}}}
    foreach($item in $items){foreach($file in (TestField $item 'Files')){
        if($file.Path -in $miroDB,$editorPrefs,$mail,$outlookData,$otherApp,$music,$cookies,$notes){throw 'Private data in cleanup'}
    }}
    'PASS selected browser, WebView2, mail and editor caches, no local data'
    $downloads=[IO.Path]::Combine($root,'Downloads')
    $oldDownload=SeedTestFile 'Downloads\old.exe' 60
    [IO.File]::SetCreationTimeUtc($oldDownload,[DateTime]::UtcNow.AddDays(-60))
    $newDownload=SeedTestFile 'Downloads\fresh.jpg' 60
    [IO.File]::SetCreationTimeUtc($newDownload,[DateTime]::UtcNow)
    $incomplete=SeedTestFile 'Downloads\fresh.msi.crdownload'
    $partial=SeedTestFile 'Downloads\fresh.msi'
    $part=SeedTestFile 'Downloads\fresh.msi.part'
    $folderFile=SeedTestFile 'Downloads\project\notes.md'
    $scan=$cache.GetMethod('ScanDownloads',$st)
    $d=$scan.Invoke($null,@($downloads,$ct))
    $files=TestField $d 'Files'
    if(!(TestField $d 'Manual') -or $files.Count -ne 2){throw 'Unexpected download scope'}
    $old=(@($files|Where-Object Path -eq $oldDownload)[0]).PSObject.BaseObject
    $new=(@($files|Where-Object Path -eq $newDownload)[0]).PSObject.BaseObject
    $age=$cache.GetMethod('OlderDownload',$st)
    $cutoff=[datetime]::UtcNow.AddDays(-30)
    if(!$age.Invoke($null,@($old,$cutoff)) -or $age.Invoke($null,@($new,$cutoff))){throw 'Check both creation and modification'}
    $candidate=$cache.GetMethod('CanRecycle',$ins)
    if(!$candidate.Invoke($d,(,$old))){throw 'Missing download'}
    $guarded=$false
    try{$cache.GetMethod('Execute',$ins).Invoke($d,@($ct,$null))|Out-Null}catch{$guarded=$_.Exception.GetBaseException() -is [InvalidOperationException]}
    if(!$guarded){throw 'Personal files may reach cache deletion'}
    $busy=[IO.File]::Open($oldDownload,'Open','Read','None')
    try{if($candidate.Invoke($d,(,$old))){throw 'Locked download'}}finally{$busy.Dispose()}
    [IO.File]::AppendAllText($oldDownload,'modified')
    if($candidate.Invoke($d,(,$old))){throw 'Changed download'}
    $late=SeedTestFile 'Downloads\late.txt'
    if($files.Count -ne 2 -or $files.Path -contains $late){throw 'Added after scan'}
    # Use fixtures even on systems with a real, busy or inaccessible bin.
    $ids=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    [void]$ids.Add('fixture')
    $snapshot=$a.GetType('Clicknwin.BinSnapshot',$true).GetConstructors($ins)[0].Invoke([object[]]@($ids,[long]4096))
    $review=$cache.GetMethod('RecycleScan',$st)
    $bin=$review.Invoke($null,(,$snapshot))
    if(!(TestField $bin 'Manual') -or (TestField $bin 'Skipped') -ne 0 -or (TestField $bin 'BinCount') -ne 1 -or (TestField $bin 'Size') -ne 4096){throw 'Recycle Bin preview failed'}
    $unknown=$review.Invoke($null,(,$null))
    if(!(TestField $unknown 'Manual') -or (TestField $unknown 'Skipped') -ne 1 -or (TestField $unknown 'BinCount') -ne 0){throw 'Unavailable bin should be skipped'}
    $order=$cache.GetProperty('CleanOrder',$ins)
    if($order.GetValue($bin,$null) -ge $order.GetValue($d,$null)){throw 'Must empty bin before downloads'}
    $sink=[Activator]::CreateInstance($a.GetType('Clicknwin.RecycleFile+Guard'))
    if($sink.PreDeleteItem(0,[IntPtr]::Zero) -ge 0 -or $sink.PreDeleteItem(128,[IntPtr]::Zero) -ne 0){throw 'Unsafe shell delete'}
    'PASS opt-in Downloads and Recycle Bin, age, cancellation guard, lock and snapshot protections'
    'PASS extended caches, games, archives, reports, media and app data exclusions'
    'PASS cache scope, profiles, junction, history and cookies'
    [IO.File]::AppendAllText($changed,'changed')
    $added=SeedTestFile 'Local\Temp\later.tmp'
    $lock=[IO.File]::Open($locked,'Open','Read','None')
    try{
        $clean=$cache.GetMethod('Clean',$ins)
        $result=$cache.GetMethod('Execute',$ins).Invoke($map['temp'],@($ct,$null))
        if((TestField $result 'Removed') -ne 1 -or (TestField $result 'Left') -ne 2 -or $result.GetType().GetProperty('Done',$ins).GetValue($result)){throw 'Invalid partial result'}
        [void]$clean.Invoke($map['shader'],@($ct))
        $cache.GetField('Busy',$ins).SetValue($map['chrome'],$true)
        [void]$clean.Invoke($map['chrome'],@($ct))
    }finally{$lock.Dispose()}
    foreach($p in $paths){
        if([IO.File]::Exists($p) -eq ($p -in $eligible,$shader)){throw ('Wrong result: '+$p)}
    }
    'PASS actual removal in test tree, changed, busy, locked, unrelated and new files kept'
    # Redirect the handler profile into the test key and replace cleanmgr with a callback.
    $native=$a.GetType('Clicknwin.WindowsCleanup')
    $handlers=$native.GetField('Names',$st).GetValue($null)
    $registry=$key.CreateSubKey('Handlers')
    $mockKeys=@{}
    foreach($handler in (@($handlers)+@('DownloadsFolder','Recycle Bin','Windows Defender','Other'))){
        $testKey=$registry.CreateSubKey($handler)
        $testKey.SetValue('StateFlags0651',2)
        $mockKeys[$handler]=$testKey
    }
    try{
        $callback=[Func[int,int]]{
            param($number)
            if($number -lt 2000 -or $number -gt 8999){return 9}
            foreach($handler in $mockKeys.Keys){
                $value=$mockKeys[$handler].GetValue('StateFlags'+$number)
                if($handler -in $handlers[0],$handlers[4],$handlers[6]){
                    if($value -ne 2){return 8}
                }elseif($null -ne $value){return 7}
            }
            return 0
        }
        $profileMethod=$native.GetMethod('WithProfile',$st)
        [void]$profileMethod.Invoke($null,@($registry,81,$callback))
        try{[void]$profileMethod.Invoke($null,@($registry,1,([Func[int,int]]{param($number) return 7})));throw 'Failure not detected'}catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
        try{[void]$profileMethod.Invoke($null,@($registry,4096,$callback));throw 'Unknown handler'}catch{if($_.Exception.GetBaseException() -isnot [ArgumentException]){throw}}
        foreach($k in $mockKeys.Values){if($k.ValueCount -ne 1 -or $k.GetValue('StateFlags0651') -ne 2){throw 'Profile not restored'}}
    }finally{foreach($k in $mockKeys.Values){$k.Dispose()};$registry.Dispose()}
    'PASS cleanmgr isolated allowlist, simulated success and failure, existing profile preserved'
    $user.SetValue($null,$key);$folder.SetValue($null,$startup)
    if($user.GetValue($null).Name -ne $key.Name -or $folder.GetValue($null) -ne $startup){throw 'Isolation'}
    [void][IO.Directory]::CreateDirectory($startup)
    $reg=$key.CreateSubKey('Software\Microsoft\Windows\CurrentVersion\Run')
    $app=[IO.Path]::Combine([IO.Path]::GetDirectoryName($Exe),'Source','Libraries','Softbeam.exe')
    if(![IO.File]::Exists($app)){$app=$Exe}
    $name='ClicknwinTest'+$g
    $command='"'+$app+'" --tray'
    $reg.SetValue($name,$command)
    $registryItems=$type.GetMethod('RegistryItems',$st)
    $container=[Collections.Generic.List[object]].Assembly.GetType('System.Collections.Generic.List' + [char]96 + '1').MakeGenericType($a.GetType('Clicknwin.StartupRow'))
    $change=$type.GetMethod('Change',$st)
    foreach($expected in $true,$false,$true){
        $list=[Activator]::CreateInstance($container)
        $registryItems.Invoke($null,@($list,$key,$false))
        if($list.Count -ne 1 -or (TestField $list[0] 'On') -ne $expected){throw 'Startup state'}
        if($expected -and $reg.GetValue($name) -ne $command){throw 'Command changed'}
        if($expected -and $checksDone){break}
        [void]$change.Invoke($null,@($list[0],(!$expected)))
        $checksDone=$true
    }
    $removed=$type.GetField('Removed',$st)
    $prevRemoved=$removed.GetValue($null)
    $removed.SetValue($null,[IO.Path]::Combine($root,'removed'))
    $profile=[IO.Path]::Combine($root,'states.xml')
    $paths.Add($profile)
    $type.GetMethod('ExportProfile',$st).Invoke($null,@($profile,$list.ToArray()))
    $imported=$type.GetMethod('ReadProfile',$st).Invoke($null,@($profile))
    if($imported.Count -ne 1){throw 'Profile'}
    $token=$type.GetMethod('RemoveEntry',$st).Invoke($null,@($list[0]))
    if($reg.GetValue($name)){throw 'Still present'}
    [void]$type.GetMethod('RestoreEntry',$st).Invoke($null,@($token))
    if($reg.GetValue($name) -ne $command){throw 'Not restored'}
    $lnk=[IO.Path]::Combine($startup,[IO.Path]::GetFileNameWithoutExtension($app)+'.lnk')
    $paths.Add($lnk)
    $candidate=$type.GetMethod('Candidate',$st).Invoke($null,@($app))
    $programType=$a.GetType('Clicknwin.TrayApp')
    $direct=$a.GetType('Clicknwin.DirectInstall')
    $programs=@($a.GetType('Clicknwin.ProgramProfiles').GetMethod('CatalogApps',$st).Invoke($null,$null) | Where-Object {(TestField $_ 'Id') -ne 'find'})
    $sources=@{beam='embedded';translate='github';bin='majorgeeks';ear='msstore';monitor='msstore';quicklook='msstore';rgb='direct';firefox='direct';chrome='direct';edge='direct';cent='direct'}
    foreach($program in $programs){
        $id=TestField $program 'Id'
        $route=$sources[$id]
        if(!$route -or $programType.GetMethod('Route',$ins).Invoke($program,@($true)) -ne $route){throw "Wrong route $id"}
        $fallback=if($route -eq 'winget'){'direct'}elseif($route -eq 'msstore'){'store-page'}else{$route}
        if($programType.GetMethod('Route',$ins).Invoke($program,@($false)) -ne $fallback){throw "Missing fallback $id"}
        if($fallback -eq 'direct' -and !$direct.GetMethod('Url',$st).Invoke($null,@($id)).StartsWith('https://')){throw "Not HTTPS $id"}
        if($route -eq 'msstore' -and (TestField $program 'Package') -notmatch '^[A-Z0-9]{12}$'){throw "Store product $id"}
        $sources.Remove($id)
    }
    if($sources.Count){throw 'Missing installer'}
    'PASS 11 program routes, with and without WinGet'
    $store=$key.CreateSubKey('DemoPackage')
    $toggle=$type.GetMethod('SetPackageState',$st)
    $store.SetValue('State',0)
    $toggle.Invoke($null,@($store,$false,$true))
    if($store.GetValue('State') -ne 2 -or $store.GetValue('UserEnabledStartupOnce') -ne 1){throw 'Package on'}
    $toggle.Invoke($null,@($store,$true,$false))
    if($store.GetValue('State') -ne 1 -or $store.GetValue('LastDisabledTime') -le 0){throw 'Package off'}
    foreach($code in 3,4,8){
        $store.SetValue('State',[int]$code)
        try{$toggle.Invoke($null,@($store,$false,$true));throw 'Policy was ignored'}
        catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
        if($store.GetValue('State') -ne $code){throw 'Policy changed'}
    }
    $store.SetValue('State',1);$store.Dispose()
    $readonly=$key.OpenSubKey('DemoPackage',$false)
    try{
        $denied=$false
        try{$toggle.Invoke($null,@($readonly,$false,$true))}catch{$denied=$true}
        if(!$denied -or $readonly.GetValue('State') -ne 1){throw 'Read-only package'}
    }finally{$readonly.Dispose()}
    'PASS packaged startup 0 -> 2 -> 1, policy and read-only state rejected'
    $method=$type.GetMethod('AddApp',$st)
    [void]$method.Invoke($null,@($candidate,'Run'))
    if($reg.GetValue([IO.Path]::GetFileNameWithoutExtension($app)) -ne ('"'+$app+'"')){throw 'Wrong Run command'}
    try{[void]$method.Invoke($null,@($candidate,'Run'));throw 'Replaced existing Run'}
    catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    'PASS add to Run and name conflict'
    if([type]::GetTypeFromProgID('Schedule.Service')){
        $svc=New-Object -ComObject 'Schedule.Service'
        $svc.Connect()
        $definition=$svc.NewTask(0)
        $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        $type.GetMethod('ConfigureTask',$st).Invoke($null,@($definition,[string]$sid,$candidate))
        if($definition.Principal.RunLevel -ne 0 -or $definition.Principal.LogonType -ne 3 -or $definition.Settings.Hidden -or
            $definition.Triggers.Count -ne 1 -or $definition.Triggers.Item(1).Type -ne 9 -or
            $definition.Actions.Count -ne 1 -or $definition.Actions.Item(1).Path -ne $app){throw 'Task mismatch'}
        'PASS interactive logon definition, no task registered'
    }
    [void]$type.GetMethod('AddShortcut',$st).Invoke($null,@($candidate))
    if(![IO.File]::Exists($lnk)){throw 'Add EXE'}
    $shortcutList=[Activator]::CreateInstance($container)
    $type.GetMethod('Shortcuts',$st).Invoke($null,@($shortcutList,$startup,$key))
    if($shortcutList.Count -ne 1 -or !$type.GetMethod('CanRemove',$st).Invoke($null,@($shortcutList[0]))){throw 'Shortcut list'}
    $token=$type.GetMethod('RemoveEntry',$st).Invoke($null,@($shortcutList[0]))
    if([IO.File]::Exists($lnk)){throw 'Did not remove shortcut'}
    [void]$type.GetMethod('RestoreEntry',$st).Invoke($null,@($token))
    if(![IO.File]::Exists($lnk)){throw 'Did not restore shortcut'}
    $original=[IO.Path]::Combine($root,'Example.lnk')
    $copy=[IO.Path]::Combine($startup,'Example.lnk')
    $paths.Add($original);$paths.Add($copy)
    [IO.File]::Copy($lnk,$original)
    $candidate=$type.GetMethod('Candidate',$st).Invoke($null,@($original))
    [void]$type.GetMethod('AddShortcut',$st).Invoke($null,@($candidate))
    if([Convert]::ToBase64String([IO.File]::ReadAllBytes($copy)) -cne [Convert]::ToBase64String([IO.File]::ReadAllBytes($original))){throw 'LNK copy'}
    try{[void]$type.GetMethod('AddShortcut',$st).Invoke($null,@($candidate));throw 'Duplicate not refused'}catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    'PASS startup EXE, LNK, duplicate, XML, delete and undo for personal Run and shortcut'
    $reg.SetValue($name,$command+' changed')
    try{[void]$change.Invoke($null,@($list[0],$false));throw 'Stale command accepted'}catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
    'PASS startup toggle, restoration and conflict detection in temporary registry'
}finally{
    if($removed){$removed.SetValue($null,$prevRemoved)}
    if($reg){$reg.Dispose()}
    $user.SetValue($null,$oldUser);$folder.SetValue($null,$oldPath)
    $key.Dispose();[Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($prefix,$false)
    if([IO.Directory]::Exists($junction) -and ([IO.File]::GetAttributes($junction) -band [IO.FileAttributes]::ReparsePoint)){
        [IO.Directory]::Delete($junction,$false)
    }
    foreach($path in $paths){
        if([IO.Path]::GetFullPath($path).StartsWith($root+'\') -and [IO.File]::Exists($path)){[IO.File]::Delete($path)}
    }
    if([IO.Directory]::Exists($root) -and ![IO.Directory]::Exists($junction)){
        $dirs=[IO.Directory]::GetDirectories($root,'*','AllDirectories') |Sort-Object Length -Descending
        foreach($d in $dirs){if($d.StartsWith($root+'\')){[IO.Directory]::Delete($d,$false)}}
        [IO.Directory]::Delete($root,$false)
    }
}
