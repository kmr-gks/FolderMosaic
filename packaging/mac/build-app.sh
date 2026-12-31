#!/bin/sh
# Builds FolderMosaic.app and packs it into a zip. Runs on macOS.
# Usage: build-app.sh <arm64|x64> <version> <output folder>
set -eu

arch=$1
version=$2
mkdir -p "$3"
out=$(cd "$3" && pwd)
root=$(cd "$(dirname "$0")/../.." && pwd)
app="$out/$arch/FolderMosaic.app"

rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
dotnet publish "$root/src/FolderMosaic.Mac" -c Release -r "osx-$arch" --self-contained \
    -p:Version="$version" -p:DebugType=embedded -o "$app/Contents/MacOS"

# The bundle version may only have numbers and dots.
sed "s/@VERSION@/${version%%-*}/g" "$root/packaging/mac/Info.plist" > "$app/Contents/Info.plist"
plutil -lint "$app/Contents/Info.plist"

# An ad-hoc signature: enough for Apple silicon to run it, but not a developer identity.
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"

ditto -c -k --keepParent "$app" "$out/FolderMosaic-mac-$arch.zip"
