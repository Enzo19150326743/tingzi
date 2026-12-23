import AppKit
import CoreAudio

struct Playback {
    let app: NSRunningApplication?
    static let system = Playback(app: nil)
    var label: String { app?.localizedName ?? "电脑声音" }
    var valid: Bool { app?.isTerminated != true }

    private func pid(_ id: AudioObjectID) -> pid_t {
        var addr = AudioObjectPropertyAddress(
            mSelector: kAudioProcessPropertyPID, mScope: kAudioObjectPropertyScopeGlobal, mElement: 0)
        var value: pid_t = 0
        var size = UInt32(MemoryLayout<pid_t>.size)
        return AudioObjectGetPropertyData(id, &addr, 0, nil, &size, &value) == noErr ? value : 0
    }
    private func belongs(_ process: pid_t, to target: NSRunningApplication) -> Bool {
        if process == target.processIdentifier { return true }
        guard process > 1 else { return false }
        if let path = NSRunningApplication(processIdentifier: process)?.executableURL?.path,
            let root = target.bundleURL?.path, path.hasPrefix(root + "/Contents/")
        {
            return true
        }
        var current = process
        for _ in 0..<12 {
            var path = [CTL_KERN, KERN_PROC, KERN_PROC_PID, current]
            var info = kinfo_proc()
            var size = MemoryLayout<kinfo_proc>.stride
            guard sysctl(&path, 4, &info, &size, nil, 0) == 0, size > 0 else { return false }
            current = info.kp_eproc.e_ppid
            if current == target.processIdentifier { return true }
            if current <= 1 { return false }
        }
        return false
    }
    func description() throws -> CATapDescription {
        guard let app else { return CATapDescription(stereoGlobalTapButExcludeProcesses: []) }
        guard valid else { throw Failure("所选应用已关闭，请重新选择播放来源。") }
        var addr = AudioObjectPropertyAddress(
            mSelector: kAudioHardwarePropertyProcessObjectList, mScope: kAudioObjectPropertyScopeGlobal,
            mElement: 0)
        let system = AudioObjectID(kAudioObjectSystemObject)
        var size: UInt32 = 0
        guard AudioObjectGetPropertyDataSize(system, &addr, 0, nil, &size) == noErr else {
            throw Failure("无法读取播放来源。")
        }
        var ids = [AudioObjectID](repeating: 0, count: Int(size) / 4)
        guard !ids.isEmpty, AudioObjectGetPropertyData(system, &addr, 0, nil, &size, &ids) == noErr else {
            throw Failure("请先让所选应用播放声音。")
        }
        let matches = ids.filter { belongs(pid($0), to: app) }
        guard !matches.isEmpty else { throw Failure("请先在「" + label + "」播放声音，再点重试。") }
        return CATapDescription(stereoMixdownOfProcesses: matches)
    }
}
