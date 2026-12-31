// The microphone helper of Agent Keys. The programs that load the plugins may not use the microphone, so this small app does it.
// It listens only between "start" and "stop", turns the speech into text on this Mac, and gives the text to the plugin.
// It saves no sound and no text. It uses the network only to get the speech model, once. It ends when the plugin closes the connection.
//
// Started as: AgentKeysVoice --socket <path>. Lines from the plugin: "start <number> <locale>", "stop", "cancel". The locale "auto" is the language of this Mac.
// Lines to the plugin, JSON: {"state": "ready" | "asking" | "downloading" | "listening" | "working"} ("downloading" has a "percent"), {"text": "..."}, {"problem": "..."}. After a "start", each has the number of the recording as "id".
import AVFoundation
import CoreAudio
import CryptoKit
import FluidAudio
import Foundation
import Security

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

    /// Any program could start this helper to listen through its microphone permission. So it works only for the two programs that
    /// load the plugins: the Logi Plugin Service, and what the Stream Deck app started, because there a plugin runs in Node.js.
    func isAllowed() -> Bool {
        var token = audit_token_t()
        var size = socklen_t(MemoryLayout<audit_token_t>.size)
        guard getsockopt(file, SOL_LOCAL, LOCAL_PEERTOKEN, &token, &size) == 0 else { return false }
        let data = withUnsafeBytes(of: &token) { Data($0) }
        if Self.isSigned([kSecGuestAttributeAudit: data], "com.logi.pluginservice", "QED4VVPZWA") { return true }
        var process = pid_t(token.val.5)
        for _ in 0..<4 {
            var info = proc_bsdinfo()
            let length = Int32(MemoryLayout<proc_bsdinfo>.size)
            guard proc_pidinfo(process, PROC_PIDTBSDINFO, 0, &info, length) == length, info.pbi_ppid > 1 else { return false }
            process = pid_t(info.pbi_ppid)
            if Self.isSigned([kSecGuestAttributePid: process], "com.elgato.StreamDeck", "Y93VXCB8Q5") { return true }
        }
        return false
    }

    private static func isSigned(_ who: [CFString: Any], _ name: String, _ team: String) -> Bool {
        var code: SecCode?
        var requirement: SecRequirement?
        let rule = "anchor apple generic and identifier \"\(name)\" and certificate leaf[subject.OU] = \"\(team)\""
        guard SecCodeCopyGuestWithAttributes(nil, who as CFDictionary, [], &code) == errSecSuccess, let code,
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

/// The sound of one recording, only in memory: 16000 numbers a second. The microphone writes from its own thread.
final class Sound: @unchecked Sendable {
    private let lock = NSLock()
    private var samples: [Float] = []

    func add(_ buffer: AVAudioPCMBuffer) {
        guard let data = buffer.floatChannelData else { return }
        lock.withLock { samples.append(contentsOf: UnsafeBufferPointer(start: data[0], count: Int(buffer.frameLength))) }
    }

    /// Gives the sound away and keeps nothing.
    func take() -> [Float] {
        lock.withLock {
            defer { samples = [] }
            return samples
        }
    }
}

/// How loud a recording was at its loudest place, as a whole number of decibels below the full scale: 0 is the loudest sound, and
/// nothing at all is -120. Speech is usually above -40. It says nothing about the words.
func loudness(_ samples: [Float]) -> Int {
    let peak = samples.reduce(into: Float(0)) { $0 = max($0, abs($1)) }
    return peak > 0.000001 ? Int((20 * log10(peak)).rounded()) : -120
}

/// The speech model Parakeet TDT 0.6b v3. It knows 25 European languages, finds the language itself, and copes with English
/// words inside another language. It comes once from Hugging Face, always the same version. After that there is no network.
enum Model {
    private static let source = "FluidInference/parakeet-tdt-0.6b-v3-coreml"
    private static let version = "7dd20fe6b1797d35f5e3307e8b1732d9a178edfe"

    /// Of all files of this version, see check().
    private static let checksum = "f14266957ff6c26909be75e1c501d58a98e46165533f493e73ba24de23fedee6"

    private static let folder: URL = {
        #if TESTING
        let base = URL(fileURLWithPath: ProcessInfo.processInfo.environment["VOICE_MODEL"]!)
        #else
        let base = URL.applicationSupportDirectory.appending(path: "AgentKeys/speech")
        #endif
        return base.appending(path: "parakeet-tdt-0.6b-v3")
    }()

    /// Written after a complete download.
    private static let mark = folder.appending(path: "complete-" + version.prefix(12))

    static var isHere: Bool { FileManager.default.fileExists(atPath: mark.path) }

    static func prepare() {
        // The library would add a Hugging Face token that it finds here. The model is public and needs none.
        for name in ["HF_TOKEN", "HUGGING_FACE_HUB_TOKEN", "HUGGINGFACEHUB_API_TOKEN"] { unsetenv(name) }
        ModelRegistry.baseURL = "https://huggingface.co"
        ModelRegistry.revisionOverrides = [source: version]
        ModelHub.offlineMode = true
    }

    static func download(_ progress: @escaping @Sendable (Int) -> Void) async throws {
        ModelHub.offlineMode = false
        defer { ModelHub.offlineMode = true }
        try await AsrModels.download(to: folder, version: .v3) { now in
            // The library counts the download as the first half.
            if case .downloading = now.phase { progress(min(99, Int(now.fractionCompleted * 200))) }
        }
        do {
            try check()
        } catch {
            try? FileManager.default.removeItem(at: folder)
            throw error
        }
        try Data().write(to: mark)
    }

    /// The library compares only the sizes of new files. This compares what is in them: the SHA-256 of a list with one line for
    /// each file, "<sha256> <path>", in the order of the paths.
    private static func check() throws {
        let files = try FileManager.default.subpathsOfDirectory(atPath: folder.path)
            .filter { !$0.hasPrefix(".") && !$0.hasPrefix("complete-") }
            .sorted { $0.utf8.lexicographicallyPrecedes($1.utf8) }
        func text(_ digest: SHA256.Digest) -> String { digest.map { String(format: "%02x", $0) }.joined() }
        var list = ""
        for file in files {
            let url = folder.appending(path: file)
            var isFolder: ObjCBool = false
            guard FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder), !isFolder.boolValue else { continue }
            list += text(SHA256.hash(data: try Data(contentsOf: url, options: .alwaysMapped))) + " " + file + "\n"
        }
        guard text(SHA256.hash(data: Data(list.utf8))) == checksum else { throw CocoaError(.fileReadCorruptFile) }
    }

    static func load() async throws -> AsrManager {
        let manager = AsrManager(config: .default)
        try await manager.loadModels(try await AsrModels.load(from: folder, version: .v3))
        return manager
    }

    /// Every language with Latin letters gets the same rule: no letters of other alphabets. English is only its name here, it is
    /// not the language to recognize. The others get no rule, because English words come in them too.
    static func alphabet(_ locale: String) -> Language? {
        let locale = locale == "auto" ? Locale.preferredLanguages.first ?? "" : locale
        return Language(rawValue: String(locale.prefix(2)))?.script == .latin ? .english : nil
    }
}

/// One recording, from "start" to "stop".
actor Listener {
    private static let longest = 60.0
    private let sound = Sound()
    private var engine: AVAudioEngine?
    private var recording = false
    private var model: Task<AsrManager, Error>?
    private var download: Task<Void, Never>?
    private var percent = -1
    private var number = 0
    private var id = ""
    private var locale = ""

    /// The plugin gave each recording a number, so a late text never goes to the next one.
    private func tell(_ message: [String: String]) {
        send(message.merging(["id": id]) { old, _ in old })
    }

    /// The first start on a Mac takes up to half a minute, later ones a moment. So it begins with the helper, not at the end of the
    /// first recording.
    func load() {
        if model == nil, Model.isHere { model = Task { try await Model.load() } }
    }

    func start(_ id: String, _ locale: String) async {
        number += 1
        let mine = number
        closeMicrophone()
        (self.id, self.locale) = (id, locale)
        // A Mac mini has no microphone of its own. Without one macOS has nothing to ask for, and the model is of no use.
        guard Self.hasMicrophone else { return tell(["problem": "no-microphone"]) }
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
        guard Model.isHere else { return getModel() }
        load()
        do {
            _ = sound.take()
            recording = true
            try record()
            tell(["state": "listening"])
            Task {
                try? await Task.sleep(for: .seconds(Self.longest))
                await self.stopIf(mine)
            }
        } catch {
            closeMicrophone()
            tell(["problem": "speech"])
        }
    }

    private func getModel() {
        tell(["state": "downloading", "percent": String(max(0, percent))])
        guard download == nil else { return }
        download = Task {
            do {
                try await Model.download { now in Task { await self.show(now) } }
                self.load()
                _ = try await self.model?.value
                self.tell(["state": "ready"])
            } catch {
                self.model = nil
                self.tell(["problem": "download"])
            }
            self.download = nil
            self.percent = -1
        }
    }

    private func show(_ now: Int) {
        if download != nil, now > percent {
            percent = now
            tell(["state": "downloading", "percent": String(now)])
        }
    }

    private func stopIf(_ old: Int) async {
        if old == number { await stop() }
    }

    func stop() async {
        guard recording else { return }
        tell(["state": "working"])
        #if !TESTING
        // People let the key go with the last word still in the air.
        try? await Task.sleep(for: .milliseconds(250))
        #endif
        closeMicrophone()
        let samples = sound.take()
        let heard = ["loudest": String(loudness(samples)), "microphone": Self.microphoneKind].compactMapValues { $0 }
        guard let model, samples.count >= ASRConstants.minimumRequiredSamples(forSampleRate: 16000) else { return tell(["problem": "silence"].merging(heard) { old, _ in old }) }
        do {
            var state = try TdtDecoderState()
            let result = try await model.value.transcribe(samples, decoderState: &state, language: Model.alphabet(locale))
            let words = result.text.trimmingCharacters(in: .whitespacesAndNewlines)
            tell((words.isEmpty ? ["problem": "silence"] : ["text": words]).merging(heard) { old, _ in old })
        } catch {
            self.model = nil
            tell(["problem": "speech"])
        }
    }

    func cancel() {
        number += 1
        closeMicrophone()
        _ = sound.take()
        tell(["state": "ready"])
    }

    private func closeMicrophone() {
        engine?.inputNode.removeTap(onBus: 0)
        engine?.stop()
        engine = nil
        recording = false
    }

    /// Without an input device the audio functions of macOS do not give an error: they end the program.
    private static var hasMicrophone: Bool {
        #if TESTING
        if testSound != nil { return true }
        #endif
        var address = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDefaultInputDevice, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
        var device = AudioDeviceID(kAudioObjectUnknown)
        var size = UInt32(MemoryLayout<AudioDeviceID>.size)
        return AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size, &device) == noErr && device != kAudioObjectUnknown
    }

    /// How the microphone is connected, for the log. Not its name: that can have the name of a person.
    private static var microphoneKind: String? {
        var address = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDefaultInputDevice, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
        var device = AudioDeviceID(kAudioObjectUnknown)
        var size = UInt32(MemoryLayout<AudioDeviceID>.size)
        guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size, &device) == noErr, device != kAudioObjectUnknown else { return nil }
        address.mSelector = kAudioDevicePropertyTransportType
        var kind = UInt32(0)
        size = UInt32(MemoryLayout<UInt32>.size)
        guard AudioObjectGetPropertyData(device, &address, 0, nil, &size, &kind) == noErr else { return nil }
        switch kind {
        case kAudioDeviceTransportTypeBuiltIn: return "built-in"
        case kAudioDeviceTransportTypeBluetooth, kAudioDeviceTransportTypeBluetoothLE: return "bluetooth"
        case kAudioDeviceTransportTypeUSB: return "usb"
        case kAudioDeviceTransportTypeContinuityCaptureWired, kAudioDeviceTransportTypeContinuityCaptureWireless: return "iphone"
        case kAudioDeviceTransportTypeVirtual, kAudioDeviceTransportTypeAggregate: return "virtual"
        default: return "other"
        }
    }

    #if TESTING
    private static var testSound: String? { ProcessInfo.processInfo.environment["VOICE_FILE"] }
    #endif

    private func record() throws {
        let format = AVAudioFormat(commonFormat: .pcmFormatFloat32, sampleRate: 16000, channels: 1, interleaved: false)!
        #if TESTING
        // In the tests a sound file takes the place of the microphone.
        guard let path = Self.testSound else { throw CocoaError(.featureUnsupported) }
        if FileManager.default.fileExists(atPath: path + ".silent") { return }
        let file = try AVAudioFile(forReading: URL(fileURLWithPath: path))
        let all = AVAudioPCMBuffer(pcmFormat: file.processingFormat, frameCapacity: AVAudioFrameCount(file.length))!
        try file.read(into: all)
        sound.add(try Self.convert(all, AVAudioConverter(from: file.processingFormat, to: format)!, format))
        #else
        let engine = AVAudioEngine()
        let source = engine.inputNode.outputFormat(forBus: 0)
        guard source.sampleRate > 0, source.channelCount > 0, let converter = AVAudioConverter(from: source, to: format) else { throw CocoaError(.featureUnsupported) }
        let sound = sound
        engine.inputNode.installTap(onBus: 0, bufferSize: 4096, format: source) { buffer, _ in
            if let part = try? Self.convert(buffer, converter, format) { sound.add(part) }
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
guard connection.isAllowed() else { exit(2) }
#endif
Model.prepare()
let listener = Listener()
Thread.detachNewThread {
    // One after the other, so "stop" never overtakes "start".
    let (commands, queue) = AsyncStream.makeStream(of: String.self)
    Task {
        await listener.load()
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
