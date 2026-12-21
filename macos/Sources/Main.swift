import AppKit

final class Overlay: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

#if !TESTING
    @main
#endif
final class App: NSObject, NSApplicationDelegate, NSMenuDelegate {
    static func main() {
        let app = NSApplication.shared
        let delegate = App()
        app.setActivationPolicy(.accessory)
        app.delegate = delegate
        withExtendedLifetime(delegate) { app.run() }
    }
    let card = Card()
    let panel = Overlay(
        contentRect: NSRect(origin: .zero, size: Card.size), styleMask: [.nonactivatingPanel, .borderless],
        backing: .buffered, defer: false)
    let shortcut = GlobalShortcut()
    let bar = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
    let menu = NSMenu()
    let decoding = DispatchQueue(label: "local.tingzi.model", qos: .userInitiated)
    var recognizer: Recognizer?
    var session: Session?
    var last = ""
    var elapsedTimer: Timer?
    var dismissWork: DispatchWorkItem?
    var checkSound: NSSound?
    var testing = false
    var cancelRequested = false
    var began: Double = 0
    let reader = Reader()
    var pasteboard = NSPasteboard.general
    var before = 0
    var stopped = 0.0
    var lastSignal = 0.0
    private var launchCheck = CommandLine.arguments.contains("--audio-check")
    var activity: NSObjectProtocol?
    var pendingStop = false
    var loadFailure = false
    var bindingWarning = ""
    var model: Display {
        get { card.model }
        set { card.model = newValue }
    }
    func applicationDidFinishLaunching(_ note: Notification) {
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.hidesOnDeactivate = false
        panel.isFloatingPanel = true
        panel.level = .floating
        panel.isReleasedWhenClosed = false
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        panel.contentView = card
        panel.title = "听字"
        position()
        menu.delegate = self
        menu.autoenablesItems = false
        bar.menu = menu
        setBar(false)
        card.onRead = { [weak self] in self?.showLast() }
        reader.onCopy = { [weak self] in
            self?.reader.reset()
            self?.repeatCopy()
        }
        card.onAction = { [weak self] in self?.button() }
        card.onClose = { [weak self] in self?.dismiss() }
        card.onMenu = { [weak self] in
            guard let self else { return }
            self.dismissWork?.cancel()
            self.menu.popUp(positioning: nil, at: NSPoint(x: 218, y: 36), in: self.card)
        }
        shortcut.fired = { [weak self] in self?.toggle() }
        let preferred = UserDefaults.standard.integer(forKey: "hotkey")
        for k in [preferred, 0, 1, 2] where shortcut.selected == nil { shortcut.bind(k) }
        if shortcut.selected == nil {
            bindingWarning = "快捷键被占用，可点按钮，或从「…」重新选择快捷键。"
        } else if shortcut.selected != preferred {
            bindingWarning = "原快捷键被占用，已改用 \(shortcut.title)。再按停止并复制。"
        }
        NSWorkspace.shared.notificationCenter.addObserver(
            self, selector: #selector(sleepNow), name: NSWorkspace.willSleepNotification, object: nil)
        load()
    }
    func setBar(_ active: Bool) {
        let icon = NSImage(
            systemSymbolName: active ? "stop.circle.fill" : "waveform",
            accessibilityDescription: active ? "听字转写中" : "听字")
        icon?.isTemplate = true
        bar.button?.image = icon
        bar.button?.toolTip = active ? "听字 · 正在转写系统声音" : "听字 · 系统音频转写"
    }
    func position() {
        let screen =
            NSScreen.screens.first(where: { $0.frame.contains(NSEvent.mouseLocation) }) ?? NSScreen.main
        guard let area = screen?.visibleFrame else { return }
        panel.setFrameOrigin(NSPoint(x: area.maxX - panel.frame.width - 28, y: area.minY + 40))
    }
    func show() {
        dismissWork?.cancel()
        if !NSScreen.screens.contains(where: { $0.visibleFrame.intersects(panel.frame) }) { position() }
        #if !TESTING
            panel.orderFrontRegardless()
        #endif
    }
    func present(_ stage: Stage, _ text: String = "", display: Bool = true) {
        model = Display(stage: stage, transcript: text, shortcut: shortcut.title, isCheck: testing)
        if display { show() }
    }
    func later(_ seconds: Double) {
        dismissWork?.cancel()
        let work = DispatchWorkItem { [weak self] in
            guard let self, self.session == nil else { return }
            self.panel.orderOut(nil)
            self.present(.ready, display: false)
        }
        dismissWork = work
        DispatchQueue.main.asyncAfter(deadline: .now() + seconds, execute: work)
    }
    func load() {
        loadFailure = false
        present(.loading)
        let url = Bundle.main.resourceURL!.appendingPathComponent("Model")
        decoding.async { [weak self] in
            do {
                let engine = try Recognizer(folder: url)
                try engine.warmup()
                DispatchQueue.main.async { [weak self] in
                    guard let self else { return }
                    self.recognizer = engine
                    self.present(.ready, self.bindingWarning, display: self.panel.isVisible)
                    self.bindingWarning = ""
                    if self.launchCheck || CommandLine.arguments.contains("--status") {
                        print("听字就绪  \(self.shortcut.title)")
                        fflush(stdout)
                    }
                    if self.launchCheck {
                        self.launchCheck = false
                        self.begin(test: true)
                    }
                }
            } catch {
                DispatchQueue.main.async { [weak self] in
                    self?.loadFailure = true
                    self?.present(.error, error.localizedDescription)
                }
            }
        }
    }
    @objc func sleepNow() { if session != nil { dismiss() } }
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        show()
        return true
    }
    func applicationWillTerminate(_ notification: Notification) {
        elapsedTimer?.invalidate()
        checkSound?.stop()
        session?.stop(cancel: true)

        NSStatusBar.system.removeStatusItem(bar)
    }
    @objc func toggle() {
        switch model.stage {
        case .loading: show()
        case .ending: break
        case .starting: dismiss()
        case .live: stop()
        default:
            if loadFailure { load() } else { begin() }
        }
    }
    @objc func button() {
        if model.canRead { repeatCopy() } else { toggle() }
    }
    @objc func dismiss() {
        dismissWork?.cancel()
        panel.orderOut(nil)
        if let s = session {
            cancelRequested = true
            checkSound?.stop()
            s.stop(cancel: true)
            elapsedTimer?.invalidate()
        } else if model.stage != .loading && !loadFailure {
            present(.ready, display: false)
        }
    }
    func begin(test: Bool = false) {
        guard let recognizer, session == nil else { return }
        dismissWork?.cancel()
        reader.reset()
        before = pasteboard.changeCount
        stopped = 0
        lastSignal = 0
        testing = test
        pendingStop = false
        cancelRequested = false
        present(.starting, test ? "允许系统录音后，将播放示例题。自检不会更改剪贴板。" : "")
        activity = ProcessInfo.processInfo.beginActivity(options: [.userInitiated], reason: "听字系统音频转写")
        let s = Session(recognizer, decoding)
        session = s
        s.onStart = { [weak self] start in
            guard let self, !self.cancelRequested else { return }
            self.began = start
            if test {
                print("Self-check started")
                fflush(stdout)
            }

            self.setBar(true)
            self.present(.live, test ? "自检将播放示例题，剪贴板不会更改。" : "")
            let timer = Timer(timeInterval: 0.2, repeats: true) { [weak self] _ in self?.tick() }
            self.elapsedTimer = timer
            RunLoop.main.add(timer, forMode: .common)
            if test { self.playCheck() }
        }
        s.onLevel = { [weak self] level, stamp in
            guard let self, self.model.stage == .live else { return }
            self.lastSignal = stamp
            var levels = self.model.levels
            levels.removeFirst()
            levels.append(level)
            self.model.levels = levels
        }
        s.onDone = { [weak self] text, signal, cancelled in
            guard let self else { return }
            let cancel = self.cancelRequested || cancelled
            self.resetSession()
            if cancel {
                self.present(.ready, display: false)
                return
            }
            if test {
                let matched = ["简单", "自我", "介绍"].filter { text.contains($0) }.count
                print("Self-check: signal=\(signal) matches=\(matched)")
                fflush(stdout)
                if matched >= 2 {
                    self.present(.ready, "自检通过，系统声音转写正常。剪贴板未改动。")
                } else {
                    self.present(.ready, "未确认示例题。请检查「…」里的录音权限后重新自检。")
                }

            } else if text.isEmpty {
                self.present(.empty, signal ? "有声音，但没听清人声。剪贴板未更改。" : "")
                self.later(6)
            } else {
                self.last = text
                self.copyResult(automatic: true)
            }
        }
        s.onError = { [weak self] message in
            guard let self else { return }
            self.resetSession()
            if test {
                print("Self-check failed to start or decode")
                fflush(stdout)
            }
            if self.cancelRequested {
                self.present(.ready, display: false)
            } else {
                self.present(.error, message)
            }
        }
        #if TESTING
            if let injectedStart {
                injectedStart(s)
                return
            }
        #endif
        s.start()
    }
    #if TESTING
        var injectedStart: ((Session) -> Void)?
    #endif
    func tick() {
        guard model.stage == .live, !testing else { return }
        let now = ProcessInfo.processInfo.systemUptime
        let seconds = max(0, Int(now - began))
        let quiet = now - max(began, lastSignal) > 1.5
        if model.quiet != quiet { model.quiet = quiet }
        if quiet && model.levels.contains(where: { $0 != 0 }) {
            model.levels = Array(repeating: 0, count: 56)
        }
        if model.elapsed != seconds { model.elapsed = seconds }
    }
    func stop() {
        guard session != nil, !pendingStop else { return }
        stopped = ProcessInfo.processInfo.systemUptime
        pendingStop = true
        session?.stop()
        model.stage = .ending
        elapsedTimer?.invalidate()
        checkSound?.stop()
    }
    func resetSession() {
        if let activity { ProcessInfo.processInfo.endActivity(activity) }
        activity = nil
        checkSound?.stop()
        checkSound = nil
        session = nil
        elapsedTimer?.invalidate()
        elapsedTimer = nil
        testing = false
        setBar(false)
    }
    @objc func repeatCopy() { copyResult(automatic: false) }
    func copyResult(automatic: Bool) {
        guard !last.isEmpty, session == nil else { return }
        let state = Clipboard.copy(last, ifUnchanged: automatic ? before : nil, to: pasteboard)
        switch state {
        case .copied:
            let ms = max(1, Int(((ProcessInfo.processInfo.systemUptime - stopped) * 1000).rounded()))
            present(.copied, last)
            if automatic && stopped > 0 { model.latency = "\(ms) ms" }
            later(4)
        case .changed, .unavailable:
            present(.manual, last)
        }
    }
    @objc func showLast() {
        if !last.isEmpty && session == nil {
            dismissWork?.cancel()
            panel.orderOut(nil)
            reader.show(last)
        }
    }
    @objc func clearLast() {
        reader.reset()
        last = ""
        present(.ready)
    }
    @objc func testAudio() { begin(test: true) }
    func playCheck() {
        guard let original = session else { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.3) { [weak self, weak original] in
            guard let self, let original, self.session === original, self.testing, self.model.stage == .live
            else { return }
            self.model.transcript = "正在播放示例题并核对识别结果…"
            if let url = Bundle.main.url(forResource: "sample", withExtension: "wav"),
                let sound = NSSound(contentsOf: url, byReference: false)
            {
                self.checkSound = sound
                sound.volume = 0.23
                sound.play()
            }
            DispatchQueue.main.asyncAfter(deadline: .now() + 4.1) { [weak self, weak original] in
                guard let self, let original, self.session === original else { return }
                self.stop()
            }
        }
    }
    @objc func showWindow() { show() }
    @objc func permissions() {
        if let url = URL(
            string:
                "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_AudioCapture")
        {
            NSWorkspace.shared.open(url)
        }
    }
    @objc func changeKey(_ sender: NSMenuItem) {
        if shortcut.bind(sender.tag) {
            UserDefaults.standard.set(sender.tag, forKey: "hotkey")
            present(.ready)
        } else {
            present(.ready, "这个快捷键已被占用，请在「…」中换一个。")
        }
    }
    @objc func quit() { NSApp.terminate(nil) }
    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        func add(_ title: String, _ sel: Selector?, _ enabled: Bool = true) -> NSMenuItem {
            let item = NSMenuItem(title: title, action: sel, keyEquivalent: "")
            item.target = self
            item.isEnabled = enabled
            menu.addItem(item)
            return item
        }
        let idle = session == nil && recognizer != nil
        _ = add("听字  ·  仅系统声音  ·  本地转写", nil, false)
        _ = add("显示小窗", #selector(showWindow))
        let desc = testing ? "结束自检" : (idle ? "开始收听" : model.action)
        _ = add(
            desc + "    " + shortcut.title, #selector(toggle),
            idle || model.stage == .live || model.stage == .starting)
        if session != nil { _ = add("取消本次，不复制", #selector(dismiss)) }
        menu.addItem(.separator())
        _ = add("查看完整转写", #selector(showLast), idle && !last.isEmpty)
        _ = add("复制上一条", #selector(repeatCopy), idle && !last.isEmpty)
        _ = add("忘记上一条", #selector(clearLast), idle && !last.isEmpty)
        menu.addItem(.separator())
        let shortcuts = NSMenu()
        for (i, pair) in GlobalShortcut.choices.enumerated() {
            let choice = NSMenuItem(title: pair.0, action: #selector(changeKey(_:)), keyEquivalent: "")
            choice.tag = i
            choice.target = self
            choice.state = shortcut.selected == i ? .on : .off
            shortcuts.addItem(choice)
        }
        add("快捷键", nil, idle).submenu = shortcuts
        _ = add("自检 · 播放并识别示例题", #selector(testAudio), idle)
        _ = add("检查系统录音权限…", #selector(permissions))
        menu.addItem(.separator())
        _ = add("退出听字", #selector(quit))
    }
}
