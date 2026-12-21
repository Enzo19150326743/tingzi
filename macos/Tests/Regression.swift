import Foundation

@main struct Regression {
    static func main() throws {
        let model = try Recognizer(folder: URL(fileURLWithPath: CommandLine.arguments[1]))
        try model.warmup()
        let empty = Utterance(engine: model)
        let quiet = [Float](repeating: 0, count: 16000)
        for _ in 0..<90 { try empty.push(quiet, rate: 16000) }
        let nothing = try empty.finish()
        precondition(nothing.isEmpty && empty.requests == 0)
        for file in ["tests/samples/q2.wav", ".build/macos/at-44100.wav", ".build/macos/at-48000.wav"] {
            guard let wave = SherpaOnnxReadWave(file) else { throw Failure(file) }
            defer { SherpaOnnxFreeWave(wave) }
            let hz = Int(wave.pointee.sample_rate)
            let pcm = UnsafeBufferPointer(start: wave.pointee.samples, count: Int(wave.pointee.num_samples))
            let u = Utterance(engine: model)
            for i in stride(from: 0, to: pcm.count, by: 512) {
                try u.push(Array(pcm[i..<min(pcm.count, i + 512)]), rate: hz)
            }
            let text = try u.finish()
            precondition(text.contains("用户反馈") && text.contains("数据库") && text.contains("效果"))
            print(hz, "Hz PASS")
        }
        let resumed = Utterance(engine: model)
        guard let wave = SherpaOnnxReadWave("tests/samples/q0.wav") else { throw Failure("q0") }
        defer { SherpaOnnxFreeWave(wave) }
        let pcm = Array(
            UnsafeBufferPointer(start: wave.pointee.samples, count: Int(wave.pointee.num_samples)))
        for _ in 0..<2 {
            try resumed.push(pcm, rate: 16000)
            try resumed.push(quiet, rate: 16000)
        }
        let repeated = try resumed.finish()
        precondition(repeated.components(separatedBy: "自我介绍").count == 3)
        print("Silence, resume and intentional repetition PASS")
    }
}
