#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p dist/tests
work=$(mktemp -d "$PWD/dist/integration.XXXXXX")
trap 'rm -rf "$work"' EXIT
cp -R App Core "$work/"
python3 catalog.py "$work/Core/ClassicCatalog.swift"
cp ../messages.json ../europe.json ../Libraries/WinUtilApps.tsv "$work/Core/MacLanguages.json" "$work/"
cp "$work/Core/WindowsCommands.tsv" "$work/"
xcrun swiftc -swift-version 6 -Onone -whole-module-optimization -warnings-as-errors \
    -target "$(uname -m)-apple-macos14.0" -D CLICKNWIN_TESTING -parse-as-library \
    "$work"/Core/*.swift "$work"/App/*.swift Tests/Integration.swift Tests/ControlTests.swift -o "$work/integration"
"$work/integration" "$@"
# The entry point reads Bundle.main. Exercise the other two roles in fresh
# unsigned fixture bundles, separate from all installed identifiers and data.
check_edition() {
    local role=$1 metadata="$work/Test$2.app/Contents/Info.plist"
    local executable="$work/Test$2.app/Contents/MacOS/ClicknWin$2"
    mkdir -p "$(dirname "$executable")"
    cp Info.plist "$metadata"
    plutil -replace CFBundleIdentifier -string "dev.clickn.clicknwin.mac.integration.$role" "$metadata"
    plutil -replace CFBundleExecutable -string "ClicknWin$2" "$metadata"
    cp "$work/integration" "$executable"
    "$executable" --edition "$role"
    if [[ "$role" == portable ]]; then
        "$executable" --edition portable --reopen
    fi
}
check_edition search Search
check_edition portable Portable
