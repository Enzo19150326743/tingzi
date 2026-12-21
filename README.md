# 听字

Windows 11 本地中文转写工具。听电脑播放的声音，按一次 **F8** 开始，再按一次结束并复制全文。转写期间可以正常打字和使用空格选词。

[下载 Windows x64 便携版](https://github.com/Enzo19150326743/tingzi/releases/latest) · [使用说明](docs/使用说明.txt) · [开发和评测](docs/开发指南.md)

![听字悬浮条的待机、监听和复制完成状态](docs/界面预览.png)

## 使用

1. 从上面的 Releases 下载名称以 `win-x64.zip` 结尾的便携包，完整解压。
2. 打开 `听字.exe`，等待“电脑声音 · F8 开始”出现。使用现有项目目录时，也可以双击根目录的“启动听字”快捷方式。
3. 按 F8 启停，看到“已复制”后按 Ctrl + V。按 × 取消，点结果查看全文。
4. 通过“…”选择播放应用、改键或设置时长。默认 30 秒自动结束。监听期间如果另复制了内容，听字会保留它，等你选择是否复制转写。

使用 X-ASR 整句模型和 CPU 推理，无需联网、Python 或 CUDA。工具不采集麦克风，不写入音频和转写历史。系统剪贴板历史和跨设备同步由 Windows 控制。

## 项目结构

| 目录 | 用途 |
| --- | --- |
| `app/` | 本地程序、运行库和唯一一套模型，由私有便携包提供 |
| `src/` | WPF 应用源码、项目文件和编译脚本 |
| `tests/` | 回归检查、集成测试、固定样本和模型横测 |
| `tools/` | 打包、界面渲染和原生接口生成工具 |
| `docs/` | 操作说明、界面预览、第三方许可和[横测报告](docs/中文短句转写横测.html) |

## 从源码构建

在 Windows 11 x64 上使用 .NET Framework 4.8 和 PowerShell。GitHub 自动生成的源码压缩包不含模型。首次构建时，将私有发行包解压到项目根目录的 `app`，确认存在 `app\model\tokens.txt`。已安装并登录 GitHub CLI 时也可使用以下命令。

```powershell
gh release download v1.0.0 --repo Enzo19150326743/tingzi --pattern 'tingzi-1.0.0-win-x64.zip'
Expand-Archive -LiteralPath .\tingzi-1.0.0-win-x64.zip -DestinationPath .\app
.\src\Build.ps1
.\tests\Run.ps1
.\app\听字.exe
```

运行库和模型的来源见[使用说明](docs/使用说明.txt)，对应许可见 [docs/licenses](docs/licenses)。
