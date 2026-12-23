import Foundation

/// This queue belongs to the audio router, not the decoder. Both wall age and
/// sample count matter: a silent device can stop delivering callbacks altogether.
struct Replay {
    struct Block {
        let samples: [Float]
        let end: Double
    }
    private var blocks = [Block]()
    private var count = 0
    private(set) var rate = 0
    mutating func clear() { self = Replay() }
    mutating func expire(_ now: Double) {
        while let b = blocks.first, now - b.end >= 5 {
            count -= b.samples.count
            blocks.removeFirst()
        }
    }
    mutating func add(_ pcm: [Float], rate hz: Int, at now: Double) {
        guard hz > 0, !pcm.isEmpty else { return }
        if hz != rate {
            clear()
            rate = hz
        }
        expire(now)
        let n = min(pcm.count, 5 * hz)
        blocks.append(Block(samples: n == pcm.count ? pcm : Array(pcm.suffix(n)), end: now))
        count += n
        while let b = blocks.first, count - b.samples.count >= 5 * hz {
            count -= b.samples.count
            blocks.removeFirst()
        }
    }
    mutating func take(_ now: Double) -> [Float] {
        defer { clear() }
        expire(now)
        var out = [Float]()
        out.reserveCapacity(min(count, rate * 5))
        for b in blocks {
            let valid = max(
                0, min(b.samples.count, Int(((5 - max(0, now - b.end)) * Double(rate)).rounded())))
            out.append(contentsOf: b.samples.suffix(valid))
        }
        return Array(out.suffix(rate * 5))
    }
}
