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

    func typing(_ key: Int) -> IzmoAction {
        switch key {
        case kVK_Space: return effects[0]
        case kVK_Return, kVK_ANSI_KeypadEnter: return effects[3]
        case kVK_Shift, kVK_RightShift: return effects[4]
        case kVK_Control, kVK_RightControl: return effects[5]
        case kVK_CapsLock: return effects[6]
        case kVK_ANSI_1, kVK_ANSI_Keypad1: return effects[7]
        case kVK_ANSI_2, kVK_ANSI_Keypad2: return effects[8]
        case kVK_ANSI_3, kVK_ANSI_Keypad3: return effects[9]
        case kVK_ANSI_0, kVK_ANSI_Keypad0: return effects[10]
        case kVK_ForwardDelete where id == "stewie", kVK_ANSI_KeypadDecimal where id == "stewie": return effects[10]
        case kVK_F9: return effects[11]
        default:
            return IzmoAction(name: "Typing", sound: "random1.wav", steps: effects[idlePreviewMotionIndices[0]].steps)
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
        let name = action.sound.hasPrefix("random") && action.name != "Typing" ? "idle.wav" : "key.wav"
        return pack.contains(name) ? name : nil
    }
}
