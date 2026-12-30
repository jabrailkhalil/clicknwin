"""Windows offline test: python -B tools/test_store_index.py. No WinGet installation required."""
import os
import sqlite3
import subprocess
from contextlib import closing
from pathlib import Path
from tempfile import TemporaryDirectory

if __package__:
    from .check_winget import catalog
else:
    from check_winget import catalog


CHECK = Path(__file__).resolve().parents[1] / "Source/Checks/StoreIndex.ps1"

# Only substitute package discovery, in a fresh PowerShell process. The real
# checker opens the synthetic database with Windows SQLite and reads the real TSV.
TEST = r"""
$ErrorActionPreference = 'Stop'
function Get-AppxPackage([string]$Name) {
    if ($Name -cne 'Microsoft.Winget.Source') { throw 'Unexpected package lookup' }
    [pscustomobject]@{
        PackageFamilyName = 'Microsoft.Winget.Source_8wekyb3d8bbwe'
        InstallLocation = $env:TEMP
        Version = 'SYNTHETIC'
    }
}
& $env:STORE_CHECK
foreach ($case in 'absent','empty','case','duplicate') {
    try {
        & $env:STORE_CHECK -Catalog (Join-Path $env:TEMP "$case.tsv")
        throw "Unexpected acceptance of $case"
    } catch {
        $expected = if ($case -eq 'duplicate') { 'Empty or duplicate identifier*' }
                    else { 'Missing from the local WinGet index*' }
        if ($_.Exception.GetBaseException().Message -notlike $expected) { throw }
        "PASS synthetic WinGet fixture rejects $case"
    }
}
"""


def main():
    packages, _ = catalog()
    with TemporaryDirectory() as folder:
        root = Path(folder)
        db = root / "Public/index.db"
        db.parent.mkdir()
        with closing(sqlite3.connect(db)) as conn, conn:
            conn.execute("CREATE TABLE packages (id TEXT PRIMARY KEY, latest_version TEXT)")
            conn.executemany("INSERT INTO packages VALUES (?, '1.0')", ((p,) for p in packages))
            conn.execute("INSERT INTO packages VALUES ('Fixture.Empty', '  ')")

        valid = next(p for p in packages if p.swapcase() != p)
        for case, ids in {
            "absent": "Fixture.Missing",
            "empty": "Fixture.Empty",
            "case": valid.swapcase(),
            "duplicate": valid + "\n" + valid.swapcase(),
        }.items():
            (root / f"{case}.tsv").write_text(ids + "\n", encoding="utf-8")

        before = db.read_bytes()
        subprocess.run(
            ["powershell.exe", "-NoProfile", "-NonInteractive",
             "-ExecutionPolicy", "RemoteSigned", "-Command", TEST],
            cwd=root, env=dict(os.environ, TEMP=folder, TMP=folder, STORE_CHECK=str(CHECK)),
            check=True, timeout=60,
        )
        if db.read_bytes() != before:
            raise RuntimeError("Synthetic WinGet database changed")
        print("PASS synthetic index unchanged")


if __name__ == "__main__":
    main()
