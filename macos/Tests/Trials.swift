import Foundation

enum Trials {
    static func run(_ model: Recognizer, pcm: [Float], rate: Int, method: String) throws -> (
        text: String, segments: Int, total: Double, lag: Double
    ) {
        let settings = method.split(separator: "-").compactMap { Int($0) }
        let policy =
            settings.count == 3
            ? Utterance.Policy(pauseMS: settings[0], minSeconds: settings[1], window: settings[2]) : .init()
        let u = Utterance(engine: model, policy: policy)
        var done = 0.0
        var total = 0.0
        u.measure = { at, cost in
            done = max(done, at) + cost
            total += cost
        }
        try u.push(pcm, rate: rate)
        let text = try u.finish()
        return (text, u.requests, total, max(0, done - Double(pcm.count) / Double(rate)))
    }
}
