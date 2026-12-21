import CoreAudio
import Foundation

// The device, model and UI each run on a separate serial queue. The audio
// callback only copies PCM into work items. Never wait on the recognizer there.
final class Session {
    let control = DispatchQueue(label: "local.tingzi.tap", qos: .userInitiated)
    private let worker: DispatchQueue
    private let source = SystemOutput()
    private let utterance: Utterance
    private var closing = false  // control queue
    private var failure: Error?  // inference queue
    private var lastLevel: Double = 0  // I/O queue
    private var lastSignal: Double = 0
    private let lock = NSLock()
    private var cancelled = false
    private var isCancelled: Bool {
        lock.lock()
        defer { lock.unlock() }
        return cancelled
    }
    var onStart: ((Double) -> Void)?
    var onLevel: ((CGFloat, Double) -> Void)?
    var onDone: ((String, Bool, Bool) -> Void)?
    var onError: ((String) -> Void)?

    init(_ asr: Recognizer, _ queue: DispatchQueue) {
        utterance = Utterance(engine: asr)
        worker = queue
    }
    func start() {
        control.async { [self] in
            guard !isCancelled else { return }
            do {
                try source.start { [weak self] pcm, hz in self?.consume(pcm, hz) }
                let now = ProcessInfo.processInfo.systemUptime
                DispatchQueue.main.async { [self] in onStart?(now) }
            } catch {
                closing = true
                DispatchQueue.main.async { [self] in onError?(error.localizedDescription) }
            }
        }
    }
    private func consume(_ samples: [Float], _ hz: Int32) {
        let now = ProcessInfo.processInfo.systemUptime
        var peak: Float = 0
        for x in samples { peak = max(peak, abs(x)) }
        if peak > 0.0006 { lastSignal = now }
        if now - lastLevel > 0.048 {
            lastLevel = now
            let level = CGFloat(min(1, sqrt(peak) * 2))
            let signal = lastSignal
            DispatchQueue.main.async { [self] in onLevel?(level, signal) }
        }
        worker.async { [self] in
            guard failure == nil && !isCancelled else { return }
            do { try utterance.push(samples, rate: Int(hz)) } catch {
                failure = error
                stop()
            }
        }
    }
    func stop(cancel: Bool = false) {
        if cancel {
            lock.lock()
            cancelled = true
            lock.unlock()
        }
        control.async { [self] in
            guard !closing else { return }
            closing = true
            source.stop()
            worker.async { [self] in
                do {
                    if let failure { throw failure }
                    let text = isCancelled ? "" : try utterance.finish()
                    let signal = utterance.hadSignal
                    DispatchQueue.main.async { [self] in onDone?(text, signal, isCancelled) }
                } catch {
                    DispatchQueue.main.async { [self] in onError?(error.localizedDescription) }
                }
            }
        }
    }

    #if TESTING
        func inject(_ pcm: [Float], rate: Int32) { consume(pcm, rate) }
    #endif
}
