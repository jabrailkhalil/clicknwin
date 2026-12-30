#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p dist
work=$(mktemp -d "$PWD/dist/build.XXXXXX")
trap 'rm -rf "$work"' EXIT
archs=(arm64 x86_64)
flags=(-O -whole-module-optimization)
name=ClicknWin.app
searchName="ClicknWin Search.app"
portableName="ClicknWin Portable.app"
checkLaunch=false
if [[ "$#" -gt 0 ]]; then
    [[ "$#" == 1 && ( "$1" == "--debug" || "$1" == "--check-launch" ) ]] ||
        { echo "Usage: $0 [--debug | --check-launch]" >&2; exit 2; }
    archs=("$(uname -m)")
    flags=(-Onone -whole-module-optimization)
    name=ClicknWinDebug.app
    searchName="ClicknWin Search Debug.app"
    portableName="ClicknWin Portable Debug.app"
    if [[ "$1" == --check-launch ]]; then
        checkLaunch=true
        flags+=(-D CLICKNWIN_LAUNCH_TEST -warnings-as-errors)
    fi
fi
app="$work/$name"
resources="$app/Contents/Resources"
bin="$app/Contents/MacOS/ClicknWin"
mkdir -p "$resources" "$app/Contents/MacOS"
# Use one source snapshot for both architectures.
cp -R App Core "$work/"
python3 catalog.py "$work/Core/ClassicCatalog.swift"
if "$checkLaunch"; then cp Tests/LaunchCheck.swift "$work/App/"; fi
plutil -lint Info.plist
plist="$app/Contents/Info.plist"
cp Info.plist "$plist"
if [[ "$name" == ClicknWinDebug.app ]]; then
    plutil -replace CFBundleIdentifier -string dev.clickn.clicknwin.mac.debug "$plist"
    plutil -replace CFBundleDisplayName -string "cliknwin Debug" "$plist"
    if "$checkLaunch"; then
        plutil -replace CFBundleIdentifier -string dev.clickn.clicknwin.mac.launchtest "$plist"
    fi
else
    plutil -insert NSServices -json "$(plutil -convert json -o - "$work/Core/SettingsServices.plist")" "$plist"
    cp -R "$work/Core/SettingsServices/" "$resources/"
fi
plutil -lint "$plist"
binaries=()
for arch in "${archs[@]}"; do
    echo "Building $arch"
    xcrun swiftc -swift-version 6 "${flags[@]}" -target "$arch-apple-macos14.0" \
        -module-name ClicknWinMac "$work"/Core/*.swift "$work"/App/*.swift -o "$work/$arch"
    binaries+=("$work/$arch")
done
lipo -create "${binaries[@]}" -output "$bin"
built=$(lipo -archs "$bin")
echo "$built"
for arch in "${archs[@]}"; do [[ " $built " == *" $arch "* ]]; done
icons="$work/ClicknWin.iconset"
mkdir "$icons"
for n in 16 32 128 256 512; do
    sips -z "$n" "$n" ../Assets/brand.png --out "$icons/icon_${n}x$n.png" >/dev/null
    sips -z "$((2*n))" "$((2*n))" ../Assets/brand.png --out "$icons/icon_${n}x$n@2x.png" >/dev/null
done
iconutil -c icns "$icons" -o "$resources/ClicknWin.icns"
cp ../Assets/Companions/welcome.png README.md PARITY.ru.md "$resources/"
cp "$work/Core/WindowsCommands.tsv" "$resources/"
cp ../Assets/Fluent/*.png "$resources/"
cp ../Assets/Fluent/LICENSE.txt "$resources/Fluent-LICENSE.txt"
cp ../Libraries/WinUtil-LICENSE.txt ../Libraries/WinUtilApps.tsv ../messages.json ../europe.json "$work/Core/MacLanguages.json" "$resources/"
unzip -nq ../Assets/CatalogIcons.zip '*.png' -d "$resources"
# Independent editions have separate preferences and never publish duplicate Services.
make_edition() {
    local copy="$work/$1" suffix="$2" title="$3"
    local metadata="$copy/Contents/Info.plist"
    ditto "$app" "$copy"
    mv "$copy/Contents/MacOS/ClicknWin" "$copy/Contents/MacOS/ClicknWin$title"
    plutil -replace CFBundleExecutable -string "ClicknWin$title" "$metadata"
    plutil -replace CFBundleIdentifier -string "$(plutil -extract CFBundleIdentifier raw "$plist").$suffix" "$metadata"
    plutil -replace CFBundleDisplayName -string "cliknwin $title" "$metadata"
    plutil -replace CFBundleName -string "cliknwin $title" "$metadata"
    if [[ "$name" == ClicknWin.app ]]; then
        plutil -remove NSServices "$metadata"
    fi
    plutil -lint "$metadata"
}
make_edition "$searchName" search Search
# Search stays lightweight. The dashboard and Portable can export the verified ZIP.
if [[ -n "${SHIFRUS_ARCHIVE:-}" ]]; then
    bash ../../Mac/tools/embed-shifrus.sh "$work" "$resources" "$SHIFRUS_ARCHIVE"
    # Different 1.4.8 builds ship different Safari lists. Record only the
    # modules present in the verified app, before signing both editions.
    for key in easy ru privacy away; do
        blocker="$work/verify/Shifrus.app/Contents/PlugIns/Shifrus-$key.appex/Contents"
        [[ -d "$blocker" ]] || continue
        test "$(plutil -extract CFBundleIdentifier raw "$blocker/Info.plist")" = "dev.clickn.shifrus.$key"
        test -s "$blocker/Resources/blockerList.json"
        test -x "$blocker/MacOS/ShifrusBlocker"
        plutil -insert "ShifrusSafari_$key" -bool YES "$plist"
    done
fi
make_edition "$portableName" portable Portable
for bundle in "$app" "$work/$searchName" "$work/$portableName"; do
    codesign --force --sign - "$bundle"
    codesign --verify --deep --strict "$bundle"
done
if "$checkLaunch"; then
    "$app/Contents/MacOS/ClicknWin"
    "$work/$searchName/Contents/MacOS/ClicknWinSearch"
    "$work/$portableName/Contents/MacOS/ClicknWinPortable"
    exit 0
fi
for bundle in "$name" "$searchName" "$portableName"; do
    if [[ -e "dist/$bundle" ]]; then
        mv "dist/$bundle" "$work/previous-$bundle"
    fi
    mv "$work/$bundle" dist/
    echo "$PWD/dist/$bundle"
done
