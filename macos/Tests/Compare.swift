import Foundation

@main struct Compare {
    static func main() throws {
        let args = CommandLine.arguments
        let r = try Recognizer(folder: URL(fileURLWithPath: args[1]))
        try r.warmup()
        for file in args.dropFirst(3) {
            guard let w = SherpaOnnxReadWave(file) else { throw Failure(file) }
            defer { SherpaOnnxFreeWave(w) }
            let rate = Int(w.pointee.sample_rate)
            let a = Array(UnsafeBufferPointer(start: w.pointee.samples, count: Int(w.pointee.num_samples)))
            for method in args[2].split(separator: ",") {
                var result = ""
                var consumed = 0
                var lag = 0.0
                var segments = 0
                var total = 0.0
                if let seconds = Int(method) {
                    if seconds == 0 && a.count > rate * 30 { continue }
                    let step = seconds == 0 ? a.count : rate * seconds
                    for i in stride(from: 0, to: a.count, by: step) {
                        let part = Array(a[i..<min(i + step, a.count)])
                        let t = ProcessInfo.processInfo.systemUptime
                        result += try r.decode(part, rate: rate).raw
                        let cost = ProcessInfo.processInfo.systemUptime - t
                        total += cost
                        lag = max(0, lag - Double(part.count) / Double(rate)) + cost
                        consumed += part.count
                        segments += 1
                    }
                }
                #if ADAPTIVE
                    if Int(method) == nil {
                        let plan = try Trials.run(r, pcm: a, rate: rate, method: String(method))
                        result = plan.text
                        segments = plan.segments
                        total = plan.total
                        lag = plan.lag
                        consumed = a.count
                    }
                #endif
                precondition(consumed == a.count)
                let row: [String: Any] = [
                    "id": URL(fileURLWithPath: file).deletingPathExtension().lastPathComponent,
                    "mode": String(method), "seconds": Double(a.count) / Double(rate), "segments": segments,
                    "totalMS": 1000 * total,
                    "tailMS": 1000 * lag, "text": Phrase.clean(result),
                ]
                print(
                    String(
                        decoding: try JSONSerialization.data(withJSONObject: row, options: .sortedKeys),
                        as: UTF8.self))
                fflush(stdout)
            }
        }
    }
}
