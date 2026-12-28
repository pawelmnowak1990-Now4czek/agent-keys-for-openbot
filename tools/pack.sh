#!/bin/sh
# Builds the plugin and makes a verified package. Does not install it and does not touch the Logi Plugin Service.
# Needs the .NET 10 SDK and LogiPluginTool (dotnet tool install LogiPluginTool).
set -eu
repo=$(cd "$(dirname "$0")/.." && pwd)
out=${AGENT_KEYS_OUT:-$repo/out}
stage=$out/stage
version=$(sed -n 's/^version: //p' "$repo/src/Plugin/package/metadata/LoupedeckPackage.yaml")
package=$out/AgentKeys_$(echo "$version" | tr . _).lplug4

dotnet build "$repo/src/Plugin/AgentKeysPlugin.csproj" -c Release -v q --nologo
rm -rf "$stage"
rm -f "$package"
mkdir -p "$stage/bin"
cp -R "$repo/src/Plugin/package/." "$stage/"
cp "$repo/LICENSE" "$repo/THIRD-PARTY.md" "$stage/"
cp "$repo/assets/avatars/README.md" "$stage/AVATARS.md"
cp "$out/bin/AgentKeysPlugin/release/AgentKeysPlugin.dll" "$out/bin/AgentKeysPlugin/release/AgentKeysPlugin.deps.json" "$stage/bin/"
# The microphone helper, when the Swift tools are here.
if command -v swiftc >/dev/null; then "$repo/tools/build-voice.sh" "$stage/bin"; fi
find "$stage" -name .DS_Store -delete
# NOTARY_PROFILE: a sign-in saved with "notarytool store-credentials". Apple checks the signed helper, and the ticket goes into it.
if [ -n "${NOTARY_PROFILE:-}" ]; then
  ditto -c -k --keepParent "$stage/bin/AgentKeysVoice.app" "$out/voice.zip"
  xcrun notarytool submit "$out/voice.zip" --keychain-profile "$NOTARY_PROFILE" --wait --timeout 20m
  xcrun stapler staple "$stage/bin/AgentKeysVoice.app"
  rm "$out/voice.zip"
fi
logiplugintool pack "$stage/" "$package"
logiplugintool verify "$package"
echo "$package"
