import AppKit
import ApplicationServices

// Isolated from system audio, the general clipboard and actual foreground apps.
// We run the real controller + ASR and deliver results in an adversarial order.
@main enum Dual {
    static var app: App!
    static let board = NSPasteboard.withUniqueName()
    static var sent = 0
    static var actual = Focus(
        pid: 41, window: AXUIElementCreateApplication(41), element: AXUIElementCreateApplication(42))
    static func pump(_ seconds: Double) {
        let until = Date().addingTimeInterval(seconds)
        while Date() < until { _ = RunLoop.main.run(mode: .default, before: until) }
    }
    static func wait(_ condition: () -> Bool) {
        let deadline = Date().addingTimeInterval(30)
        while !condition() {
            precondition(Date() < deadline)
            pump(0.015)
        }
    }
    static func wave(_ n: Int) -> [Float] {
        let w = SherpaOnnxReadWave("tests/samples/q\(n).wav")!
        defer { SherpaOnnxFreeWave(w) }
        return Array(UnsafeBufferPointer(start: w.pointee.samples, count: Int(w.pointee.num_samples)))
    }
    static func start(_ samples: [Float]) -> Int {
        app.handle(.begin)
        let id = app.number
        app.handle(.begin)
        precondition(app.number == id && app.model.stage == .live)
        for i in stride(from: 0, to: samples.count, by: 512) {
            app.session!.inject(Array(samples[i..<min(i + 512, samples.count)]), rate: 16000)
        }
        app.handle(.paste)
        precondition(app.pending[id] != nil)
        return id
    }
    static func release(_ id: Int) {
        wait { app.deferred[id] != nil }
        app.deferred.removeValue(forKey: id)!()
        pump(0.04)
    }
    static func main() throws {
        _ = NSApplication.shared
        var cache = Replay()
        for i in 1...625 {
            cache.add([Float](repeating: Float(i), count: 160), rate: 16000, at: Double(i) / 100)
        }
        let prefix = cache.take(6.25)
        precondition(
            prefix.count == 80000 && prefix.first == 126 && prefix.last == 625 && cache.take(6.25).isEmpty)
        cache.add([Float](repeating: 0.5, count: 8000), rate: 16000, at: 1)
        precondition(cache.take(5.75).count == 4000)
        cache.add([1], rate: 48000, at: 1)
        precondition(cache.take(7).isEmpty)
        cache.add([1], rate: 48000, at: 7)
        cache.clear()
        precondition(cache.take(7).isEmpty)
        print("PASS exact replay, partial packet, expiry, consume once, clear")
        app = App()
        app.pasteboard = board
        app.recognizer = try Recognizer(folder: URL(fileURLWithPath: CommandLine.arguments[1]))
        try app.recognizer!.warmup()
        app.mode = .doubleV
        app.ready = true
        app.holdResults = true
        app.injectedStart = { s in s.onStart?(app.now) }
        app.focus = { actual }
        app.send = { _ in
            sent += 1
            return true
        }
        let original = actual
        precondition(!app.safePaste(nil, board.changeCount))
        let a = wave(0)
        let b = wave(3)
        let first = start(a)
        app.handle(.paste)
        app.handle(.paste)
        release(first)
        precondition(sent == 1 && app.last.contains("自我介绍"))
        let second = start(b)
        app.handle(.paste)
        actual = Focus(pid: 41, window: original.window, element: AXUIElementCreateApplication(43))
        release(second)
        precondition(sent == 1 && app.model.feedback.contains("手动"))
        actual = original
        _ = Clipboard.copy("another", to: board)
        precondition(!app.safePaste(original, board.changeCount - 1))
        print("PASS one queued paste, no duplicates, focus and clipboard guards")
        let old = start(a)
        app.handle(.paste)
        let fresh = start(b)
        release(fresh)
        let saved = board.string(forType: .string)
        release(old)
        precondition(
            saved == board.string(forType: .string) && saved == app.last && app.last.contains("同事")
                && sent == 1)
        precondition(app.recent.records.map { $0.id } == [fresh, old, second])

        app.copyManual(app.recent.records[1].text)
        precondition(board.string(forType: .string)!.contains("自我介绍"))
        let previous = board.changeCount
        app.clearLast()
        precondition(app.recent.records.isEmpty && previous == board.changeCount)
        print("PASS follow-up before completion, reverse delivery, three records, manual copy, clear")
        app.handle(.begin)
        app.handle(.cancel)
        precondition(!app.busy && board.changeCount == previous)
        let paused = start(a)
        app.handle(.paste)
        wait { app.deferred[paused] != nil }
        app.handle(.pause)
        release(paused)
        precondition(app.paused && board.changeCount == previous && sent == 1 && !app.busy)
        app.handle(.pause)
        precondition(!app.paused && app.ready)
        let silent = start([Float](repeating: 0, count: 32000))
        app.handle(.paste)
        release(silent)
        precondition(app.model.stage == .empty && sent == 1 && board.changeCount == previous)
        print("PASS Esc cancel, pause cancels pending result, resume, empty guard")
        app.mode = .oneV
        let once = start(a)
        release(once)
        precondition(sent == 2)
        app.handle(.begin)
        app.session!.inject(a, rate: 16000)
        app.stop()
        release(app.number)
        precondition(sent == 2)
        print("PASS single paste, button copies only")
        app.mode = .doubleV
        let oldCancelled = start(a)
        app.handle(.paste)
        app.handle(.begin)
        app.handle(.cancel)
        let afterCancel = board.changeCount
        release(oldCancelled)
        precondition(board.changeCount == afterCancel, "A late result rewrote the clipboard after cancellation")
        precondition(app.recent.records.first?.id == oldCancelled && sent == 2)
        print("PASS cancellation protects against outstanding writes, keeps history")

        let draining = start(a)
        let visible = start(b)
        release(visible)
        precondition(!app.busy, "Background delivery should not block the visible result")
        app.button()
        precondition(board.string(forType: .string) == app.last)
        app.clearLast()
        let afterClear = board.changeCount
        release(draining)
        precondition(app.recent.records.isEmpty && board.changeCount == afterClear)
        print("PASS usable current result and durable clear while an older job drains")
        for mode: Mode in [.doubleV, .oneV] {
            app.mode = mode
            let copyOnly = start(a)
            if mode == .doubleV { app.handle(.paste) }
            precondition(app.model.canWithdraw && app.card.actionButton.isEnabled)
            app.button()
            app.handle(.paste)
            precondition(app.pending[copyOnly]?.paste == .copyOnly && app.pending[copyOnly]?.target == nil)
            precondition(!app.model.canWithdraw && !app.card.actionButton.isEnabled)
            release(copyOnly)
            precondition(sent == 2 && app.model.stage == .copied && board.string(forType: .string) == app.last)
        }
        print("PASS withdraw paste, repeated V cannot re-arm, both modes still copy")
        app.mode = .doubleV
        app.protect = true
        let protected = start(a)
        app.handle(.paste)
        app.button()
        _ = Clipboard.copy("other work", to: board)
        release(protected)
        precondition(sent == 2 && app.model.stage == .manual && board.string(forType: .string) == "other work")
        app.button()
        precondition(app.last == board.string(forType: .string))
        print("PASS withdrawal respects clipboard protection and explicit manual retry")
        board.releaseGlobally()
        print("Dual PASS")
    }
}
