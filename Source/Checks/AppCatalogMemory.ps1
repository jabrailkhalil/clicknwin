# Optional Windows desktop diagnostic. Read app registrations without opening,
# modifying or logging any applications. Only aggregate counts and timings leave
# this process. Run in a new 64-bit Windows PowerShell process for each build.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Exe,[ValidateRange(4,40)][int]$Rounds=12)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -ne 'Desktop' -or ![Environment]::Is64BitProcess){
    throw 'Use 64-bit Windows PowerShell 5.1.'
}
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$read=$assembly.GetType('Clicknwin.FindApps',$true).GetMethod('Catalog',[Reflection.BindingFlags]'Static,NonPublic')
$token=[Threading.CancellationTokenSource]::new()
try{
    $token.Cancel()
    try{
        $null=$read.Invoke($null,@($token.Token))
        throw 'Pre-cancelled enumeration was accepted.'
    }catch{if($_.Exception.GetBaseException() -isnot [OperationCanceledException]){throw}}
}finally{$token.Dispose()}

function Read-Count {
    $items=$read.Invoke($null,@([Threading.CancellationToken]::None))
    return $items.Count
}
function Read-Heap {
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()
    return [GC]::GetTotalMemory($true)
}
# Warm up COM interop, the PowerShell call sites and both counters.
$timer=[Diagnostics.Stopwatch]::StartNew()
$null=Read-Heap
foreach($i in 1..3){$count=Read-Count}
if($count -lt 1){throw 'Empty AppsFolder. Use a Windows account with a populated Start menu.'}
$before=Read-Heap
$timer.Restart()
for($i=0;$i -lt $Rounds;$i++){
    if((Read-Count) -ne $count){throw 'The number of registered apps changed. Retry with other installers closed.'}
}
$timer.Stop()
$growth=(Read-Heap)-$before
$mean=[Math]::Round($timer.Elapsed.TotalMilliseconds/$Rounds,1)
"Catalog $count apps x $Rounds · mean $mean ms · managed heap change $([Math]::Round($growth/1KB,1)) KiB"
# A generous, size-scaled guard. A single measurement is not a leak detector.
# The historical regression kept several KiB per item on every refresh.
if($growth -gt [Math]::Max(1MB,1024*$count*$Rounds)){
    throw 'Excessive retained memory across repeated scans. Check dynamic bindings to COM objects.'
}
'PASS cancellation and repeated application discovery'
