#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
native=false
if [[ "$#" -gt 0 ]]; then
    [[ "$#" == 1 && "$1" == "--native" ]] || { echo "Usage: $0 [--native]" >&2; exit 2; }
    native=true
    export CLICKNWIN_TEST_FINDER=1 CLICKNWIN_TEST_FSEVENTS=1
fi
mkdir -p dist/tests
work=$(mktemp -d "$PWD/dist/test.XXXXXX")
trap 'rm -rf "$work"' EXIT
cp -R Core Tests "$work/"
python3 catalog.py "$work/Core/ClassicCatalog.swift"
for suite in "$work"/Tests/*Tests.swift; do
    name=$(basename "$suite" .swift)
    echo "== $name =="
    xcrun swiftc -swift-version 6 -Onone -whole-module-optimization -warnings-as-errors \
        -target "$(uname -m)-apple-macos14.0" -parse-as-library \
        "$work"/Core/*.swift "$suite" -o "$work/$name"
    mv "$work/$name" "dist/tests/$name"
    if [[ "$name" == SystemTests && "$native" == true ]]; then
        "dist/tests/$name" --recognition --reports --compile-apple-events
    elif [[ "$name" == SettingsTests && "$native" == true ]]; then
        "dist/tests/$name" --compile-apple-events
    elif [[ "$name" == DiskImageTests && "$native" == true ]]; then
        "dist/tests/$name" --create
    else
        "dist/tests/$name"
    fi
done
echo "== Integration =="
if [[ "$native" == true ]]; then
    ./integration.sh --player --services
else
    ./integration.sh
fi
