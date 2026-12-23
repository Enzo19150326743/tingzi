import AudioToolbox
import CoreAudio
import Foundation

// A tap on the system output mix only. No audio input device or screen is opened.
final class SystemOutput {
    private var tap: AudioObjectID = 0
    private var device: AudioObjectID = 0
    private var proc: AudioDeviceIOProcID?
    private let io = DispatchQueue(label: "local.tingzi.audio", qos: .userInteractive)
    private var running = false

    private func check(_ status: OSStatus, _ action: String) throws {
        if status != noErr {
            throw Failure("\(action)失败 (\(status))。请在「…」检查系统录音权限。")
        }
    }
    private func property<T>(
        _ id: AudioObjectID, _ key: AudioObjectPropertySelector, _ value: inout T,
        scope: AudioObjectPropertyScope = kAudioObjectPropertyScopeGlobal
    ) throws {
        var addr = AudioObjectPropertyAddress(
            mSelector: key, mScope: scope, mElement: kAudioObjectPropertyElementMain)
        var size = UInt32(MemoryLayout<T>.size)
        let code = withUnsafeMutablePointer(to: &value) { p in
            AudioObjectGetPropertyData(id, &addr, 0, nil, &size, p)
        }
        try check(code, "读取播放设备")
    }
    func start(source: Playback, _ onPCM: @escaping ([Float], Int32, Bool) -> Void) throws {
        do {
            let desc = try source.description()
            desc.name = "听字 · 系统声音"
            desc.isPrivate = true
            desc.muteBehavior = .unmuted
            desc.uuid = UUID()
            try check(AudioHardwareCreateProcessTap(desc, &tap), "连接系统声音")
            var format = AudioStreamBasicDescription()
            try property(tap, kAudioTapPropertyFormat, &format)
            guard format.mFormatID == kAudioFormatLinearPCM,
                format.mFormatFlags & kAudioFormatFlagIsFloat != 0, format.mBitsPerChannel == 32
            else {
                throw Failure("播放设备格式不支持，请切换输出设备后重试")
            }
            let aggregate: [String: Any] = [
                kAudioAggregateDeviceNameKey: "听字 · 系统音频",
                kAudioAggregateDeviceUIDKey: UUID().uuidString,
                kAudioAggregateDeviceIsPrivateKey: true,
                kAudioAggregateDeviceIsStackedKey: false,
                kAudioAggregateDeviceTapAutoStartKey: true,
                kAudioAggregateDeviceTapListKey: [
                    [kAudioSubTapUIDKey: desc.uuid.uuidString, kAudioSubTapDriftCompensationKey: true]
                        as [String: Any]
                ],
            ]
            try check(AudioHardwareCreateAggregateDevice(aggregate as CFDictionary, &device), "创建系统音频通道")
            var rate: Double = 0
            try? property(device, kAudioDevicePropertyNominalSampleRate, &rate)
            if rate == 0 { rate = format.mSampleRate }
            guard rate >= 8000 && rate <= 384000 else { throw Failure("无法获取采样率，请检查系统输出设备") }
            let hz = Int32(rate.rounded())
            var nextSample: Double?
            let status = AudioDeviceCreateIOProcIDWithBlock(&proc, device, io) { _, input, stamp, _, _ in
                let buffers = UnsafeMutableAudioBufferListPointer(UnsafeMutablePointer(mutating: input))
                let mix = Self.mono(buffers)
                if !mix.isEmpty {
                    let t = stamp.pointee
                    var gap = false
                    if t.mFlags.contains(.sampleTimeValid) {
                        gap = nextSample.map { abs($0 - t.mSampleTime) > 1 } ?? false
                        nextSample = t.mSampleTime + Double(mix.count)
                    } else {
                        nextSample = nil
                    }
                    onPCM(mix, hz, gap)
                }
            }
            try check(status, "连接播放设备")
            guard let proc else { throw Failure("无法创建系统音频通道") }
            try check(AudioDeviceStart(device, proc), "录制系统音频")
            running = true
        } catch {
            stop()
            throw error
        }
    }
    static func mono(_ buffers: UnsafeMutableAudioBufferListPointer) -> [Float] {
        var n = Int.max
        var channels = 0
        for b in buffers where b.mData != nil && b.mNumberChannels > 0 {
            n = min(n, Int(b.mDataByteSize) / 4 / Int(b.mNumberChannels))
            channels += Int(b.mNumberChannels)
        }
        guard channels > 0, n > 0 else { return [] }
        var mono = [Float](repeating: 0, count: n)
        let scale = 1 / Float(channels)
        for b in buffers {
            guard let base = b.mData?.assumingMemoryBound(to: Float.self) else { continue }
            let c = Int(b.mNumberChannels)
            if c == 2 {
                for i in 0..<n { mono[i] += (base[2 * i] + base[2 * i + 1]) * scale }
            } else if c > 0 {
                for i in 0..<n {
                    var v: Float = 0
                    for j in 0..<c { v += base[i * c + j] }
                    mono[i] += v * scale
                }
            }
        }
        return mono
    }
    func stop() {
        if let proc {
            if running { AudioDeviceStop(device, proc) }
            AudioDeviceDestroyIOProcID(device, proc)
            self.proc = nil
            io.sync {}
        }
        running = false
        if device != 0 {
            AudioHardwareDestroyAggregateDevice(device)
            device = 0
        }
        if tap != 0 {
            AudioHardwareDestroyProcessTap(tap)
            tap = 0
        }
    }
    deinit { stop() }
}
