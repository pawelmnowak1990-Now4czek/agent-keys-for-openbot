// swift-tools-version: 6.2
import Foundation
import PackageDescription

// VOICE_TEST: a helper that reads a sound file instead of the microphone and works for any program. Only for tests.
let testing = ProcessInfo.processInfo.environment["VOICE_TEST"] == "1"

let package = Package(
    name: "AgentKeysVoice",
    platforms: [.macOS(.v26)],
    // Without its traits only the speech recognition part is built.
    dependencies: [.package(url: "https://github.com/FluidInference/FluidAudio.git", exact: "0.18.8", traits: [])],
    targets: [
        .executableTarget(
            name: "AgentKeysVoice",
            dependencies: [.product(name: "FluidAudio", package: "FluidAudio")],
            path: ".",
            exclude: ["Info.plist", "entitlements.plist"],
            sources: ["main.swift"],
            swiftSettings: [.swiftLanguageMode(.v5)] + (testing ? [.define("TESTING")] : []))
    ])
