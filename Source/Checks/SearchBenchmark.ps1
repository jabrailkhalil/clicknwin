param([Parameter(Mandatory=$true)][string]$Exe,[switch]$LocalOnly)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic'
$ct=[Threading.CancellationToken]::None
$scan=$a.GetType('Clicknwin.SpaceScan');$find=$a.GetType('Clicknwin.FindIndex')
$indexes=[Array]::CreateInstance($find,1)
$id='cnw-speed-'+[guid]::NewGuid().ToString('N')
$benchmarkParent=(Get-Location).Path
$root=[IO.Path]::Combine($benchmarkParent,$id)
if([IO.Directory]::Exists($root)){throw 'Temp collision'}
$created=[Collections.Generic.List[string]]::new()
$folders=[Collections.Generic.List[string]]::new()
try{
    for($i=0;$i -lt 100;$i++){
        $folder=Join-Path $root "batch-$i"
        [void][IO.Directory]::CreateDirectory($folder);$folders.Add($folder)
        for($j=0;$j -lt 100;$j++){
            $ext=if($j -eq 1){'txt'}else{'dat'}
            $file=Join-Path $folder "note-$j.$ext"
            [IO.File]::Open($file,[IO.FileMode]::CreateNew).Dispose()
            $created.Add($file)
        }
    }
    $w=[diagnostics.stopwatch]::StartNew()
    $data=$scan.GetMethod('Read',$st).Invoke($null,@($root,$ct,$null))
    $ctor=$find.GetConstructor($ins,$null,[type[]]@($scan,[Threading.CancellationToken]),$null)
    $indexes[0]=$ctor.Invoke(@($data,$ct))
    $setup=$w.Elapsed.TotalMilliseconds
    $query=$find.GetMethod('Search',$st)
    $windows=@();$app=@()
    if($LocalOnly){
        # CI scratch folders are not covered by the Windows Search service.
        # Exercise the embedded index without changing Windows indexing scopes.
        for($i=0;$i -lt 22;$i++){
            $w.Restart()
            $result=$query.Invoke($null,@($indexes,'*.txt',1,$ct))
            $elapsed=$w.Elapsed.TotalMilliseconds
            if($result.GetType().GetField('Total',$ins).GetValue($result) -ne 100){throw 'Index count'}
            if($i){$app+=$elapsed}
        }
        "PASS 10000 files, 100 folders, 100 matches, median $([Math]::Round(($app|Sort-Object)[10],3)) ms"
        return
    }
    $conn=New-Object -ComObject 'ADODB.Connection'
    $conn.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';")
    $scope="SCOPE='file:$($root.Replace("'","''"))'"
    $sql="SELECT System.ItemPathDisplay FROM SYSTEMINDEX WHERE $scope AND System.FileExtension='.txt'"
    $ready=$false
    for($i=0;$i -lt 100;$i++){
        $rs=$conn.Execute("SELECT System.ItemPathDisplay FROM SYSTEMINDEX WHERE $scope")
        if(!$rs.EOF){$cnt=$rs.GetRows().Length}else{$cnt=0}
        $rs.Close()
        if($cnt -ge 10100){$ready=$true;break}
        Start-Sleep -Seconds 2
    }
    if(!$ready){throw "Incomplete Windows index: $cnt"}
    $sorted=[string[]]($created | Where-Object { $_.EndsWith('.txt') }|Sort-Object)

    for($i=0;$i -lt 22;$i++){
        foreach($which in @(($i%2),(1-($i%2)))){
            if($which -eq 0){
                $w.Restart()
                $rs=$conn.Execute($sql)
                $files=$rs.GetRows()
                $rs.Close()
                $elapsed=$w.Elapsed.TotalMilliseconds
                $paths=@(foreach($entry in $files){[string]$entry})
                if($paths.Count -ne 100 -or (Compare-Object @($sorted|ForEach-Object {$_.Substring($_.IndexOf($id))}) @($paths|ForEach-Object {$_.Substring($_.IndexOf($id))}))){throw 'Different result sets'}
                if($i){$windows+=$elapsed}
            }else{
                $w.Restart()
                $result=$query.Invoke($null,@($indexes,'*.txt',1,$ct))
                $elapsed=$w.Elapsed.TotalMilliseconds
                if($result.GetType().GetField('Total',$ins).GetValue($result) -ne 100){throw 'Index count'}
                if($i){$app+=$elapsed}
            }
        }
    }
    [pscustomobject]@{Version=$a.GetName().Version.ToString();Files=10000;Folders=100;Hits=100;Trials=21;IndexMs=$setup;SearchMedianMs=($app|Sort-Object)[10];WindowsSearchMedianMs=($windows|Sort-Object)[10];SearchMs=$app;WindowsSearchMs=$windows}|ConvertTo-Json
}finally{
    if($indexes[0]){$indexes[0].Dispose()}
    if($conn -and $conn.State){$conn.Close()}
    if($id -cmatch '^cnw-speed-[a-f0-9]{32}$' -and [IO.Path]::GetFullPath($root) -eq [IO.Path]::Combine($benchmarkParent,$id)){
        foreach($f in $created){[IO.File]::Delete($f)}
        foreach($f in $folders){[IO.Directory]::Delete($f)}
        if([IO.Directory]::Exists($root)){[IO.Directory]::Delete($root)}
    }
}
