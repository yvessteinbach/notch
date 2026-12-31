#!/bin/sh
# Requires dmgbuild on PATH. Keep the ZIP for in-app updates.
set -eu
cd "$(dirname "$0")/.."
arch=${1:-$(uname -m)}
[ "$arch" != x86_64 ] || arch=x64
case "$arch" in arm64|x64) ;; *) echo "Expected arm64 or x64" >&2; exit 1;; esac
base="Notch-macos-$arch"
sh scripts/bundle-mac.sh "$arch"
codesign --verify --deep --strict dist/Notch.app
ditto -c -k --keepParent dist/Notch.app "dist/$base.zip"
dmgbuild -s scripts/dmg-settings.py "Notch" "dist/$base.dmg"
hdiutil verify "dist/$base.dmg"
