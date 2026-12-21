import Foundation

struct Failure: LocalizedError {
    let message: String
    var errorDescription: String? { message }
    init(_ message: String) { self.message = message }
}

struct Word {
    let surface: String
    let time: Double
    var key: String { surface.trimmingCharacters(in: .whitespacesAndNewlines).lowercased() }
}

struct Phrase {
    let raw: String
    let words: [Word]

    static func clean(_ raw: String) -> String {
        let text = raw.trimmingCharacters(in: .whitespacesAndNewlines)
            .replacingOccurrences(
                of: #"(?<=[\u3000-\u9fff，。！？；：、])\s+(?=[\u3000-\u9fff，。！？；：、])"#, with: "",
                options: .regularExpression
            )
            .replacingOccurrences(
                of: #"(?<![a-zA-Z])([A-Z])\s+(?=[A-Z](?![a-zA-Z]))"#, with: "$1", options: .regularExpression
            )
            .replacingOccurrences(of: #"\s+([，。！？：；、,.!?:;])"#, with: "$1", options: .regularExpression)
        return text.rangeOfCharacter(from: .alphanumerics) == nil ? "" : text
    }
}

// One CPU session, warmed once and only used by the serial inference worker.
final class Recognizer {
    private let engine: OpaquePointer

    init(folder: URL, threads: Int32 = 2) throws {
        let names = [
            "encoder-epoch-99-avg-1.int8.onnx", "decoder-epoch-99-avg-1.onnx",
            "joiner-epoch-99-avg-1.int8.onnx", "tokens.txt",
        ]
        let paths = names.map { folder.appendingPathComponent($0).path }
        guard paths.allSatisfy({ FileManager.default.isReadableFile(atPath: $0) }) else {
            throw Failure("缺少模型，请使用完整的听字应用")
        }
        var c = SherpaOnnxOfflineRecognizerConfig()
        let strs = (paths + ["cpu", "greedy_search", "transducer"]).map { strdup($0)! }
        defer { strs.forEach { free($0) } }
        c.feat_config.sample_rate = 16000
        c.feat_config.feature_dim = 80
        c.model_config.transducer.encoder = UnsafePointer(strs[0])
        c.model_config.transducer.decoder = UnsafePointer(strs[1])
        c.model_config.transducer.joiner = UnsafePointer(strs[2])
        c.model_config.tokens = UnsafePointer(strs[3])
        c.model_config.provider = UnsafePointer(strs[4])
        c.model_config.num_threads = threads
        c.decoding_method = UnsafePointer(strs[5])
        c.model_config.model_type = UnsafePointer(strs[6])
        c.max_active_paths = 4
        guard let r = SherpaOnnxCreateOfflineRecognizer(&c) else { throw Failure("无法加载本地模型") }
        engine = r
    }
    deinit { SherpaOnnxDestroyOfflineRecognizer(engine) }

    func warmup() throws { _ = try decode([Float](repeating: 0, count: 16000), rate: 16000) }

    func decode(_ pcm: [Float], rate: Int, offset: Double = 0) throws -> Phrase {
        guard rate >= 8000, rate <= 384000, !pcm.isEmpty, pcm.count <= rate * 30,
            let s = SherpaOnnxCreateOfflineStream(engine)
        else {
            throw Failure("无法准备语音片段")
        }
        defer { SherpaOnnxDestroyOfflineStream(s) }
        let audio = pcm.count < rate / 4 ? (pcm + [Float](repeating: 0, count: rate / 4 - pcm.count)) : pcm
        SherpaOnnxAcceptWaveformOffline(s, Int32(rate), audio, Int32(audio.count))
        SherpaOnnxDecodeOfflineStream(engine, s)
        guard let result = SherpaOnnxGetOfflineStreamResult(s) else { throw Failure("识别失败，请重试") }
        defer { SherpaOnnxDestroyOfflineRecognizerResult(result) }
        let p = result.pointee
        guard let raw = p.text else { throw Failure("无法读取识别结果") }
        var words = [Word]()
        if let times = p.timestamps, let tokens = p.tokens_arr {
            for i in 0..<Int(p.count) {
                if let token = tokens[i] {
                    words.append(Word(surface: String(cString: token), time: offset + Double(times[i])))
                }
            }
        }
        return Phrase(raw: String(cString: raw), words: words)
    }
}
