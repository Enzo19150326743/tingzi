import Foundation

// Each overlap is decoded twice by the same offline model. Match a spoken token
// close in absolute audio time before dropping either copy of the shared audio.
private struct Transcript {
    var committed = ""
    var previous: [Word] = []
    var overlapCenter: Double?

    mutating func append(_ phrase: Phrase, nextOverlap: Double?) {
        var incoming = phrase.words
        if let center = overlapCenter, !previous.isEmpty, !incoming.isEmpty {
            var best: (Double, Int, Int)?
            for (i, a) in previous.enumerated() where abs(a.time - center) < 1.1 {
                guard a.key.rangeOfCharacter(from: .alphanumerics) != nil else { continue }
                for (j, b) in incoming.enumerated() where b.time < center + 1.4 {
                    let delta = abs(a.time - b.time)
                    guard delta <= 0.32, b.key == a.key else { continue }
                    var score = delta * 2 + abs(center - (a.time + b.time) / 2)
                    for d in [-1, 1]
                    where previous.indices.contains(i + d) && incoming.indices.contains(j + d) {
                        if previous[i + d].key == incoming[j + d].key { score -= 0.16 }
                    }
                    if best == nil || score < best!.0 { best = (score, i, j) }
                }
            }
            if let (_, i, j) = best {
                previous = Array(previous.prefix(i + 1))
                incoming = Array(incoming.dropFirst(j + 1))
            } else {
                previous.removeAll { $0.time >= center }
                incoming.removeAll { $0.time < center }
            }
        }
        if !previous.isEmpty {
            committed += previous.map(\.surface).joined()
        }
        if phrase.words.isEmpty {
            committed += phrase.raw
        }
        previous = incoming
        overlapCenter = nextOverlap
    }
    var text: String { Phrase.clean(committed + previous.map(\.surface).joined()) }
}

// The session's serial worker owns all mutable state. Audio never goes to disk.
// Silence and window limits below apply to individual model calls, not to recording.
final class Utterance {
    struct Policy {
        var pauseMS = 150
        var minSeconds = 4
        var window = 10
    }
    private let engine: Recognizer
    let policy: Policy
    private var transcript = Transcript()
    private var pcm = [Float]()
    private var frame = [Float]()
    private var rate = 0
    private var base = 0.0
    private var hot = 0, voiceEnd = 0
    private var peak: Float = 0
    private var preview: Phrase?
    private var lastRequest = -1_000_000
    private var carried = 0
    private(set) var hadSignal = false
    private(set) var requests = 0
    #if BENCH
        var measure: ((Double, Double) -> Void)?
    #endif

    init(engine: Recognizer, policy: Policy = Policy()) {
        self.engine = engine
        self.policy = policy
        precondition((6...24).contains(policy.window))
    }

    func push(_ block: [Float], rate hz: Int) throws {
        guard (8000...384000).contains(hz), rate == 0 || rate == hz else { throw Failure("音频设备已切换，请重新开始") }
        rate = hz
        let step = rate / 100
        var i = 0
        while i < block.count {
            let end = min(block.count, i + step - frame.count)
            frame.append(contentsOf: block[i..<end])
            i = end
            if frame.count == step {
                try processFrame()
                frame.removeAll(keepingCapacity: true)
            }
        }
    }

    private func processFrame() throws {
        var power: Float = 0
        for raw in frame {
            let x = raw.isFinite ? min(1, max(-1, raw)) : 0
            power += x * x
            peak = max(peak, abs(x))
            pcm.append(x)
        }
        let rms = sqrt(power / Float(frame.count))
        let voiced = rms > max(0.00025, min(0.003, peak * 0.007))
        if voiced {
            hot += 1
            if hot >= 5 { hadSignal = true }
            voiceEnd = pcm.count
            preview = nil
        }
        let silence = pcm.count - voiceEnd
        if hot < 5 && silence >= rate / 2 {
            // Keep pre-roll but do not let silence or isolated clicks accumulate.
            advance(keeping: rate / 5)
            return
        }
        if hot >= 5 && silence >= rate * policy.pauseMS / 1000 {
            let canCommit = voiceEnd - carried >= policy.minSeconds * rate || silence >= rate * 7 / 10
            if preview == nil && (canCommit || pcm.count - lastRequest >= rate) {
                preview = try recognize()
                lastRequest = pcm.count
            }
            if canCommit, let phrase = preview {
                transcript.append(phrase, nextOverlap: nil)
                advance(keeping: min(silence / 2, rate / 10))
            }
        }
        if pcm.count >= policy.window * rate {
            // Speech/noise without a reliable word break. Bound the encoder input
            // and retain 2.4 s for matching, with the seam centered in that region.
            if hot >= 5 {
                let overlap = rate * 24 / 10
                let part = try recognize()
                let center = base + Double(pcm.count - overlap / 2) / Double(rate)
                transcript.append(part, nextOverlap: center)
                advance(keeping: overlap)
                carried = overlap
            } else {
                advance(keeping: rate / 5)
            }
        }
    }

    private func advance(keeping n: Int) {
        base += Double(pcm.count - n) / Double(rate)
        pcm = Array(pcm.suffix(n))
        hot = 0
        voiceEnd = 0
        peak = 0
        carried = 0
        lastRequest = -rate
        preview = nil
    }

    private func recognize() throws -> Phrase {
        #if BENCH
            let position = base + Double(pcm.count) / Double(rate)
            let began = ProcessInfo.processInfo.systemUptime
            defer { measure?(position, ProcessInfo.processInfo.systemUptime - began) }
        #endif
        requests += 1
        let end = min(pcm.count, voiceEnd + rate / 5)
        var audio = Array(pcm.prefix(end))
        if peak > 0 && peak < 0.12 {
            let gain = min(12, 0.32 / peak)
            for i in audio.indices { audio[i] *= gain }
        }
        return try engine.decode(audio, rate: rate, offset: base)
    }

    func finish() throws -> String {
        if !frame.isEmpty {
            try processFrame()
            frame.removeAll()
        }
        if hot >= 5 || (carried > 0 && hot > 0) {
            let phrase = try preview ?? recognize()
            transcript.append(phrase, nextOverlap: nil)
        }
        return transcript.text
    }
}
