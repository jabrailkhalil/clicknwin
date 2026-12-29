# Run in Windows PowerShell with a local Click'n'Win build. This check is entirely
# synthetic. It neither enumerates installed packages nor launches WinGet.
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,NonPublic'
$cat=$a.GetType('Clicknwin.PackageShelf')
$pkg=$a.GetType('Clicknwin.Packages')
$all=$cat.GetField('All',$flags).GetValue($null)
$idField=$cat.GetField('Id',$inst)
$source=$cat.GetProperty('Source',$inst)
$byId=$cat.GetMethod('ById',$flags)
$validate=$pkg.GetMethod('ValidPackageId',$flags)
$filter=$cat.GetMethod('Filter',$flags)
$seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$direct=@('app:shifrus','app:translate','app:beam','app:find','app:clicknwin')
foreach($p in $all){
    $id=$idField.GetValue($p)
    if(!$seen.Add($id)){throw "Duplicate ID $id"}
    if($direct -ccontains $id){
        if($validate.Invoke($null,@($id))){throw "Internal ID accepted as a WinGet argument: $id"}
    }elseif(!$validate.Invoke($null,@($id))){throw "Invalid ID $id"}
    if($byId.Invoke($null,@($id.ToLowerInvariant())) -ne $p){throw "Noncanonical lookup for $id"}
    $expected=if($id -cin 'Xynapse','XynapseLight','app:translate','app:beam','app:shifrus'){'GitHub'}elseif($id -cin $direct){'В комплекте'}elseif($id -clike 'msstore:*'){'Microsoft Store'}else{'WinGet'}
    if($source.GetValue($p) -cne $expected){throw "Source for $id"}
}
if($seen.Count -ne 262){throw 'Catalog size'}
foreach($p in $all){
    if($cat.GetField('Name',$inst).GetValue($p) -match ' \(.+\)$'){throw "Description leaked into title $($idField.GetValue($p))"}
}
if($cat.GetField('Name',$inst).GetValue($byId.Invoke($null,@('ShareX.ShareX'))) -cne 'ShareX'){throw 'ShareX title'}
$wasEar=$cat.GetMethod('KnownIds',$flags).Invoke($null,(,[string[]]@('File-New-Project.EarTrumpet','msstore:9NBLGGH516XP')))
if($wasEar.Count -ne 1 -or !$wasEar.Contains('msstore:9NBLGGH516XP')){throw 'EarTrumpet favorites migration'}
$featured=$a.GetType('Clicknwin.Shell').GetField('FeaturedPackages',$flags).GetValue($null)
$expectedFeatured=@('Valve.Steam','EpicGames.EpicGamesLauncher','Telegram.TelegramDesktop','Spotify.Spotify','msstore:9NKSQGP7F2NH','chen08209.FlClash','2dust.v2rayN','zed.rainxch.githubstore')
if($featured.Count -ne $expectedFeatured.Count -or (Compare-Object $expectedFeatured $featured -CaseSensitive)){throw 'Featured list missing a package or has duplicates'}
foreach($id in $featured){
    if(!$seen.Contains($id)){throw "Unknown featured ID $id"}
    $app=$a.GetType('Clicknwin.TrayApp').GetConstructors($inst)[0].Invoke(@(('catalog:'+$id),$id,'','apps','',$id,'',$null,$null,$null))
    $plan=$a.GetType('Clicknwin.InstallPlan').GetConstructors($inst)[0].Invoke(@($app,$true))
    $route=$plan.GetType().GetProperty('Primary',$inst).GetValue($plan)
    if($route -ne 'winget'){throw "Broken route for $id"}
    if($plan.GetType().GetProperty('Package',$inst).GetValue($plan) -cne $id){throw "Changed package $id"}
}
foreach($id in 'Xynapse','XynapseLight'){
    $app=$a.GetType('Clicknwin.TrayApp').GetConstructors($inst)[0].Invoke(@($id,$id,'','apps','',$null,'',$null,$null,$null))
    $plan=$a.GetType('Clicknwin.InstallPlan').GetConstructors($inst)[0].Invoke(@($app,$true))
    if($plan.GetType().GetProperty('Primary',$inst).GetValue($plan) -ne 'github'){throw "Wrong IDE route $id"}
}
'PASS clean app titles, EarTrumpet migration, exact featured IDs and sources'
$author=$filter.Invoke($null,@('','clickn.dev'))
if(@($author).Count -ne 7 -or $idField.GetValue(@($author)[0]) -cne 'app:shifrus'){throw 'Missing or misplaced author products'}
foreach($id in ($direct+@('Xynapse','XynapseLight'))){
    if($author -notcontains $byId.Invoke($null,@($id))){throw "Missing author entry $id"}
}
$edition=$cat.GetMethod('IdeEdition',$flags)
foreach($row in @(@('Xynapse Light (User)','XynapseLight'),@('XynapseLight 1.108.1','XynapseLight'),@('Xynapse (User)','Xynapse'),@('XynapseHelper',''))){
    if([string]$edition.Invoke($null,@($row[0])) -cne $row[1]){throw "Edition collision $row"}
}
$known=$cat.GetMethod('KnownIds',$flags).Invoke($null,(,[string[]]@('spotify.spotify','SPOTIFY.SPOTIFY','unknown',' msstore:9NKSQGP7F2NH','Xynapse','spotify.spotify --silent')))
if($known.Count -ne 2 -or @($known) -cnotcontains 'Spotify.Spotify' -or !$known.Contains('xynapse')){throw 'Favorite canonicalization and deduplication'}
foreach($bad in 'Xynapse ','Winget.Invalid --source test','https://invalid','msstore:123','msstore:9NKSQGP7F2NH.','-Foo.Bar',"Vendor.Test`n"){
    if($validate.Invoke($null,@($bad)) -or $byId.Invoke($null,@($bad))){throw "Invalid ID accepted: $bad"}
}
foreach($entry in @(
    @('7zip.7zip','Files','утилиты 7-zip'),
    @('Bitwarden.Bitwarden','Security','утилиты bitwarden'),
    @('REALiX.HWiNFO','Diagnostics','hwinfo'),
    @('Anomaly.OpenCode.Desktop','Development','opencode desktop'),
    @('OpenAI.ChatGPT','Development','chatgpt')
)){
    $package=$byId.Invoke($null,@($entry[0]))
    if(!$package -or @($filter.Invoke($null,@($entry[2],$entry[1]))) -notcontains $package){throw "Filter failed for $entry"}
}
'PASS 262 unique IDs, seven first-party products, canonical favorites, editions and sources'
$desktop=$cat.GetMethod('MatchDesktop',$flags)
function Assert-Identity([string]$Expected,[string]$Title,[string]$Publisher,[string]$Version='1.0',[string]$Key='Example',[string]$PackageId='',[string]$Feed=''){
    $p=$desktop.Invoke($null,@($PackageId,$Feed,$Key,$Title,$Publisher,$Version))
    $actual=if($p){$idField.GetValue($p)}else{''}
    if($actual -cne $Expected){throw "Expected '$Expected', got '$actual' for $Title / $Publisher / $Version / $Key / $PackageId / $Feed"}
}
Assert-Identity '7zip.7zip' '7-Zip 25.01 (x64)' 'Igor Pavlov'
Assert-Identity 'Mozilla.Firefox' 'Mozilla Firefox (x64 ru)' 'Mozilla'
Assert-Identity 'Mozilla.Firefox.ESR' 'Mozilla Firefox ESR (x64 en-US)' 'Mozilla'
Assert-Identity 'Microsoft.VisualStudioCode' 'Microsoft Visual Studio Code (User)' 'Microsoft Corporation'
Assert-Identity 'Microsoft.Edge' 'Microsoft Edge' 'Корпорация Майкрософт'
Assert-Identity 'Google.Chrome' 'Google Chrome' 'Google LLC'
Assert-Identity 'Guru3D.Afterburner' 'MSI Afterburner 4.6.6' 'MSI Co., LTD'
Assert-Identity 'Spotify.Spotify' 'Spotify' 'Spotify AB'
Assert-Identity '' 'Spotify Helper' 'Spotify AB' '1.0' 'Spotify'
Assert-Identity '' 'Mozilla Firefox Developer Edition' 'Mozilla' '1.0' 'Mozilla Firefox'
Assert-Identity '' 'Mozilla Firefox' 'Mozilla' '1.0' 'Example' '' 'OtherFeed'
Assert-Identity '' 'Mozilla Firefox' 'Mozilla' '1.0' 'Example' 'Google.Chrome' 'winget'
Assert-Identity '' 'Microsoft Windows Desktop Runtime - 8.0.17 (x86)' 'Microsoft' '8.0.17'
Assert-Identity '' 'Microsoft Windows Desktop Runtime - 8.0.17 (x64)' 'Microsoft' '9.0.1'
Assert-Identity 'Zoom.Zoom' 'Zoom Workplace' 'Zoom Communications, Inc.'
Assert-Identity 'Notepad++.Notepad++' 'Notepad++ (64-bit x64)' 'Don Ho' '8.0' 'Notepad++'
Assert-Identity 'Microsoft.DotNet.DesktopRuntime.10' 'Microsoft Windows Desktop Runtime - 10.0.12 (x64)' 'Microsoft Corporation' '10.0.12'
Assert-Identity 'Microsoft.VCRedist.2015+.x86' 'Microsoft Visual C++ 2015-2022 Redistributable (x86) - 14.50.37025' 'Microsoft Corporation' '14.50.37025'
Assert-Identity 'Microsoft.VCRedist.2015+.x64' 'Microsoft Visual C++ Redistributable (x64) - 14.51.37025' 'Microsoft Corporation' '14.51.37025'
Assert-Identity 'Python.Python.3.14' 'Python 3.14.2 (64-bit)' 'Python Software Foundation' '3.14.2'
Assert-Identity 'Anomaly.OpenCode.Desktop' 'OpenCode' 'OpenCode'
Assert-Identity 'Anomaly.OpenCode' 'OpenCode CLI' 'OpenCode'
Assert-Identity 'OpenJS.NodeJS.LTS' 'Node.js' 'Node.js Foundation' '22.0' 'Example' 'openjs.nodejs.lts' 'Microsoft.Winget.Source_8wekyb3d8bbwe'
Assert-Identity 'msstore:9NKSQGP7F2NH' 'WhatsApp' '' '1.2' 'Example' '9NKSQGP7F2NH' 'msstore'
Assert-Identity '' 'Node.js' 'Node.js Foundation'
Assert-Identity '' 'Python 3.13.2 (64-bit)' 'Python Software Foundation' '3.13.2'
Assert-Identity '' 'Python Launcher' 'Python Software Foundation'
Assert-Identity '' 'Google Chrome' 'Other vendor'
Assert-Identity '' 'Google Chrome Canary' 'Google LLC'
Assert-Identity '' 'Notepad' 'Don Ho'
Assert-Identity '' 'Microsoft Edge WebView2 Runtime' 'Microsoft Corporation'
Assert-Identity '' 'Mozilla Firefox' 'Mozilla' '1.0' 'Example' 'Mozilla.Firefox' 'Untrusted'
Assert-Identity '' 'Mozilla Firefox' 'Mozilla' '1.0' 'Example' 'Unknown.Program' 'winget'
Assert-Identity '' 'Mozilla Firefox' 'Mozilla' '1.0' 'Mozilla Firefox ESR'
Assert-Identity '' 'Microsoft Visual C++ 2010 Redistributable (x86)' 'Microsoft Corporation' '10.0.40219'
Assert-Identity '' 'Microsoft Windows Desktop Runtime - 7.0.12 (x64)' 'Microsoft Corporation' '7.0.12'
Assert-Identity '' 'Unknown utility' ''
'PASS exact desktop identities, localized publishers, editions, version families, conflicts and foreign sources'
$family=$cat.GetMethod('MatchFamily',$flags)
foreach($case in @(
    @('microsoft.windowsterminal_8wekyb3d8bbwe','Microsoft.WindowsTerminal'),
    @('40459File-New-Project.EarTrumpet_1sdd7yawvg6ne','msstore:9NBLGGH516XP'),
    @('OpenAI.Codex_2p2nqsd0c76g0','OpenAI.ChatGPT'),
    @('OpenAI.ChatGPT-Desktop_2p2nqsd0c76g0','msstore:9NT1R1C2HH7J'),
    @('5319275A.WhatsAppDesktop_cv1g1gvanyjgm','msstore:9NKSQGP7F2NH'),
    @('Mozilla.MozillaFirefox_gmpnhwe7bv608',''),
    @('Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe',''),
    @('Microsoft.WindowsTerminal_UnknownFamily','')
)){
    $p=$family.Invoke($null,@($case[0]))
    $id=if($p){$idField.GetValue($p)}else{''}
    if($id -cne $case[1]){throw "Store family mismatch $case"}
}
'PASS Store package families, ambiguous families ignored'
$check=$a.GetType('Clicknwin.ProgramUpdateInfo').GetMethod('PackagePresent',$flags)
$header='Name'.PadRight(20)+'Id'.PadRight(25)+'Version   Available Source'+"`r`n"+('-'*70)+"`r`n"
$row='Test'.PadRight(20)+'Vendor.Test'.PadRight(25)+'1.0       1.2       winget'
$short='名称'+' '*16+'ID'.PadRight(25)+'版本 可用'+"`r`n"+('-'*54)+"`r`n"+'测试'+' '*16+'Vendor.Test'.PadRight(25)+'1.0'
if(!$check.Invoke($null,@(($header+$row),'Vendor.Test','winget',$null))){throw 'WinGet presence'}
if(!$check.Invoke($null,@($short,'Vendor.Test','winget','1.0'))){throw 'Missing empty Available column'}
if(!$check.Invoke($null,@('9NKSQGP7F2NH 1.0 msstore','9NKSQGP7F2NH','msstore',$null))){throw 'Store presence'}
foreach($bad in 'Vendor.Test msstore','Vendor.Test unavailable','Failed to query Vendor.Test package','Error Vendor.Test 404','Vendor.Test 1.0','Vendor.Test 1.0 winge',($header+$row.Replace('winget','msstore')),($header+$row.Replace('Vendor.Test','Vendor.Next')),($header+$row+"`r`n"+$row),($header+$row.Replace('1.0','1.2')),'No packages found','Other.Vendor.Test 1.0'){
    if($check.Invoke($null,@($bad,'Vendor.Test','winget','1.0'))){throw "Unexpected exact match $bad"}
}
'PASS exact package and source verification, wide CJK columns and unprinted trailing cells'
$parse=$a.GetType('Clicknwin.ProgramUpdateInfo').GetMethod('Parse',$flags)
function New-Cell([string]$Text,[int]$Width){
    $wide=@($Text.ToCharArray()|Where-Object {[int]$_ -ge 0x3000}).Count
    return $Text.PadRight($Width-$wide)
}
foreach($labels in 'Name|Id|Version|Available|Source','Имя|ИД|Версия|Доступно|Источник',
    'Name|ID|Version|Verfügbar|Quelle','Nombre|Id|Versión|Disponible|Origen','Nom|ID|Version|Disponible|Source',
    '名称|ID|版本|可用|源','名稱|識別碼|版本|可用|來源','名前|ID|バージョン|利用可能|ソース',
    'Nome|ID|Versão|Disponível|Origem','Nome|Id|Versione|Disponibile|Origine','이름|장치 ID|버전|사용 가능|원본'){
    $fields=$labels.Split('|')
    $head=(New-Cell $fields[0] 20)+(New-Cell $fields[1] 25)+(New-Cell $fields[2] 12)+(New-Cell $fields[3] 14)+$fields[4]
    $line=(New-Cell $fields[0] 20)+(New-Cell 'Vendor.Test' 25)+(New-Cell '1.0' 12)+(New-Cell '1.2' 14)+'winget'
    $raw=$head+"`n"+('-'*82)+"`n"+$line
    if($parse.Invoke($null,@($raw)).Count -ne 1 -or !$check.Invoke($null,@($raw,'Vendor.Test','winget','1.0'))){throw "Localized row failed: $labels"}
}
try{$null=$parse.Invoke($null,@('Unknown option: --include-pinned'));throw 'Bad option treated as no updates'}
catch{if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}}
'PASS 11 localized WinGet tables, invalid option rejected'
$cancel=[Threading.CancellationToken]::new($true)
foreach($name in 'Installed','InstallIde','InstallLight'){
    try{$null=$cat.GetMethod($name,$flags).Invoke($null,@($cancel));throw "Pre-cancelled $name returned normally"}
    catch{if($_.Exception.GetBaseException() -isnot [OperationCanceledException]){throw}}
}
try{$null=$pkg.GetMethod('NamedPackage',$flags).Invoke($null,@('Vendor.Test',$cancel));throw 'Pre-cancelled queue started'}
catch{if($_.Exception.GetBaseException() -isnot [OperationCanceledException]){throw}}
'PASS pre-cancelled scan and install requests'

# Test only the language in this process. Do not write to the real user profile.
$language=$a.GetType('Clicknwin.L').GetProperty('Code',$flags)
$prior=$language.GetValue($null)
$hint=$cat.GetProperty('Hint',$inst)
try{
    $groups=[Collections.Generic.HashSet[string]]::new()
    foreach($code in 'en','de','fr','es','zh','ru'){
        $language.SetValue($null,$code)
        foreach($app in $all){
            $group=$cat.GetField('Group',$inst).GetValue($app)
            $exact=$idField.GetValue($app)
            if(@($filter.Invoke($null,@($exact,$group))) -notcontains $app -or @($filter.Invoke($null,@($exact,$null))).Count -ne 1){throw "Missing package by exact ID $code $exact"}
            $caption=$hint.GetValue($app)
            if([string]::IsNullOrWhiteSpace($caption) -or $caption -match '[\x00-\x1F]'){throw "Missing description $code $($idField.GetValue($app))"}
            $null=$groups.Add($group)
            if(@($filter.Invoke($null,@($caption,$null))) -notcontains $app){throw "Description not searchable $code $caption"}
        }
    }
    if($groups.Count -ne 15){throw "Catalog categories changed ($($groups.Count))"}
    foreach($term in 'архивы','распаковка','7zip'){
        if(@($filter.Invoke($null,@($term,$null))) -notcontains $byId.Invoke($null,@('7zip.7zip'))){throw "Alias $term"}
    }
    foreach($entry in @(
        @('Steam','Valve.Steam'),@('mozilla.firefox','Mozilla.Firefox'),@("'l;",'Microsoft.Edge'),@('шифрус','app:shifrus'),
        @('фильтр трекеров','app:shifrus'),@('tracker blocking','app:shifrus'),
        @('Adobe.Acrobat.Reader.64-bit','Adobe.Acrobat.Reader.64-bit'),
        @('VS сode','Microsoft.VisualStudioCode'),@('7 зип','7zip.7zip'),
        @('браузеры ашкуащч esr','Mozilla.Firefox.ESR'),@('торрент','qBittorrent.qBittorrent'),
        @('блокнот','Notepad++.Notepad++'),@('GoogleChrome','Google.Chrome')
    )){
        $hits=@($filter.Invoke($null,@($entry[0],$null)))
        if($hits.Count -ne 1 -or $idField.GetValue($hits[0]) -cne $entry[1]){throw ('Unexpected catalog match '+$entry[0])}
    }
    if(@($filter.Invoke($null,@('Mozilla.Firefox','Document'))).Count){throw 'Exact ID ignored category'}
    if(@($filter.Invoke($null,@('браузеры ашкуащч esr','Files'))).Count){throw 'Partial correction ignored category'}
    'PASS exact edition, publisher boundaries, common names and partially mistyped queries'
    foreach($term in 'ашкуащч','Mozilla Firefox','файрфокс'){
        if(@($filter.Invoke($null,@($term,'Browsers'))) -notcontains $byId.Invoke($null,@('Mozilla.Firefox'))){throw "Alias $term"}
        if(@($filter.Invoke($null,@($term,'Document'))).Count -ne 0){throw "Category leak $term"}
    }
}finally{$language.SetValue($null,$prior)}
'PASS 262 descriptions in 6 languages, search aliases, layout correction and category boundaries'

$hit=$a.GetType('Clicknwin.FindIndex+Hit')
$resolve=$a.GetType('Clicknwin.StoreLaunch').GetMethod('Match',$flags)
function New-FixtureHit([string]$name,[string]$path,[string]$model){
    $h=[Activator]::CreateInstance($hit,$true)
    $hit.GetField('App',$inst).SetValue($h,$true)
    $hit.GetField('Name',$inst).SetValue($h,$name)
    $hit.GetField('Path',$inst).SetValue($h,$path)
    $hit.GetField('AppId',$inst).SetValue($h,$model)
    return $h
}
function Test-LauncherMatch([string]$id,[int]$count,[object[]]$entries){
    $array=[Array]::CreateInstance($hit,$entries.Count)
    for($i=0;$i -lt $entries.Count;$i++){$array[$i]=$entries[$i]}
    $matches=$resolve.Invoke($null,[object[]]@([string[]]@($id),$array))
    if($matches.Count -ne $count){throw "Ambiguous or missing shortcut for $id"}
}
$alternate='OpenAI.ChatGPT-Desktop_2p2nqsd0c76g0!App'
$modern='OpenAI.Codex_2p2nqsd0c76g0!App'
Test-LauncherMatch 'OpenAI.ChatGPT' 0 (New-FixtureHit 'ChatGPT' $alternate $alternate)
Test-LauncherMatch 'OpenAI.ChatGPT' 1 (New-FixtureHit 'ChatGPT' $modern $modern)
Test-LauncherMatch 'OpenAI.ChatGPT' 0 @((New-FixtureHit 'ChatGPT' 'same' $modern),(New-FixtureHit 'ChatGPT' 'same' $alternate))
Test-LauncherMatch 'Spotify.Spotify' 0 (New-FixtureHit 'Spotify' 'wrong' 'Unknown.Package_1234567890!App')
Test-LauncherMatch 'Google.Chrome' 0 (New-FixtureHit 'Chrome' 'MSedge' 'MSEdge')
Test-LauncherMatch 'Google.Chrome' 1 (New-FixtureHit 'Google Chrome' 'Chrome' 'Chrome')
Test-LauncherMatch 'Google.Chrome' 0 @((New-FixtureHit 'Chrome' 'A' 'Chrome'),(New-FixtureHit 'Google Chrome' 'B' 'Chrome'))
Test-LauncherMatch 'Mozilla.Firefox' 0 (New-FixtureHit 'Firefox ESR' 'Firefox' '')
Test-LauncherMatch 'zed.rainxch.githubstore' 1 (New-FixtureHit 'Komi-Store' 'Komi-Store.exe' 'Komi-Store.exe')
Test-LauncherMatch 'zed.rainxch.githubstore' 0 @((New-FixtureHit 'Komi-Store' 'A' 'A'),(New-FixtureHit 'Komi Store' 'B' 'B'))
Test-LauncherMatch 'Telegram.TelegramDesktop' 1 (New-FixtureHit 'Telegram Desktop' 'Telegram' 'Telegram.TelegramDesktop')
Test-LauncherMatch 'msstore:9NBLGGH516XP' 1 (New-FixtureHit 'EarTrumpet' 'ear' '40459File-New-Project.EarTrumpet_1sdd7yawvg6ne!EarTrumpet')
'PASS Start shortcuts, conflicting application identifiers, aliases and editions'

$version=$cat.GetMethod('Remember',$flags)
foreach($pair in @(@('unknown','120.0'),@('118.0esr','120.0esr'),@('v118.0','v120.0'))){
    $map=[Collections.Generic.Dictionary[string,string]]::new()
    $app=$byId.Invoke($null,@('Mozilla.Firefox'))
    foreach($v in $pair[0],$pair[1],$pair[0]){$version.Invoke($null,@($map,$app,$v))}
    if($map['Mozilla.Firefox'] -ne $pair[1]){throw 'Wrong display version'}
}
$pending=$pkg.GetMethod('NeedsRestart',$flags)
foreach($value in 3010,0x8A150109,0x8A15010B){
    if(!$pending.Invoke($null,@($value))){throw "Waiting for reboot $value"}
}
foreach($value in 0,1,0x8A15010A,0x8A15002B){
    if($pending.Invoke($null,@($value))){throw "Unexpected restart $value"}
}
'PASS version precedence and distinct restart codes'

# Exercise disk persistence under a temporary profile only. The real application
# profile must never be touched, even when running Verify.ps1 in a shared process.
function Test-StoreDisk {
    $store=$a.GetType('Clicknwin.StoreFavorites')
    $load=$store.GetMethod('Load',$flags)
    $save=$store.GetMethod('Save',$flags)
    $profile=$a.GetType('Clicknwin.Platform').GetField('UserStore',$flags)
    $saved=$profile.GetValue($null)
    $temp=[IO.Path]::Combine([IO.Path]::GetTempPath(),('cnw-favorites-'+[Guid]::NewGuid().ToString('N')))
    $path=Join-Path $temp 'store-favorites.txt'
    try {
        $profile.SetValue($null,$temp)
        if($store.GetProperty('Location',$flags).GetValue($null) -cne $path){throw 'Store test profile was not isolated'}
        if($load.Invoke($null,$null).Count -ne 0){throw 'Initial favorites'}
        $idList=[string[]]@('Spotify.Spotify','spotify.spotify','7zip.7zip','Xynapse','unknown','Google.Chrome --force')
        $null=$save.Invoke($null,(,$idList))
        $first=[IO.File]::ReadAllText($path)
        if($first -cne "7zip.7zip`nSpotify.Spotify`nXynapse"){throw 'Unexpected format or unknown IDs in favorites'}
        $lock=[IO.File]::Open($path,'Open','Read','Read')
        try {
            $failed=$false
            try{$null=$save.Invoke($null,(,[string[]]@('Google.Chrome')))}catch{$failed=$true}
            if(!$failed){throw 'Expected failure replacing a locked file'}
        }finally{$lock.Dispose()}
        if([IO.File]::ReadAllText($path) -cne $first -or [IO.Directory]::GetFiles($temp).Length -ne 1){
            throw 'Lost existing favorites or leaked a partial file'
        }
        $ids=[string[]]@($all|ForEach-Object {$idField.GetValue($_)})
        $null=$save.Invoke($null,(,$ids))
        if(!$load.Invoke($null,$null).SetEquals($ids)){throw 'Did not retain all favorite IDs'}
        $null=$save.Invoke($null,(,[string[]]@()))
        if($load.Invoke($null,$null).Count -ne 0){throw 'Empty favorites were not retained'}
        foreach($sample in @([byte[]](0xff,0xff),[byte[]](65,0,66),[byte[]]::new(131073))){
            [IO.File]::WriteAllBytes($path,$sample)
            $failed=$false
            try{$null=$load.Invoke($null,$null)}catch{$failed=$true}
            if(!$failed){throw 'Malformed or excessive file treated as empty'}
        }
        [IO.File]::WriteAllText($path,"spotify.spotify`r`nSPOTIFY.SPOTIFY`r`n7zip.7zip`r`n",[Text.UTF8Encoding]::new($true))
        if(!$load.Invoke($null,$null).SetEquals([string[]]@('Spotify.Spotify','7zip.7zip'))){throw 'BOM/CRLF favorites'}
    }finally{
        $profile.SetValue($null,$saved)
        if([IO.File]::Exists($path)){[IO.File]::Delete($path)}
        if([IO.Directory]::Exists($temp)){[IO.Directory]::Delete($temp,$false)}
    }
}
Test-StoreDisk
'PASS scoped favorites persistence, lock rollback, complete catalog, UTF-8 recovery, invalid files'
& (Join-Path $PSScriptRoot 'StoreReleases.ps1') -Exe $Exe
