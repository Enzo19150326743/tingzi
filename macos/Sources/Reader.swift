import AppKit

// Only an explicit request for the full transcript opens a focusable, selectable view.
final class Reader {
    private let panel = NSPanel(
        contentRect: NSRect(x: 0, y: 0, width: 440, height: 285),
        styleMask: [.titled, .closable, .resizable, .utilityWindow], backing: .buffered, defer: false)
    private let body = NSTextView()
    private let copyButton = NSButton(title: "复制全文", target: nil, action: nil)
    var onCopy: (() -> Void)?
    init() {
        panel.title = "听字 · 最近一次转写"
        panel.minSize = NSSize(width: 320, height: 180)
        panel.hidesOnDeactivate = false
        panel.level = .floating
        panel.isReleasedWhenClosed = false
        let scroll = NSScrollView(frame: NSRect(x: 0, y: 48, width: 440, height: 237))
        scroll.autoresizingMask = [.width, .height]
        scroll.hasVerticalScroller = true
        body.isEditable = false
        body.isSelectable = true
        body.isVerticallyResizable = true
        body.isHorizontallyResizable = false
        body.maxSize = NSSize(width: CGFloat.greatestFiniteMagnitude, height: CGFloat.greatestFiniteMagnitude)
        body.frame = NSRect(origin: .zero, size: scroll.contentSize)
        body.autoresizingMask = .width
        body.textContainer?.widthTracksTextView = true
        body.textContainerInset = NSSize(width: 14, height: 14)
        body.font = .systemFont(ofSize: 16)
        scroll.documentView = body
        panel.contentView?.addSubview(scroll)
        copyButton.target = self
        copyButton.action = #selector(copyText)
        copyButton.bezelStyle = .rounded
        copyButton.frame = NSRect(x: 321, y: 6, width: 110, height: 34)
        copyButton.autoresizingMask = [.minXMargin, .maxYMargin]
        panel.contentView?.addSubview(copyButton)
        panel.center()
    }
    func show(_ text: String) {
        guard !text.isEmpty else { return }
        body.string = text
        body.scrollToBeginningOfDocument(nil)
        copyButton.title = "复制全文"
        NSApp.activate(ignoringOtherApps: true)
        panel.makeKeyAndOrderFront(nil)
    }
    func reset() {
        panel.orderOut(nil)
        body.string = ""
    }
    @objc private func copyText() { onCopy?() }
}
