import AppKit
import Carbon

@main struct Controls {
    static func main() throws {
        _ = NSApplication.shared
        let key = GlobalShortcut()
        var calls = 0
        key.fired = { calls += 1 }
        func dispatch(_ down: Bool) {
            var event: EventRef?
            let kind = UInt32(down ? kEventHotKeyPressed : kEventHotKeyReleased)
            precondition(CreateEvent(nil, OSType(kEventClassKeyboard), kind, 0, 0, &event) == noErr)
            var id = EventHotKeyID(signature: 0x5348_4A55, id: 1)
            precondition(
                SetEventParameter(
                    event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID),
                    MemoryLayout<EventHotKeyID>.size, &id) == noErr)
            precondition(SendEventToEventTarget(event, GetApplicationEventTarget()) == noErr)
            ReleaseEvent(event)
        }
        dispatch(true)
        dispatch(true)
        dispatch(false)
        precondition(calls == 1)
        dispatch(true)
        dispatch(false)
        precondition(calls == 2)
        for (n, expected) in [
            (0, "00:00"), (1, "00:01"), (20, "00:20"), (59, "00:59"), (60, "01:00"), (67, "01:07"),
            (3600, "1:00:00"),
        ] {
            let m = Display(stage: .live, elapsed: n)
            precondition(m.timer == expected && m.status == "收听中")
        }
        let card = Card()
        let panel = NSPanel(
            contentRect: card.bounds, styleMask: [.nonactivatingPanel, .borderless], backing: .buffered,
            defer: false)
        panel.contentView = card
        var actions = 0
        var closes = 0
        var menus = 0
        var reads = 0
        card.onAction = { actions += 1 }
        card.onMenu = { menus += 1 }
        card.onClose = { closes += 1 }
        card.onRead = { reads += 1 }
        for stage: Stage in [.loading, .ready, .starting, .live, .ending, .copied, .manual, .empty, .error] {
            card.model = Display(stage: stage, elapsed: 67, mode: .doubleV)
            card.model.shortcut = stage == .live ? "⌘V" : "⌘C"
            if stage == .live {
                card.model.levels = (0..<56).map {
                    CGFloat(0.12 + 0.75 * abs(sin(Double($0) * 0.9) * cos(Double($0) * 0.17)))
                }
            } else if card.model.canRead {
                card.model.transcript = "从最开始拿到需求，到最后看到结果，具体说说你都做了什么？"
                if stage == .copied { card.model.latency = "152 ms" }
                card.readButton.performClick(nil)
            }
            card.actionButton.performClick(nil)
            card.menuButton.performClick(nil)
            card.closeButton.performClick(nil)
            precondition(card.model.canRead != card.readButton.isHidden)
            precondition(!card.actionButton.frame.intersects(card.menuButton.frame))
            precondition(!card.menuButton.frame.intersects(card.closeButton.frame))
            precondition(!card.readButton.frame.intersects(card.actionButton.frame))
            precondition(card.bounds.contains(card.actionButton.frame))
            let rep = card.bitmapImageRepForCachingDisplay(in: card.bounds)!
            card.cacheDisplay(in: card.bounds, to: rep)
            try rep.representation(using: .png, properties: [:])!.write(
                to: URL(fileURLWithPath: ".build/macos/\(stage).png"))
        }
        precondition(actions == 7 && closes == 9 && menus == 9 && reads == 2)
        for (name, display) in [
            ("queued", Display(stage: .ending, mode: .doubleV, paste: .requested)),
            ("copy-only", Display(stage: .ending, mode: .doubleV, paste: .copyOnly)),
            ("paused", Display(stage: .ready, mode: .doubleV, paused: true, pauseKey: false)),
            ("no-esc", Display(stage: .live, shortcut: "⌘V", mode: .doubleV, cancelKey: false)),
        ] {
            card.model = display
            precondition(card.actionButton.isEnabled == (name != "copy-only"))
            if name == "queued" {
                precondition(card.actionButton.accessibilityLabel() == "改为只复制")
                card.actionButton.performClick(nil)
                precondition(actions == 8)
            }
            if name == "paused" { precondition(!card.model.body.contains("F8")) }
            precondition(card.pauseButton.accessibilityLabel() == card.pauseButton.toolTip)
            let rep = card.bitmapImageRepForCachingDisplay(in: card.bounds)!
            card.cacheDisplay(in: card.bounds, to: rep)
            try rep.representation(using: .png, properties: [:])!.write(
                to: URL(fileURLWithPath: ".build/macos/\(name).png"))
        }
        print("Controls PASS")
    }
}
