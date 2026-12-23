import CoreAudio
import Foundation

// The device, model and UI each run on a separate serial queue. The audio
// callback only copies PCM into work items. Never wait on the recognizer there.
final class Session {
    private let worker: DispatchQueue
    private let utterance: Utterance
    var interrupted = false  // audio lane, read after finish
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
    func consume(_ samples: [Float], _ hz: Int32) {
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
                DispatchQueue.main.async { [self] in onError?(error.localizedDescription) }
            }
        }
    }
    func cancel() {
        lock.lock()
        cancelled = true
        lock.unlock()
    }
    func finish() {
        worker.async { [self] in
            guard failure == nil else { return }
            do {
                let text = isCancelled ? "" : try utterance.finish()
                let signal = utterance.hadSignal
                DispatchQueue.main.async { [self] in onDone?(text, signal, isCancelled) }
            } catch { DispatchQueue.main.async { [self] in onError?(error.localizedDescription) } }
        }
    }
    #if TESTING
        func inject(_ pcm: [Float], rate: Int32) { consume(pcm, rate) }
    #endif
}
