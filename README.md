# 听字

把电脑里播放的人声转成可以直接粘贴的文字。按一次快捷键开始收听，再按一次停止并复制全文。收听时悬浮窗显示音量和时长，停止后显示识别结果。

## 下载与启动

| 系统 | 下载 | 开始 / 停止 | 粘贴 |
| --- | --- | --- | --- |
| Windows 11 x64 | [Windows 1.1.0 便携版 ZIP](https://github.com/Enzo19150326743/tingzi/releases/download/v1.1.0/tingzi-1.1.0-win-x64.zip) | **F8** | **Ctrl + V** |
| macOS 14.2 及以上，Apple 芯片 | [Mac 版 ZIP](https://github.com/Enzo19150326743/tingzi/releases/download/v1.0.0/tingzi-1.0.0-macos-arm64.zip) | **⌥ 空格** | **⌘V** |

两个安装包都带有 X-ASR 整句模型和运行库。解压即可使用，无需联网、Python 或 CUDA。[Windows 1.1.0](https://github.com/Enzo19150326743/tingzi/releases/tag/v1.1.0) 和 [Mac 1.0.0](https://github.com/Enzo19150326743/tingzi/releases/tag/v1.0.0) 的发布页分别提供校验值。请登录有仓库访问权限的 GitHub 账号，选择对应系统的附件。GitHub 自动生成的 Source code 压缩包不含模型。

### Windows

完整解压 `tingzi-1.1.0-win-x64.zip` 后，直接打开 `听字.exe`。升级前先从系统托盘退出旧版。需要保留快捷键和窗口位置时，将原程序目录里的 `preferences.json` 复制到新版程序旁。

等小窗显示「开始收听」。按 **F8** 收听，再按一次停止并复制，部分键盘需按 **Fn + F8**。不限制收听时长，静音时仍会等待。点击「…」可运行示例题自检，或在设置中更换快捷键和播放来源。点击结果正文可选取全文。右键托盘图标可查看、复制或忘记上一条。[Windows 使用说明](docs/使用说明.txt)

<img src="docs/界面预览.png" alt="Windows 小窗的待机、收听和已复制状态" width="420">

### Mac

解压 `tingzi-1.0.0-macos-arm64.zip`，将 `听字.app` 拖到「应用程序」后打开。首次收听时允许录制系统音频。可在菜单栏点声波图标，选择「自检 · 播放并识别示例题」验证是否能收到声音。

按 **⌥ 空格** 收听系统播放声，**手动停止，不限时长**。停顿时会提前识别，继续讲话不会结束收听。快捷键冲突时可在「…」里换键。Mac 版采用本机临时签名，未经 Apple 公证，首次打开时 macOS 可能提示无法验证开发者。[Mac 使用说明与权限设置](macos/README.md)

<img src="macos/preview.png" alt="Mac 收听窗口显示已用时间、波形和停止并复制按钮" width="320">

## 复制与隐私

- 看到「已复制」后即可粘贴，点结果正文可查看全文。点 × 取消本次收听。
- 默认开启剪贴板保护。如果收听期间另复制了内容，听字会保留新内容。点「复制转写」才会覆盖。
- 识别在本机完成，不打开麦克风，不保存录音或转写历史。最近一次结果保留在内存中，剪贴板中的文字由操作系统管理。
- 同时播放的其他人声也可能被转写。转写他人声音前，请确认已获许可。

## 开发与测试

### Windows 11 x64

使用 .NET Framework 4.8 和 PowerShell。首次构建时将 Windows 便携包解压到项目根目录的 `app`，确认存在 `app\model\tokens.txt`。已登录 GitHub CLI 时可运行以下命令。

```powershell
gh release download v1.1.0 --repo Enzo19150326743/tingzi --pattern 'tingzi-1.1.0-win-x64.zip'
Expand-Archive -LiteralPath .\tingzi-1.1.0-win-x64.zip -DestinationPath .\app
.\src\Build.ps1
.\tests\Run.ps1
.\app\听字.exe
```

### macOS · Apple 芯片

在 `main` 分支的仓库根目录构建。需要 Xcode Command Line Tools。首次构建需要联网并登录 GitHub CLI，已有 `app/model` 时可直接复用模型。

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
| [tools/](tools/) | Windows 打包、界面渲染和原生接口生成工具 |
| [docs/](docs/) | [Windows 开发指南](docs/开发指南.md)、[中文短句横测](docs/中文短句转写横测.html)和[第三方许可](docs/licenses/) |
| `app/` | 本地 Windows 程序、运行库和模型，由便携包提供 |
