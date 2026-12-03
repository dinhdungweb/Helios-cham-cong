#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
project="$root/src/Helios.Attendance.Mac"
architecture="${1:-$(uname -m)}"
case "$architecture" in
    arm64) rid=osx-arm64 ;;
    x86_64|x64) rid=osx-x64 ;;
    *) echo "Kiến trúc macOS chưa hỗ trợ: $architecture" >&2; exit 1 ;;
esac

if [[ "$(uname -s)" != Darwin ]]; then
    echo "Chạy script đóng gói trên macOS." >&2
    exit 1
fi

output="$root/publish/$rid"
mkdir -p "$output"
temporary="$(mktemp -d "$output/.bundle.XXXXXX")"
trap 'rm -rf "$temporary"' EXIT
app="$temporary/HOFFICE.app"
iconset="$temporary/hoffice.iconset"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" "$iconset"

(
    cd "$project"
    "${DOTNET_BIN:-dotnet}" publish -c Release -r "$rid" --self-contained true \
        -p:PublishSingleFile=true -o "$app/Contents/MacOS"
)
mv "$app/Contents/MacOS/THIRD-PARTY-NOTICES.txt" "$app/Contents/Resources/"
rm -f "$app/Contents/MacOS/HeliosAttendanceMac.pdb" "$app/Contents/MacOS/Helios.Attendance.Core.pdb"
cp "$project/Info.plist" "$app/Contents/Info.plist"
sips -s format png "$root/src/Helios.Attendance.App/Assets/hoffice.ico" --out "$temporary/icon.png" >/dev/null
for size in 16 32 128 256 512; do
    sips -z "$size" "$size" "$temporary/icon.png" --out "$iconset/icon_${size}x${size}.png" >/dev/null
    doubled=$((size * 2))
    sips -z "$doubled" "$doubled" "$temporary/icon.png" --out "$iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$iconset" -o "$app/Contents/Resources/hoffice.icns"
plutil -lint "$app/Contents/Info.plist"

while IFS= read -r -d '' library; do
    codesign --force --sign - "$library"
done < <(find "$app/Contents/MacOS" -name '*.dylib' -type f -print0)
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"

ditto -c -k --keepParent "$app" "$temporary/HOFFICE-$rid.zip"
if [[ -d "$output/HOFFICE.app" ]]; then
    mv "$output/HOFFICE.app" "$temporary/previous.app"
fi
mv "$app" "$output/HOFFICE.app"
mv -f "$temporary/HOFFICE-$rid.zip" "$output/HOFFICE-$rid.zip"
codesign --verify --deep --strict "$output/HOFFICE.app"
printf 'HOFFICE.app: %s\nZIP: %s\n' "$output/HOFFICE.app" "$output/HOFFICE-$rid.zip"
