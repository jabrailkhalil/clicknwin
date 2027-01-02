# Windows distribution

Use a fresh staging directory outside the source tree. Build the Windows x64 binaries with Windows PowerShell, .NET Framework 4.8 and WiX Toolset 5. The public development build is unsigned. The maintainer builds the two EXEs with `SignCommunity.ps1 -Mode Build` and `-Mode Search` using the project key instead.

```powershell
$src = (Resolve-Path .\Source).Path
$out = [IO.Directory]::CreateDirectory((Join-Path $PWD 'dist\0.23.2')).FullName
.\Source\build.ps1 -Destination $out
.\Source\Standalone\BuildSearch.ps1 -Destination $out
$version = [Reflection.AssemblyName]::GetAssemblyName("$out\cliknwin.exe").Version.ToString(3)
Copy-Item "$out\cliknwin.exe" "$out\clicknwin.exe"
Copy-Item "$out\cliknwin.Search.exe" "$out\ClickNWin.Search.exe"
wix build "$src\Packaging\cliknwin.wxs" -arch x64 -d Source=$src -d Output=$out -d Version=$version -o "$out\cliknwin-setup.msi" -intermediateFolder "$out\obj" -pdbtype none
if ($LASTEXITCODE) { throw 'WiX failed' }
Copy-Item "$out\cliknwin-setup.msi" "$out\clicknwin-setup.msi"
[IO.File]::WriteAllText("$out\version.txt", $version + [char]10, [Text.Encoding]::ASCII)
$payload = 'cliknwin.exe','cliknwin.Search.exe','ExplorerTAP.dll','ExplorerTAP-LICENSE.md','ExplorerTAP-2026.4-source.zip','Jepri-Cursors-LICENSE.txt' | ForEach-Object {Join-Path $out $_}
$payload += "$src\Packaging\portable.txt"
Compress-Archive -LiteralPath $payload -DestinationPath "$out\cliknwin-portable.zip"
Compress-Archive -LiteralPath ($payload + @("$out\clicknwin.exe","$out\ClickNWin.Search.exe")) -DestinationPath "$out\clicknwin-portable.zip"
```

The MSI uses a stable upgrade code, a local Programs directory and Start menu shortcuts. The installed marker selects MSI updates. Keep the two package markers separate. Portable reads its own Data directory and never registers an installation on first run. Explicit changes to Windows or third-party installations can affect the machine.

For the full bundle, add a Packages directory with verified Microsoft Visual C++ x86 and x64 redistributables, DirectX June 2010, .NET Framework 4.8.1 web installer, .NET repair tool and the pinned Click’n’Translate installer. Verify distributor signatures, sizes, hashes and redistribution terms before packaging. Use the same portable payload in both ZIP files. Network installers and WinGet can still require a connection.

On a fresh per-user installation, the MSI runs the installed executable once with `--install-login` after the transaction succeeds. It creates the same visible Startup shortcut as the application switch, targeting `cliknwin.exe --background` for the next sign-in. Existing settings, other copies and Windows Startup preferences are respected. Repairs and upgrades skip initialization. When upgrading an MSI, the installer runs the new executable with `--upgrade-links` in the user's context. It migrates existing startup shortcuts, Explorer commands and matching personal tool shortcuts to the renamed executables. The previous installation directory stays in place. Uninstall removes only a matching shortcut. Startup is optional and its failure does not invalidate the installation. The regular first launch retains the same fallback.

## Publishing

Sign the MSI with the same project certificate as the executables. Use the Windows SDK SignTool with SHA-256. Keep the private key local. Generate SHA256SUMS.txt and SHA256SUMS.txt.p7s with `SignCommunity.ps1 -Mode Manifest -Directory $out`. The update verifier pins the DER certificate fingerprint, checks the detached signature, then checks the exact file and version hashes. No root store changes are needed. A key change requires a migration release.

```powershell
.\Source\Checks\Release.ps1 -Directory $out
.\Source\Checks\Verify.ps1 -Exe "$out\cliknwin.exe"
```

Attach the six entries listed in the manifest plus both manifest files to a draft release. Compare every uploaded digest with the local files, then publish the stable tag in the form `v0.22.0`. Verify the latest redirect, manual links and update from an earlier version before distributing further.

## Local validation of 0.22.0

- Built and signed both x64 binaries, the per-user MSI and the release manifest. Tested verification from the portable archive, including a locked Search process, rollback and refusal of a changed payload, signature or version.
- Verified all 252 WinGet IDs against the installed 2026.1227.2023.8 index. The three Microsoft Store entries use a separate allowlist. Six first-party entries include the two bundled tools.
- Imported the six website language samples and a full set of 259 installable entries on Windows 11. No installer ran in the import check. Store checks cover branch-specific stable releases, changed asset names, pagination, cancellation and repeated inventory reads in parallel.
- Checked Chrome and Edge web app commands without deleting live apps. Reviewed Store and Search in six interface languages and tested both themes, keyboard controls and narrow windows on Windows 11.

## Local validation of 0.21.0

- Windows 11 x64. Both the MSI and portable helper upgraded a test build numbered 0.20.99 and relaunched the matching executable. The portable data sentinel survived. Tampered packages, modified signatures and a mismatched release version were rejected.
- The MSI was uninstalled from the app. A disposable profile verified cancellation, default retention and opt-in data removal with an unrelated neighbor file preserved. Profile cleanup precedes the Windows Installer handoff, so cancelling MSI afterwards does not restore removed data.
- Real catalog install and removal of PuTTY 0.85 x64. Windows Installer removed ten registered files and ten tracked registry keys. A separate comparison of 5,885 checked entries including PATH and shortcuts returned to baseline. One key could not be read in the additional scan. This was not a comparison of all system state.
- Run [SearchBenchmark.ps1](../Checks/SearchBenchmark.ps1) with `-Exe` pointing at the main executable from an indexed, writable directory. The script creates disposable files, waits for Windows Search and alternates the order of timed queries. [Raw results](../../docs/search-benchmark-0.21.0.json) exclude rendering and index preparation.

Keep both entry point names in the compatibility ZIP. The 0.22 and 0.23 updaters extract different names from that same archive. Use the smaller cliknwin ZIP for new installations. Preserve the original MSI upgrade code and verify the signed manifest against both previous clients. Portable application settings live in Data. Applied Explorer folder icons and undo records persist in the local Windows profile.
