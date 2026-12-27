# Windows PowerShell, temporary synthetic profiles only. No user cache is modified.
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Xaml,System.Management
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic'
$type=$a.GetType('Clicknwin.CacheSweep',$true)
$ct=[Threading.CancellationToken]::None
$root=[IO.Path]::Combine([IO.Path]::GetTempPath(),('cnw-cache-test-'+[guid]::NewGuid().ToString('N')))
[void][IO.Directory]::CreateDirectory($root)
$local="$root\Local";$roaming="$root\Roaming"
function Test-File([string]$path,[bool]$old=$true,[bool]$valid=$true) {
 [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
 $bytes=[byte[]]::new(192)
 if($valid){[Array]::Copy([byte[]]@(48,92,114,167,27,109,251,252),$bytes,8)}
 [IO.File]::WriteAllBytes($path,$bytes)
 if($old){
  [IO.File]::SetCreationTimeUtc($path,[DateTime]::UtcNow.AddDays(-11))
  [IO.File]::SetLastWriteTimeUtc($path,[DateTime]::UtcNow.AddDays(-10))
 }
}
function Fixture([string]$path){
 Test-File "$path\index"
 Test-File "$path\index-dir\the-real-index"
 foreach($i in 1..8){Test-File "$path\$($i.ToString('x16'))_0"}
}
function Field($obj,$name){$type.GetField($name,$ins).GetValue($obj)}
function Discover {
 $type.GetMethod('Discover',$st).Invoke($null,@($regular,$local,$roaming,$ct))
}
try{
 $one="$roaming\SampleNovel\Code Cache\js"
 $two="$local\Vendor\SampleSecond\User Data\Default\Cache\Cache_Data"
 $standard="$roaming\discord\Code Cache\js"
 $noise="$local\SomeTool\Code Cache\js"
 $other="$local\SampleAnother\Code Cache\js"
 Fixture $one;Fixture $two;Fixture $standard
 Fixture "$roaming\SampleNovel\Downloads\Code Cache\js"
 Fixture "$roaming\SampleNovel\Service Worker\CacheStorage"
 Fixture "$local\NVIDIA\Code Cache\js"
 Test-File "$noise\0000000000000801_0"
 Fixture $other
 foreach($i in 1..130){Test-File "$other\user$i.txt"}
 Test-File "$one\0000000000000089_0" $true $false
 Test-File "$one\000000000000008a_0" $false
 Test-File "$one\000000000000008b_0.txt"
 Test-File "$one\thing\000000000000008c_0"
 $regular=$type.GetMethod('Inspect',$st).Invoke($null,@($local,$roaming,$ct))
 $found=@(Discover)
 if($found.Count -ne 2){throw "Unexpected discovery count $($found.Count)"}
 foreach($c in $found){
   if(!(Field $c 'Manual') -or (Field $c 'Files').Count -ne 8 -or (Field $c 'Size') -ne 1536){throw 'Wrong file selection'}
 }
 if($a.GetType('Clicknwin.Shell').GetMethod('CachePreference',$st).Invoke($null,@([string](Field $found[0] 'Id')))){throw 'Must not retain a previous checkmark'}
 "PASS manual selection without duplicates, noise, wrong header, personal names, subdirectory or recent file"
 $first=($found | Where-Object {(Field $_ 'Files')[0].Path.StartsWith($one+'\')})
 $second=($found | Where-Object {(Field $_ 'Files')[0].Path.StartsWith($two+'\')})
 if(!$first -or !$second){throw 'Discovery scope mismatch'}
 [IO.File]::AppendAllText("$one\0000000000000001_0",'changed')
 Test-File "$one\0000000000000009_0"
 [IO.File]::Delete("$two\index")
 [IO.File]::Delete("$two\index-dir\the-real-index")
 $hold=[IO.File]::Open("$one\0000000000000002_0",'Open','Read','None')
 try{foreach($c in $first,$second){[void]$type.GetMethod('Clean',$ins).Invoke($c,@($ct))}}finally{$hold.Dispose()}
 foreach($p in "$one\index","$one\index-dir\the-real-index","$one\0000000000000009_0","$one\0000000000000001_0","$one\0000000000000002_0","$one\0000000000000089_0","$one\000000000000008a_0","$one\000000000000008b_0.txt","$one\thing\000000000000008c_0","$standard\0000000000000001_0","$two\0000000000000001_0","$other\user2.txt"){
    if(![IO.File]::Exists($p)){throw "Lost test file $p"}
 }
 foreach($i in 3..8){if([IO.File]::Exists("$one\$($i.ToString('x16'))_0")){throw 'File not removed'}}
 'PASS six verified test entries removed, indexes, changed, new and locked files preserved'
 $cancel=[Threading.CancellationTokenSource]::new()
 $cancel.Cancel()
 try{[void]$type.GetMethod('Discover',$st).Invoke($null,@($regular,$local,$roaming,$cancel.Token));throw 'Cancellation failed'}catch{if($_.Exception.GetBaseException() -isnot [OperationCanceledException]){throw}}
 finally{$cancel.Dispose()}
 'PASS cancellation'
}finally{
 $tmp=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
 if([IO.Path]::GetDirectoryName($root) -eq $tmp -and [IO.Path]::GetFileName($root) -match '^cnw-cache-test-[0-9a-f]{32}$' -and (Resolve-Path -LiteralPath $root).Path -eq $root -and !((Get-Item -LiteralPath $root).Attributes -band [IO.FileAttributes]::ReparsePoint)){
   [IO.Directory]::Delete($root,$true)
 }
}
