// The microphone helper of Agent Keys. The Logi Plugin Service may not use the microphone, so this small app does it.
// It listens only between "start" and "stop", turns the speech into text on this Mac, and gives the text to the plugin.
// It saves no sound and no text, and has no network code. It ends when the plugin closes the connection.
//
// Started as: AgentKeysVoice --socket <path>. Lines from the plugin: "start <number> <locale>", "stop", "cancel".
// Lines to the plugin, JSON: {"state": "ready" | "asking" | "downloading" | "listening" | "working"}, {"text": "..."}, {"problem": "..."}. After a "start", each has the number of the recording as "id".
import AVFoundation
import Foundation
import Security
import Speech

let connection = Connection()

func send(_ message: [String: String]) {
    connection.write(message)
}

/// The Unix socket of the plugin.
final class Connection: @unchecked Sendable {
    private var file: Int32 = -1
    private let lock = NSLock()

    func open(_ path: String) -> Bool {
        file = socket(AF_UNIX, SOCK_STREAM, 0)
        var address = sockaddr_un()
        address.sun_family = sa_family_t(AF_UNIX)
        guard file >= 0, path.utf8.count < MemoryLayout.size(ofValue: address.sun_path) else { return false }
        withUnsafeMutableBytes(of: &address.sun_path) { $0.copyBytes(from: path.utf8) }
        let size = socklen_t(MemoryLayout<sockaddr_un>.size)
        let result = withUnsafePointer(to: &address) { $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { connect(file, $0, size) } }
        return result == 0
    }

    /// Any program could start this helper to listen through its microphone permission. So it works only for the Logi Plugin
    /// Service, signed by Logitech.
    func isLogitech() -> Bool {
        var token = audit_token_t()
        var size = socklen_t(MemoryLayout<audit_token_t>.size)
        guard getsockopt(file, SOL_LOCAL, LOCAL_PEERTOKEN, &token, &size) == 0 else { return false }
        let data = withUnsafeBytes(of: &token) { Data($0) }
        var code: SecCode?
        var requirement: SecRequirement?
        let rule = "anchor apple generic and identifier \"com.logi.pluginservice\" and certificate leaf[subject.OU] = \"QED4VVPZWA\""
        guard SecCodeCopyGuestWithAttributes(nil, [kSecGuestAttributeAudit: data] as CFDictionary, [], &code) == errSecSuccess, let code,
              SecRequirementCreateWithString(rule as CFString, [], &requirement) == errSecSuccess, let requirement else { return false }
        return SecCodeCheckValidity(code, [], requirement) == errSecSuccess
    }

    func write(_ message: [String: String]) {
        guard var data = try? JSONSerialization.data(withJSONObject: message) else { return }
        data.append(10)
        lock.withLock { _ = data.withUnsafeBytes { Darwin.write(file, $0.baseAddress, data.count) } }
    }

    /// Each line from the plugin. Returns when the plugin closes the connection.
    func lines(_ use: (String) -> Void) {
        var rest = Data()
        var buffer = [UInt8](repeating: 0, count: 1024)
        while true {
            let count = read(file, &buffer, buffer.count)
            if count <= 0 { return }
            rest.append(contentsOf: buffer[0..<count])
            if rest.count > 4096 { return }
            while let end = rest.firstIndex(of: 10) {
                use(String(decoding: rest[rest.startIndex..<end], as: UTF8.self))
                rest = Data(rest[rest.index(after: end)...])
            }
        }
    }
}

/// Counts the pieces of sound of one recording. The microphone writes from its own thread.
final class Counter: @unchecked Sendable {
    private let lock = NSLock()
    private var count = 0
    func add() { lock.withLock { count += 1 } }
    func reset() { lock.withLock { count = 0 } }
    var isEmpty: Bool { lock.withLock { count == 0 } }
}

/// One recording, from "start" to "stop".
actor Listener {
    private static let longest = 60.0
    private var engine: AVAudioEngine?
    private var input: AsyncStream<AnalyzerInput>.Continuation?
    private var analyzer: SpeechAnalyzer?
    private var text: Task<String, Error>?
    private var number = 0
    private var wanted = false
    private let sound = Counter()
    private var id = ""

    /// The plugin gave each recording a number, so a late text never goes to the next one.
    private func tell(_ message: [String: String]) {
        send(message.merging(["id": id]) { old, _ in old })
    }

    func start(_ id: String, _ locale: String) async {
        number += 1
        let mine = number
        await end()
        self.id = id
        wanted = true
        #if !TESTING
        switch AVCaptureDevice.authorizationStatus(for: .audio) {
        case .authorized: break
        case .notDetermined:
            // The user holds the key while macOS asks, so this recording cannot work. The next one does.
            tell(["state": "asking"])
            tell(await AVCaptureDevice.requestAccess(for: .audio) ? ["state": "ready"] : ["problem": "microphone"])
            return
        default:
            tell(["problem": "microphone"])
            return
        }
        #endif
        do {
            let wish = Locale(identifier: locale)
            guard let language = await DictationTranscriber.supportedLocale(equivalentTo: wish) else { return tell(["problem": "language"]) }
            let transcriber = DictationTranscriber(locale: language, contentHints: [], transcriptionOptions: [.punctuation], reportingOptions: [], attributeOptions: [])
            if let download = try await AssetInventory.assetInstallationRequest(supporting: [transcriber]) {
                tell(["state": "downloading"])
                try await download.downloadAndInstall()
                return tell(["state": "ready"])
            }

            guard let format = await SpeechAnalyzer.bestAvailableAudioFormat(compatibleWith: [transcriber]) else { return tell(["problem": "speech"]) }
            guard wanted, mine == number else { return }
            let (stream, continuation) = AsyncStream.makeStream(of: AnalyzerInput.self)
            let analyzer = SpeechAnalyzer(modules: [transcriber])
            text = Task {
                var parts = ""
                for try await result in transcriber.results where result.isFinal { parts += String(result.text.characters) }
                return parts
            }
            self.analyzer = analyzer
            input = continuation
            sound.reset()
            try record(format, continuation)
            tell(["state": "listening"])
            try await analyzer.start(inputSequence: stream)
            Task {
                try? await Task.sleep(for: .seconds(Self.longest))
                await self.stopIf(mine)
            }
        } catch {
            await end()
            tell(["problem": "speech"])
        }
    }

    private func stopIf(_ old: Int) async {
        if old == number, input != nil { await stop() }
    }

    func stop() async {
        wanted = false
        guard let analyzer, let text, input != nil else { return }
        tell(["state": "working"])
        #if !TESTING
        // People let the key go with the last word still in the air.
        try? await Task.sleep(for: .milliseconds(250))
        #endif
        closeMicrophone()
        if sound.isEmpty {
            // Without any sound the analyzer would never end.
            await end()
            return tell(["problem": "silence"])
        }

        let limit = Task {
            try await Task.sleep(for: .seconds(8))
            await analyzer.cancelAndFinishNow()
            text.cancel()
        }
        defer { limit.cancel() }
        do {
            try await analyzer.finalizeAndFinishThroughEndOfInput()
            let words = try await text.value.trimmingCharacters(in: .whitespacesAndNewlines)
            tell(words.isEmpty ? ["problem": "silence"] : ["text": words])
        } catch {
            tell(["problem": "speech"])
        }
        self.analyzer = nil
        self.text = nil
    }

    func cancel() async {
        number += 1
        await end()
        tell(["state": "ready"])
    }

    private func end() async {
        wanted = false
        closeMicrophone()
        await analyzer?.cancelAndFinishNow()
        text?.cancel()
        analyzer = nil
        text = nil
    }

    private func closeMicrophone() {
        #if !TESTING
        engine?.inputNode.removeTap(onBus: 0)
        engine?.stop()
        #endif
        engine = nil
        input?.finish()
        input = nil
    }

    private func record(_ format: AVAudioFormat, _ output: AsyncStream<AnalyzerInput>.Continuation) throws {
        #if TESTING
        // The test has no microphone: a sound file takes its place.
        let path = ProcessInfo.processInfo.environment["VOICE_FILE"]!
        if FileManager.default.fileExists(atPath: path + ".silent") { return }
        let file = try AVAudioFile(forReading: URL(fileURLWithPath: path))
        let sound = AVAudioPCMBuffer(pcmFormat: file.processingFormat, frameCapacity: AVAudioFrameCount(file.length))!
        try file.read(into: sound)
        self.sound.add()
        output.yield(AnalyzerInput(buffer: try Self.convert(sound, AVAudioConverter(from: file.processingFormat, to: format)!, format)))
        #else
        let engine = AVAudioEngine()
        let source = engine.inputNode.outputFormat(forBus: 0)
        guard source.sampleRate > 0, let converter = AVAudioConverter(from: source, to: format) else { throw CocoaError(.featureUnsupported) }
        let counter = sound
        engine.inputNode.installTap(onBus: 0, bufferSize: 4096, format: source) { buffer, _ in
            if let sound = try? Self.convert(buffer, converter, format), sound.frameLength > 0 {
                counter.add()
                output.yield(AnalyzerInput(buffer: sound))
            }
        }
        engine.prepare()
        try engine.start()
        self.engine = engine
        #endif
    }

    private static func convert(_ sound: AVAudioPCMBuffer, _ converter: AVAudioConverter, _ format: AVAudioFormat) throws -> AVAudioPCMBuffer {
        let size = AVAudioFrameCount((Double(sound.frameLength) * format.sampleRate / sound.format.sampleRate).rounded(.up)) + 64
        guard let result = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: size) else { throw CocoaError(.featureUnsupported) }
        var problem: NSError?
        nonisolated(unsafe) var given = false
        converter.convert(to: result, error: &problem) { _, status in
            status.pointee = given ? .noDataNow : .haveData
            defer { given = true }
            return given ? nil : sound
        }
        if let problem { throw problem }
        return result
    }
}

signal(SIGPIPE, SIG_IGN)
let arguments = CommandLine.arguments
guard let place = arguments.firstIndex(of: "--socket"), arguments.count > place + 1, connection.open(arguments[place + 1]) else { exit(1) }
#if !TESTING
guard connection.isLogitech() else { exit(2) }
#endif
let listener = Listener()
Thread.detachNewThread {
    // One after the other, so "stop" never overtakes "start".
    let (commands, queue) = AsyncStream.makeStream(of: String.self)
    Task {
        for await command in commands {
            let words = command.split(separator: " ")
            switch words.first {
            case "start" where words.count == 3: await listener.start(String(words[1]), String(words[2]))
            case "stop": await listener.stop()
            case "cancel": await listener.cancel()
            default: break
            }
        }
    }
    send(["state": "ready"])
    connection.lines { queue.yield($0) }
    exit(0)
}
dispatchMain()
