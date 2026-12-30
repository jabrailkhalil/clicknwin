# Windows PowerShell, offline fixtures. No registry access, downloads or installs.
param([Parameter(Mandatory=$true)][string]$Exe,[string]$ShifrusExe)
$ErrorActionPreference='Stop'
$library=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$st=[Reflection.BindingFlags]'Static,NonPublic'
$ins=[Reflection.BindingFlags]'Instance,NonPublic'
$releaseType=$library.GetType('Clicknwin.StoreRelease')
# Xynapse and Xynapse Light share one in-flight request. Drive that request
# with a local delegate, including the exception from HttpWebRequest.Abort().
if(!('ClicknwinChecks.SharedReleasePage' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
namespace ClicknwinChecks {
    public static class SharedReleasePage {
        public static void Check(Type release,string scenario){
            var read=release.GetMethod("ReadPage",BindingFlags.Static|BindingFlags.NonPublic);
            bool abort=scenario=="owner"||scenario=="closed stream"||scenario=="canceled read";
            bool cancelOwner=abort||scenario=="completed";
            int calls=0;
            var answers=new string[2];
            var errors=new Exception[2];
            using(var owner=new CancellationTokenSource())
            using(var waiter=new CancellationTokenSource())
            using(var started=new ManualResetEventSlim())
            using(var finish=new ManualResetEventSlim()){
                Func<string,int,CancellationToken,string> fetch=(repo,page,ct)=>{
                    if(Interlocked.Increment(ref calls)==1){
                        started.Set();
                        if(!finish.Wait(10000))throw new TimeoutException("Test request");
                        if(scenario=="closed stream")throw new ObjectDisposedException("Test stream");
                        if(scenario=="canceled read")ct.ThrowIfCancellationRequested();
                        if(scenario=="owner")throw new WebException("Canceled",WebExceptionStatus.RequestCanceled);
                        if(scenario=="failure")throw new IOException("Offline fixture");
                    }
                    return "page";
                };
                Func<int,Thread> worker=i=>new Thread(delegate(){
                    try{
                        var token=i==0?owner.Token:waiter.Token;
                        answers[i]=(string)read.Invoke(null,new object[]{"fixture",1,token,fetch});
                    }catch(Exception e){errors[i]=e.GetBaseException();}
                }){IsBackground=true};
                var first=worker(0);
                var second=worker(1);
                first.Start();
                if(!started.Wait(5000))throw new TimeoutException("Missing first request");
                second.Start();
                try {
                    if(!SpinWait.SpinUntil(()=>(second.ThreadState & ThreadState.WaitSleepJoin)!=0,5000))
                        throw new TimeoutException("Second reader did not join the request");
                    if(cancelOwner)owner.Cancel();
                    if(scenario=="waiter"){
                        waiter.Cancel();
                        if(!second.Join(5000))throw new TimeoutException("Waiter did not cancel independently");
                    }
                }finally{
                    finish.Set();
                    if(!first.Join(5000)||!second.Join(5000))throw new TimeoutException("Blocked release request");
                }
            }
            if(calls!=(abort?2:1))throw new Exception("Unexpected request count: "+scenario+" "+calls);
            for(int i=0;i<2;i++){
                bool canceled=i==0?cancelOwner:scenario=="waiter";
                if(canceled?errors[i] is OperationCanceledException:
                    scenario=="failure"?errors[i] is IOException:answers[i]=="page")continue;
                throw new Exception("Unexpected release result: "+scenario+" reader "+i,errors[i]);
            }
        }
    }
}
'@
}
foreach($scenario in 'success','failure','waiter','owner','closed stream','canceled read','completed'){
    [ClicknwinChecks.SharedReleasePage]::Check($releaseType,$scenario)
}
'PASS shared release requests, independent cancellation, single handoff and no retry on failure'
$reader=$releaseType.GetMethod('Select',$st)
$approved=$library.GetType('Clicknwin.DirectInstall').GetMethod('ApprovedAsset',$st)
$ct=[Threading.CancellationToken]::None
$knownShifrus=$library.GetType('Clicknwin.PackageShelf').GetMethod('KnownShifrus',$st)
foreach($invalidPath in 'Shifrus.exe','\\server\share\Shifrus.exe','C:\x\..\Shifrus.exe','C:\x\Shifrus.exe:other','C:\x\Shifrus.exe" --tray'){
    if($knownShifrus.Invoke($null,@($invalidPath))){throw 'Untrusted standalone executable accepted'}
}
# Optional local release fixture. Never launch the downloaded program.
if($ShifrusExe){
    $folder=[IO.Path]::Combine([IO.Path]::GetTempPath(),[Guid]::NewGuid().ToString('N'))
    $bytes=[IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $ShifrusExe).Path)
    [void][IO.Directory]::CreateDirectory($folder)
    try {
        foreach($file in 'Shifrus.exe','shifrus-windows-amd64.exe','other.exe'){
            $path=[IO.Path]::Combine($folder,$file)
            [IO.File]::WriteAllBytes($path,$bytes)
            try{
                $found=$knownShifrus.Invoke($null,@($path))
                if($file -eq 'other.exe'){
                    if($found){throw 'Unrecognized Shifrus filename accepted'}
                    continue
                }
                if($found -cne $path){throw "Shifrus not recognized under $file"}
                $copy=$bytes.Clone()
                $copy[0]=$copy[0] -bxor 1
                [IO.File]::WriteAllBytes($path,$copy)
                if($knownShifrus.Invoke($null,@($path))){throw "Modified $file accepted"}
            }finally{[IO.File]::Delete($path)}
        }
    }finally{[IO.Directory]::Delete($folder)}
    'PASS Shifrus ZIP and direct downloads, rejected unknown filename and modified copies'
}
function New-StoreRelease([string]$Kind,[string]$Version){
    $repo='xynapse'
    $tag="v$Version"
    switch($Kind){
        'xynapse' {$files=@("XynapseSetup-x64-$Version.exe","Xynapse-portable-win32-x64-$Version.zip")}
        'xynapse-light' {$tag="light-v$Version";$files=@("XynapseLightSetup-x64-$Version.exe","Xynapse-Light-portable-win32-x64-$Version.zip")}
        'translate' {$repo='clickntranslate';$files=@("Click-n-Translate-$Version-windows-x64-installer.exe","Click-n-Translate-$Version-windows-portable-x64.zip")}
        'beam' {$repo='Softbeam';$files=@('Softbeam.exe','Softbeam.exe.sig')}
        'shifrus' {$repo='shifrus';$files=@("Shifrus-$Version-Windows.zip","Shifrus-$Version-macOS.zip","checksums.txt")}
        default {throw 'fixture key'}
    }
    $base="https://github.com/jabrailkhalil/$repo/releases"
    $assets=foreach($file in $files){
        @{name=$file;size=64;state='uploaded';digest=('sha256:'+('8'*64));browser_download_url="$base/download/$tag/$file"}
    }
    return @{html_url="$base/tag/$tag";tag_name=$tag;draft=$false;prerelease=$false;assets=$assets}
}
function Read-StoreRelease([string]$Key,[object[]]$Rows,[object[]]$Page2=@()){
    $json1=ConvertTo-Json -Depth 7 -Compress -InputObject $Rows
    $json2=ConvertTo-Json -Depth 7 -Compress -InputObject $Page2
    $feed=[Func[int,string]]({param($number) if($number -eq 1){return $json1};return $json2}.GetNewClosure())
    return $reader.Invoke($null,@($Key,$feed,$ct))
}
function Assert-ReleaseRejected([string]$Key,[object[]]$Rows){
    try{[void](Read-StoreRelease $Key $Rows)}catch{
        if($_.Exception.GetBaseException() -is [IO.IOException]){return}
        throw
    }
    throw "Accepted an invalid $Key release"
}
function Assert-ReleaseVersion($Record,[string]$Version){
    if($releaseType.GetField('Version',$ins).GetValue($Record).ToString() -cne $Version){throw "Wrong edition or version, expected $Version"}
}
$ide=New-StoreRelease xynapse 2.10.0
$old=New-StoreRelease shifrus 1.4.7
$next=New-StoreRelease shifrus 1.11.0
$preview=New-StoreRelease shifrus 2.0.0
$preview.prerelease=$true
$release=Read-StoreRelease 'app:shifrus' @($old,$preview,$next)
Assert-ReleaseVersion $release 1.11.0
if($releaseType.GetField('Setup',$ins).GetValue($release) -or $releaseType.GetProperty('Summary',$ins).GetValue($release) -notmatch 'ZIP'){throw 'Shifrus must be portable only'}
if(!$approved.Invoke($null,@([Uri]$next.assets[0].browser_download_url,0))){throw 'Shifrus source rejected'}
Assert-ReleaseRejected shifrus @((New-StoreRelease shifrus 1.4.5))
foreach($case in 'mac','wrong-version','bad-digest','duplicate','wrong-origin'){
    $bad=New-StoreRelease shifrus 1.5.0
    switch($case){
        mac {$bad.assets=@($bad.assets[1])}
        wrong-version {$bad.assets[0].name='Shifrus-1.4.8-Windows.zip'}
        bad-digest {$bad.assets[0].digest=''}
        duplicate {$bad.assets+=@($bad.assets[0])}
        wrong-origin {$bad.assets[0].browser_download_url=$ide.assets[0].browser_download_url}
    }
    Assert-ReleaseRejected shifrus @($old,$bad)
}
'PASS Shifrus portable ZIP, future versions, exact asset and digest, no fallback'
$light=New-StoreRelease xynapse-light 2.20.1
$previous=New-StoreRelease xynapse 2.9.9
$draft=New-StoreRelease xynapse 3.2.0
$draft.draft=$true
$pre=New-StoreRelease xynapse 3.1.9
$pre.prerelease=$true
$rows=@($light,$draft,$previous,$pre,$ide)
Assert-ReleaseVersion (Read-StoreRelease Xynapse $rows) 2.10.0
Assert-ReleaseVersion (Read-StoreRelease XynapseLight $rows) 2.20.1
Assert-ReleaseVersion (Read-StoreRelease xynapse (@($light)*100) @($ide)) 2.10.0
Assert-ReleaseRejected xynapse @($light,$pre,$draft)
Assert-ReleaseRejected xynapse @($ide,$ide)
Assert-ReleaseRejected xynapse @((New-StoreRelease xynapse 1.108.1))
Assert-ReleaseVersion (Read-StoreRelease app:translate @((New-StoreRelease translate 2.0.0))) 2.0.0
$oldBeam=Read-StoreRelease app:beam @((New-StoreRelease beam 1.2.0))
if(!$releaseType.GetProperty('PreferBundle',$ins).GetValue($oldBeam)){throw 'Bundled Softbeam would downgrade'}
$noSig=New-StoreRelease beam 8.0.0
$noSig.assets=@($noSig.assets[0])
Assert-ReleaseRejected beam @($noSig)
foreach($case in 'host','checksum','size','state','duplicate','wrong-name','owner','empty'){
    $bad=New-StoreRelease xynapse 2.11.0
    switch($case){
        host {$bad.assets[0].browser_download_url='https://invalid.example/untrusted.exe'}
        checksum {$bad.assets[1].digest='sha256:00'}
        size {$bad.assets[0].size=0}
        state {$bad.assets[0].state='starter'}
        duplicate {$bad.assets+=@($bad.assets[0])}
        wrong-name {$bad.assets[0].name='XynapseLightSetup-x64-2.11.0.exe';$bad.assets=@($bad.assets[0])}
        owner {$bad.html_url='https://github.com/other/xynapse/releases/tag/v2.11.0'}
        empty {$bad.assets=@()}
    }
    Assert-ReleaseRejected xynapse @($ide,$bad)
}
$zipOnly=New-StoreRelease xynapse 2.13.3
$zipOnly.assets=@($zipOnly.assets[1])
$single=Read-StoreRelease xynapse @($ide,$zipOnly)
Assert-ReleaseVersion $single 2.13.3
if($releaseType.GetField('Setup',$ins).GetValue($single)){throw 'Stale setup offered alongside newest zip'}
foreach($u in 'http://github.com/jabrailkhalil/xynapse/releases/download/v1/a.exe','https://github.com.invalid.example/x','https://github.com/other/x/releases/download/v1/a.zip','https://evil@objects.githubusercontent.com/x','https://objects.githubusercontent.com:8888/x'){
    if($approved.Invoke($null,@([Uri]$u,1))){throw "Accepted redirect $u"}
}
if(!$approved.Invoke($null,@([Uri]'https://release-assets.githubusercontent.com/assets/test',1))){throw 'Rejected GitHub release CDN'}
$cancel=[Threading.CancellationToken]::new($true)
$blocked=$false
try{$reader.Invoke($null,@('xynapse',[Func[int,string]]{throw 'Canceled read called provider'},$cancel))}
catch{$blocked=$_.Exception.GetBaseException() -is [OperationCanceledException]}
if(!$blocked){throw 'Canceled metadata request was allowed'}
'PASS Store releases, editions, pagination, stable tags, failed metadata, source allowlist, no downgrade, cancellation'
# Future release names can change order, casing, optional version and separators.
function New-StoreAlias([string]$Kind,[string]$Tag,[string]$ExeName,[string]$ArchiveName){
    $variant=New-StoreRelease $Kind '5.10.2'
    $base=$variant.html_url.Substring(0,$variant.html_url.IndexOf('/tag/'))
    $variant.tag_name=$Tag
    $variant.html_url="$base/tag/$Tag"
    $variant.assets[0].name=$ExeName
    $variant.assets[1].name=$ArchiveName
    foreach($asset in $variant.assets){$asset.browser_download_url="$base/download/$Tag/"+$asset.name}
    return $variant
}
$ideNext=New-StoreAlias xynapse 'Xynapse-v5.10.2' 'Xynapse-Windows-x64-Setup-v5.10.2.exe' 'Xynapse-Portable-x64.zip'
$lightNext=New-StoreAlias xynapse-light 'Xynapse-Light-v5.10.2' 'XynapseLightInstaller-win64-5.10.2.exe' 'Xynapse-Light-v5.10.2-portable-amd64.zip'
$tNext=New-StoreAlias translate 'click-n-translate-5.10.2' 'ClicknTranslate-v5.10.2-setup-x64.exe' 'Click-n-Translate-Win64-portable.zip'
$bNext=New-StoreAlias beam 'Softbeam-v5.10.2' 'Softbeam-5.10.2-Windows-x64.exe' 'Softbeam-5.10.2-Windows-x64.exe.sig'
foreach($entry in @(@('xynapse',$ideNext),@('xynapse-light',$lightNext),@('translate',$tNext),@('beam',$bNext))){
    $record=Read-StoreRelease $entry[0] @($entry[1])
    Assert-ReleaseVersion $record '5.10.2'
    $first=$releaseType.GetField('Setup',$ins).GetValue($record)
    if($first.GetType().GetField('Name',$ins).GetValue($first) -cne $entry[1].assets[0].name){throw 'Wrong executable selected'}
    $role=if($entry[0] -eq 'beam'){'Proof'}else{'Portable'}
    if(!$releaseType.GetField($role,$ins).GetValue($record)){throw "Missing $role"}
}
Assert-ReleaseVersion (Read-StoreRelease xynapse @($lightNext,$ide)) '2.10.0'
Assert-ReleaseVersion (Read-StoreRelease xynapse-light @($ideNext,$light)) '2.20.1'
$bare=New-StoreAlias translate '5.10.2' 'Click-n-Translate-v5.10.2-Installer-amd64.exe' 'ClicknTranslate-win64-portable.zip'
Assert-ReleaseVersion (Read-StoreRelease translate @($bare)) '5.10.2'
foreach($badName in 'XynapseSetup-arm64.exe','XynapseLightSetup-x64-5.10.2.exe','XynapseSetup-x64-5.10.1.exe','Xynapse-Debug-Setup-win64.exe','XynapseSetup.exe','XynapseInstaller-win64-5.10.2.exe.zip','XynapseSetup-x64-5.10.2.exe?download','../XynapseSetup-x64-5.10.2.exe'){
    $row=New-StoreAlias xynapse 'v5.10.2' $badName 'Xynapse-Portable-arm64.zip'
    Assert-ReleaseRejected xynapse @($ide,$row)
}
$ambiguous=New-StoreAlias xynapse 'v5.10.2' 'XynapseSetup-win64.exe' 'XynapseInstaller-5.10.2-x64.exe'
Assert-ReleaseRejected xynapse @($ide,$ambiguous)
$brokenProof=New-StoreAlias beam 'v5.10.2' 'Softbeam-5.10.2.exe' 'Softbeam.exe.sig'
Assert-ReleaseRejected beam @($brokenProof)
$retry=$releaseType.GetMethod('RetrySeconds',$st)
foreach($r in @(@(429,'2','90','',90),@(403,'0','','1300',300),@(403,'2','','',0),@(403,'1','60','',60),@(429,'','','',60),@(403,'0','9000','',3600),@(500,'0','','',0))){
    if($retry.Invoke($null,@($r[0],$r[1],$r[2],$r[3],[long]1000)) -ne $r[4]){throw 'Wrong GitHub retry interval'}
}
$limitJson=ConvertTo-Json -InputObject (@($light)*100) -Depth 7 -Compress
$limitFeed=[Func[int,string]]({param($n) if($n -gt 8){throw 'Page cap bypassed'};return $limitJson}.GetNewClosure())
$rejected=$false
try{[void]$reader.Invoke($null,@('xynapse',$limitFeed,$ct))}catch{$rejected=$_.Exception.GetBaseException() -is [IO.IOException]}
if(!$rejected){throw 'Incomplete release pagination accepted'}
$vendor=$library.GetType('Clicknwin.DirectInstall').GetMethod('VendorRedirect',$st)
$source=[Uri]'https://download.mozilla.org/?product=firefox-latest-ssl'
foreach($url in 'http://download.mozilla.org/a','https://download-installer.cdn.mozilla.net.example.org/file','https://dl.google.com/other.exe','https://download.mozilla.org:8443/file','https://user@download.mozilla.org/file'){
    if($vendor.Invoke($null,@($source,[Uri]$url,1))){throw 'Unexpected redirect allowed'}
}
if(!$vendor.Invoke($null,@($source,[Uri]'https://download-installer.cdn.mozilla.net/file.exe',1))){throw 'Official Mozilla CDN rejected'}
$trayType=$library.GetType('Clicknwin.TrayApp')
$planType=$library.GetType('Clicknwin.InstallPlan')
foreach($r in @(@('ear','9NBLGGH516XP',''),@('monitor','9NW33J738BL0','emoacht.Monitorian'),@('quicklook','9NV4BS3L1H4S','QL-Win.QuickLook'))){
    $app=$trayType.GetMethod('ById',$st).Invoke($null,@($r[0]))
    $plan=$planType.GetConstructors($ins)[0].Invoke(@($app,$true))
    if($trayType.GetField('Package',$ins).GetValue($app) -cne $r[1]){throw 'Incorrect Store product ID'}
    if($planType.GetProperty('Selected',$ins).GetValue($plan) -ne 'msstore'){throw 'Microsoft Store should remain the default'}
    $choices=@($planType.GetMethod('Choices',$ins).Invoke($plan,$null))
    if($choices -notcontains 'store-page'){throw 'Manual source unavailable'}
    if($r[2] -and ($choices -notcontains 'winget' -or $planType.GetProperty('Package',$ins).GetValue($plan) -cne $r[2])){throw 'Incorrect WinGet alternative'}
    if(!$r[2] -and $choices -contains 'winget'){throw 'Obsolete EarTrumpet package offered'}
}
'PASS future releases, alternative filenames, ambiguous builds, retries, pagination cap, redirects and official Store identities'
# Selection wrappers must not turn a library lookup into a launch argument.
foreach($id in 'Valve.Steam','EpicGames.EpicGamesLauncher','Telegram.TelegramDesktop','msstore:9NKSQGP7F2NH','Spotify.Spotify','chen08209.FlClash','2dust.v2rayN','zed.rainxch.githubstore','Xynapse','XynapseLight'){
    $isIde=$id -in 'Xynapse','XynapseLight'
    $key=if($isIde){$id}else{'catalog:'+$id}
    $external=$null;if(!$isIde){$external=[string]$id}
    $item=$trayType.GetConstructors($ins)[0].Invoke(@([string]$key,[string]$id,'Hint','apps','',$external,'',$null,$null,$null))
    $plan=$planType.GetConstructors($ins)[0].Invoke(@($item,$true))
    $route=if($isIde){'github'}else{'winget'}
    if($planType.GetProperty('Selected',$ins).GetValue($plan) -ne $route){throw "Wrong package source for $id"}
    if($planType.GetProperty('Alternative',$ins).GetValue($plan)){throw "Duplicate source on $id"}
    if($id.StartsWith('msstore:') -and $planType.GetProperty('Caption',$ins).GetValue($plan) -cne 'Microsoft Store'){throw 'Incorrect Store source caption'}
}
'PASS mixed featured selection routes 8 catalog packages plus both Xynapse editions'
