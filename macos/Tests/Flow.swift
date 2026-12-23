import AppKit

// Exercise the same controller, serial recognizer and pasteboard path. Replace
// hardware capture with paced PCM. No global keys, real clipboard or tap here.
@main final class Flow {
    static var app: App!
    static let board = NSPasteboard.withUniqueName()
    static let now = { ProcessInfo.processInfo.systemUptime }
    static let inputs = ["q0", "q2", "new1", "mix07", "q6", "protect", "silent", "cancel"]
    static let feed = DispatchQueue(label: "tingzi.test.feed", qos: .userInitiated)
    static var idx = 0
    static var stop = 0.0
    static var before = 0
    static func main() throws {
        _ = NSApplication.shared
        app = App()
        app.pasteboard = board
        app.protect = true
        app.mode = .doubleV
        app.ready = true
        app.recognizer = try Recognizer(folder: URL(fileURLWithPath: CommandLine.arguments[1]))
        try app.recognizer!.warmup()
        app.injectedStart = { s in s.onStart?(now()) }
        precondition(Clipboard.copy("test", to: board) == .copied)
        DispatchQueue.main.asyncAfter(deadline: .now() + 240) { fatalError("timeout") }
        next()
        RunLoop.main.run()
    }
    static func next() {
        if idx == inputs.count {
            board.releaseGlobally()
            print("PASS")
            exit(0)
        }
        let id = inputs[idx]
        var audio = [Float]()
        if id == "silent" {
            audio = Array(repeating: 0, count: 1600)
        } else {
            let file = ["protect", "cancel"].contains(id) ? "q0" : id
            let wave = SherpaOnnxReadWave(".build/macos/cases/" + file + ".wav")!
            precondition(wave.pointee.sample_rate == 16000)
            audio = Array(
                UnsafeBufferPointer(start: wave.pointee.samples, count: Int(wave.pointee.num_samples)))
            SherpaOnnxFreeWave(wave)
        }
        if id == "q2", let last = audio.lastIndex(where: { abs($0) > 0.002 }) {
            audio = Array(audio.prefix(last + 800))
        }
        if id == "cancel" { audio = Array(audio.prefix(16000)) }
        let samples = audio
        before = board.changeCount
        app.toggle()
        guard let session = app.session else { fatalError("not started") }
        print("start", id, Double(samples.count) / 16000)
        fflush(stdout)
        if id == "protect" { precondition(Clipboard.copy("new clipboard", to: board) == .copied) }
        feed.async {
            let t = now()
            for i in stride(from: 0, to: samples.count, by: 320) {
                let end = min(samples.count, i + 320)
                let delay = t + Double(end) / 16000 - now()
                if delay > 0 { Thread.sleep(forTimeInterval: delay) }
                session.inject(Array(samples[i..<end]), rate: 16000)
            }
            DispatchQueue.main.async {
                precondition(app.model.stage == .live && app.model.transcript.isEmpty)
                precondition(id == "protect" || board.changeCount == before)
                stop = now()
                if id == "cancel" { app.dismiss() } else { app.toggle() }
                verify()
            }
        }
    }
    static func verify() {
        if app.busy {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.003) { verify() }
            return
        }
        let id = inputs[idx]
        print(
            "done", id, app.model.status, app.model.latency, "chars", app.last.count, "poll ms",
            Int((now() - stop) * 1000))
        fflush(stdout)
        switch id {
        case "silent", "cancel":
            precondition(board.changeCount == before)
        case "protect":
            precondition(board.string(forType: .string) == "new clipboard" && app.model.stage == .manual)
            app.button()
            precondition(board.string(forType: .string) == app.last && app.model.stage == .copied)
        default:
            precondition(
                board.string(forType: .string) == app.last && app.model.stage == .copied && !app.last.isEmpty)
            if id == "mix07" {
                precondition(app.last.contains("团队") && app.last.contains("数据库") && app.last.contains("订单"))
            }
            if id == "q2" { precondition(app.last.contains("优化") && app.last.contains("效果")) }
        }
        idx += 1
        next()
    }
}
