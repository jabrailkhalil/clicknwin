#!/bin/bash
# Shared build-time input for the Classic and SwiftUI Store. CI pins the source revision.
set -euo pipefail
stage=$1
res=$2
test -f "$3" && test -s "$3"
mkdir -p "$stage/verify" "$res/Extras"
archive="$res/Extras/Shifrus-macos-universal.zip"
cp "$3" "$archive"
ditto -x -k "$archive" "$stage/verify"
companion="$stage/verify/Shifrus.app"
codesign --verify --deep --strict --all-architectures "$companion"
test "$(plutil -extract CFBundleIdentifier raw "$companion/Contents/Info.plist")" = dev.clickn.shifrus
test "$(plutil -extract CFBundleShortVersionString raw "$companion/Contents/Info.plist")" = 1.4.8
lipo "$companion/Contents/MacOS/shifrus" -verify_arch x86_64 arm64
shasum -a 256 "$archive" | awk '{print $1}' > "$archive.sha256"
