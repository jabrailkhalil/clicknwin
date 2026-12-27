param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'SearchEdges.ps1') -Exe $Exe
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic'
$ct=[Threading.CancellationToken]::None
$scan=$a.GetType('Clicknwin.SpaceScan')
$report=$a.GetType('Clicknwin.SpaceReport')
$snap=$a.GetType('Clicknwin.SpaceSnapshot')
function FieldValue($obj,[string]$name){return ,$obj.GetType().GetField($name,$ins).GetValue($obj)}
function ScanTree([string]$path){$scan.GetMethod('Read',$st).Invoke($null,@($path,$ct,$null))}
function MustReject([scriptblock]$action){
    try{& $action}
    catch{return}
    throw 'Unsafe or invalid input accepted'
}
$temp=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$base=[IO.Path]::Combine($temp,'clicknwin-space-'+[Guid]::NewGuid().ToString('N'))
$dir=Join-Path $base 'sample'
$folder=Join-Path $dir 'Папка, 文件'
$junction=Join-Path $dir 'loop'
$first=Join-Path $dir 'alpha.BIN'
$copy=Join-Path $folder 'copy.bin'
$third=Join-Path $folder 'other.zip'
$ntfs=([IO.DriveInfo]::new([IO.Path]::GetPathRoot($dir))).DriveFormat -eq 'NTFS'
[void][IO.Directory]::CreateDirectory($folder)
try{
    $bytes=[byte[]]::new(70003)
    [IO.File]::WriteAllBytes($first,$bytes)
    [IO.File]::WriteAllBytes($copy,$bytes)
    $bytes[70001]=23
    [IO.File]::WriteAllBytes($third,$bytes)
    [IO.File]::WriteAllBytes((Join-Path $folder 'empty'),[byte[]]::new(0))
    [IO.File]::SetLastWriteTimeUtc($third,[DateTime]::UtcNow.AddDays(-70))
    $data=ScanTree $dir
    $top=FieldValue $data Root
    if((FieldValue $top Files) -ne 4 -or (FieldValue $top Folders) -ne 1 -or (FieldValue $top Bytes) -ne 210009){throw 'bad totals'}
    $view=$a.GetType('Clicknwin.SpaceView')
    $resolve=$view.GetMethod('ResolveFolder',$st)
    $nested=$resolve.Invoke($null,@($top,[string]($folder.ToUpperInvariant()+'\')))
    if(!$nested -or (FieldValue $nested Name) -ne 'Папка, 文件' -or
       $resolve.Invoke($null,@($top,($dir+'extra'))) -or $resolve.Invoke($null,@($top,[string]$copy))){throw 'address navigation'}
    $ids=$scan.GetNestedType('FileIds',[Reflection.BindingFlags]'NonPublic')
    $set=$ids.GetConstructors($ins)[0].Invoke(@([long]1024))
    foreach($number in 42L,281474976710698L,562949953421354L,281474976720698L,-1L,281474993487873L){
        if(!$ids.GetMethod('Add',$ins).Invoke($set,@($number)) -or $ids.GetMethod('Add',$ins).Invoke($set,@($number))){throw 'file ID collision'}
    }
    'PASS FreeSpace address lookup and distinct NTFS sequence numbers'
    $index=$a.GetType('Clicknwin.FindIndex')
    $indices=[Array]::CreateInstance($index,1)
    $indices[0]=$index.GetConstructors($ins)[0].Invoke(@($data,$ct))
    function CheckFind([string]$term,[int]$mode,[int]$count){
        $m=$index.GetMethod('Search',$st).Invoke($null,@($indices,$term,$mode,$ct))
        if((FieldValue $m Total) -ne $count -or (FieldValue $m Results).Count -ne $count){throw ('Search: '+$term)}
        foreach($hit in (FieldValue $m Results)){if(!(Test-Path -LiteralPath (FieldValue $hit Path))){throw 'missing path'}}
    }
    CheckFind 'ALPHA' 1 1
    CheckFind 'паПКа' 2 1
    CheckFind '文件' 1 0
    CheckFind '*.bin' 1 2
    CheckFind '*.b?n' 1 2
    CheckFind 'ext:bin;zip' 1 3
    CheckFind 'ext:bin;zip !*.zip' 1 2
    CheckFind '"other" *.zip' 1 1
    CheckFind 'other *.ZIP' 0 1
    CheckFind '文件\cop' 1 1
    CheckFind '文件/*.bin' 1 1
    CheckFind '件\cop' 1 0
    CheckFind '文件\opy' 1 0
    CheckFind ($folder+'\copy.bin') 1 1
    CheckFind ($dir+'\文件\cop') 1 0
    CheckFind 'Пап*文?\*.b?n' 1 1
    CheckFind 'ext:bin;zip !文件\*.bin' 1 2
    CheckFind 'empty' 1 1
    CheckFind '' 0 0
    $abort=[Threading.CancellationTokenSource]::new()
    $abort.Cancel()
    MustReject {$index.GetMethod('Search',$st).Invoke($null,@($indices,'*.bin',1,$abort.Token))}
    $abort.Dispose()
    'PASS shared filename search, Unicode, path, wildcard, type and cancellation'
    $parser=$scan.GetNestedType('MftReader',[Reflection.BindingFlags]'NonPublic')
    $restore=$parser.GetMethod('Restore',$st)
    $block=[byte[]]::new(1024)
    $block[4]=48;$block[6]=3;$block[20]=56
    $block[48]=85;$block[510]=85;$block[1022]=85;$block[50]=7;$block[52]=9
    $torn=$block.Clone();$torn[1022]=0
    if(!$restore.Invoke($null,@($block,0,1024)) -or $block[510] -ne 7 -or $block[1022] -ne 9 -or
       $restore.Invoke($null,@($torn,0,1024))){throw 'bad MFT multi-sector validation'}
    $checkpoint=$a.GetType('Clicknwin.NtfsVolume+Cursor')
    $cursor=[Activator]::CreateInstance($checkpoint)
    $checkpoint.GetField('Serial',$ins).SetValue($cursor,123L)
    $checkpoint.GetField('Journal',$ins).SetValue($cursor,54L)
    $checkpoint.GetField('Next',$ins).SetValue($cursor,99L)
    $accept=$checkpoint.GetMethod('Accept',$ins)
    if(!$accept.Invoke($cursor,@(123L,54L,99L,103L)) -or $accept.Invoke($cursor,@(124L,54L,99L,103L)) -or
        $accept.Invoke($cursor,@(123L,88L,99L,103L)) -or $accept.Invoke($cursor,@(123L,54L,100L,103L)) -or
        $accept.Invoke($cursor,@(123L,54L,1L,92L))){throw 'stale USN checkpoint accepted'}
    'PASS MFT fixups, torn page, volume replacement and USN wrap'
    function WaitLive([string]$name,[string]$path,[int]$bytes){
        for($attempt=0;$attempt -lt 100;$attempt++){
            [void]$index.GetMethod('Poll',$ins).Invoke($indices[0],@($ct))
            $hits=FieldValue ($index.GetMethod('Search',$st).Invoke($null,@($indices,$name,0,$ct))) Results
            if($bytes -lt 0 -and $hits.Count -eq 0){return}
            if($bytes -ge 0 -and $hits.Count -eq 1 -and (FieldValue $hits[0] Path) -ceq $path -and (FieldValue $hits[0] Size) -eq $bytes){return}
            Start-Sleep -Milliseconds 40
        }
        throw "stale search results for $name"
    }
    $indices[0]=$index.GetMethod('Open',$st).Invoke($null,@([string]$dir,$null,$ct,$false,$false))
    try{
        $testDir=Join-Path $dir 'Live-测试'
        $renamed=Join-Path $dir 'Moved-тест'
        [void][IO.Directory]::CreateDirectory($testDir)
        $testFile=Join-Path $testDir 'live-index.txt'
        [IO.File]::WriteAllBytes($testFile,[byte[]]::new(123))
        WaitLive 'live-index' $testFile 123
        [IO.File]::WriteAllBytes($testFile,[byte[]]::new(27))
        WaitLive 'Live-测试' $testDir 27
        [IO.Directory]::Move($testDir,$renamed)
        WaitLive 'live-index' (Join-Path $renamed 'live-index.txt') 27
        WaitLive 'Live-测试' '' -1
        $testDest=Join-Path $dir 'relocated.dat'
        [IO.File]::Move((Join-Path $renamed 'live-index.txt'),$testDest)
        WaitLive 'relocated' $testDest 27
        WaitLive 'Moved-тест' $renamed 0
        [IO.File]::Delete($testDest)
        [IO.Directory]::Delete($renamed)
        WaitLive 'relocated' '' -1
        WaitLive 'Moved-тест' '' -1
        if($index.GetProperty('Count',$ins).GetValue($indices[0]) -ne 5){throw 'stale live count'}
        'PASS live folder notifications, subtree rename, move, resize and delete'
    }finally{$indices[0].Dispose()}
    $types=$report.GetMethod('Types',$st).Invoke($null,@($data,$top,$false,$ct))
    $rows=FieldValue $types Items
    if($rows.Count -ne 3 -or (FieldValue $rows[0] Group) -ne '.bin' -or (FieldValue $rows[0] Count) -ne 2){throw 'extension grouping'}
    $files=$report.GetMethod('Files',$st)
    $subset=$files.Invoke($null,@($data,$top,$false,'文件\other','.zip',[long]32,[DateTime]::UtcNow.AddDays(-30).ToFileTimeUtc(),$ct))
    if((FieldValue $subset Matches) -ne 1 -or (FieldValue $subset Bytes) -ne 70003){throw 'filters'}
    $pairs=$report.GetMethod('Copies',$st).Invoke($null,@($data,$top,$ct,$null))
    if((FieldValue $pairs Matches) -ne 1){throw 'duplicate content comparison'}
    $csv=Join-Path $base 'report.csv'
    $report.GetMethod('Export',$st).Invoke($null,@($data,$top,[string]$csv,$ct))
    $lines=Import-Csv -LiteralPath $csv -Encoding UTF8
    if($lines.Count -ne 6 -or $copy -notin $lines.Path){throw 'CSV Unicode / quoted path'}
    $prior=$snap.GetMethod('Capture',$st).Invoke($null,@($data,$ct))
    $file=Join-Path $base 'report.cnwspace'
    $snap.GetMethod('Save',$ins).Invoke($prior,@([string]$file,$ct))
    $loaded=$snap.GetMethod('Load',$st).Invoke($null,@([string]$file,[string]$dir,$ct))
    MustReject {$snap.GetMethod('Load',$st).Invoke($null,@([string]$file,[string]$folder,$ct))}
    [IO.File]::AppendAllText($copy,'!')
    [void][IO.Directory]::CreateDirectory((Join-Path $dir 'nothing'))
    $changed=ScanTree $dir
    $empty=$report.GetMethod('EmptyFolders',$st).Invoke($null,@($changed,(FieldValue $changed Root),'NOTH',$ct))
    if((FieldValue $empty Matches) -ne 1){throw 'empty directory detection'}
    $text=$snap.GetMethod('Difference',$ins).Invoke($loaded,@($changed,$ct))
    if(!$text.Contains('+1 ') -or !$text.Contains($folder)){throw 'folder size diff'}
    $liveDiff=$snap.GetMethod('Difference',$ins).Invoke($prior,@($changed,$ct))
    if($liveDiff -cne $text){throw 'refresh baseline differs from saved snapshot'}
    $deep=Join-Path $dir 'archives\2025\winter'
    [void][IO.Directory]::CreateDirectory($deep)
    [IO.File]::WriteAllBytes((Join-Path $deep 'one.bin'),[byte[]]::new(367))
    $deepSibling=Join-Path $dir 'archives\2026\winter'
    [void][IO.Directory]::CreateDirectory($deepSibling)
    [IO.File]::WriteAllBytes((Join-Path $deepSibling 'two.bin'),[byte[]]::new(258))
    $extended=ScanTree $dir
    $baseline=$snap.GetMethod('Capture',$st).Invoke($null,@($extended,$ct))
    $diff=$snap.GetMethod('Difference',$ins).Invoke($baseline,@($changed,$ct))
    if(!$diff.Contains($deep) -or !$diff.Contains($deepSibling) -or !$diff.Contains('−367 ') -or !$diff.Contains('−258 ')){throw 'nested snapshot paths'}
    $skip=$scan.GetMethod('Skip',$ins)
    foreach($n in 0..64){$skip.Invoke($extended,@((FieldValue $extended Root),[string]$dir,('link'+$n),[uint32]1024,[int]0))}
    $skip.Invoke($extended,@((FieldValue $extended Root),'sample-denied',$null,[uint32]0,[int]5))
    $skip.Invoke($extended,@((FieldValue $extended Root),'sample-missing',$null,[uint32]0,[int]3))
    $examples=FieldValue $extended Omitted
    if($examples.Count -ne 60 -or $examples[0] -ne 'sample-denied' -or $examples[1] -ne 'sample-missing' -or
       (FieldValue $extended Denied) -ne 1 -or (FieldValue $extended Missing) -ne 1){throw 'skip classification'}
    'PASS FreeSpace compact snapshot, nested changes and access failure priority'
    $changed=ScanTree $dir
    $candidate=(FieldValue $pairs Items)[0]
    if((FieldValue $candidate Name) -ne 'copy.bin'){$candidate=FieldValue $candidate Original}
    MustReject {$report.GetMethod('Verify',$st).Invoke($null,@($candidate))}
    'PASS FreeSpace sizes, filters, duplicate verification, CSV, snapshot round trip and comparison'
    if($ntfs){
        $allocated=FieldValue $changed Allocated
        [void](New-Item -ItemType HardLink -Path (Join-Path $dir 'alias.bin') -Target $first)
        [void](New-Item -ItemType Junction -Path $junction -Target $dir)
        $linked=ScanTree $dir
        if(!(FieldValue $linked AllocationKnown) -or (FieldValue $linked Allocated) -ne $allocated -or (FieldValue $linked HardLinks) -ne 1 -or (FieldValue $linked Skipped) -ne 1 -or (FieldValue $linked Reparse) -ne 1 -or (FieldValue $linked Files) -ne 7){throw 'links and allocation'}
        MustReject {ScanTree $junction}
        [IO.Directory]::Delete($junction)
        'PASS FreeSpace NTFS allocation, hard links and junction loop'
        $wide=Join-Path $base 'wide'
        foreach($i in 1..96){
            $leaf=Join-Path $wide "$i\sub"
            [void][IO.Directory]::CreateDirectory($leaf)
            [IO.File]::WriteAllBytes((Join-Path $leaf 'data.bin'),[byte[]]::new($i))
            [void](New-Item -ItemType HardLink -Path (Join-Path $leaf 'common.bin') -Target $first)
        }
        $order=$null
        foreach($round in 1..4){
            $tree=ScanTree $wide
            $head=FieldValue $tree Root
            if((FieldValue $head Files) -ne 192 -or (FieldValue $head Folders) -ne 192 -or
                (FieldValue $head Bytes) -ne (70003*96+4656) -or (FieldValue $tree HardLinks) -ne 95 -or
                (FieldValue $tree Allocated) -ne (FieldValue $head Allocated)){throw 'lost subtree'}
            $sizes=foreach($leaf in (FieldValue $head Children)){FieldValue $leaf Allocated}
            $current=$sizes -join ','
            if($order -and $current -ne $order){throw 'unstable NTFS hard link attribution'}
            $order=$current
        }
        'PASS FreeSpace concurrent traversal, stable link attribution and subtree totals'
    }
    $cancel=[Threading.CancellationTokenSource]::new()
    $cancel.Cancel()
    MustReject {$scan.GetMethod('Read',$st).Invoke($null,@([string]$dir,$cancel.Token,$null))}
    $cancel.Dispose()
    MustReject {ScanTree $first}
    MustReject {ScanTree '\\host\sample'}
    MustReject {ScanTree '..\relative'}
    if([IO.File]::ReadAllBytes($third)[70001] -ne 23){throw 'unexpected file change'}
    'PASS FreeSpace cancellation, invalid roots and read-only scan'
}finally{
    if([IO.Path]::GetDirectoryName($base).TrimEnd('\') -ne $temp.TrimEnd('\') -or [IO.Path]::GetFileName($base) -notmatch '^clicknwin-space-[a-f0-9]{32}$'){throw 'unexpected test path'}
    if([IO.Directory]::Exists($junction)){[IO.Directory]::Delete($junction)}
    [IO.Directory]::Delete($base,$true)
}
