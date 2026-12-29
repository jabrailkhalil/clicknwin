#!/bin/bash
# Reproducible, relocatable Python distribution from the upstream GitHub release.
set -euo pipefail
cd "$(dirname "$0")/.."
case "$(uname -m)" in
    arm64) cpu=aarch64; digest=608715a9847420a9928bdf8d2fb8138b85fdd688880a5f957c25513160597255 ;;
    x86_64) cpu=x86_64; digest=c6383b7e07bfda82bde259e716b1a66b57e794601bc883c4a60a14d5685fa995 ;;
    *) exit 2 ;;
esac
archive="cpython-3.12.16+20261215-$cpu-apple-darwin-install_only_stripped.tar.gz"
mkdir -p build
cd build
gh release download 20261215 --repo astral-sh/python-build-standalone --pattern "$archive" --skip-existing
echo "$digest  $archive" | shasum -a 256 -c -
tar -xzf "$archive"
python/bin/python3 -I -B -c "import sqlite3, plistlib; print(sqlite3.sqlite_version)"
