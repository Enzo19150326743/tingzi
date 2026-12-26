import AppKit
import ApplicationServices

extension App {
    @objc func permissions() {
        NSWorkspace.shared.open(
            URL(
                string:
                    "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_AudioCapture"
            )!)
    }
    @objc func accessibility() {
        if !AXIsProcessTrusted() {
            _ = AXIsProcessTrustedWithOptions(["AXTrustedCheckOptionPrompt": true] as CFDictionary)
        }
        NSWorkspace.shared.open(
            URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!)
    }
    @objc func changeMode(_ sender: NSMenuItem) {
        guard !busy, let choice = Mode(rawValue: sender.tag) else { return }
        mode = choice
        paused = false
        defaults.set(choice.rawValue, forKey: "mode12")
        defaults.set(false, forKey: "paused12")
        configure()
    }
    @objc func changeKey(_ sender: NSMenuItem) {
        guard !busy else { return }
        preferred = sender.tag
        defaults.set(preferred, forKey: "hotkey")
        mode = .toggle
        paused = false
        defaults.set(0, forKey: "mode12")
        configure()
    }
    @objc func selectSource(_ sender: NSMenuItem) {
        guard !busy else { return }
        let target = Playback(app: sender.representedObject as? NSRunningApplication)
        guard target.valid else {
            idle("该应用已关闭。")
            return
        }
        source = target
        configure()
    }
    @objc func protection() {
        guard !busy else { return }
        protect.toggle()
        defaults.set(protect, forKey: "protect12")
    }
    @objc func hide() {
        hideIdle.toggle()
        defaults.set(hideIdle, forKey: "hideIdle12")
        if !busy { idle() }
    }
    @objc func readItem(_ sender: NSMenuItem) {
        if let text = sender.representedObject as? String { read(text) }
    }
    @objc func testAudio() { begin(test: true) }
    @objc func quit() { NSApp.terminate(nil) }
    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        @discardableResult func item(
            _ title: String, _ action: Selector? = nil, _ active: Bool = true, in parent: NSMenu? = nil,
            checked: Bool = false, tag: Int = 0
        ) -> NSMenuItem {
            let it = NSMenuItem(title: title, action: action, keyEquivalent: "")
            it.target = self
            it.isEnabled = active
            it.tag = tag
            it.state = checked ? .on : .off
            (parent ?? menu).addItem(it)
            return it
        }
        func sub(_ title: String, _ active: Bool = true) -> NSMenu {
            let child = NSMenu()
            child.autoenablesItems = false
            item(title, nil, active).submenu = child
            return child
        }
        let idle = !busy && recognizer != nil
        let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String
        item((version.map { "听字 " + $0 } ?? "听字") + "  ·  " + source.label, nil, false)
        item("显示小窗", #selector(showWindow))
        if mode.paired {
            item(
                (paused ? "恢复听字" : "暂停并恢复普通复制粘贴") + (shortcut.bound(.pause) ? "    F8" : ""),
                #selector(pauseMode))
        }
        if !paused {
            item(
                session != nil ? "停止并复制" : "开始收听", #selector(toggle),
                session != nil || (ready && (idle || (mode.rewind && !testing))))
        }
        if busy { item("取消本次，不复制", #selector(dismiss)) }
        menu.addItem(.separator())
        item("查看完整转写", #selector(showLast), idle && !last.isEmpty)
        item("复制上一条", #selector(repeatCopy), idle && !last.isEmpty)
        let history = sub("最近三条", idle && !last.isEmpty)
        for (i, row) in recent.records.enumerated() {
            let preview = String(row.text.prefix(26)) + (row.text.count > 26 ? "…" : "")
            item("\(i+1)  " + preview, #selector(readItem(_:)), in: history).representedObject = row.text
        }
        item("清除转写记录", #selector(clearLast), idle && !last.isEmpty)
        menu.addItem(.separator())
        let modes = sub("启停方式  ·  " + mode.title, idle)
        for option in Mode.allCases {
            item(
                option.title, #selector(changeMode(_:)), in: modes, checked: option == mode,
                tag: option.rawValue)
        }
        modes.addItem(.separator())
        item("双次模式待机回溯 5 秒，占用开始键", nil, false, in: modes)
        let keys = sub("单键快捷键", idle)
        for (i, pair) in GlobalShortcut.choices.enumerated() {
            item(pair.0, #selector(changeKey(_:)), in: keys, checked: shortcut.selected == i, tag: i)
        }
        let sources = sub("播放来源", idle)
        item("所有电脑声音", #selector(selectSource(_:)), in: sources, checked: source.app == nil)
        sources.addItem(.separator())
        for app in NSWorkspace.shared.runningApplications.filter({
            $0.activationPolicy == .regular && !$0.isTerminated
        }).sorted(by: { ($0.localizedName ?? "") < ($1.localizedName ?? "") }) {
            item(
                app.localizedName ?? "进程 \(app.processIdentifier)", #selector(selectSource(_:)), in: sources,
                checked: app == source.app
            ).representedObject = app
        }
        item("保护中途复制的内容", #selector(protection), idle, checked: protect)
        item("单键待机时隐藏小窗", #selector(hide), idle && !mode.paired, checked: hideIdle)
        menu.addItem(.separator())
        item("自检 · 仅收听示例题", #selector(testAudio), idle && !paused)
        item("系统录音权限…", #selector(permissions))
        item("自动粘贴 · 辅助功能权限…", #selector(accessibility))
        menu.addItem(.separator())
        item("退出听字", #selector(quit))
    }
    func menuDidClose(_ menu: NSMenu) {
        if model.stage == .copied || model.stage == .empty { later() }
    }
}
