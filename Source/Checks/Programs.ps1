param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationFramework,PresentationCore,System.Management
$a=[Reflection.Assembly]::LoadFrom($Exe)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic'
$profile=$a.GetType('Clicknwin.ProgramProfiles')
$readProfile=$profile.GetMethod('Read',$st)
$ids=[string[]]@('chrome','beam','firefox','translate','find','Xynapse','XynapseLight','catalog:Valve.Steam','catalog:msstore:9NKSQGP7F2NH','catalog:zed.rainxch.githubstore')
$f=[IO.Path]::Combine([IO.Path]::GetTempPath(),('clicknwin-'+[Guid]::NewGuid().ToString('N')+'.json'))
try{
    $profile.GetMethod('Save',$st).Invoke($null,@($f,$ids))
    $values=$readProfile.Invoke($null,@($f,0))
    if(($values|Sort-Object) -join ',' -ne (($ids|Sort-Object) -join ',')){throw 'Profile round trip'}
    [IO.File]::WriteAllText($f,'{"clicknwin":1,"programs":["everything"]}')
    if(($readProfile.Invoke($null,@($f,0)) -join ',') -ne 'find'){throw 'Legacy search profile'}
    foreach($text in '["WPFInstallfirefox","WPFInstallfirefox","WPFInstallopenrgb","WPFTweaksExample"]','{"WPFInstall":["WPFInstallfirefox","WPFInstallopenrgb"],"Install":{"origin":"example"}}'){
        [IO.File]::WriteAllText($f,$text,[Text.Encoding]::Unicode)
        $values=$readProfile.Invoke($null,@($f,0))
        if($values.Count -ne 2 -or 'firefox' -notin $values -or 'rgb' -notin $values){throw 'WinUtil selections'}
    }
    [IO.File]::WriteAllText($f,'"WPFInstalleartrumpet"')
    if(($readProfile.Invoke($null,@($f,0)) -join '') -ne 'ear'){throw 'Single app'}
    foreach($bad in '[]','{}','[','{"clicknwin":3,"programs":["chrome"]}','{"clicknwin":1,"programs":["firefox","unexpected.exe"]}','["file:///test"]','["WPFInstallfirefoxesr"]'){
        [IO.File]::WriteAllText($f,$bad)
        $failed=$false;try{[void]$readProfile.Invoke($null,@($f,0))}catch{$failed=$true}
        if(!$failed){throw "Accepted $bad"}
    }
    'PASS program profile, WinUtil current, single and legacy formats, invalid records rejected'
    $planType=$a.GetType('Clicknwin.InstallPlan')
    $ff=$a.GetType('Clicknwin.DirectInstall').GetField('Browsers',$st).GetValue($null)|Where-Object {$_.GetType().GetField('Id',$ins).GetValue($_) -eq 'firefox'}
    $plan=$planType.GetConstructors($ins)[0].Invoke(@($ff.PSObject.BaseObject,$true))
    $execute=$planType.GetMethod('Execute',$ins)
    $choose=$planType.GetField('Pick',$ins)
    if(!('ClicknwinPlanTest' -as [type])){
        Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Net;
public static class ClicknwinPlanTest {
    public static string Log;
    public static Func<string,string> Stub(string reason){
        Log="";
        return delegate(string provider){
            Log+=provider;
            if(provider!="direct")return provider;
            if(reason=="validation")throw new InvalidDataException("checksum");
            if(reason=="cancel")throw new OperationCanceledException();
            if(reason=="trust")throw new WebException("trust", WebExceptionStatus.TrustFailure);
            throw new WebException("timeout",WebExceptionStatus.Timeout);
        };
    }
}
'@
    }
    $net=[ClicknwinPlanTest]::Stub('timeout')
    $result=$execute.Invoke($plan,@($net))
    if($result -ne 'winget' -or [ClicknwinPlanTest]::Log -ne 'directwinget'){throw 'Network failure not handled'}
    foreach($kind in 'validation','cancel','trust','explicit'){
        if($kind -eq 'explicit'){$choose.SetValue($plan,'direct')}
        $reject=[ClicknwinPlanTest]::Stub($kind)
        $failed=$false;try{[void]$execute.Invoke($plan,@($reject))}catch{$failed=$true}
        if(!$failed -or [ClicknwinPlanTest]::Log -ne 'direct'){throw "Unexpected retry $kind"}
    }
    $noWinget=$planType.GetConstructors($ins)[0].Invoke(@($ff.PSObject.BaseObject,$false))
    $choose.SetValue($noWinget,'winget')
    [ClicknwinPlanTest]::Log=''
    $failed=$false;try{[void]$execute.Invoke($noWinget,@($net))}catch{$failed=$true}
    if(!$failed -or [ClicknwinPlanTest]::Log){throw 'Unavailable route ran'}
    'PASS automatic fallback only before launch, no retries after invalid signature, cancellation or explicit choice'
}finally{if([IO.File]::Exists($f)){[IO.File]::Delete($f)}}
$point=$a.GetType('Clicknwin.RestoreEntry')
$service=$a.GetType('Clicknwin.SystemCheckpoints')
$ctor=$point.GetConstructors($ins)[0]
$before=[Array]::CreateInstance($point,1)
$before[0]=$ctor.Invoke(@([uint32]5,'Test',[DateTime]::Now.AddDays(-1)))
$script:after=[Array]::CreateInstance($point,2)
$script:after[0]=$before[0]
$script:after[1]=$ctor.Invoke(@([uint32]6,'Test',[DateTime]::Now))
$readerType=[Func[int]].GetGenericTypeDefinition().MakeGenericType($before.GetType())
$fetch=[Management.Automation.LanguagePrimitives]::ConvertTo({return ,$script:after},$readerType)
$submit=[Func[string,uint32]]{param($desc) return [uint32]0}
$pause=[Action]{}
$check=$service.GetMethod('Check',$st)
if($check.Invoke($null,@('Test',$before,$submit,$fetch,$pause)) -notmatch '6'){throw 'New point missing'}
$script:after=$before
$denied=[Func[string,uint32]]{param($desc) return [uint32]5}
foreach($provider in $submit,$denied){
    $failed=$false
    try{[void]$check.Invoke($null,@('Test',$before,$provider,$fetch,$pause))}catch{$failed=$true}
    if(!$failed){throw 'False success for a skipped point'}
}
'PASS simulated restore point, duplicate name, no change on provider success and access refusal'
