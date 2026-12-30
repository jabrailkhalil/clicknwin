#!/bin/bash
# Package the release binaries that ./build.sh created. Check each extracted app.
set -euo pipefail
cd "$(dirname "$0")"
if [[ $# -gt 0 ]] && [[ $# -ne 1 || "$1" != "--dmg" ]]; then
    echo "Usage: $0 [--dmg]" >&2
    exit 2
fi
version=$(plutil -extract CFBundleShortVersionString raw Info.plist)
expectedID=$(plutil -extract CFBundleIdentifier raw Info.plist)
cd dist
work=$(mktemp -d "$PWD/package.XXXXXX")
mounted=false
cleanup_package() {
    if "$mounted" && ! hdiutil detach "$work/volume"; then
        echo "Unmount $work/volume before removing $work" >&2
        return
    fi
    rm -rf "$work"
}
trap cleanup_package EXIT
package() {
    local bundle=$1 archive="$2-macOS-$version.zip" identifier=$3 executable=$4
    local plist="$bundle/Contents/Info.plist"
    [[ "$(plutil -extract CFBundleShortVersionString raw "$plist")" == "$version" ]]
    [[ "$(plutil -extract CFBundleIdentifier raw "$plist")" == "$identifier" ]]
    [[ "$(plutil -extract CFBundleExecutable raw "$plist")" == "$executable" ]]
    for arch in arm64 x86_64; do
        lipo "$bundle/Contents/MacOS/$executable" -verify_arch "$arch"
    done
    codesign --verify --deep --strict --all-architectures "$bundle"
    ditto -c -k --keepParent "$bundle" "$work/$archive"
    ditto -x -k "$work/$archive" "$work/unpacked"
    codesign --verify --deep --strict --all-architectures "$work/unpacked/$bundle"
    diff -qr "$bundle" "$work/unpacked/$bundle"
    mv "$work/$archive" .
    shasum -a 256 "$archive" >"$archive.sha256"
    shasum -a 256 -c "$archive.sha256"
}
package ClicknWin.app ClicknWin "$expectedID" ClicknWin
package "ClicknWin Search.app" ClicknWin-Search "$expectedID.search" ClicknWinSearch
package "ClicknWin Portable.app" ClicknWin-Portable "$expectedID.portable" ClicknWinPortable
if [[ $# == 1 ]]; then
    # Only the installable builds belong on a read-only volume. Portable
    # needs its own writable folder, so it travels in the separate ZIP.
    image="ClicknWin-macOS-$version.dmg"
    mkdir "$work/installer" "$work/volume"
    for bundle in ClicknWin.app "ClicknWin Search.app"; do
        ditto "$bundle" "$work/installer/$bundle"
    done
    ln -s /Applications "$work/installer/Applications"
    cp ../README.md ../PARITY.ru.md "$work/installer/"
    hdiutil create -quiet -srcfolder "$work/installer" -format UDZO -volname "ClicknWin $version" \
        -nospotlight -noskipunreadable -srcowners any "$work/$image"
    hdiutil verify -quiet -nocache "$work/$image"
    hdiutil attach -quiet -readonly -nobrowse -noautoopen -mountpoint "$work/volume" "$work/$image"
    mounted=true
    [[ "$(readlink "$work/volume/Applications")" == /Applications ]]
    for bundle in ClicknWin.app "ClicknWin Search.app"; do
        codesign --verify --deep --strict --all-architectures "$work/volume/$bundle"
        diff -qr "$bundle" "$work/volume/$bundle"
    done
    hdiutil detach -quiet "$work/volume"
    mounted=false
    mv "$work/$image" .
    shasum -a 256 "$image" > "$image.sha256"
    shasum -a 256 -c "$image.sha256"
fi
