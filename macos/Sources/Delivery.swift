import AppKit
import ApplicationServices
import Carbon

/// Store focus identity only. Never read text, selected text, or the contents of the clipboard.
struct Focus {
    let pid: pid_t
    let window: AXUIElement
    let element: AXUIElement
    static func current() -> Focus? {
        guard AXIsProcessTrusted(), let front = NSWorkspace.shared.frontmostApplication,
            front.processIdentifier != getpid()
        else { return nil }
        let app = AXUIElementCreateApplication(front.processIdentifier)
        AXUIElementSetMessagingTimeout(app, 0.12)
        func attribute(_ node: AXUIElement, _ key: String) -> CFTypeRef? {
            var value: CFTypeRef?
            guard AXUIElementCopyAttributeValue(node, key as CFString, &value) == .success else { return nil }
            return value
        }
        guard let w = attribute(app, kAXFocusedWindowAttribute),
            let f = attribute(app, kAXFocusedUIElementAttribute),
            CFGetTypeID(w) == AXUIElementGetTypeID(), CFGetTypeID(f) == AXUIElementGetTypeID()
        else { return nil }
        let element = f as! AXUIElement
        if attribute(element, kAXSubroleAttribute) as? String == kAXSecureTextFieldSubrole { return nil }
        return Focus(pid: front.processIdentifier, window: w as! AXUIElement, element: element)
    }
    func matches(_ other: Focus?) -> Bool {
        guard let other else { return false }
        return pid == other.pid && CFEqual(window, other.window) && CFEqual(element, other.element)
    }
    func send() -> Bool {
        guard AXIsProcessTrusted(), NSWorkspace.shared.frontmostApplication?.processIdentifier == pid,
            let press = CGEvent(keyboardEventSource: nil, virtualKey: CGKeyCode(kVK_ANSI_V), keyDown: true),
            let release = CGEvent(keyboardEventSource: nil, virtualKey: CGKeyCode(kVK_ANSI_V), keyDown: false)
        else { return false }
        press.flags = .maskCommand
        release.flags = .maskCommand
        press.postToPid(pid)
        release.postToPid(pid)
        return true
    }
}

final class Delivery {
    let id: Int
    let session: Session
    let stopped: Double
    var before: Int
    private(set) var paste = PastePlan.none
    private(set) var target: Focus?
    init(_ id: Int, _ session: Session, _ before: Int, _ time: Double) {
        self.id = id
        self.session = session
        self.before = before
        stopped = time
    }
    func request(_ current: () -> Focus?) {
        guard paste == .none else { return }
        paste = .requested
        target = current()
    }
    func copyOnly() {
        guard paste == .requested else { return }
        target = nil
        paste = .copyOnly
    }
}
struct Recent {
    private(set) var records: [(id: Int, text: String)] = []
    var last: String { records.first?.text ?? "" }
    mutating func add(_ id: Int, _ text: String) {
        guard !text.isEmpty else { return }
        records.removeAll { $0.id == id }
        records.append((id, text))
        records.sort { $0.id > $1.id }
        records = Array(records.prefix(3))
    }
}
