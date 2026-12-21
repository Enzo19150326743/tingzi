import Carbon
import Foundation

final class GlobalShortcut {
    private var ref: EventHotKeyRef?
    private var handler: EventHandlerRef?
    private var down = false
    var fired: (() -> Void)?
    private(set) var selected: Int?
    static let choices: [(String, UInt32)] = [
        ("⌥ 空格", UInt32(optionKey)), ("⌥⇧ 空格", UInt32(optionKey | shiftKey)),
        ("⌃⌥ 空格", UInt32(controlKey | optionKey)),
    ]
    var title: String { selected.map { Self.choices[$0].0 } ?? "" }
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
                guard ok == noErr, id.signature == 0x5348_4A55 else { return OSStatus(eventNotHandledErr) }
                let key = Unmanaged<GlobalShortcut>.fromOpaque(ctx).takeUnretainedValue()
                if GetEventKind(event) == UInt32(kEventHotKeyReleased) {
                    key.down = false
                } else if !key.down {
                    key.down = true
                    key.fired?()
                }
                return noErr
            }, 2, &events, Unmanaged.passUnretained(self).toOpaque(), &handler)
    }
    @discardableResult func bind(_ idx: Int) -> Bool {
        guard Self.choices.indices.contains(idx), handler != nil else { return false }
        if idx == selected { return true }
        var fresh: EventHotKeyRef?
        let ok = RegisterEventHotKey(
            UInt32(kVK_Space), Self.choices[idx].1,
            EventHotKeyID(signature: 0x5348_4A55, id: UInt32(idx + 1)), GetApplicationEventTarget(), 0, &fresh
        )
        guard ok == noErr, let fresh else { return false }
        if let ref { UnregisterEventHotKey(ref) }
        ref = fresh
        selected = idx
        down = false
        return true
    }
    deinit {
        if let ref { UnregisterEventHotKey(ref) }
        if let handler { RemoveEventHandler(handler) }
    }
}
