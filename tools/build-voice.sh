#!/bin/sh
# Builds the microphone helper. Needs the Swift tools of Xcode, and at the first time the network for its speech library.
# SIGN_AS: the name of a Developer ID certificate; without it the helper has only a local signature, which is enough for a trial
# on one's own Mac. NOTARY_PROFILE: a sign-in saved with "notarytool store-credentials"; then Apple checks the app and its ticket goes
# into it. VOICE_BUILD: the folder for the work files.
# Usage: tools/build-voice.sh <folder> [test]     "test" makes a helper that reads a sound file and works for any program
set -eu
repo=$(cd "$(dirname "$0")/.." && pwd)
source=$repo/src/Voice
version=$(sed -n 's/^version: //p' "$repo/src/Plugin/package/metadata/LoupedeckPackage.yaml")
test=
[ "${2:-}" = test ] && test=1
build=${VOICE_BUILD:-${AGENT_KEYS_OUT:-$repo/out}/voice}
mkdir -p "$1"
VOICE_TEST=$test swift build -c release --package-path "$source" --scratch-path "$build" --disable-automatic-resolution --disable-keychain
program=$(VOICE_TEST=$test swift build -c release --package-path "$source" --scratch-path "$build" --show-bin-path)/AgentKeysVoice
if [ -n "$test" ]; then
  cp "$program" "$1/AgentKeysVoiceTest"
  exit
fi
app=$1/AgentKeysVoice.app
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp "$build/checkouts/FluidAudio/LICENSE" "$app/Contents/Resources/FluidAudio-LICENSE.txt"
cp "$build/checkouts/FluidAudio/ThirdPartyLicenses/fastcluster-LICENSE.md" "$app/Contents/Resources/"
sed "s/VERSION/$version/" "$source/Info.plist" > "$app/Contents/Info.plist"
cp "$program" "$app/Contents/MacOS/AgentKeysVoice"
strip -x "$app/Contents/MacOS/AgentKeysVoice"
codesign --force --options runtime ${SIGN_AS:+--timestamp} --entitlements "$source/entitlements.plist" --sign "${SIGN_AS:--}" "$app"
codesign --verify --strict "$app"
if [ -n "${NOTARY_PROFILE:-}" ]; then
  ditto -c -k --keepParent "$app" "$build/voice.zip"
  xcrun notarytool submit "$build/voice.zip" --keychain-profile "$NOTARY_PROFILE" --wait --timeout 20m
  xcrun stapler staple "$app"
  rm "$build/voice.zip"
fi
echo "$app"
