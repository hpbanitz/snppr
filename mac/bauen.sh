#!/bin/bash
# Baut snppr.app für Intel und Apple Silicon in den angegebenen Ordner. Braucht nur Apples Befehlszeilenwerkzeuge.
set -euo pipefail
cd "$(dirname "$0")"; ziel="${1:-bau}"; mkdir -p "$ziel"; a="$ziel/snppr.app"; rm -rf "$a"; mkdir -p "$a/Contents/MacOS" "$a/Contents/Resources"
for arch in x86_64 arm64; do
  swiftc -O ${SCHALTER:-} -swift-version 5 -target $arch-apple-macos13.0 -o "$ziel/snppr-$arch" quelle/*.swift
done
lipo -create "$ziel/snppr-x86_64" "$ziel/snppr-arm64" -output "$a/Contents/MacOS/snppr"; strip -x "$a/Contents/MacOS/snppr"
cp ressourcen/Info.plist "$a/Contents/"; cp ressourcen/*.png ressourcen/snppr.icns "$a/Contents/Resources/"
codesign --force --sign - "$a"; rm "$ziel"/snppr-*; echo "$a"
