#!/bin/sh
# Baut dist/Notch.app. Auf dem Mac ausführen: sh mac/bundle.sh
set -e
cd "$(dirname "$0")/.."
arch=arm64; [ "$(uname -m)" = x86_64 ] && arch=x64
app=dist/Notch.app/Contents
dotnet publish -c Release -f net8.0 -r osx-$arch --self-contained -p:DebugType=none -o "$app/MacOS"
cat > "$app/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleName</key><string>Notch</string>
  <key>CFBundleIdentifier</key><string>app.notch</string>
  <key>CFBundleExecutable</key><string>Notch</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>0.1</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>LSUIElement</key><true/>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSAppleEventsUsageDescription</key><string>Notch shows and controls what Spotify and Music are playing.</string>
</dict></plist>
PLIST
# Ohne Entwicklerkonto nur lokal signiert, das genügt auf dem eigenen Mac.
codesign --force --deep --sign - dist/Notch.app
echo "Fertig: dist/Notch.app"
