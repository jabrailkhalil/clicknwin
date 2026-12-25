param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore,System.IO.Compression
$a=[Reflection.Assembly]::LoadFrom($Exe)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$start=$a.GetType('Clicknwin.ExplorerRefresh').GetMethod('MayLaunch',$st)
foreach($id in 0..7){
    $can=$start.Invoke($null,@([bool]($id -band 1),[bool]($id -band 2),[bool]($id -band 4)))
    if($can -ne ($id -eq 1)){throw "Unsafe Explorer launch state $id"}
}
'PASS no competing shell while a previous PID, desktop or tray is present'

# Generate a throwaway MUN. No changes to Explorer, Windows or the registry.
$blue=$a.GetType('Clicknwin.BlueResources')
$live=$blue.GetField('FileName',$st).GetValue($null)
if(![IO.File]::Exists($live) -or [Diagnostics.FileVersionInfo]::GetVersionInfo($live).FileBuildPart -lt 22000){
    'SKIP no Windows 11 icon resource';return
}
$source=$live
if($blue.GetMethod('IsBlue',$st).Invoke($null,@($live))){
    $type=$a.GetType('Clicknwin.WindowsIconFile')
    $state=$type.GetField('State',$st).GetValue($null)
    if(![IO.File]::Exists($state)){'SKIP cannot identify original Windows resource';return}
    $original=([xml][IO.File]::ReadAllText($state)).theme.original
    $source=$type.GetMethod('Original',$st).Invoke($null,@([string]$original))
}
foreach($file in 'AsmResolver.dll','AsmResolver.PE.File.dll','AsmResolver.PE.dll'){
    [void][Reflection.Assembly]::Load($a.GetType('Clicknwin.Platform').GetMethod('Resource',$st).Invoke($null,@($file)))
}
$open=$blue.GetMethod('Open',$st)
$read=$blue.GetMethod('Read',$st)
$close=$blue.GetMethod('FreeLibrary',$st)
$target=[IO.Path]::Combine([IO.Path]::GetTempPath(),('icons-'+[Guid]::NewGuid().ToString('N')+'.mun'))
function Test-FilledCover([byte[]]$bytes,[int]$width){
    $png=$bytes[0] -eq 137
    if($png){
        $d=[Windows.Media.Imaging.PngBitmapDecoder]::new([IO.MemoryStream]::new($bytes),[Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
        $frame=[Windows.Media.Imaging.FormatConvertedBitmap]::new($d.Frames[0],[Windows.Media.PixelFormats]::Bgra32,$null,0)
        if($frame.PixelWidth -ne $width -or $frame.PixelHeight -ne $width){throw 'Cover dimensions changed'}
        $pixels=[byte[]]::new(4*$width*$width)
        $frame.CopyPixels($pixels,4*$width,0)
    }else{
        $stride=4*$width
        $mask=40+$stride*$width
        $pitch=4*[int][Math]::Ceiling($width/32)
        if($bytes.Length -ne $mask+$pitch*$width){throw 'Unexpected icon data length'}
        $pixels=[byte[]]::new($stride*$width)
        for($y=0;$y -lt $width;$y++){
            $row=40+$stride*$y
            [Array]::Copy($bytes,$row,$pixels,($width-1-$y)*$stride,$stride)
            for($x=0;$x -lt $width;$x++){
                $clear=$bytes[$row+4*$x+3] -eq 0
                $bit=$bytes[$mask+$y*$pitch+($x -shr 3)] -band (128 -shr ($x%8))
                if($clear -ne [bool]$bit){throw 'Invalid cover mask'}
            }
        }
    }
    if($pixels[3] -ne 0 -or $pixels[-1] -ne 0){throw 'Opaque corners'}
    foreach($row in 0.33,0.44,0.55,0.70){
        foreach($col in 0.2,0.5,0.8){
            $i=4*([int]($row*$width)*$width+[int]($col*$width))
            if($pixels[$i+3] -lt 250){throw "Visible preview through the cover at $width"}
        }
    }
    if($width -eq 256){
        $white=0
        for($y=37;$y -lt 128;$y++){
            $i=4*($y*256+60)
            if($pixels[$i+3] -eq 255 -and $pixels[$i] -ge 235 -and $pixels[$i+1] -ge 235 -and $pixels[$i+2] -ge 235){$white++}
        }
        if($white -lt 7 -or $white -gt 15){throw "Unexpected paper edge height $white"}
    }
}
function Get-Shape([byte[]]$bytes,[int]$width){
    $alpha=[byte[]]::new($width*$width)
    if($bytes[0] -eq 137){
        $d=[Windows.Media.Imaging.PngBitmapDecoder]::new([IO.MemoryStream]::new($bytes),[Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
        $frame=[Windows.Media.Imaging.FormatConvertedBitmap]::new($d.Frames[0],[Windows.Media.PixelFormats]::Bgra32,$null,0)
        if($frame.PixelWidth -ne $width -or $frame.PixelHeight -ne $width){throw 'PNG size changed'}
        $pixels=[byte[]]::new(4*$width*$width)
        $frame.CopyPixels($pixels,4*$width,0)
        $first=3
    }else{
        $pixels=$bytes
        $first=43
    }
    for($i=0;$i -lt $alpha.Length;$i++){$alpha[$i]=$pixels[$first+4*$i]}
    $mask=if($first -eq 43){[Convert]::ToBase64String($pixels,40+4*$alpha.Length,$pixels.Length-40-4*$alpha.Length)}else{''}
    return [Convert]::ToBase64String($alpha)+'.'+$mask
}
try{
    $count=$blue.GetMethod('PrepareTone',$st).Invoke($null,@([string]$source,$target,'rose'))
    if($count -lt 2){throw 'Missing Windows icon groups'}
    $old=$open.Invoke($null,@([string]$source))
    try{
        $current=$open.Invoke($null,@($target))
        try{
            $checked=0
            foreach($id in 5,6){
                $before=$read.Invoke($null,@($old,14,$id))
                $after=$read.Invoke($null,@($current,14,$id))
                if($before.Length -ne $after.Length -or $after[6] -ne 0){throw 'Wrong leading layer or frame count'}
                for($p=6;$p -lt $before.Length;$p+=14){
                    $size=if(!$before[$p]){256}else{[int]$before[$p]}
                    if([Convert]::ToBase64String($before,$p,8) -ne [Convert]::ToBase64String($after,$p,8)){throw 'Layer metadata changed'}
                    $one=$read.Invoke($null,@($old,3,[int][BitConverter]::ToUInt16($before,$p+12)))
                    $two=$read.Invoke($null,@($current,3,[int][BitConverter]::ToUInt16($after,$p+12)))
                    if($id -eq 6){Test-FilledCover $two $size}
                    elseif((Get-Shape $one $size) -cne (Get-Shape $two $size)){throw "Mask changed in group $id size $size"}
                    if($size -eq 256 -and [Convert]::ToBase64String($one) -ceq [Convert]::ToBase64String($two)){throw 'No color change'}
                    $checked++
                }
            }
            "PASS Windows thumbnail layers 5 and 6, $checked frames, native order, opaque front, paper edge and masks"
        }finally{[void]$close.Invoke($null,@($current))}
    }finally{[void]$close.Invoke($null,@($old))}
}finally{if([IO.File]::Exists($target)){[IO.File]::Delete($target)}}
