# Synthetic directories only. No known-folder settings are changed.
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,NonPublic'
$ct=[Threading.CancellationToken]::None
$type=$a.GetType('Clicknwin.CacheExclusions',$true)
$cache=$a.GetType('Clicknwin.CacheSweep',$true)
$root=[IO.Path]::Combine([IO.Path]::GetTempPath(),('cnw-personal-'+[guid]::NewGuid().ToString('N')))
$downloads=[IO.Path]::Combine($root,'Downloads')
$nested=[IO.Path]::Combine($downloads,'Unpacked')
$neighbor=[IO.Path]::Combine($root,'Downloads2')
$files=@([IO.Path]::Combine($downloads,'project.pdf'),[IO.Path]::Combine($nested,'clip.tmp'),
    [IO.Path]::Combine($neighbor,'cache.tmp'),[IO.Path]::Combine($root,'first.tmp'))
if([IO.Directory]::Exists($root)){throw 'Unexpected test folder'}
$old=[DateTime]::UtcNow.AddDays(-12)
function Boundary([string[]]$paths){$type.GetConstructors($inst)[0].Invoke([object[]]@(,$paths))}
function Scan-Tree($protection){
    $item=$cache.GetConstructors($inst)[0].Invoke([object[]]@('shader','Test cache','','',''))
    [void]$cache.GetMethod('Measure',$inst).Invoke($item,@($root,$ct,[datetime]::UtcNow,$protection))
    $cache.GetField('Files',$inst).GetValue($item)
}
try{
    foreach($d in @($nested,$neighbor)){[void][IO.Directory]::CreateDirectory($d)}
    foreach($file in $files){
        [IO.File]::WriteAllText($file,'test')
        [IO.File]::SetCreationTimeUtc($file,$old)
        [IO.File]::SetLastWriteTimeUtc($file,$old)
    }
    $empty=Boundary ([string[]]@())
    if(@(Scan-Tree $empty).Count -ne 4){throw 'Bad fixture'}
    $protected=Boundary ([string[]]@(($downloads.ToUpperInvariant()+'\'),$downloads))
    $inside=$type.GetMethod('Contains',$inst)
    $overlap=$type.GetMethod('Intersects',$inst)
    if(!$overlap.Invoke($protected,@($root)) -or !$overlap.Invoke($protected,@($nested)) -or
       $overlap.Invoke($protected,@($neighbor))){throw 'Unreliable package overlap check'}
    $expected=@($files[2],$files[3])
    $before=@(Scan-Tree $empty)
    $eligible=@($before|Where-Object {!$inside.Invoke($protected,@($_.Path))})
    $actual=@(Scan-Tree $protected)
    if($eligible.Count -ne 2 -or $actual.Count -ne 2){throw 'Protection omitted files or crossed a prefix boundary'}
    foreach($i in ($eligible+$actual)){if($i.Path -notin $expected){throw 'Unexpected candidate'}}
    $exact=Boundary ([string[]]@($root))
    if(@(Scan-Tree $exact).Count -ne 0){throw 'Personal folder at the cache root'}
    foreach($file in $files){if(![IO.File]::Exists($file)){throw 'Non-destructive test removed a fixture'}}
    'PASS personal folder at or inside cache, nested files, redirection after scan, case and sibling prefix'
}finally{
    foreach($file in $files){if([IO.File]::Exists($file)){[IO.File]::Delete($file)}}
    foreach($d in @($nested,$downloads,$neighbor,$root)){if([IO.Directory]::Exists($d)){[IO.Directory]::Delete($d)}}
}
