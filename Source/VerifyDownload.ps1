# Download this verifier from the project tag, separately from the file being checked.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$File, [string]$ManifestDirectory)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Security
$target=Get-Item -LiteralPath $File
if(!$ManifestDirectory){$ManifestDirectory=$target.DirectoryName}
$manifest=(Get-Item -LiteralPath (Join-Path $ManifestDirectory 'SHA256SUMS.txt')).FullName
$data=[IO.File]::ReadAllBytes($manifest)
$cms=[Security.Cryptography.Pkcs.SignedCms]::new([Security.Cryptography.Pkcs.ContentInfo]::new($data),$true)
$cms.Decode([IO.File]::ReadAllBytes($manifest+'.p7s'))
if(!$cms.Detached -or $cms.SignerInfos.Count -ne 1 -or $cms.SignerInfos[0].DigestAlgorithm.Value -ne '2.16.840.1.101.3.4.2.1'){throw 'Expected one detached SHA-256 signature.'}
# Validate this project's signature only. This does not confer Windows publisher trust.
$cms.CheckSignature($true)
$sha=[Security.Cryptography.SHA256]::Create()
try{$pin=[BitConverter]::ToString($sha.ComputeHash($cms.SignerInfos[0].Certificate.RawData)).Replace('-','')}finally{$sha.Dispose()}
if($pin -cne 'AB623BCAB117CF0AC9A0701FE9DF2CA7BFB1DCFFB81A74C7610E20D647AF784E'){throw 'Wrong project certificate.'}
$expected=@{}
foreach($line in ([Text.Encoding]::ASCII.GetString($data).TrimEnd() -split '\r?\n')){
    if($line -cnotmatch '^([a-f0-9]{64})  ((?:cliknwin|clicknwin)(?:-offline\.zip|-portable\.zip|-setup\.msi|\.exe)|(?:cliknwin|ClickNWin)\.Search\.exe|version\.txt)$'){throw 'Invalid manifest entry.'}
    if($expected.ContainsKey($Matches[2])){throw 'Duplicate manifest entry.'}
    $expected[$Matches[2]]=$Matches[1]
}
if(!$expected.ContainsKey($target.Name) -or $expected[$target.Name] -ne (Get-FileHash -LiteralPath $target.FullName -Algorithm SHA256).Hash){
    throw 'File missing from manifest or SHA-256 mismatch.'
}
"PASS $($target.Name) matches the project signature and SHA-256. Self-signed certificate, no Windows trust changes."
