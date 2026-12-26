param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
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
