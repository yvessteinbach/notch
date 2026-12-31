#!/bin/sh
# Builds dist/Notch.app. Run on macOS: sh scripts/bundle-mac.sh [arm64|x64]
set -e
cd "$(dirname "$0")/.."

arch=$1
if [ -z "$arch" ]; then
  arch=arm64
  [ "$(uname -m)" = x86_64 ] && arch=x64
fi
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Notch.csproj)
app=dist/Notch.app/Contents

rm -rf dist/Notch.app
dotnet publish -c Release -f net10.0 -r "osx-$arch" --self-contained -p:DebugType=none -o "$app/MacOS"

# Only code may sit next to the program, otherwise signing fails.
mkdir -p "$app/Resources"
mv "$app/MacOS/LICENSE" "$app/MacOS/THIRD_PARTY_LICENSES.md" "$app/Resources/"

cp assets/installer/Notch.icns "$app/Resources/"

cat > "$app/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleIconFile</key><string>Notch.icns</string>
  <key>CFBundleName</key><string>Notch</string>
  <key>CFBundleIdentifier</key><string>app.notch</string>
  <key>CFBundleExecutable</key><string>Notch</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$version</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>LSUIElement</key><true/>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSAppleEventsUsageDescription</key><string>Notch shows and controls what Spotify and Music are playing.</string>
</dict></plist>
PLIST

# Signed locally only, because there is no developer account.
codesign --force --deep --sign - dist/Notch.app
echo "Done: dist/Notch.app"
