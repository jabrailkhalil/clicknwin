$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore
$dir=(Resolve-Path "$PSScriptRoot/Assets").Path
$image=[Windows.Media.Imaging.BitmapFrame]::Create([uri]"$dir\brand.png")
$sizes=16,20,24,32,40,48,64,96,128,256
$writer=[IO.BinaryWriter]::new([IO.File]::Create("$dir\brand.ico"))
try {
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
$frames=@()
$pos=6+16*$sizes.Count
foreach($size in $sizes){
 $frame=[Windows.Media.Imaging.TransformedBitmap]::new($image,[Windows.Media.ScaleTransform]::new(($size/$image.PixelWidth),($size/$image.PixelHeight)))
 if($frame.PixelWidth -ne $size -or $frame.PixelHeight -ne $size){throw 'bad frame'}
 $png=[Windows.Media.Imaging.PngBitmapEncoder]::new()
 $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($frame))
 $data=[IO.MemoryStream]::new()
 $png.Save($data)
 $frames+=,($data.ToArray())
 $writer.Write([byte]($size%256));$writer.Write([byte]($size%256))
 $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]32)
 $writer.Write([int32]$data.Length);$writer.Write([int32]$pos)
 $pos+=$data.Length;$data.Dispose()
}
foreach($bytes in $frames){$writer.Write([byte[]]$bytes)}
}finally{$writer.Dispose()}
$ico=[Windows.Media.Imaging.IconBitmapDecoder]::new([uri]"$dir\brand.ico",0,1)
$ico.Frames | ForEach-Object {$_.PixelWidth}
