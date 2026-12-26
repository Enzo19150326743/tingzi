import AVFoundation
import AppKit
import Carbon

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
    let reader = Reader()
    let router = AudioRouter()
    let decoding = DispatchQueue(label: "local.tingzi.model", qos: .userInitiated)
    let defaults = UserDefaults.standard
    var recognizer: Recognizer?
    var session: Session?
    var recent = Recent()
    var last: String { recent.last }
    var selectedText = ""
    var mode: Mode = .toggle
    var source = Playback.system
    var paused = false, protect = false, hideIdle = false, testing = false, ready = false
    var preferred = 0
    var generation = 0, number = 0, lastStop = 0
    var pending = [Int: Delivery]()
    var elapsedTimer: Timer?
    var dismissWork: DispatchWorkItem?
    var sound: AVAudioPlayer?
    var began = 0.0, lastSignal = 0.0
    var pasteboard = NSPasteboard.general
    var before = 0
    var focus: () -> Focus? = Focus.current
    var send: (Focus) -> Bool = { $0.send() }
    var activity: NSObjectProtocol?
    var notice = ""
    var queuedStart = false
    var launchCheck = CommandLine.arguments.contains("--audio-check")
    var model: Display {
        get { card.model }
        set { card.model = newValue }
    }
    // Superseded jobs may still be filling history, but cannot own the card.
    var busy: Bool { session != nil || pending[number] != nil }
    var now: Double { ProcessInfo.processInfo.systemUptime }
    #if TESTING
        var injectedStart: ((Session) -> Void)?
        var pretendKeys = true
        var holdResults = false
        var deferred = [Int: () -> Void]()
    #endif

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
        if !panel.setFrameUsingName("TingziOverlay") { position() }
        panel.setFrameAutosaveName("TingziOverlay")
        menu.delegate = self
        menu.autoenablesItems = false
        bar.menu = menu
        card.onRead = { [weak self] in
            guard let self else { return }
            self.read(self.model.transcript)
        }
        reader.onCopy = { [weak self] in
            guard let self else { return }
            self.reader.reset()
            self.copyManual(self.selectedText)
        }
        card.onAction = { [weak self] in self?.button() }
        card.onClose = { [weak self] in self?.closeCard() }
        card.onPause = { [weak self] in self?.pauseMode() }
        card.onMenu = { [weak self] in
            guard let self else { return }
            self.dismissWork?.cancel()
            self.menu.popUp(positioning: nil, at: NSPoint(x: 212, y: 32), in: self.card)
        }
        shortcut.pressed = { [weak self] key in self?.handle(key) }
        preferred = defaults.integer(forKey: "hotkey")
        mode = Mode(rawValue: defaults.object(forKey: "mode12") as? Int ?? Mode.doubleV.rawValue) ?? .doubleV
        protect = defaults.bool(forKey: "protect12")
        hideIdle = defaults.bool(forKey: "hideIdle12")
        paused = mode.paired && defaults.bool(forKey: "paused12")
        let center = NSWorkspace.shared.notificationCenter
        center.addObserver(
            self, selector: #selector(sleepNow), name: NSWorkspace.willSleepNotification, object: nil)
        center.addObserver(
            self, selector: #selector(terminated(_:)), name: NSWorkspace.didTerminateApplicationNotification,
            object: nil)
        load()
    }

    func position() {
        let screen = NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) } ?? NSScreen.main
        if let area = screen?.visibleFrame {
            panel.setFrameOrigin(NSPoint(x: area.maxX - panel.frame.width - 28, y: area.minY + 40))
        }
    }
    @objc func showWindow() {
        dismissWork?.cancel()
        if !NSScreen.screens.contains(where: { $0.visibleFrame.intersects(panel.frame) }) { position() }
        #if !TESTING
            panel.orderFrontRegardless()
        #endif
    }
    func present(_ stage: Stage, _ text: String = "", display: Bool = true) {
        let key =
            mode.paired ? mode.chord + (stage == .live || stage == .starting ? "V" : "C") : shortcut.title
        model = Display(
            stage: stage, transcript: text, shortcut: key, isCheck: testing, mode: mode, paused: paused,
            source: source.label, pauseKey: shortcut.bound(.pause), cancelKey: shortcut.bound(.cancel))
        let icon =
            stage == .live
            ? "stop.circle.fill"
            : (paused ? "pause.circle" : (mode.rewind && ready ? "waveform.circle.fill" : "waveform"))
        bar.button?.image = NSImage(systemSymbolName: icon, accessibilityDescription: "听字")
        bar.button?.toolTip =
            "听字 · "
            + (paused
                ? "已暂停"
                : stage == .live ? "正在收听" : (mode.rewind && ready ? "回溯 5 秒 · " + source.label : "待机"))
        if display { showWindow() } else { panel.orderOut(nil) }
    }
    func idle(_ text: String = "", hide: Bool = false) {
        let visible =
            !text.isEmpty || paused || !(hide || (hideIdle && !mode.paired && shortcut.selected != nil))
        present(.ready, text, display: visible)
    }
    func later(_ seconds: Double = 4) {
        dismissWork?.cancel()
        let work = DispatchWorkItem { [weak self] in
            guard let self, !self.busy else { return }
            self.idle(hide: !self.mode.paired)
        }
        dismissWork = work
        DispatchQueue.main.asyncAfter(deadline: .now() + seconds, execute: work)
    }
    func load() {
        present(.loading)
        let url = Bundle.main.resourceURL!.appendingPathComponent("Model")
        decoding.async { [weak self] in
            do {
                let engine = try Recognizer(folder: url)
                try engine.warmup()
                DispatchQueue.main.async { [weak self] in
                    guard let self else { return }
                    self.recognizer = engine
                    if self.launchCheck {
                        self.launchCheck = false
                        self.begin(test: true)
                    } else {
                        self.configure()
                        if self.queuedStart && self.mode.rewind && !self.paused {
                            self.queuedStart = false
                            self.begin()
                        }
                    }
                }
            } catch { DispatchQueue.main.async { [weak self] in self?.fail(error.localizedDescription) } }
        }
    }
    func bind(_ key: Key, index: Int = 0) -> Bool {
        #if TESTING
            if pretendKeys { return true }
        #endif
        return shortcut.register(key, mode: mode, index: index)
    }
    func configure(_ message: String = "") {
        generation += 1
        let token = generation
        dismissWork?.cancel()
        shortcut.reset()
        router.close()
        ready = false
        notice = message
        if mode.paired {
            if !bind(.pause) { notice = "F8 已占用，可点右上方暂停或恢复。" }
            if paused {
                idle()
                return
            }
            if !bind(.begin) {
                mode = .toggle
                shortcut.reset()
                notice = "开始键已占用，已临时切回单键。"
            }
        }
        if !mode.paired {
            for i in [preferred, 0, 1, 2, 3] where shortcut.selected == nil {
                if bind(.toggle, index: i) { break }
            }
            if !shortcut.bound(.toggle) {
                notice = "快捷键已占用，请点按钮或换键。"
            } else if preferred != shortcut.selected {
                notice = "原快捷键被占用，本次使用 " + shortcut.title
            }
        }
        if mode.rewind {
            present(.loading, "正在连接" + source.label + "，准备最近 5 秒回溯。")
            #if TESTING
                if pretendKeys {
                    connected(token, nil)
                    return
                }
            #endif
            router.standby(source) { [weak self] error in self?.connected(token, error) }
        } else {
            connected(token, nil)
        }
    }
    func connected(_ token: Int, _ error: String?) {
        guard token == generation else { return }
        if let error {
            fail(error)
            return
        }
        ready = true
        if !busy { idle(notice) }
        if CommandLine.arguments.contains("--status") || CommandLine.arguments.contains("--audio-check") {
            print("Ready mode=\(mode.rawValue) hotkey=\(model.shortcut)")
            fflush(stdout)
        }
    }
    func invalidateAll() {
        generation += 1
        number += 1
        lastStop = 0
        dismissWork?.cancel()
        session?.cancel()
        session = nil
        for job in pending.values { job.session.cancel() }
        pending.removeAll()
        resetCurrent()
        testing = false
        ready = false
        shortcut.reset()
        router.close()
    }
    func fail(_ message: String) {
        if CommandLine.arguments.contains("--audio-check") {
            print("Audio error: " + message)
            fflush(stdout)
        }
        queuedStart = false
        invalidateAll()
        present(.error, message)
    }
    @objc func terminated(_ n: Notification) {
        guard let target = source.app,
            let app = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication,
            app.processIdentifier == target.processIdentifier
        else { return }
        fail("所选应用已关闭，请在「…」重新选择播放来源。")
    }
    @objc func sleepNow() {
        if mode.paired && !paused { pauseMode() } else if busy { dismiss() }
    }
    @objc func pauseMode() {
        guard mode.paired, recognizer != nil else { return }
        paused.toggle()
        invalidateAll()
        #if !TESTING
            defaults.set(paused, forKey: "paused12")
        #endif
        configure()
    }
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        showWindow()
        return true
    }
    func applicationWillTerminate(_ notification: Notification) {
        invalidateAll()
        NSStatusBar.system.removeStatusItem(bar)
    }
    func handle(_ key: Key) {
        switch key {
        case .toggle: toggle()
        case .pause: pauseMode()
        case .cancel: if session != nil { dismiss() }
        case .begin:
            if recognizer == nil && mode.rewind && !paused && !launchCheck {
                queuedStart = true
                return
            }
            if mode.paired && !paused && !testing && session == nil
                && (ready || (mode.rewind && model.stage == .loading))
            {
                begin()
            }
        case .paste:
            guard mode.paired && !paused && !testing else { return }
            if session != nil {
                stop(paste: !mode.rewind)
            } else if let job = pending[number], mode.rewind, job.paste == .none {
                job.request(focus)
                model.paste = job.paste
            }
        }
    }
    @objc func toggle() {
        if paused {
            pauseMode()
            return
        }
        switch model.stage {
        case .loading: showWindow()
        case .ending: if mode.rewind && !testing { begin() }
        case .starting: stop()
        case .live: stop()
        case .error: if recognizer == nil { load() } else { configure() }
        default: begin()
        }
    }
    @objc func button() {
        if model.stage == .ending {
            guard model.canWithdraw, let job = pending[number] else { return }
            job.copyOnly()
            model.paste = job.paste
        } else if model.canRead {
            copyManual(model.transcript)
        } else {
            toggle()
        }
    }
    func closeCard() {
        if busy {
            dismiss()
        } else if mode.paired {
            quit()
        } else {
            dismissWork?.cancel()
            panel.orderOut(nil)
        }
    }
    @objc func dismiss() {
        dismissWork?.cancel()
        let test = testing
        // An earlier result may still arrive after cancelling a follow-up.
        // Keep it in history, never in a clipboard the user now owns again.
        lastStop = 0
        if let s = session {
            session = nil
            router.end(s, cancel: true)
        } else if let job = pending.removeValue(forKey: number) {
            job.session.cancel()
        }
        number += 1
        resetCurrent()
        testing = false
        shortcut.release(.paste)
        if test { configure() } else { idle(hide: !mode.paired) }
    }
    func begin(test: Bool = false) {
        guard let recognizer, session == nil, !paused, !testing, pending[number] == nil || (mode.rewind && !test)
        else { return }
        if test {
            guard let url = Bundle.main.url(forResource: "sample", withExtension: "wav"),
                let player = try? AVAudioPlayer(contentsOf: url)
            else {
                idle("示例题无法播放。")
                return
            }
            player.volume = 0.16
            guard player.prepareToPlay() else {
                idle("播放设备未就绪，请检查后重试。")
                return
            }
            sound = player
            shortcut.release(.paste)
        } else if mode.paired && !bind(.paste) {
            idle("粘贴键被占用，未开始收听。请切换快捷键。")
            return
        }
        number += 1
        let id = number
        if mode.paired && !test { _ = bind(.cancel) }
        reader.reset()
        selectedText = ""
        before = pasteboard.changeCount
        lastSignal = 0
        testing = test
        present(.starting, test ? "将只收听自检示例，剪贴板不变。" : "")
        activity = ProcessInfo.processInfo.beginActivity(options: .userInitiated, reason: "听字系统音频转写")
        let s = Session(recognizer, decoding)
        session = s
        s.onStart = { [weak self, weak s] start in
            guard let self, let s, self.session === s else { return }
            self.began = start
            self.present(.live, test ? "自检将播放示例题，剪贴板不变。" : "")
            let timer = Timer(timeInterval: 0.2, repeats: true) { [weak self] _ in self?.tick() }
            self.elapsedTimer = timer
            RunLoop.main.add(timer, forMode: .common)
            if test {
                print("Self-check running")
                fflush(stdout)
                self.playCheck(s)
            }
        }
        s.onLevel = { [weak self, weak s] level, stamp in
            guard let self, let s, self.session === s, self.model.stage == .live else { return }
            self.lastSignal = stamp
            var bars = self.model.levels
            bars.removeFirst()
            bars.append(level)
            self.model.levels = bars
        }
        s.onDone = { [weak self] text, signal, cancelled in
            guard let self, !cancelled else { return }
            let finish = { [weak self] in
                self?.deliver(id, text, signal: signal, test: test)
                return ()
            }
            #if TESTING
                if self.holdResults {
                    self.deferred[id] = finish
                    return
                }
            #endif
            finish()
        }
        s.onError = { [weak self] message in
            guard let self else { return }
            if self.number == id {
                if test {
                    print("Self-check failed: " + message)
                    fflush(stdout)
                }
                self.fail(message)
            } else {
                self.pending.removeValue(forKey: id)
            }
        }
        #if TESTING
            if let injectedStart {
                injectedStart(s)
                return
            }
        #endif
        router.begin(
            s, target: test ? Playback(app: NSRunningApplication.current) : source,
            useReplay: mode.rewind && !test)
    }
    func playCheck(_ s: Session) {
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.55) { [weak self, weak s] in
            guard let self, let s, self.session === s else { return }
            if self.sound?.play() != true {
                self.dismiss()
                return
            }
            DispatchQueue.main.asyncAfter(deadline: .now() + 4.05) { [weak self, weak s] in
                if let self, let s, self.session === s { self.stop() }
            }
        }
    }
    func tick() {
        guard model.stage == .live, !testing else { return }
        let quiet = now - max(began, lastSignal) > 1.5
        if model.quiet != quiet { model.quiet = quiet }
        if quiet && model.levels.contains(where: { $0 != 0 }) {
            model.levels = Array(repeating: 0, count: 56)
        }
        model.elapsed = max(0, Int(now - began))
    }
    func resetCurrent() {
        if let activity { ProcessInfo.processInfo.endActivity(activity) }
        activity = nil
        elapsedTimer?.invalidate()
        elapsedTimer = nil
        shortcut.release(.cancel)
        sound?.stop()
        sound = nil
    }
    func stop(paste: Bool = false) {
        guard let s = session else { return }
        let job = Delivery(number, s, before, now)
        lastStop = number
        pending[number] = job
        session = nil
        router.end(s)
        resetCurrent()
        if paste { job.request(focus) }
        present(.ending)
        model.paste = job.paste
    }
}
