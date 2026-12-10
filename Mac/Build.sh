#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 1 ]]; then
    echo "Usage: bash Mac/Build.sh OUTPUT_DIRECTORY" >&2
    exit 2
fi

if [[ $(uname -s) != Darwin ]]; then
    echo "Building OpenIZMO.app requires macOS and the Xcode command line tools." >&2
    exit 1
fi

root=$(cd "$(dirname "$0")/.." && pwd)
mkdir -p -- "$1"
output=$(cd "$1" && pwd)
app="$output/OpenIZMO.app"
archive="$output/OpenIZMO-macOS.zip"
if [[ -e $app || -L $app || -e $archive || -L $archive ]]; then
    echo "Select an output directory without an existing OpenIZMO app or archive." >&2
    exit 1
fi

work=$(mktemp -d "$output/.openizmo-build.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
export TMPDIR="$work"
sdk=$(xcrun --sdk macosx --show-sdk-path)
for architecture in arm64 x86_64; do
    xcrun swiftc -sdk "$sdk" -target "$architecture-apple-macos12.0" -swift-version 5 \
        -module-cache-path "$work/module-cache-$architecture" -parse-as-library -O \
        "$root/Mac/Sources/OpenIZMO/"*.swift -o "$work/$architecture"
done

staged="$work/OpenIZMO.app"
mkdir -p "$staged/Contents/MacOS" "$staged/Contents/Resources"
cp "$root/Mac/Info.plist" "$staged/Contents/Info.plist"
cp "$root/Shared/Profiles.json" "$root/Bench/Assets/OpenIzmoSounds.knzf" "$staged/Contents/Resources/"
xcrun lipo -create "$work/arm64" "$work/x86_64" -output "$staged/Contents/MacOS/OpenIZMO"
xcrun lipo "$staged/Contents/MacOS/OpenIZMO" -verify_arch arm64 x86_64
chmod 755 "$staged/Contents/MacOS/OpenIZMO"
codesign --force --sign - "$staged"
codesign --verify --strict "$staged"
"$staged/Contents/MacOS/OpenIZMO" --check
ditto -c -k --keepParent "$staged" "$work/OpenIZMO-macOS.zip"
mv "$staged" "$app"
mv "$work/OpenIZMO-macOS.zip" "$archive"
printf '%s\n' "$archive"
