import Carbon.HIToolbox
import Foundation

struct IzmoStep: Decodable {
    let milliseconds: Int
    let state: UInt8
}

struct IzmoAction: Decodable {
    let name: String
    let sound: String
    let steps: [IzmoStep]
}

enum IzmoTypingKey: CaseIterable, Hashable {
    case regular, space, enter

    init(keyCode: Int) {
        switch keyCode {
        case kVK_Space: self = .space
        case kVK_Return, kVK_ANSI_KeypadEnter: self = .enter
        default: self = .regular
        }
    }

    var cue: String {
        switch self {
        case .regular: "key.wav"
        case .space: "space.wav"
        case .enter: "return.wav"
        }
    }

    var motionIndex: Int {
        switch self {
        case .regular: 7
        case .space: 0
        case .enter: 3
        }
    }
}

struct IzmoProfile: Decodable {
    let id: String
    let name: String
    let idlePreviewMotionIndices: [Int]
    let effects: [IzmoAction]
    let hardwareTests: [IzmoAction]

    private struct Document: Decodable {
        let profiles: [IzmoProfile]
    }

    static func load(bundle: Bundle = .main) throws -> [IzmoProfile] {
        guard let url = bundle.url(forResource: "Profiles", withExtension: "json") else {
            throw CocoaError(.fileNoSuchFile)
        }
        let profiles = try JSONDecoder().decode(Document.self, from: Data(contentsOf: url)).profiles
        guard !profiles.isEmpty, Set(profiles.map(\.id)).count == profiles.count,
            profiles.allSatisfy({ $0.effects.count == 12 && !$0.idlePreviewMotionIndices.isEmpty &&
                $0.idlePreviewMotionIndices.allSatisfy($0.effects.indices.contains) &&
                ($0.effects + $0.hardwareTests).allSatisfy(Self.isValid) }) else {
            throw CocoaError(.fileReadCorruptFile)
        }
        return profiles
    }

    private static func isValid(_ action: IzmoAction) -> Bool {
        action.steps.first?.milliseconds == 0 && action.steps.last?.state == .max &&
            zip(action.steps, action.steps.dropFirst()).allSatisfy { $0.0.milliseconds <= $0.1.milliseconds }
    }

    var introduction: IzmoAction { effects[1] }
    var exit: IzmoAction { effects[2] }
    var idlePreviews: [IzmoAction] {
        idlePreviewMotionIndices.enumerated().map { index, motion in
            let number = index + 1
            return IzmoAction(name: "Idle clip \(number)", sound: "random\(number).wav", steps: effects[motion].steps)
        }
    }

    func typingPulse(_ key: IzmoTypingKey) -> IzmoAction {
        let state = effects[key.motionIndex].steps.first { $0.state != .max }?.state ?? .max
        return IzmoAction(name: "Typing", sound: "", steps: [
            IzmoStep(milliseconds: 0, state: state),
            IzmoStep(milliseconds: 100, state: .max),
        ])
    }

    func customTypingCue(_ key: IzmoTypingKey, pack: IzmoSoundPack) -> String? {
        let candidates = key == .regular ? [key.cue] : [effects[key.motionIndex].sound, key.cue]
        return candidates.first { name in
            guard let duration = try? pack.duration(of: name) else { return false }
            return duration <= 0.25
        }
    }

    func idleAction() -> IzmoAction {
        let motion = effects.randomElement() ?? introduction
        let clip = Int.random(in: 1...idlePreviewMotionIndices.count)
        return IzmoAction(name: "Idle clip \(clip)", sound: "random\(clip).wav", steps: motion.steps)
    }

    func soundName(for action: IzmoAction, pack: IzmoSoundPack) -> String? {
        guard !action.sound.isEmpty else { return nil }
        if pack.contains(action.sound) { return action.sound }
        let name = action.name == "Space" ? "space.wav" : action.sound.hasPrefix("random") ? "idle.wav" : "key.wav"
        return pack.contains(name) ? name : nil
    }
}
