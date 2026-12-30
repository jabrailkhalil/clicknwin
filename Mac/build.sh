#!/bin/bash
# Local build: bash Mac/build.sh. CI can include an already verified relocatable CPython.
set -euo pipefail
cd "$(dirname "$0")"
arch="$(uname -m)"
out="$PWD/build"
mkdir -p "$out"
stage="$(mktemp -d "$out/pack.XXXXXX")"
app="$stage/cliknwin.app"
contents="$app/Contents"
res="$contents/Resources"
mkdir -p "$contents/MacOS" "$res/backend" "$res/web/assets" "$stage/AppIcon.iconset"
cp native/Info.plist "$contents/Info.plist"
plutil -lint "$contents/Info.plist"
cp backend/*.py backend/catalog.json backend/brew_packages.json "$res/backend/"
cp web/*.html web/*.css web/*.js "$res/web/"
cp -R ../Source/Assets/Fluent "$res/web/assets/"
cp ../Source/Assets/Companions/welcome.png ../Source/Assets/Companions/README.md "$res/web/assets/"
cp ../Source/Assets/brand.png "$res/web/assets/"
cp ../Source/Assets/translate.ico ../Source/Assets/softbeam.ico ../Source/Assets/shifrus.ico "$res/web/assets/"
unzip -q ../Source/Assets/CatalogIcons.zip -d "$res/web/assets/catalog"
cp ../Source/Libraries/Devicon-LICENSE.txt "$res/"
cp -R ../Source/Presets "$res/"
cp ../Source/Libraries/WinUtil-LICENSE.txt "$res/"
# Only a build-time input. Local developers can omit the companion completely.
if [[ -n "${2:-}" ]]; then
    bash tools/embed-shifrus.sh "$stage" "$res" "$2"
fi
if [[ -n "${1:-}" ]]; then
    test -x "$1/bin/python3"
    ditto "$1" "$res/python"
    # Sign copied Mach-O binaries first. Preserve the runtime's license files.
    find "$res/python" -type f \( -name '*.so' -o -name '*.dylib' -o -name 'python3.*' \) -print0 |
    while IFS= read -r -d '' bin; do
        if file -b "$bin" | grep -q 'Mach-O'; then
            codesign --force --sign - "$bin" 2>/dev/null
        fi
    done
fi
for n in 16 32 128 256 512; do
    sips -z "$n" "$n" "$res/web/assets/brand.png" --out "$stage/AppIcon.iconset/icon_${n}x${n}.png" >/dev/null
    sips -z "$((n*2))" "$((n*2))" "$res/web/assets/brand.png" --out "$stage/AppIcon.iconset/icon_${n}x${n}@2x.png" >/dev/null
done
iconutil --convert icns -o "$res/AppIcon.icns" "$stage/AppIcon.iconset"
xcrun swiftc -swift-version 5 -O -target "$arch-apple-macos13.0" -framework AppKit -framework WebKit \
    -framework Carbon -framework CoreServices -framework ServiceManagement -framework UniformTypeIdentifiers \
    native/*.swift -o "$contents/MacOS/cliknwin"
codesign --force --sign - "$app"
codesign --verify --strict "$app"
if [[ -e "$out/cliknwin.app" ]]; then
    mv "$out/cliknwin.app" "$stage/Previous.app"
fi
mv "$app" "$out/cliknwin.app"
ditto -c -k --sequesterRsrc --keepParent "$out/cliknwin.app" "$out/cliknwin-macOS-$arch.zip"
shasum -a 256 "$out/cliknwin-macOS-$arch.zip"
