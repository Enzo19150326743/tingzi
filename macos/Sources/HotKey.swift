import Carbon
import Foundation

enum Mode: Int, CaseIterable {
    case toggle, doubleV, oneV
    var paired: Bool { self != .toggle }
    var rewind: Bool { self == .doubleV }
    var chord: String { "⌘" }
    var title: String {
        if !paired { return "单键启停" }
        return chord + "C 开始，" + (rewind ? "两次 " : "一次 ") + chord + "V"
    }
}
enum Key: UInt32 {
    case toggle = 1
    case begin, paste, pause, cancel
}

final class GlobalShortcut {
    private var refs = [Key: EventHotKeyRef]()
    private var handler: EventHandlerRef?
    private var down = Set<Key>()
    var fired: (() -> Void)?
    var pressed: ((Key) -> Void)?
    private(set) var selected: Int?
    static let choices: [(String, UInt32)] = [
        ("⌥ 空格", UInt32(optionKey)), ("⌥⇧ 空格", UInt32(optionKey | shiftKey)),
        ("⌃⌥ 空格", UInt32(controlKey | optionKey)), ("F8", 0),
    ]
    var title: String { selected.map { Self.choices[$0].0 } ?? "" }
    var vHeld: Bool { down.contains(.paste) }
    init() {
        var events = [
            EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed)),
            EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyReleased)),
        ]
        InstallEventHandler(
            GetApplicationEventTarget(),
            { _, event, ctx in
                guard let event, let ctx else { return OSStatus(eventNotHandledErr) }
                var id = EventHotKeyID()
                let ok = GetEventParameter(
                    event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil,
                    MemoryLayout<EventHotKeyID>.size, nil, &id)
                guard ok == noErr, id.signature == 0x5348_4A55, let key = Key(rawValue: id.id) else {
                    return OSStatus(eventNotHandledErr)
                }
                let owner = Unmanaged<GlobalShortcut>.fromOpaque(ctx).takeUnretainedValue()
                if GetEventKind(event) == UInt32(kEventHotKeyReleased) {
                    owner.down.remove(key)
                } else if owner.down.insert(key).inserted {
                    if key == .toggle { owner.fired?() }
                    owner.pressed?(key)
                }
                return noErr
            }, 2, &events, Unmanaged.passUnretained(self).toOpaque(), &handler)
    }
    @discardableResult func register(_ key: Key, mode: Mode, index: Int = 0) -> Bool {
        if refs[key] != nil { return true }
        guard handler != nil else { return false }
        let code: Int
        let flags: UInt32
        switch key {
        case .toggle:
            guard Self.choices.indices.contains(index) else { return false }
            code = index == 3 ? kVK_F8 : kVK_Space
            flags = Self.choices[index].1
        case .begin, .paste:
            code = key == .begin ? kVK_ANSI_C : kVK_ANSI_V
            flags = UInt32(cmdKey)
        case .pause:
            code = kVK_F8
            flags = 0
        case .cancel:
            code = kVK_Escape
            flags = 0
        }
        var ref: EventHotKeyRef?
        guard
            RegisterEventHotKey(
                UInt32(code), flags, EventHotKeyID(signature: 0x5348_4A55, id: key.rawValue),
                GetApplicationEventTarget(), 0, &ref) == noErr, let ref
        else { return false }
        refs[key] = ref
        if key == .toggle { selected = index }
        return true
    }
    func release(_ key: Key) {
        if let ref = refs.removeValue(forKey: key) { UnregisterEventHotKey(ref) }
        if key == .toggle { selected = nil }
        down.remove(key)
    }
    func reset() { for key in Array(refs.keys) { release(key) } }
    func bound(_ key: Key) -> Bool { refs[key] != nil }
    deinit {
        reset()
        if let handler { RemoveEventHandler(handler) }
    }
}
