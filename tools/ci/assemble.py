"""Validate both same-run ZIPs without extracting or executing their contents."""
import hashlib
import os
from pathlib import Path
import plistlib
import re
import shutil
import stat
import struct
import sys
from tempfile import TemporaryDirectory
from zipfile import BadZipFile, ZipFile
import zlib

from dependencies import DLLS
from version import numbers


ROOT = Path(__file__).resolve().parents[2]
APP = "听字.app/Contents/"
RES = APP + "Resources/"
DEFAULTS = b'{"Key":131139,"Protect":false,"HideIdle":false,"X":-1,"Y":-1}'
GUIDE = "使用说明.txt"
MODELS = {"tokens.txt", "encoder-epoch-99-avg-1.int8.onnx",
          "decoder-epoch-99-avg-1.onnx", "joiner-epoch-99-avg-1.int8.onnx"}
LICENSES = {"LICENSE-X-ASR.txt", "LICENSE-onnxruntime.txt", "LICENSE-sherpa-onnx.txt"}
WINDOWS = {GUIDE, "听字.exe", "preferences.json", "界面预览.png", "onnxruntime.dll",
           "sherpa-onnx-c-api.dll"} | LICENSES | {"model/" + name for name in MODELS}
MAC = {GUIDE, APP + "Info.plist", APP + "MacOS/Tingzi", APP + "_CodeSignature/CodeResources",
       APP + "Frameworks/libonnxruntime.dylib", APP + "Frameworks/libsherpa-onnx-c-api.dylib",
       RES + "Tingzi.icns", RES + "sample.wav"} | {RES + "Model/" + name for name in MODELS} | {
           RES + "Licenses/" + name for name in LICENSES}


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def digest(stream):
    sha = hashlib.sha256()
    for chunk in iter(lambda: stream.read(1024 * 1024), b""):
        sha.update(chunk)
    return sha.hexdigest()


def verify(archive, expected, version):
    entries = archive.infolist()
    require(len(entries) == len(expected) and {e.orig_filename for e in entries} == expected,
            f"{archive.filename} 的文件清单不符或有重复条目")
    require(sum(e.file_size for e in entries) < 512 * 1024**2, "安装包内容超出预期大小")
    hashes = {}
    for entry in entries:
        require(entry.file_size and stat.S_IFMT(entry.external_attr >> 16) in (0, stat.S_IFREG)
                and not entry.is_dir() and not entry.flag_bits & 1, "发现空文件、特殊文件或加密条目")
        # Consuming each member through EOF also verifies its ZIP CRC.
        with archive.open(entry) as stream:
            hashes[entry.filename] = digest(stream)
    require(archive.getinfo(GUIDE).file_size < 1024**2, "说明文件过大")
    header = archive.read(GUIDE).decode("utf-8-sig").partition("\n")[0].split()
    require(header[:2] == ["听字", version], "使用说明中的版本不符")
    return hashes


def verify_versions(win, mac, version):
    require(win.getinfo("听字.exe").file_size < 16 * 1024**2 and
            mac.getinfo(APP + "Info.plist").file_size < 1024**2, "程序或版本信息大小异常")
    exe = win.read("听字.exe")
    offset = int.from_bytes(exe[60:64], "little")
    require(exe.startswith(b"MZ") and exe[offset:offset + 6] == b"PE\x00\x00\x64\x86", "Windows 程序不是 x64")
    major, minor, patch = numbers(version)
    # VS_FIXEDFILEINFO signature, structure version and four file-version words.
    require(struct.pack("<IIHHHH", 0xFEEF04BD, 0x10000, minor, major, 0, patch) in exe,
            "Windows 文件版本不符")
    info = plistlib.loads(mac.read(APP + "Info.plist"))
    require(info.get("CFBundleShortVersionString") == version and info.get("CFBundleExecutable") == "Tingzi",
            "Mac 应用版本或主程序不符")
    binary = mac.getinfo(APP + "MacOS/Tingzi")
    with mac.open(binary) as stream:
        require(binary.external_attr >> 16 & 0o111 and stream.read(8) == struct.pack("<II", 0xFEEDFACF, 0x100000C),
                "Mac 主程序缺少执行权限或不是 arm64")


def verify_runtimes(win, mac, windows_hashes):
    for stem, (expected, sha) in DLLS.items():
        name = stem + ".dll"
        require(windows_hashes[name] == sha, f"Windows 运行库摘要不符：{name}")
        # The Mac build re-signs each dylib, so its archive digest can vary.
        # Cross-check the versions covered by OSV against both packaged binaries.
        marker = b"\0" + expected.encode("ascii") + b"\0"
        for package, path in [(win, name), (mac, APP + "Frameworks/lib" + stem + ".dylib")]:
            require(package.getinfo(path).file_size < 64 * 1024**2 and marker in package.read(path),
                    f"运行库版本与审计清单不符：{path} (期望 {expected})")


def notes(version, names, sums):
    repo, sha = os.environ["GITHUB_REPOSITORY"], os.environ["GITHUB_SHA"]
    require(re.fullmatch(r"[\w.-]+/[\w.-]+", repo) and re.fullmatch(r"[0-9a-f]{40}", sha),
            "构建仓库或提交标识无效")
    base = f"https://github.com/{repo}"
    download = f"{base}/releases/download/v{version}"
    changes = ROOT / "docs/releases" / f"{version}.md"
    require(not changes.is_symlink() and not changes.parent.is_symlink(), "发布说明不能使用符号链接")
    extra = changes.read_text(encoding="utf-8-sig").strip() if changes.is_file() else ""
    if extra:
        extra = f"\n{extra}\n"
    return f"""## 下载听字 {version}

两个安装包均含离线模型、运行库和使用说明。请先退出旧版，再解压适合你的 ZIP。GitHub 自动生成的源码压缩包不含模型。

- [Windows 11 x64 便携版]({download}/{names[0]}) · 解压到新文件夹，打开「听字.exe」。如需沿用个人设置，可复制旧版的 `preferences.json`。
- [Apple 芯片 Mac 版]({download}/{names[1]}) · 适用于 macOS 14.2 及以上。将「听字.app」移入「应用程序」，首次启动时允许录制系统音频。应用使用临时签名，未经 Apple 公证。

请在获准的场景下转写。[Windows 使用说明]({base}/blob/{sha}/docs/使用说明.txt) · [Mac 使用说明]({base}/blob/{sha}/macos/README.md)
{extra}
## 校验下载

[构建提交 `{sha[:7]}`]({base}/commit/{sha}) · [下载 SHA-256 清单]({download}/SHA256SUMS.txt)

```text
{sums}```
"""


def main(version):
    numbers(version)
    dist = Path("dist")
    require(not dist.is_symlink() and (not dist.exists() or not any(dist.iterdir())), "请使用空的 dist 目录")
    with TemporaryDirectory(dir=".") as temp:
        stage = Path(temp) / "release"
        stage.mkdir()
        names, sums = [], ""
        for platform in ("win-x64", "macos-arm64"):
            name = f"tingzi-{version}-{platform}.zip"
            folder = Path("packages") / f"tingzi-{platform}"
            source = folder / name
            require(not folder.parent.is_symlink() and not folder.is_symlink() and not source.is_symlink()
                    and source.is_file() and list(folder.iterdir()) == [source], f"产物缺失或目录含其他文件：{folder}")
            shutil.copyfile(source, stage / name)
            with (stage / name).open("rb") as stream:
                sums += f"{digest(stream)}  {name}\n"
            names.append(name)
        with ZipFile(stage / names[0]) as win, ZipFile(stage / names[1]) as mac:
            w = verify(win, WINDOWS, version)
            m = verify(mac, MAC, version)
            verify_versions(win, mac, version)
            verify_runtimes(win, mac, w)
            for name in MODELS:
                require(w["model/" + name] == m[RES + "Model/" + name], f"两端模型不一致：{name}")
            for name in LICENSES:
                original = (ROOT / "docs/licenses" / name).read_bytes()
                require(w[name] == m[RES + "Licenses/" + name] == hashlib.sha256(original).hexdigest(),
                        f"许可文件不一致：{name}")
            require(w["preferences.json"] == hashlib.sha256(DEFAULTS).hexdigest(), "Windows 默认设置不符")
        (stage / "SHA256SUMS.txt").write_text(sums, encoding="utf-8")
        (stage / "notes.md").write_text(notes(version, names, sums), encoding="utf-8")
        stage.replace(dist)
    print(sums, end="")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("用法：python3 tools/ci/assemble.py X.Y.Z")
    try:
        main(sys.argv[1])
    except (OSError, ValueError, BadZipFile, plistlib.InvalidFileException, zlib.error) as error:
        raise SystemExit(f"发布包校验失败：{error}") from error
