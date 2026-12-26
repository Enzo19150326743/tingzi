"""Upload both native packages to a private draft. Never replace a live release."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

from version import numbers


def require(condition, reason):
    if not condition:
        raise RuntimeError(reason)


class GitHub:
    def __init__(self, repo):
        self.repo = repo

    def api(self, path, method="GET", data=None, pages=False):
        args = ["gh", "api", f"repos/{self.repo}/{path}", "--method", method]
        if pages:
            args += ["--paginate", "--slurp"]
        payload = None
        if data is not None:
            args += ["--input", "-"]
            payload = json.dumps(data)
        raw = subprocess.check_output(args, input=payload, text=True, timeout=90)
        return json.loads(raw) if raw.strip() else None

    def releases(self):
        return [r for page in self.api("releases?per_page=100", pages=True) for r in page]

    def tag_commit(self, tag):
        refs = self.api("git/matching-refs/tags/" + tag)
        for ref in refs:
            if ref["ref"] == "refs/tags/" + tag:
                obj = ref["object"]
                while obj["type"] == "tag":
                    obj = self.api("git/tags/" + obj["sha"])["object"]
                return obj["sha"]
        return None

    def upload(self, tag, path):
        # Never use --clobber. A retry can fill missing assets in our own draft.
        subprocess.run(["gh", "release", "upload", tag, "--repo", self.repo, str(path)],
                       check=True, timeout=480)


def check_assets(release, expected, *, partial=False):
    assets = release["assets"]
    found = {a["name"] for a in assets}
    require(len(assets) == len(found) and found <= expected.keys(), "Unexpected draft contents")
    for asset in assets:
        size, digest = expected[asset["name"]]
        require(asset["state"] == "uploaded" and asset["size"] == size
                and asset.get("digest") == digest, f"Asset mismatch: {asset['name']}")
    if not partial:
        require(found == expected.keys(), "Missing assets, refusing to publish")
    return found


def deploy(client, folder, version, sha, run, rehearsal, tag_push):
    numbers(version)
    tag = f"ci-rehearsal-{run}" if rehearsal else f"v{version}"
    files = [folder / f"tingzi-{version}-{platform}.zip" for platform in ("win-x64", "macos-arm64")]
    sums = "".join(f"{hashlib.sha256(p.read_bytes()).hexdigest()}  {p.name}\n" for p in files)
    require((folder / "SHA256SUMS.txt").read_bytes() == sums.encode(), "Checksum manifest changed")
    files.append(folder / "SHA256SUMS.txt")
    expected = {p.name: (p.stat().st_size, "sha256:" + hashlib.sha256(p.read_bytes()).hexdigest())
                for p in files}
    marker = f"<!-- tingzi-actions {sha} {run} -->"
    body = (folder / "notes.md").read_text(encoding="utf-8").strip() + "\n\n" + marker
    title = f"听字 {version} · Windows x64 与 macOS Apple 芯片版"
    if rehearsal:
        title = "仅供发布演练 · " + title

    def guard():
        require(client.api("commits/main")["sha"] == sha, "Only the current main commit can ship")
        target = client.tag_commit(tag)
        require(target == sha if tag_push else target is None, "Unexpected or moved tag")
        latest = client.api("releases/latest")["tag_name"]
        if not rehearsal:
            require(latest.startswith("v") and numbers(version) > numbers(latest[1:]),
                    f"Version must be newer than {latest}")

    def ours(release):
        require(release["draft"] and release["tag_name"] == tag
                and release["target_commitish"] == sha and release["name"] == title
                and release["body"].replace("\r\n", "\n").strip() == body,
                "Existing or edited release, refusing to overwrite")

    guard()
    matches = [r for r in client.releases() if r["tag_name"] == tag]
    require(len(matches) <= 1, "Ambiguous draft")
    release = matches[0] if matches else client.api("releases", "POST", {
        "tag_name": tag, "target_commitish": sha, "name": title, "body": body, "draft": True})
    ours(release)
    endpoint = f"releases/{release['id']}"
    found = check_assets(release, expected, partial=True)
    for path in files:
        if path.name not in found:
            client.upload(tag, path)
    draft = client.api(endpoint)
    ours(draft)
    check_assets(draft, expected)
    print(f"Server verified all three assets for {tag}", flush=True)
    if rehearsal:
        # A rehearsal never creates a git tag. Delete only this run's intact private draft.
        client.api(endpoint, "DELETE")
        require(client.tag_commit(tag) is None, "Unexpected rehearsal tag")
        print("Rehearsal passed, temporary draft removed")
        return
    guard()
    published = client.api(endpoint, "PATCH", {"draft": False, "make_latest": "true"})
    require(not published["draft"] and client.tag_commit(tag) == sha,
            "Check the published tag before retrying")
    check_assets(published, expected)
    require(client.api("releases/latest")["id"] == release["id"], "Unexpected Latest release")
    print(published["html_url"])


if __name__ == "__main__":
    env = os.environ
    version, mode = sys.argv[1:]
    ref = env["GITHUB_REF"]
    pushed = env["GITHUB_EVENT_NAME"] == "push"
    if pushed:
        require(ref == "refs/tags/v" + version and mode == "publish", "Expected a version tag")
    else:
        require(env["GITHUB_EVENT_NAME"] == "workflow_dispatch" and ref == "refs/heads/main"
                and mode in ("publish", "rehearse"), "Expected manual release on main")
    deploy(GitHub(env["GITHUB_REPOSITORY"]), Path("dist"), version, env["GITHUB_SHA"],
           env["GITHUB_RUN_ID"], mode == "rehearse", pushed)
