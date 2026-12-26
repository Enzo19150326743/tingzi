import AppKit
import Carbon

extension App {
    func deliver(_ id: Int, _ text: String, signal: Bool, test: Bool) {
        guard let job = pending[id] else { return }
        if test {
            pending.removeValue(forKey: id)
            testing = false
            let matched = ["简单", "自我", "介绍"].filter { text.contains($0) }.count
            print("Self-check: signal=\(signal) matches=\(matched)")
            fflush(stdout)
            configure(matched >= 2 ? "自检通过，示例题识别正常。\n剪贴板未改动。" : "未确认示例题，请检查录音权限后重试。")
            return
        }
        recent.add(id, text)
        guard lastStop == id else {
            pending.removeValue(forKey: id)
            return
        }
        if text.isEmpty {
            pending.removeValue(forKey: id)
            if id == number {
                guardPaste(id)
                present(.empty, signal ? "有声音，但没听清人声。剪贴板未更改。" : "")
                later(6)
            }
            return
        }
        let state = Clipboard.copy(text, ifUnchanged: protect ? job.before : nil, to: pasteboard)
        let seq = pasteboard.changeCount
        let ms = max(1, Int(((now - job.stopped) * 1000).rounded()))
        if number != id {
            if state == .copied && before == job.before { before = seq }
            pending.removeValue(forKey: id)
            return
        }
        guard state == .copied else {
            pending.removeValue(forKey: id)
            guardPaste(id)
            present(.manual, text)
            if state == .unavailable { model.feedback = "复制失败 · 请重试" }
            return
        }
        // Do not unbind while the first V is physically held. A second press
        // arriving during the write can still attach one request to this job.
        settle(job, seq: seq, text: text, ms: ms)
    }
    func guardPaste(_ id: Int) {
        guard mode.rewind else {
            shortcut.release(.paste)
            return
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 2) { [weak self] in
            guard let self, self.number == id else { return }
            self.shortcut.release(.paste)
        }
    }
    private func settle(_ job: Delivery, seq: Int, text: String, ms: Int) {
        guard pending[job.id] === job else { return }
        guard job.id == number, job.id == lastStop else {
            pending.removeValue(forKey: job.id)
            return
        }
        if shortcut.vHeld && now - job.stopped < 2 {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.012) { [weak self] in
                self?.settle(job, seq: seq, text: text, ms: ms)
            }
            return
        }
        pending.removeValue(forKey: job.id)
        let held = shortcut.vHeld
        shortcut.release(.paste)
        present(.copied, text)
        model.latency = "\(ms) ms"
        if job.session.interrupted { model.feedback = "已复制 · 音频有中断" }
        if job.paste == .requested {
            let sent = !held && safePaste(job.target, seq)
            model.feedback = sent ? "已发出粘贴" : "已复制 · 请手动粘贴"
        }
        later()
    }
    func safePaste(_ target: Focus?, _ seq: Int) -> Bool {
        guard let target, seq == pasteboard.changeCount, target.matches(focus()) else { return false }
        #if !TESTING
            let flags = CGEventSource.flagsState(.combinedSessionState)
            if !flags.intersection([.maskAlternate, .maskShift, .maskSecondaryFn]).isEmpty
                || flags.contains(.maskControl)
                || CGEventSource.keyState(.combinedSessionState, key: CGKeyCode(kVK_ANSI_V))
                || NSEvent.pressedMouseButtons != 0
            {
                return false
            }
        #endif
        guard seq == pasteboard.changeCount else { return false }
        return send(target)
    }
    func copyManual(_ text: String) {
        guard !busy, !text.isEmpty else { return }
        shortcut.release(.paste)
        if Clipboard.copy(text, to: pasteboard) == .copied {
            if paused || text != last {
                idle("已复制所选记录。")
            } else {
                present(.copied, text)
                later()
            }
        } else {
            present(.manual, text)
            model.feedback = "复制失败 · 请重试"
        }
    }
    @objc func repeatCopy() { copyManual(last) }
    func read(_ text: String) {
        guard !busy, !text.isEmpty else { return }
        dismissWork?.cancel()
        if !mode.paired { panel.orderOut(nil) }
        selectedText = text
        reader.show(text)
    }
    @objc func showLast() { read(last) }
    @objc func clearLast() {
        guard !busy else { return }
        // Clearing must also discard any superseded result still in flight.
        for job in pending.values { job.session.cancel() }
        pending.removeAll()
        recent = Recent()
        selectedText = ""
        reader.reset()
        idle("已清除应用内记录，剪贴板未更改。")
    }
}
