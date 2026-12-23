import Foundation

/// One serial boundary assigns each incoming block to exactly one question or
/// to idle replay. Stopping never waits for inference to start capturing again.
final class AudioRouter {
    private let lane = DispatchQueue(label: "local.tingzi.route", qos: .userInitiated)
    private var source: SystemOutput?
    private var active: Session?
    private var replay = Replay()
    private var keep = false
    private var clock: DispatchSourceTimer?
    private var serial = 0
    private func disconnect() {
        serial += 1
        clock?.cancel()
        clock = nil
        replay.clear()
        source?.stop()
        source = nil
        keep = false
    }
    private func open(_ target: Playback) throws {
        let input = SystemOutput()
        let version = serial
        try input.start(source: target) { [weak self] samples, hz, gap in
            let timestamp = ProcessInfo.processInfo.systemUptime
            self?.lane.async { [weak self] in
                guard let self, version == self.serial else { return }
                if let s = self.active {
                    if gap { s.interrupted = true }
                    s.consume(samples, hz)
                } else if self.keep {
                    self.replay.add(samples, rate: Int(hz), at: timestamp)
                }
            }
        }
        source = input
    }
    func standby(_ target: Playback, completion: @escaping (String?) -> Void) {
        lane.async { [self] in
            disconnect()
            do {
                try open(target)
                keep = true
                let timer = DispatchSource.makeTimerSource(queue: lane)
                timer.schedule(deadline: .now() + 0.25, repeating: 0.25)
                timer.setEventHandler { [weak self] in
                    self?.replay.expire(ProcessInfo.processInfo.systemUptime)
                }
                timer.resume()
                clock = timer
                DispatchQueue.main.async { completion(nil) }
            } catch {
                disconnect()
                DispatchQueue.main.async { completion(error.localizedDescription) }
            }
        }
    }
    func begin(_ question: Session, target: Playback, useReplay: Bool) {
        lane.async { [self] in
            do {
                guard target.valid else { throw Failure("所选应用已关闭，请重新选择来源。") }
                if useReplay {
                    guard keep, source != nil else { throw Failure("回溯未就绪，请点重试。") }
                    let rate = Int32(replay.rate)
                    let prefix = replay.take(ProcessInfo.processInfo.systemUptime)
                    if !prefix.isEmpty { question.consume(prefix, rate) }
                } else {
                    disconnect()
                    try open(target)
                }
                active = question
                let t = ProcessInfo.processInfo.systemUptime
                DispatchQueue.main.async { question.onStart?(t) }
            } catch {
                disconnect()
                DispatchQueue.main.async { question.onError?(error.localizedDescription) }
            }
        }
    }
    func end(_ question: Session, cancel: Bool = false) {
        if cancel { question.cancel() }
        lane.async { [self] in
            if active === question {
                active = nil
                replay.clear()
                if !keep { disconnect() }
            }
            question.finish()
        }
    }
    func close() {
        lane.async { [self] in
            active?.cancel()
            active = nil
            disconnect()
        }
    }
}
