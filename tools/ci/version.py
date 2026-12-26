"""Select one version for both jobs. Modify only the disposable build checkout."""
import os
from pathlib import Path
import plistlib
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
VERSION = re.compile(r"[1-9][0-9]{0,3}(?:\.(?:0|[1-9][0-9]?)){2}")


def numbers(version):
    if not VERSION.fullmatch(version):
        raise ValueError(f"Expected a stable version such as 1.4.0, got {version!r}")
    return tuple(map(int, version.split(".")))


def plan(event, ref, requested, mode, current):
    """Only version-tag pushes and explicitly confirmed main dispatches release."""
    if event == "push" and ref.startswith("refs/tags/"):
        tag = ref.removeprefix("refs/tags/")
        if not tag.startswith("v"):
            raise ValueError("Expected a vX.Y.Z tag")
        version, action = tag[1:], "publish"
    elif event == "workflow_dispatch":
        if mode not in ("verify", "rehearse", "publish"):
            raise ValueError("Unknown action")
        if mode != "verify" and (ref != "refs/heads/main" or not requested):
            raise ValueError("Publishing requires main and an explicit version")
        version, action = requested or current, mode
    else:
        version, action = current, "verify"
    numbers(version)
    return version, action


def stamp(root, version, run_number):
    numbers(version)
    plist = root / "macos/Info.plist"
    info = plistlib.loads(plist.read_bytes())
    old = info["CFBundleShortVersionString"]
    numbers(old)
    # 130 was the last hand-built Mac release. Keep the build number monotonic.
    build = int(info["CFBundleVersion"]) + int(run_number)
    cs = root / "src/Version.cs"
    guide = root / "docs/使用说明.txt"
    code = cs.read_bytes().decode("utf-8")
    manual = guide.read_bytes().decode("utf-8")
    for field in ("AssemblyVersion", "AssemblyFileVersion"):
        key = f'{field}("{old}.0")'
        if code.count(key) != 1:
            raise ValueError(f"Windows {field} and macOS source versions disagree")
        code = code.replace(key, f'{field}("{version}.0")')
    if f"听字 {old}" not in manual:
        raise ValueError("Unexpected Windows manual header")
    cs.write_bytes(code.encode("utf-8"))
    guide.write_bytes(manual.replace(old, version).encode("utf-8"))
    info.update(CFBundleShortVersionString=version, CFBundleVersion=str(build))
    plist.write_bytes(plistlib.dumps(info, sort_keys=False))
    print(f"Building {version} / Mac build {build} / Windows {version}.0")


def main():
    if sys.argv[1] == "stamp":
        stamp(ROOT, sys.argv[2], os.environ.get("GITHUB_RUN_NUMBER", "1"))
        return
    if sys.argv[1] != "plan":
        raise SystemExit("usage: version.py plan | stamp X.Y.Z")
    env = os.environ
    source = plistlib.loads((ROOT / "macos/Info.plist").read_bytes())
    tags = subprocess.check_output(["git", "tag", "--merged", "HEAD", "-l", "v*"], text=True)
    versions = [tag[1:] for tag in tags.splitlines() if VERSION.fullmatch(tag[1:])]
    current = max([source["CFBundleShortVersionString"], *versions], key=numbers)
    version, action = plan(env["GITHUB_EVENT_NAME"], env["GITHUB_REF"],
                            env.get("INPUT_VERSION", ""), env.get("MODE", "verify"), current)
    if action == "publish" and numbers(version) < numbers(current):
        raise ValueError(f"A newer version {current} is already in this history")
    print(f"Version {version}, action={action}")
    with open(env["GITHUB_OUTPUT"], "a", encoding="utf-8") as out:
        print(f"version={version}", f"action={action}", sep="\n", file=out)


if __name__ == "__main__":
    main()
