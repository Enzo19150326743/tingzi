# 听字

把电脑里播放的人声转成可以直接粘贴的文字。Windows 和 Mac 默认都能补上开始前最近 5 秒的声音。收听时悬浮窗显示音量和时长，停止后显示识别结果。

## 下载与启动

**[下载最新正式版](https://github.com/Enzo19150326743/tingzi/releases/latest)** · [全部历史版本](https://github.com/Enzo19150326743/tingzi/releases)

打开最新发布页，Windows 选文件名以 `win-x64.zip` 结尾的附件，Apple 芯片 Mac 选 `macos-arm64.zip`。下表保留 1.3.0 的固定下载地址。

| 系统 | 下载 | 开始 / 停止 | 粘贴 |
| --- | --- | --- | --- |
| Windows 11 x64 | [Windows 1.3.0 便携版 ZIP](https://github.com/Enzo19150326743/tingzi/releases/download/v1.3.0/tingzi-1.3.0-win-x64.zip) | **Ctrl+C** 开始，**Ctrl+V** 停止并复制 | 再按 **Ctrl+V** |
| macOS 14.2 及以上，Apple 芯片 | [Mac 1.3.0 版 ZIP](https://github.com/Enzo19150326743/tingzi/releases/download/v1.3.0/tingzi-1.3.0-macos-arm64.zip) | **⌘C** 开始，**⌘V** 停止并复制 | 再按 **⌘V** |

直接下载上表中的 ZIP，无需登录 GitHub。两个安装包都带有 X-ASR 整句模型和运行库。解压后可离线使用，无需 Python 或 CUDA。[1.3.0 发布页](https://github.com/Enzo19150326743/tingzi/releases/tag/v1.3.0) 提供两个安装包的 SHA-256 校验值。GitHub 自动生成的 Source code 压缩包不含模型。

### Windows

请退出旧版，把 `tingzi-1.3.0-win-x64.zip` 解压到新目录，打开 `听字.exe`。新包预设两次 Ctrl+V 模式。要沿用旧版快捷键和窗口位置，可用原来的 `preferences.json` 覆盖新版配置。

1. **Ctrl+C** 开始收听，自动补入待机期间最近最多 5 秒的电脑声音。回溯不越过上一次结束或取消的位置。
2. **第一次 Ctrl+V** 停止并复制。可以立即切换输入框，也可以直接按 Ctrl+C 开始下一题。
3. **第二次 Ctrl+V** 粘贴。如果还在转写，听字会等到复制完成再尝试粘贴一次，期间请保持光标位置。若已开始下一题，Ctrl+V 会结束新题，旧题可从「… → 最近三条」找回。

**Esc** 取消当前收听。**F8** 暂停并恢复普通复制粘贴，再按一次重新启用。部分键盘需按 Fn + F8。待机时点 × 退出。点「…」可自检，或在设置中改用一次 Ctrl+V、单键启停和指定播放来源。[Windows 使用说明](docs/使用说明.txt)

<img src="docs/界面预览.png" alt="Windows 小窗的待机、收听和已复制状态" width="420">

### Mac

退出旧版，解压 `tingzi-1.3.0-macos-arm64.zip`，将 `听字.app` 放入「应用程序」后打开，允许录制系统音频。Mac 版使用本机临时签名，未经 Apple 公证。

1. 看到「听字 · 回溯 5 秒」后按 **⌘C** 开始，自动补入最近最多五秒的播放声。再次按 ⌘C 不打断本题。
2. 按 **⌘V** 停止并复制。选好目标输入框后再按 **⌘V** 粘贴。若转写还没完成，可提前按第二次，保持焦点不变。提前粘贴需要在「… → 自动粘贴 · 辅助功能权限」里授权。未授权时请等「已复制」出现后再按 ⌘V。
3. 转写期间可直接按 **⌘C** 接下一题。点「… → 最近三条」查看之前的结果。**Esc** 取消本题，**F8** 或小窗暂停键停止采音、清空回溯并恢复普通复制粘贴。部分键盘需按 Fn + F8。

「…」里可切换单键启停、一次 ⌘V、播放来源及剪贴板保护。详见 [Mac 使用说明和权限设置](macos/README.md)。

<img src="macos/preview.png" alt="Mac 版待机时显示五秒回溯和两次粘贴快捷键" width="320">

## 复制与隐私

- Windows 便携包默认让转写结果覆盖剪贴板。如需保留收听期间新复制的内容，请在设置里开启剪贴板保护。Mac 版同样默认覆盖，可在「…」里开启保护。
- Windows 两次 Ctrl+V 模式在待机时持续缓存最近 5 秒电脑声音。F8 暂停会停止采音并清空回溯。运行时 Ctrl+C 也会占用终端中断键。
- Mac 默认占用 ⌘C，待机在内存里保留最近最多五秒的播放声。暂停或退出可释放快捷键并清空回溯。
- 两端都在本机识别，不开麦克风，不保存录音文件。Windows 在内存中保留最近三条文字，Mac 也只保留最近三条。系统剪贴板由操作系统管理。
- 同时播放的其他人声也可能被转写。转写他人声音前，请确认已获许可。

## 1.3.0 新增操作

- 提前按下粘贴键后，在「等待粘贴」小窗点「改为只复制」，本次转写继续，自动粘贴取消。转写期间再按粘贴键也不会重新排队。等到「已复制」再手动粘贴。若启用了剪贴板保护，仍会保留中途复制的内容。
- 取消正在收听的追问后，迟到的上一题结果只进「最近三条」，不会再改动剪贴板或发出粘贴。已完成的复制和粘贴不会被撤销。

## 开发与测试

[![双端测试](https://github.com/Enzo19150326743/tingzi/actions/workflows/desktop.yml/badge.svg?branch=main)](https://github.com/Enzo19150326743/tingzi/actions/workflows/desktop.yml)

提交到 `main` 或发起 PR 时，GitHub Actions 会在 Windows x64 和 Apple 芯片 Mac 上分别编译、运行原生测试、打包并解压检查。维护者可在 [Actions](https://github.com/Enzo19150326743/tingzi/actions/workflows/desktop.yml) 上输入版本号，一次完成双端发布。默认只验包，详见[发布指南](docs/发布指南.md)。

### Windows 11 x64

使用 .NET Framework 4.8 和 PowerShell。首次构建时将 Windows 便携包解压到项目根目录的 `app`，确认存在 `app\model\tokens.txt`。也可在干净的源码目录中运行以下命令。

```powershell
curl.exe -fL https://github.com/Enzo19150326743/tingzi/releases/download/v1.3.0/tingzi-1.3.0-win-x64.zip -o tingzi-1.3.0-win-x64.zip
Expand-Archive -LiteralPath .\tingzi-1.3.0-win-x64.zip -DestinationPath .\app
.\src\Build.ps1
.\tests\Run.ps1
.\app\听字.exe
```

### macOS · Apple 芯片

在仓库根目录构建。需要 Xcode Command Line Tools。首次构建会联网下载并校验依赖，无需 GitHub CLI。已有 `app/model` 时可直接复用模型。

```bash
bash macos/build.sh
bash macos/test.sh quick
open .build/macos/听字.app
```

## 项目结构

| 目录 | 用途 |
| --- | --- |
| [macos/](macos/) | Mac 原生应用、构建脚本和[分段识别实测](macos/BENCHMARK.md) |
| [src/](src/) | Windows WPF 应用、项目文件和编译脚本 |
| [tests/](tests/) | Windows 回归检查、集成测试、模型横测和两端共用的固定样本 |
| [tools/](tools/) | 双端构建、验包和发布，Windows 界面渲染及原生接口生成 |
| [docs/](docs/) | [Windows 开发指南](docs/开发指南.md)、[中文短句横测](docs/中文短句转写横测.html)和[第三方许可](docs/licenses/) |
| `app/` | 本地 Windows 程序、运行库和模型，由便携包提供 |
