# Windows PowerShell -STA. DataObject and the mouse writer are local fixtures.
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic'
$text=$a.GetType('Clicknwin.TextTools')
$data=[Windows.DataObject]::new()
$source="Проверка 文字 `r`n  Windows"
$data.SetData([Windows.DataFormats]::UnicodeText,$source)
$data.SetData([Windows.DataFormats]::Html,'<b>Ignored</b>')
$plain=$text.GetMethod('PlainText',$st).Invoke($null,@($data))
if($plain -cne $source){throw 'Plain text mismatch'}
$line=$text.GetMethod('OneLine',$st).Invoke($null,@($plain))
if($line -cne 'Проверка 文字 Windows'){throw 'Line normalization'}
$path=[IO.Path]::Combine([IO.Path]::GetTempPath(),('clicknwin-'+[guid]::NewGuid().ToString('N')+'.txt'))
try{
    $text.GetMethod('SaveText',$st).Invoke($null,@($path,$plain))
    if([IO.File]::ReadAllText($path) -cne $source){throw 'Export encoding'}
    if($text.GetMethod('Recognize',$st) -or $text.GetMethod('LoadImage',$st)){throw 'Duplicate OCR entry point'}
    $bad=$false
    $noText=[Windows.DataObject]::new()
    $noText.SetData([Windows.DataFormats]::Html,'<i>not plain text</i>')
    try{[void]$text.GetMethod('PlainText',$st).Invoke($null,@($noText))}catch{$bad=$_.Exception.GetBaseException().Message.Contains("Click’n’Translate")}
    if(!$bad){throw "Missing Click’n’Translate guidance"}
    $joined=$text.GetMethod('OneLine',$st).Invoke($null,@("a  b  "+[Environment]::NewLine+"  "+[Environment]::NewLine+"c"))
    if($joined -cne 'a  b c'){throw 'Line normalization lost spaces'}
}finally{if([IO.File]::Exists($path)){[IO.File]::Delete($path)}}
'PASS plain text, mixed languages, line joining, TXT export and no duplicate OCR'
$pointer=$a.GetType('Clicknwin.PointerSettings')
$fake=[Collections.Generic.Dictionary[int,int[]]]::new()
$fake[0]=[int[]]@(0);$fake[1]=[int[]]@(1);$fake[2]=[int[]]@(7,11,2)
$get=[Func[int,int[]]]{param($index) return ,$fake[$index].Clone()}
$put=[Action[int,int[]]]{param($index,$values) $fake[$index]=$values.Clone()}
$constructor=$pointer.GetConstructors($ins)|Where-Object {$_.GetParameters().Length -eq 2}
$settings=$constructor.Invoke(@($get,$put))
$set=$pointer.GetMethod('Set',$ins)
foreach($index in 0..2){
    $before=$fake[$index] -join ','
    $initial=$pointer.GetMethod('Read',$ins).Invoke($settings,@($index))
    $set.Invoke($settings,@($index,!$initial))
    if($pointer.GetMethod('Read',$ins).Invoke($settings,@($index)) -eq $initial){throw "Switch $index"}
    $set.Invoke($settings,@($index,$initial))
    if(($fake[$index] -join ',') -ne $before){throw "Restore $index"}
}
$fake[2]=[int[]]@(0,0,0);$set.Invoke($settings,@(2,$true))
if(($fake[2] -join ',') -ne '6,10,1'){throw 'Acceleration defaults'}
$set.Invoke($settings,@(2,$false))
if(($fake[2] -join ',') -ne '0,0,0'){throw 'Restore disabled thresholds'}
$ignore=[Action[int,int[]]]{param($index,$values)}
$failed=$constructor.Invoke(@($get,$ignore))
$rejected=$false
try{$set.Invoke($failed,@(0,$true))}catch{$rejected=$true}
if(!$rejected -or $fake[0][0] -ne 0){throw 'Unconfirmed setting accepted'}
'PASS pointer: locate, hide, acceleration, custom thresholds, refused write on test backend'
