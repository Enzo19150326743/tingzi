"""Build the macOS release ZIP and verify what Archive Utility will extract."""
from __future__ import annotations

import hashlib
import os
from pathlib import Path
import plistlib
import re
import subprocess
from tempfile import TemporaryDirectory
import zipfile


ROOT = Path(__file__).resolve().parents[2]
BUILD = ROOT / ".build" / "macos"
RELEASE = ROOT / ".build" / "release"
APP = "听字.app"
GUIDE = "使用说明.txt"
LIBS = {"libsherpa-onnx-c-api.dylib", "libonnxruntime.dylib"}


def check(condition, message):
    if not condition:
        raise SystemExit(message)


def digest(path):
    sha = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            sha.update(chunk)
    return sha.hexdigest()


def instructions(info):
    # Reuse the user-facing instructions, excluding the release-specific
    # download header, images, developer notes and benchmark links.
    readme = (ROOT / "macos/README.md").read_text(encoding="utf-8")
    start = readme.index("## 第一次使用")
    end = readme.index("## 怎么处理长问题", start)
    body = readme[start:end]
    body = re.sub(r"^<img .*?>\s*$", "", body, flags=re.M)
    body = re.sub(r"^## ", "", body, flags=re.M).replace("**", "")
    body = re.sub(r"^\|(?: --- \|)+\s*$", "", body, flags=re.M)
    body = re.sub(r"^\| (.*?) \| (.*?) \|$", r"\1　\2", body, flags=re.M)
    check("⌘C" in body and "⌘V" in body and "系统音频" in body, "Missing usage instructions")
    return (
        f"听字 {info['CFBundleShortVersionString']} · Mac 版\n"
        f"适用于 Apple 芯片（arm64）和 macOS {info['LSMinimumSystemVersion']} 或更高版本。\n"
        "本版本使用本机临时签名，未经 Apple 公证。请核对来源和发布校验值，无需关闭系统安全设置。\n"
        "内含离线模型与运行库。请仅在获准的场景使用。第三方许可位于听字应用包内的 Contents/Resources/Licenses。\n\n"
        + body.strip() + "\n"
    )


def manifest(app):
    files = {}
    check(app.is_dir() and not app.is_symlink(), f"Missing app or symlink: {app}")
    for path in app.rglob("*"):
        check(not path.is_symlink() and not path.name.startswith("."), f"Unexpected bundle entry: {path}")
        if path.is_file():
            files[f"{APP}/{path.relative_to(app).as_posix()}"] = path
    return files


def verify_app(app, info):
    contents = app / "Contents"
    resources = contents / "Resources"
    check(plistlib.loads((contents / "Info.plist").read_bytes()) == info, "Info.plist mismatch")
    binary = contents / "MacOS" / info["CFBundleExecutable"]
    check(os.access(binary, os.X_OK), "App executable bit missing")
    check((resources / (info["CFBundleIconFile"] + ".icns")).stat().st_size > 0, "Missing icon")
    check(digest(resources / "sample.wav") == digest(ROOT / "tests/samples/q0.wav"), "Sample mismatch")

    licenses = {p.name: p for p in (ROOT / "docs/licenses").glob("*.txt")}
    check({"LICENSE-onnxruntime.txt", "LICENSE-X-ASR.txt", "LICENSE-sherpa-onnx.txt"} <= set(licenses),
          "Missing license in repository")
    for name, original in licenses.items():
        check(digest(resources / "Licenses" / name) == digest(original), f"Invalid license: {name}")
    # bootstrap.sh checks the downloaded model against the project's pinned hashes.
    models = {p.name: p for p in (BUILD / "deps/model").glob("*.onnx")}
    check(len(models) == 3, "Expected encoder, decoder and joiner")
    models["tokens.txt"] = BUILD / "deps/model/tokens.txt"
    check({p.name for p in (resources / "Model").iterdir()} == set(models), "Wrong model manifest")
    for name, original in models.items():
        check(digest(resources / "Model" / name) == digest(original), f"Model mismatch: {name}")

    libraries = contents / "Frameworks"
    check({p.name for p in libraries.iterdir()} == LIBS, "Wrong dylib manifest")
    subprocess.run(["codesign", "--verify", "--deep", "--strict", app], check=True)
    for path in [binary] + [libraries / name for name in sorted(LIBS)]:
        arch = subprocess.check_output(["lipo", "-archs", path], text=True).strip()
        check(arch == "arm64", f"Wrong architecture for {path}: {arch}")
        subprocess.run(["codesign", "--verify", "--strict", path], check=True)
        links = subprocess.check_output(["otool", "-L", path], text=True).splitlines()[1:]
        for line in links:
            link = line.strip().split(" (compatibility version", 1)[0]
            check(link.startswith(("/usr/lib/", "/System/Library/")) or link in {"@rpath/" + n for n in LIBS},
                  f"Unbundled dynamic dependency: {link}")
    commands = subprocess.check_output(["otool", "-l", binary], text=True)
    check("path @executable_path/../Frameworks " in commands, "Missing local frameworks search path")


def main():
    info = plistlib.loads((ROOT / "macos/Info.plist").read_bytes())
    version = info["CFBundleShortVersionString"]
    check(re.fullmatch(r"[0-9]+(?:\.[0-9]+){1,2}", version), "Invalid CFBundleShortVersionString")
    check(info["CFBundleName"] + ".app" == APP and info["CFBundleVersion"], "Unexpected bundle name or build number")
    source = BUILD / APP
    files = manifest(source)
    note = instructions(info)
    subprocess.run(["codesign", "--verify", "--deep", "--strict", source], check=True)
    RELEASE.mkdir(parents=True, exist_ok=True)
    target = RELEASE / f"tingzi-{version}-macos-arm64.zip"
    with TemporaryDirectory(dir=RELEASE) as temp:
        archive = Path(temp) / target.name
        guide = Path(temp) / GUIDE
        guide.write_text(note, encoding="utf-8")
        with zipfile.ZipFile(archive, "x", zipfile.ZIP_DEFLATED, compresslevel=5) as package:
            package.write(guide, GUIDE)
            for name, path in sorted(files.items()):
                package.write(path, name)
        with zipfile.ZipFile(archive) as package:
            names = package.namelist()
            check(len(names) == len(set(names)) and set(names) == set(files) | {GUIDE}, "Unexpected ZIP contents")
            check(package.testzip() is None, "ZIP CRC check failed")
        unpacked = Path(temp) / "unpacked"
        subprocess.run(["ditto", "-x", "-k", archive, unpacked], check=True)
        check({p.name for p in unpacked.iterdir()} == {APP, GUIDE}, "Unexpected ZIP root")
        check((unpacked / GUIDE).read_text(encoding="utf-8") == note, "Usage instructions changed")
        restored = manifest(unpacked / APP)
        check(restored.keys() == files.keys(), "Extracted file list mismatch")
        for name, path in files.items():
            check(digest(path) == digest(restored[name]), f"Extracted file mismatch: {name}")
        verify_app(unpacked / APP, info)
        archive.replace(target)
    print(f"macOS release PASS · {len(files) + 1} files · {target.name} · {target.stat().st_size} bytes")
    print(f"{digest(target)}  {target.name}")


if __name__ == "__main__":
    main()
