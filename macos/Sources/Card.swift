import AppKit

extension NSColor {
    convenience init(_ rgb: Int) {
        self.init(
            srgbRed: CGFloat((rgb >> 16) & 255) / 255, green: CGFloat((rgb >> 8) & 255) / 255,
            blue: CGFloat(rgb & 255) / 255, alpha: 1)
    }
}
enum Stage { case loading, ready, starting, live, ending, copied, manual, empty, error }
enum PastePlan { case none, requested, copyOnly }
struct Display {
    var stage: Stage = .ready
    var transcript = ""
    var shortcut = "⌥ 空格"
    var elapsed = 0
    var levels: [CGFloat] = Array(repeating: 0, count: 56)
    var quiet = false
    var latency = ""
    var canRead: Bool { stage == .copied || stage == .manual }
    var isCheck = false
    var mode: Mode = .toggle
    var paused = false
    var source = "电脑声音"
    var feedback = ""
    var paste = PastePlan.none
    var pauseKey = true, cancelKey = true
    var canWithdraw: Bool { stage == .ending && paste == .requested && !isCheck }
    var status: String {
        if paused && stage == .ready { return "听字已暂停" }
        if !feedback.isEmpty { return feedback }
        if isCheck && stage == .live { return "系统声音自检" }
        switch stage {
        case .loading: return transcript.isEmpty ? "加载模型" : "正在连接"
        case .starting: return "正在连接"
        case .ready: return mode.rewind ? "听字 · 回溯 5 秒" : "听字"
        case .live: return quiet ? "等待声音" : "收听中"
        case .ending: return canWithdraw ? "等待粘贴" : "正在转写"
        case .copied: return "已复制 · ⌘V 粘贴"
        case .manual: return "未覆盖剪贴板"
        case .empty: return "未识别到语音"
        case .error: return "需要处理"
        }
    }
    var body: String {
        if !transcript.isEmpty { return transcript }
        switch stage {
        case .loading: return "正在准备本地语音模型…"
        case .ready:
            if paused {
                return "已停止采音，恢复普通复制粘贴。\n" + (pauseKey ? "按 F8 或点下方按钮重新启用。" : "点下方按钮重新启用。")
            }
            let name = String(source.prefix(15))
            if mode.paired {
                return name + " · " + mode.chord + "C 开始收听\n" + mode.chord + "V"
                    + (mode.rewind ? " 停止并复制，再按一次粘贴。" : " 停止并粘贴到当前光标位置。")
            }
            return "收听" + name + "，不使用麦克风。\n再按一次快捷键，停止并复制。"
        case .starting: return "首次使用请允许录制系统音频。"
        case .live: return "等待系统播放人声…"
        case .ending:
            switch paste {
            case .requested: return "请保持输入框焦点。\n不想自动粘贴，可改为只复制。"
            case .copyOnly: return "已取消自动粘贴。\n转写完成后可手动粘贴。"
            case .none:
                return mode.rewind && !isCheck
                    ? "可提前按 ⌘V，转写完成后粘贴。\n按 ⌘C 可接着录下一题。" : "正在处理最后几个字…"
            }
        case .empty: return "剪贴板未更改。请确认有播放声音，\n或点「…」检查录音权限。"
        case .error: return "请检查播放来源和系统音频权限，再点重试。"
        default: return ""
        }
    }
    var action: String {
        switch stage {
        case .ready: return paused ? "恢复听字" : "开始收听"
        case .live: return isCheck ? "结束自检" : "停止并复制"
        case .copied: return "再次复制"
        case .manual: return "复制转写"
        case .empty, .error: return "重试"
        case .starting: return isCheck ? "结束自检" : "停止并复制"
        case .ending: return canWithdraw ? "改为只复制" : "请稍候"
        default: return "请稍候"
        }
    }
    var timer: String {
        if elapsed >= 3600 {
            return String(format: "%d:%02d:%02d", elapsed / 3600, (elapsed / 60) % 60, elapsed % 60)
        }
        return String(format: "%02d:%02d", elapsed / 60, elapsed % 60)
    }
}
final class Card: NSView {
    override var isFlipped: Bool { true }
    static let size = NSSize(width: 320, height: 132)
    var model = Display() {
        didSet {
            needsDisplay = true
            if oldValue.stage != model.stage || oldValue.quiet != model.quiet
                || oldValue.transcript != model.transcript || oldValue.mode != model.mode
                || oldValue.paused != model.paused || oldValue.feedback != model.feedback
                || oldValue.paste != model.paste || oldValue.pauseKey != model.pauseKey
                || oldValue.cancelKey != model.cancelKey || oldValue.isCheck != model.isCheck
            {
                updateButtons()
            }
        }
    }
    var onAction: (() -> Void)?
    var onClose: (() -> Void)?
    var onMenu: (() -> Void)?
    var onPause: (() -> Void)?
    let pauseButton = NSButton()
    var onRead: (() -> Void)?
    let actionButton = NSButton(), closeButton = NSButton(), menuButton = NSButton(), readButton = NSButton()
    init() {
        super.init(frame: NSRect(origin: .zero, size: Self.size))
        for (button, sel, label) in [
            (pauseButton, #selector(pauseAction), "暂停或恢复"), (readButton, #selector(readText), "查看完整转写"),
            (actionButton, #selector(action), "开始收听"),
            (closeButton, #selector(closeCard), "关闭"), (menuButton, #selector(menuOpen), "更多选项"),
        ] {
            button.isBordered = false
            button.setButtonType(.momentaryChange)
            button.title = ""
            button.setAccessibilityLabel(label)
            button.target = self
            button.action = sel
            button.focusRingType = .none
            button.toolTip = label
            addSubview(button)
        }
        setAccessibilityElement(true)
        setAccessibilityRole(.group)
        updateButtons()
    }
    required init?(coder: NSCoder) { fatalError() }
    @objc func pauseAction() { onPause?() }
    @objc func readText() { onRead?() }
    @objc func action() { onAction?() }
    @objc func closeCard() { onClose?() }
    @objc func menuOpen() { onMenu?() }
    override func mouseDown(with event: NSEvent) { window?.performDrag(with: event) }
    override func rightMouseDown(with event: NSEvent) { onMenu?() }
    private func updateButtons() {
        setAccessibilityLabel(model.status + "。" + model.body)
        let active = model.stage == .live || model.stage == .starting
        closeButton.toolTip = active || model.stage == .ending ? "取消本次转写" : "隐藏小窗"
        closeButton.setAccessibilityLabel(closeButton.toolTip)
        actionButton.toolTip = model.action
        actionButton.setAccessibilityLabel(model.action)
        actionButton.isEnabled = model.canWithdraw || (model.stage != .ending && model.stage != .loading)
        pauseButton.isHidden = !model.mode.paired || model.isCheck
        pauseButton.frame = NSRect(x: 235, y: 5, width: 26, height: 30)
        pauseButton.toolTip = model.paused ? "恢复听字" : "暂停并释放快捷键"
        pauseButton.setAccessibilityLabel(pauseButton.toolTip)
        if model.mode.paired && !active && model.stage != .ending {
            closeButton.toolTip = "退出听字"
            closeButton.setAccessibilityLabel("退出听字")
        }
        let w = bounds.width
        readButton.frame = NSRect(x: 12, y: 39, width: 294, height: 47)
        readButton.isHidden = !model.canRead
        actionButton.frame = NSRect(x: 192, y: 89, width: 112, height: 31)
        closeButton.frame = NSRect(x: w - 28, y: 5, width: 25, height: 30)
        menuButton.frame = NSRect(x: w - 56, y: 5, width: 25, height: 30)
    }
    func fill(_ r: NSRect, _ color: NSColor, _ radius: CGFloat = 0) {
        color.setFill()
        NSBezierPath(roundedRect: r, xRadius: radius, yRadius: radius).fill()
    }
    func label(
        _ s: String, _ x: CGFloat, _ y: CGFloat, _ size: CGFloat, _ color: NSColor,
        _ weight: NSFont.Weight = .regular, mono: Bool = false
    ) {
        let font =
            mono
            ? NSFont.monospacedDigitSystemFont(ofSize: size, weight: weight)
            : NSFont.systemFont(ofSize: size, weight: weight)
        (s as NSString).draw(at: NSPoint(x: x, y: y), withAttributes: [.font: font, .foregroundColor: color])
    }
    func lines(_ rect: NSRect, _ sz: CGFloat, _ ink: NSColor) {
        let p = NSMutableParagraphStyle()
        p.lineSpacing = 3
        p.lineBreakMode = .byCharWrapping
        let attr: [NSAttributedString.Key: Any] = [
            .font: NSFont.systemFont(ofSize: sz, weight: .medium), .foregroundColor: ink, .paragraphStyle: p,
        ]
        let opts: NSString.DrawingOptions = [.usesLineFragmentOrigin, .usesFontLeading]
        let text = String(model.body.suffix(256))
        var snippet = text
        let fits: (String) -> Bool = { s in
            (s as NSString).boundingRect(
                with: NSSize(width: rect.width, height: 1000), options: opts, attributes: attr
            ).height <= rect.height
        }
        if !fits(text) {
            var lo = 0
            var hi = text.count
            while lo < hi {
                let n = (lo + hi + 1) / 2
                if fits("…" + text.suffix(n)) { lo = n } else { hi = n - 1 }
            }
            snippet = "…" + text.suffix(lo)
        }
        (snippet as NSString).draw(with: rect, options: opts, attributes: attr)
    }
    func wave(_ x: CGFloat, _ cy: CGFloat, _ tint: NSColor, _ n: Int = 7) {
        let h: [CGFloat] = [5, 10, 18, 10, 15, 8, 4, 12, 5]
        for i in 0..<n {
            let bar = h[i]
            fill(NSRect(x: x + CGFloat(i) * 4, y: cy - bar / 2, width: 2.4, height: bar), tint, 1.2)
        }
    }
    func round(_ r: NSRect, _ ink: NSColor) { fill(r, ink, min(r.width, r.height) / 2) }
    func controls(_ tint: NSColor) {
        for (button, isClose) in [(closeButton, true), (menuButton, false)] {
            let x = button.frame.midX
            let y = button.frame.midY
            if isClose {
                let path = NSBezierPath()
                for d: CGFloat in [-1, 1] {
                    path.move(to: NSPoint(x: x - 3.8, y: y - d * 3.8))
                    path.line(to: NSPoint(x: x + 3.8, y: y + d * 3.8))
                }
                path.lineWidth = 1.5
                path.lineCapStyle = .round
                tint.setStroke()
                path.stroke()
            } else {
                for i in -1...1 {
                    round(NSRect(x: x + CGFloat(i) * 4.5 - 1.25, y: y - 1.25, width: 2.5, height: 2.5), tint)
                }
            }
        }
    }
    func base(_ bg: NSColor, _ border: NSColor) {
        fill(bounds, bg, 18)
        let path = NSBezierPath(roundedRect: bounds.insetBy(dx: 0.5, dy: 0.5), xRadius: 17.5, yRadius: 17.5)
        path.lineWidth = 1
        border.setStroke()
        path.stroke()
    }
    func actionLabel(_ fillColor: NSColor, _ color: NSColor) {
        let r = actionButton.frame
        let s = model.action
        let sz: CGFloat = 13
        let font = NSFont.systemFont(ofSize: sz, weight: .semibold)
        let width = (s as NSString).size(withAttributes: [.font: font]).width
        let stop = model.stage == .live
        let left = r.midX - (width + (stop ? 16 : 0)) / 2
        fill(r, fillColor, 10)
        if stop { fill(NSRect(x: left, y: r.midY - 4.5, width: 9, height: 9), color, 2.5) }
        label(s, left + (stop ? 16 : 0), r.midY - sz * 0.68, sz, color, .semibold)
    }
    override func draw(_ dirtyRect: NSRect) {
        let m = model
        let live = m.stage == .live
        let copied = m.stage == .copied
        let ink = NSColor(0xF9F8FF)
        let dim = NSColor(0xC5C3D2)
        let accent = NSColor(0xCDBBFF)
        let mint = NSColor(0xAEF2CD)
        let gold = NSColor(0xFFD091)
        base(NSColor(0x242331), NSColor(0x454353))
        if copied {
            round(NSRect(x: 16, y: 12, width: 22, height: 22), mint)
            let check = NSBezierPath()
            check.move(to: NSPoint(x: 22, y: 23))
            check.line(to: NSPoint(x: 26, y: 26))
            check.line(to: NSPoint(x: 32, y: 20))
            check.lineWidth = 2.2
            check.lineJoinStyle = .round
            check.lineCapStyle = .round
            NSColor(0x154434).setStroke()
            check.stroke()
        } else if live {
            round(NSRect(x: 16, y: 17, width: 11, height: 11), m.quiet ? dim : mint)
        } else {
            wave(16, 23, accent)
        }
        let warning = m.stage == .manual || m.stage == .error
        label(
            m.status, live ? 36 : (copied ? 47 : 53), 13, 14, copied ? mint : (warning ? gold : accent),
            .semibold)
        if !pauseButton.isHidden {
            if m.paused {
                label("▶", 241, 11, 13, dim)
            } else {
                for x: CGFloat in [243, 250] { fill(NSRect(x: x, y: 14, width: 3, height: 12), dim, 1.5) }
            }
        }
        controls(dim)
        if live && !m.isCheck {
            label(m.timer, 122, 11, 17, ink, .semibold, mono: true)
            for (i, sample) in m.levels.enumerated() {
                let h = 3 + min(1, sample) * 29
                let x = 16 + CGFloat(i) * 5.16
                let tint =
                    sample < 0.015 ? NSColor(0x615B73) : accent.withAlphaComponent(0.45 + CGFloat(i) * 0.01)
                round(NSRect(x: x, y: 61 - h / 2, width: 2.8, height: h), tint)
            }
        } else {
            if copied && m.feedback.isEmpty { label(m.latency, 176, 15, 11, dim, .regular, mono: true) }
            lines(NSRect(x: 16, y: 41, width: m.canRead ? 267 : 289, height: 42), 14.5, m.canRead ? ink : dim)
            if m.canRead { label("›", 294, 43, 21, accent) }
        }
        if m.paused {
            if m.pauseKey { label("F8  恢复", 16, 96, 12.5, dim) }
        } else if m.isCheck {
            label("自检中", 16, 96, 12.5, dim)
        } else if m.stage == .live && m.mode.paired && !m.isCheck {
            label(m.shortcut + (m.mode.rewind ? " 停止" : " 粘贴") + (m.cancelKey ? "   Esc 取消" : ""), 16, 96, 12.5, dim)
        } else if m.stage == .ending {
            if m.canWithdraw { label("×  取消本次转写", 16, 96, 12.5, dim) }
        } else if m.stage == .error {
            label("点「…」检查设置", 16, 96, 12, dim)
        } else if m.stage == .manual {
            label("点正文查看全文", 16, 96, 12, dim)
        } else if !m.shortcut.isEmpty && m.stage != .loading && m.stage != .ending {
            label(m.shortcut, 16, 96, 12.5, dim, .medium)
            let hint = live ? "停止" : (copied ? "再录一题" : (m.stage == .starting ? "连接中" : "开始"))
            label(hint, m.shortcut.count > 4 ? 92 : 72, 96, 12.5, dim)
        }
        actionLabel(
            actionButton.isEnabled ? accent : NSColor(0x413D53),
            actionButton.isEnabled ? NSColor(0x2B203F) : NSColor(0xD5D1E5))
    }
}
