# Tests use a temporary profile, disposable files and the embedded language table.
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Web.Extensions
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic'
$lang=$a.GetType('Clicknwin.L')
$planType=$a.GetType('Clicknwin.RenamePlan')
$profile=$a.GetType('Clicknwin.Platform').GetField('UserStore',$st)
$original=$profile.GetValue($null)
$root=Join-Path ([IO.Path]::GetTempPath()) ('clicknwin-test-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
function Assert-Rejection([scriptblock]$Operation){
    try{& $Operation}catch{return}
    throw 'Unsafe rename accepted'
}
function New-RenamePlan([string[]]$paths,[string]$find,[string]$replacement){
    $planType.GetMethod('Create',$st).Invoke($null,[object[]]@($paths,$find,$replacement))
}
function Invoke-RenamePlan($plan){$planType.GetMethod('Execute',$ins).Invoke($plan,$null)}
try{
    $profile.SetValue($null,$root)
    foreach($pair in 'ru ru','en en','zh zh','fr fr','de de','es es','pt en'){
        $argsPair=$pair.Split(' ')
        if($lang.GetMethod('Resolve',$st).Invoke($null,@('system',$argsPair[0])) -ne $argsPair[1]){throw 'Wrong system language'}
    }
    $catalog=$a.GetType('Clicknwin.Catalog')
    $catalog.GetMethod('Init',$st).Invoke($null,$null)
    $items=$catalog.GetField('All',$st).GetValue($null)
    $identifiers=$items.Id -join ','
    $raw=[IO.StreamReader]::new($a.GetManifestResourceStream('messages.json'))
    try{$labels=[Web.Script.Serialization.JavaScriptSerializer]::new().DeserializeObject($raw.ReadToEnd())}finally{$raw.Dispose()}
    foreach($key in $labels.Keys){
        $texts=$labels[$key]
        if($texts.Length -ne 2){throw "Missing translation for $key"}
        foreach($text in $texts){
            if([string]::IsNullOrWhiteSpace($text) -or $text -match '[А-Яа-яЁё�]' -or $text.Contains('[end of text]')){throw "Bad translation for $key"}
            if($key.Contains('|') -and $key.Substring($key.IndexOf('|')) -ne $text.Substring($text.IndexOf('|'))){throw "Changed file type filter $key"}
        }
    }
    $raw=[IO.StreamReader]::new($a.GetManifestResourceStream('europe.json'))
    try{$europe=[Web.Script.Serialization.JavaScriptSerializer]::new().DeserializeObject($raw.ReadToEnd())}finally{$raw.Dispose()}
    foreach($entry in $labels.Values){
        $key=$entry[0].Trim()
        if(!$key){continue}
        $other=$europe[$key]
        if($other.Length -ne 3){throw "Missing translation for $key"}
        foreach($x in $other){if(!$x.Trim() -or $x -match '[А-Яа-яЁё�]' -or ($key.Contains('|') -and !$x.EndsWith($key.Substring($key.IndexOf('|'))))){throw $key}}
    }
    'PASS de, fr and es UI resources'
    foreach($code in 'en','zh','ru','fr','de','es','system'){
        $lang.GetMethod('Select',$st).Invoke($null,@($code))
        $lang.GetMethod('Initialize',$st).Invoke($null,$null)
        if($lang.GetProperty('Mode',$st).GetValue($null,$null) -ne $code){throw 'Language not persisted'}
        if(($items.Id -join ',') -ne $identifiers){throw 'Catalog IDs changed'}
        if($code -in 'en','zh'){
            foreach($item in $items){
                if(($item.Title+$item.Detail+$item.Button+$item.Question) -match '[А-Яа-яЁё]|\{app\}'){throw ('Missing translation: '+$item.Id)}
            }
            $name=($items|Where-Object Id -eq 'batch-rename').Title
            if($name -ne @{'en'='Batch rename';'zh'='批量重命名'}[$code]){throw 'Language switch failed'}
        }
    }
    [IO.File]::WriteAllText((Join-Path $root 'language.txt'),'invalid')
    $lang.GetMethod('Initialize',$st).Invoke($null,$null)
    if($lang.GetProperty('Mode',$st).GetValue($null,$null) -ne 'system'){throw 'Invalid preference not handled'}
    "PASS localization: $($labels.Count) keys, $($items.Count) commands, file filters, switching, persistence and fallback"

    $files=@('Тест_1.txt','Тест_2.zip','keep.txt')|ForEach-Object {Join-Path $root $_}
    foreach($file in $files){[IO.File]::WriteAllText($file,$file)}
    $plan=New-RenamePlan $files 'Тест' '文档'
    if($planType.GetProperty('Count',$ins).GetValue($plan,$null) -ne 2){throw 'Incorrect preview'}
    $first=Join-Path $root '文档_1.txt'
    $second=Join-Path $root '文档_2.zip'
    if([IO.File]::Exists($first)){throw 'Preview modified files'}
    Invoke-RenamePlan $plan
    if([IO.File]::ReadAllText($first) -ne $files[0] -or [IO.File]::ReadAllText($second) -ne $files[1]){throw 'Renamed content mismatch'}
    $back=$planType.GetMethod('Reverse',$ins).Invoke($plan,$null)
    Invoke-RenamePlan $back
    foreach($file in $files){if([IO.File]::ReadAllText($file) -ne $file){throw 'Undo failed'}}
    foreach($bad in 'CON','NUL','COM1','..\escape','x:y','?',''){
        Assert-Rejection {New-RenamePlan $files 'keep' $bad}
    }
    $collision=Join-Path $root 'keepkeep.txt'
    [IO.File]::WriteAllText($collision,'stay')
    Assert-Rejection {New-RenamePlan @($files[2],$collision) 'keep' 'keepkeep'}
    [IO.File]::WriteAllText($second,'occupied')
    Assert-Rejection {Invoke-RenamePlan $plan}
    if([IO.File]::Exists($first) -or [IO.File]::ReadAllText($second) -ne 'occupied'){throw 'Preflight or overwrite error'}
    [IO.File]::Delete($second)
    [IO.File]::AppendAllText($files[1],'changed')
    Assert-Rejection {Invoke-RenamePlan $plan}
    $fresh=New-RenamePlan $files 'Тест' '文档'
    $locked=[IO.File]::Open($files[1],'Open','Read','None')
    try{Assert-Rejection {Invoke-RenamePlan $fresh}}finally{$locked.Dispose()}
    if([IO.File]::Exists($first) -or ![IO.File]::Exists($files[0])){throw 'Rollback failed'}
    'PASS batch rename: preview, Unicode, extensions, undo, invalid names, collisions, stale plan and rollback'
}finally{
    $profile.SetValue($null,$original)
    $lang.GetMethod('Initialize',$st).Invoke($null,$null)
    if([IO.Path]::GetDirectoryName($root) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($root) -match '^clicknwin-test-[0-9a-f]{32}$'){
        foreach($file in [IO.Directory]::GetFiles($root)){[IO.File]::Delete($file)}
        [IO.Directory]::Delete($root)
    }
}
