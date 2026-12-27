# Recycle Bin review in Cleanup

Emptying the Recycle Bin is an explicit choice. Cleanup processes it before moving any selected downloads to the bin. Windows still asks for final confirmation. If you have deleted or restored anything since reviewing the list, cancel the prompt and scan again.

## What Click’n’Win checks

1. The preview reads the [item count and total size](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shqueryrecyclebinw). For a nonempty bin it [enumerates the virtual Shell folder](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ishellfolder-enumobjects) and reads the totals again.
2. Click’n’Win keeps an in-memory SHA-256 digest for each [child item identifier](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ienumidlist-next). It does not resolve original paths, open files, traverse deleted folders or save these digests to disk.
3. Before requesting permanent deletion, Cleanup repeats the review and requires the same **nonempty set of identifiers**, count and size. Order does not matter. A replacement with the same size and a different identifier blocks the operation.
4. Cleanup calls [SHEmptyRecycleBin](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shemptyrecyclebinw) with flags set to zero to keep Windows confirmation enabled. It reports success only after Windows returns success and the bin reads as empty.

Incomplete, malformed, duplicate or unreadable results cancel the check. Each review allows three seconds, 50,000 items and 64 MiB of identifiers. If one Shell read stalls, it can finish in the background without triggering any deletion. At most one reader runs at a time. If review is unavailable, open the Recycle Bin in Explorer to inspect it manually.

## Limits

Windows empties the current bin across drives. Its confirmation dialog **does not lock the reviewed items**. An item added between the last check and completion of the Windows operation may also be removed. This review compares top-level Shell identifiers and totals. It cannot detect a change that leaves those identifiers and totals untouched. These checks cover the Cleanup page. The separate tray utility offers the standard Windows command.

## Test with synthetic data

Run the following command from the project root after building. The test substitutes item IDs and totals, then checks the real Shell enumerator on a temporary fixture folder. It never queries or empties the user's Recycle Bin.

```powershell
powershell.exe -NoProfile -File .\Source\Checks\BinSnapshot.ps1 -Exe .\clicknwin.exe
```
