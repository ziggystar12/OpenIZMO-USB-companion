import Foundation
import IOKit
import IOKit.hid

struct USBFigure: Identifiable, Equatable, Sendable {
    let id: String
    let displayName: String
    fileprivate let deviceEntryID: UInt64
    fileprivate let controlEntryID: UInt64
    fileprivate let dataEntryID: UInt64
}

enum IzmoUSB {
    private static let vendorID = 0x1130
    private static let productID = 0x0202
    private static let controlSize = 8
    private static let dataSize = 64
    private static let options = IOOptionBits(kIOHIDOptionsTypeNone)
    private static let writer = NSLock()

    private static let reset: [UInt8] = [0x55, 0x53, 0x42, 0x43, 0, 0, 4, 0]
    private static let header: [UInt8] = [0x55, 0x53, 0x42, 0x43, 0, 0x40, 2, 0]

    static func findFigures() -> [USBFigure] {
        withPairs { pairs in pairs.map(\.figure).sorted { $0.id < $1.id } }
    }

    static func write(state: UInt8, to figure: USBFigure) throws {
        writer.lock()
        defer { writer.unlock() }

        try withPairs { pairs in
            guard let pair = pairs.first(where: { $0.figure == figure }) else {
                throw USBError.disconnected
            }

            let control = pair.control.device
            let data = pair.data.device
            try check(IOHIDDeviceOpen(control, options), operation: "open IZMO control interface")
            defer { _ = IOHIDDeviceClose(control, options) }
            try check(IOHIDDeviceOpen(data, options), operation: "open IZMO data interface")
            defer { _ = IOHIDDeviceClose(data, options) }

            var motion: [UInt8] = [0x18, 0x91, 0x68, 0x9A, 0xA5, 0, state, 0x60, 0xC0, 7]
            motion.append(contentsOf: repeatElement(0, count: dataSize - motion.count))

            try send(reset, to: control, operation: "send IZMO reset")
            try send(header, to: control, operation: "send IZMO header")
            try send(motion, to: data, operation: "send IZMO state")
        }
    }

    private static func send(_ payload: [UInt8], to device: IOHIDDevice, operation: String) throws {
        // These are unnumbered reports. IOKit takes ID zero separately from the payload.
        let result = payload.withUnsafeBufferPointer { bytes in
            IOHIDDeviceSetReport(device, kIOHIDReportTypeOutput, 0, bytes.baseAddress!, bytes.count)
        }
        try check(result, operation: operation)
    }

    private static func check(_ result: IOReturn, operation: String) throws {
        guard result == kIOReturnSuccess else {
            throw USBError.io(operation, result)
        }
    }

    private static func withPairs<Result>(_ body: ([RoutePair]) throws -> Result) rethrows -> Result {
        let instance: IOHIDManager? = IOHIDManagerCreate(kCFAllocatorDefault, options)
        guard let manager = instance else { return try body([]) }
        let matching = [kIOHIDVendorIDKey: vendorID, kIOHIDProductIDKey: productID]
        IOHIDManagerSetDeviceMatching(manager, matching as CFDictionary)
        return try withExtendedLifetime(manager) {
            let devices = IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> ?? []
            let endpoints = devices.compactMap(locate)
            let groups = Dictionary(grouping: endpoints, by: \.location)
            return try body(groups.values.compactMap(matchPair))
        }
    }

    private static func matchPair(_ endpoints: [Endpoint]) -> RoutePair? {
        guard endpoints.count == 2,
              let control = endpoints.first(where: { matches($0, number: 1, usage: 3, size: controlSize) }),
              let data = endpoints.first(where: { matches($0, number: 0, usage: 0, size: dataSize) }),
              control.deviceEntryID == data.deviceEntryID,
              control.hidEntryID != data.hidEntryID else { return nil }
        return RoutePair(control: control, data: data)
    }

    private static func matches(_ endpoint: Endpoint, number: Int, usage: Int, size: Int) -> Bool {
        guard endpoint.interfaceNumber == number,
              let maximum = hidNumber(endpoint.device, kIOHIDMaxOutputReportSizeKey),
              maximum == size || maximum == size + 1 else { return false }

        // macOS may omit the primary usage of a vendor interface. The physical USB
        // interface number still identifies its role; a reported usage must agree.
        let page = hidNumber(endpoint.device, kIOHIDPrimaryUsagePageKey)
        let reportedUsage = hidNumber(endpoint.device, kIOHIDPrimaryUsageKey)
        if page == nil || page == 0 { return reportedUsage == nil || reportedUsage == 0 }
        return page == 1 && (reportedUsage == nil || reportedUsage == usage)
    }

    private static func locate(_ device: IOHIDDevice) -> Endpoint? {
        let service = IOHIDDeviceGetService(device)
        guard service != 0, let hidEntryID = entryID(service) else { return nil }

        var entry = service
        var interfaceNumber: Int?
        defer { if entry != service { _ = IOObjectRelease(entry) } }

        while true {
            if IOObjectConformsTo(entry, "IOUSBHostInterface") != 0 ||
                IOObjectConformsTo(entry, "IOUSBInterface") != 0 {
                interfaceNumber = registryNumber(entry, "bInterfaceNumber")?.intValue
            }

            if IOObjectConformsTo(entry, "IOUSBHostDevice") != 0 ||
                IOObjectConformsTo(entry, "IOUSBDevice") != 0 {
                guard registryNumber(entry, "idVendor")?.intValue == vendorID,
                      registryNumber(entry, "idProduct")?.intValue == productID,
                      let location = registryNumber(entry, "locationID")?.uint32Value,
                      location != 0, let deviceEntryID = entryID(entry) else { return nil }
                return Endpoint(device: device, location: location, deviceEntryID: deviceEntryID,
                                hidEntryID: hidEntryID, interfaceNumber: interfaceNumber)
            }

            var parent: io_registry_entry_t = 0
            guard IORegistryEntryGetParentEntry(entry, kIOServicePlane, &parent) == kIOReturnSuccess,
                  parent != 0 else { return nil }
            if entry != service { _ = IOObjectRelease(entry) }
            entry = parent
        }
    }

    private static func entryID(_ entry: io_registry_entry_t) -> UInt64? {
        var identifier: UInt64 = 0
        guard IORegistryEntryGetRegistryEntryID(entry, &identifier) == kIOReturnSuccess,
              identifier != 0 else { return nil }
        return identifier
    }

    private static func hidNumber(_ device: IOHIDDevice, _ key: String) -> Int? {
        (IOHIDDeviceGetProperty(device, key as CFString) as? NSNumber)?.intValue
    }

    private static func registryNumber(_ entry: io_registry_entry_t, _ key: String) -> NSNumber? {
        IORegistryEntryCreateCFProperty(entry, key as CFString, kCFAllocatorDefault, 0)?
            .takeRetainedValue() as? NSNumber
    }

    private struct Endpoint {
        let device: IOHIDDevice
        let location: UInt32
        let deviceEntryID: UInt64
        let hidEntryID: UInt64
        let interfaceNumber: Int?
    }

    private struct RoutePair {
        let control: Endpoint
        let data: Endpoint

        var figure: USBFigure {
            let port = String(format: "%08X", control.location)
            return USBFigure(id: "usb-\(port)", displayName: "USB IZMO (port \(port))",
                             deviceEntryID: control.deviceEntryID,
                             controlEntryID: control.hidEntryID, dataEntryID: data.hidEntryID)
        }
    }

    private enum USBError: LocalizedError {
        case disconnected
        case io(String, IOReturn)

        var errorDescription: String? {
            switch self {
            case .disconnected:
                "The selected IZMO is no longer connected. Refresh the USB figure list."
            case let .io(operation, result):
                "macOS could not \(operation) (IOKit 0x\(String(format: "%08X", UInt32(bitPattern: result))))."
            }
        }
    }
}
