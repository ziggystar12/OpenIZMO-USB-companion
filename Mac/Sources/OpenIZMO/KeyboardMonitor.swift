import Carbon.HIToolbox
import CoreGraphics
import Foundation

/// A listen-only event tap. Only the hardware key code leaves the callback.
final class KeyboardMonitor {
    private var tap: CFMachPort?
    private var source: CFRunLoopSource?
    private var pressedModifiers = Set<Int>()
    private var onKey: ((Int) -> Void)?

    func start(onKey: @escaping (Int) -> Void) -> Bool {
        stop()
        guard CGPreflightListenEventAccess() || CGRequestListenEventAccess() else { return false }
        let mask = (CGEventMask(1) << CGEventType.keyDown.rawValue) |
            (CGEventMask(1) << CGEventType.flagsChanged.rawValue)
        guard let tap = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .headInsertEventTap, options: .listenOnly,
            eventsOfInterest: mask, callback: { _, type, event, context in
                if let context {
                    Unmanaged<KeyboardMonitor>.fromOpaque(context).takeUnretainedValue().receive(type, event)
                }
                return Unmanaged.passUnretained(event)
            }, userInfo: Unmanaged.passUnretained(self).toOpaque()),
            let source = CFMachPortCreateRunLoopSource(kCFAllocatorDefault, tap, 0) else { return false }
        self.tap = tap
        self.source = source
        self.onKey = onKey
        CFRunLoopAddSource(CFRunLoopGetMain(), source, .commonModes)
        CGEvent.tapEnable(tap: tap, enable: true)
        return true
    }

    func stop() {
        if let tap {
            CGEvent.tapEnable(tap: tap, enable: false)
            CFMachPortInvalidate(tap)
        }
        if let source { CFRunLoopRemoveSource(CFRunLoopGetMain(), source, .commonModes) }
        tap = nil
        source = nil
        pressedModifiers.removeAll()
        onKey = nil
    }

    private func receive(_ type: CGEventType, _ event: CGEvent) {
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            if let tap { CGEvent.tapEnable(tap: tap, enable: true) }
            return
        }
        let key = Int(event.getIntegerValueField(.keyboardEventKeycode))
        if type == .keyDown && event.getIntegerValueField(.keyboardEventAutorepeat) == 0 {
            onKey?(key)
        } else if type == .flagsChanged {
            switch key {
            case kVK_CapsLock:
                onKey?(key)
            case kVK_Shift, kVK_RightShift, kVK_Control, kVK_RightControl:
                if pressedModifiers.remove(key) == nil {
                    pressedModifiers.insert(key)
                    onKey?(key)
                }
            default:
                break
            }
        }
    }
}
