#!/bin/sh
# Builds the microphone helper. Needs the Swift tools of Xcode. SIGN_AS: the name of a Developer ID certificate; without it the
# helper has only a local signature, which is enough for a trial on one's own Mac.
# Usage: tools/build-voice.sh <folder> [test]     "test" makes a helper that reads a sound file and works for any program
set -eu
repo=$(cd "$(dirname "$0")/.." && pwd)
version=$(sed -n 's/^version: //p' "$repo/src/Plugin/package/metadata/LoupedeckPackage.yaml")
if [ "${2:-}" = test ]; then
  mkdir -p "$1"
  exec swiftc -O -swift-version 5 -D TESTING -target arm64-apple-macos26.0 "$repo/src/Voice/main.swift" -o "$1/AgentKeysVoiceTest"
fi
app=$1/AgentKeysVoice.app
rm -rf "$app"
mkdir -p "$app/Contents/MacOS"
sed "s/VERSION/$version/" "$repo/src/Voice/Info.plist" > "$app/Contents/Info.plist"
swiftc -O -swift-version 5 -target arm64-apple-macos26.0 "$repo/src/Voice/main.swift" -o "$app/Contents/MacOS/AgentKeysVoice"
codesign --force --options runtime ${SIGN_AS:+--timestamp} --entitlements "$repo/src/Voice/entitlements.plist" --sign "${SIGN_AS:--}" "$app"
codesign --verify --strict "$app"
echo "$app"
