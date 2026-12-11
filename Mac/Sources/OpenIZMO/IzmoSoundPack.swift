import AVFoundation
import Foundation

struct IzmoSoundPack: Sendable {
    private static let entrySize = 8
    private static let maximumBankBytes = 16 * 1024 * 1024
    private static let maximumZipBytes = 128 * 1024 * 1024
    private static let maximumZipListingBytes = 1024 * 1024
    private static let maximumNamesBytes = 64 * 1024

    private struct Sound: Sendable {
        let range: Range<Int>
        let duration: TimeInterval
    }

    private let bank: Data
    private let sounds: [String: Sound]
    let names: [String]

    static func loadBuiltIn(bundle: Bundle = .main) throws -> IzmoSoundPack {
        guard let url = bundle.url(forResource: "OpenIzmoSounds", withExtension: "knzf") else {
            throw IzmoSoundError.invalid("The built-in OpenIZMO sound pack is missing.")
        }
        return try load(from: url)
    }

    static func load(from url: URL) throws -> IzmoSoundPack {
        guard url.isFileURL else {
            throw IzmoSoundError.invalid("Choose a local IZMO sound pack.")
        }
        let path = url.resolvingSymlinksInPath()
        switch url.pathExtension.lowercased() {
        case "knzf":
            try checkFile(path, limit: maximumBankBytes)
            let input = try FileHandle(forReadingFrom: path)
            defer { try? input.close() }
            return try IzmoSoundPack(bank: read(input, limit: maximumBankBytes))
        case "zip":
            try checkFile(path, limit: maximumZipBytes)
            return try IzmoSoundPack(bank: readZip(path))
        default:
            throw IzmoSoundError.invalid("Choose a .knzf file or a .zip containing sound.knzf.")
        }
    }

    func contains(_ name: String) -> Bool {
        sounds[name.lowercased()] != nil
    }

    func duration(of name: String) throws -> TimeInterval {
        try sound(named: name).duration
    }

    fileprivate func audioData(for name: String) throws -> Data {
        bank.subdata(in: try sound(named: name).range)
    }

    private func sound(named name: String) throws -> Sound {
        guard let sound = sounds[name.lowercased()] else {
            throw IzmoSoundError.invalid("The sound pack has no '\(name)' cue.")
        }
        return sound
    }

    private init(bank: Data) throws {
        guard bank.count > Self.entrySize + 4, bank.count <= Self.maximumBankBytes else {
            throw IzmoSoundError.invalid("The sound.knzf file has an invalid size.")
        }

        // The first WAV offset doubles as the index length. A final pointer
        // identifies the beginning of the CRLF-delimited filename footer.
        let indexLength = Int(bank.littleEndianUInt32(at: 0))
        let namesEnd = bank.count - 4
        let namesStart = Int(bank.littleEndianUInt32(at: namesEnd))
        guard indexLength >= Self.entrySize, indexLength.isMultiple(of: Self.entrySize),
              indexLength < namesStart, namesStart < namesEnd,
              namesEnd - namesStart <= Self.maximumNamesBytes,
              let footer = String(data: bank[namesStart..<namesEnd], encoding: .ascii),
              footer.hasSuffix("\r\n") else {
            throw IzmoSoundError.invalid("The sound.knzf index or filename footer is invalid.")
        }

        let names = footer.components(separatedBy: "\r\n").dropLast()
        guard names.count == indexLength / Self.entrySize else {
            throw IzmoSoundError.invalid("The sound.knzf index and filename list have different lengths.")
        }

        var sounds: [String: Sound] = [:]
        var nextOffset = indexLength
        for (index, name) in names.enumerated() {
            let entry = index * Self.entrySize
            let offset = Int(bank.littleEndianUInt32(at: entry))
            let length = Int(bank.littleEndianUInt32(at: entry + 4))
            guard offset == nextOffset, length >= 12, length <= namesStart - offset else {
                throw IzmoSoundError.invalid("The sound.knzf entry \(index + 1) is outside the audio data.")
            }

            let key = name.lowercased()
            let stem = key.utf8.dropLast(4)
            guard key.hasSuffix(".wav"), !stem.isEmpty,
                  stem.allSatisfy({ (97...122).contains($0) || (48...57).contains($0) }),
                  sounds[key] == nil else {
                throw IzmoSoundError.invalid("The sound.knzf entry \(index + 1) has an invalid or duplicate name.")
            }

            nextOffset = offset + length
            let range = offset..<nextOffset
            sounds[key] = Sound(range: range, duration: try Self.wavDuration(bank, range: range, name: name))
        }
        guard nextOffset == namesStart else {
            throw IzmoSoundError.invalid("The sound.knzf audio does not end at the filename footer.")
        }
        self.bank = bank
        self.sounds = sounds
        self.names = Array(names)
    }

    private static func wavDuration(_ bank: Data, range: Range<Int>, name: String) throws -> TimeInterval {
        let start = range.lowerBound
        let end = range.upperBound
        guard bank[start..<(start + 4)].elementsEqual("RIFF".utf8),
              bank[(start + 8)..<(start + 12)].elementsEqual("WAVE".utf8),
              Int(bank.littleEndianUInt32(at: start + 4)) == range.count - 8 else {
            throw IzmoSoundError.invalid("'\(name)' is not a complete WAV file.")
        }

        var position = start + 12
        var byteRate: UInt32?
        var audioBytes: Int?
        while position < end {
            guard end - position >= 8 else {
                throw IzmoSoundError.invalid("'\(name)' has an incomplete WAV chunk header.")
            }
            let kind = bank[position..<(position + 4)]
            let length = Int(bank.littleEndianUInt32(at: position + 4))
            let content = position + 8
            let paddedLength = length + (length & 1)
            guard paddedLength <= end - content else {
                throw IzmoSoundError.invalid("'\(name)' has a WAV chunk outside the file.")
            }

            if kind.elementsEqual("fmt ".utf8) {
                guard length >= 16, byteRate == nil else {
                    throw IzmoSoundError.invalid("'\(name)' has an invalid WAV format chunk.")
                }
                byteRate = bank.littleEndianUInt32(at: content + 8)
            } else if kind.elementsEqual("data".utf8) {
                guard audioBytes == nil else {
                    throw IzmoSoundError.invalid("'\(name)' has more than one WAV audio chunk.")
                }
                audioBytes = length
            }
            position = content + paddedLength
        }
        guard let byteRate, byteRate > 0, let audioBytes, audioBytes > 0 else {
            throw IzmoSoundError.invalid("'\(name)' has no usable WAV format or audio data.")
        }
        return TimeInterval(audioBytes) / TimeInterval(byteRate)
    }

    private static func checkFile(_ url: URL, limit: Int) throws {
        let values = try url.resourceValues(forKeys: [.fileSizeKey, .isRegularFileKey])
        guard values.isRegularFile == true, let size = values.fileSize else {
            throw IzmoSoundError.invalid("Choose an IZMO sound pack file.")
        }
        guard size <= limit else {
            throw IzmoSoundError.invalid("The selected IZMO sound pack is too large.")
        }
    }

    private static func readZip(_ url: URL) throws -> Data {
        // Info-ZIP treats the archive filename itself as a pattern.
        guard !url.lastPathComponent.contains(where: { "*?[]\\".contains($0) }) else {
            throw IzmoSoundError.invalid("The ZIP filename contains wildcard characters. Rename it and try again.")
        }
        let listing = try unzip(["-Z", "-1", url.path], limit: maximumZipListingBytes)
        let matches = String(decoding: listing, as: UTF8.self)
            .split(separator: "\n")
            .filter { $0.split(separator: "/", omittingEmptySubsequences: false).last?.lowercased() == "sound.knzf" }
        guard matches.count == 1, let entry = matches.first else {
            throw IzmoSoundError.invalid("The ZIP must contain exactly one sound.knzf file.")
        }
        // Use fixed selection patterns. User-supplied entry names never become
        // options or patterns, and the selected bytes are streamed to stdout.
        let pattern = entry.contains("/") ? "*/sound.knzf" : "sound.knzf"
        return try unzip(["-p", "-C", "-P", "", url.path, pattern], limit: maximumBankBytes)
    }

    private static func unzip(_ arguments: [String], limit: Int) throws -> Data {
        let output = Pipe()
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/unzip")
        process.arguments = arguments
        process.environment = ["LC_ALL": "C"]
        process.standardInput = FileHandle.nullDevice
        process.standardOutput = output
        process.standardError = FileHandle.nullDevice
        try process.run()
        defer { try? output.fileHandleForReading.close() }

        do {
            let data = try read(output.fileHandleForReading, limit: limit)
            process.waitUntilExit()
            guard process.terminationStatus == 0 else {
                throw IzmoSoundError.invalid("macOS could not read the ZIP. Use an unencrypted IZMO sound pack.")
            }
            return data
        } catch {
            if process.isRunning {
                process.terminate()
                process.waitUntilExit()
            }
            throw error
        }
    }

    private static func read(_ input: FileHandle, limit: Int) throws -> Data {
        var data = Data()
        while let chunk = try input.read(upToCount: min(64 * 1024, limit + 1 - data.count)), !chunk.isEmpty {
            guard chunk.count <= limit - data.count else {
                throw IzmoSoundError.invalid("The IZMO sound pack data exceeds the supported size.")
            }
            data.append(chunk)
        }
        return data
    }
}

@MainActor
final class IzmoSoundPlayer {
    private var player: AVAudioPlayer?
    private var typingPlayers: [IzmoTypingKey: AVAudioPlayer] = [:]

    func prepareTyping(profile: IzmoProfile, pack: IzmoSoundPack, builtIn: IzmoSoundPack) {
        stopTyping()
        typingPlayers.removeAll()
        for key in IzmoTypingKey.allCases {
            let custom = profile.customTypingCue(key, pack: pack).flatMap { try? pack.audioData(for: $0) }
            guard let data = custom ?? (try? builtIn.audioData(for: key.cue)),
                let prepared = try? AVAudioPlayer(data: data) else { continue }
            prepared.prepareToPlay()
            typingPlayers[key] = prepared
        }
    }

    func playTyping(_ key: IzmoTypingKey) {
        guard let prepared = typingPlayers[key] else { return }
        prepared.currentTime = 0
        prepared.play()
    }

    func stopTyping() {
        for prepared in typingPlayers.values where prepared.isPlaying { prepared.stop() }
    }

    func play(_ name: String, from pack: IzmoSoundPack) throws {
        let data = try pack.audioData(for: name)
        let next: AVAudioPlayer
        do {
            next = try AVAudioPlayer(data: data)
        } catch {
            throw IzmoSoundError.invalid("Could not open '\(name)' for playback. \(error.localizedDescription)")
        }
        stop()
        guard next.play() else {
            throw IzmoSoundError.invalid("Could not play '\(name)' through the Mac audio output.")
        }
        player = next
    }

    func stop() {
        player?.stop()
        player = nil
    }
}

private enum IzmoSoundError: LocalizedError {
    case invalid(String)

    var errorDescription: String? {
        switch self {
        case .invalid(let message): message
        }
    }
}

private extension Data {
    func littleEndianUInt32(at offset: Int) -> UInt32 {
        UInt32(self[offset])
            | UInt32(self[offset + 1]) << 8
            | UInt32(self[offset + 2]) << 16
            | UInt32(self[offset + 3]) << 24
    }
}
