"""Query OSV without installing the benchmark environment or loading native code."""
import json
from pathlib import Path
import re
import time
from urllib.request import Request, urlopen

ROOT = Path(__file__).resolve().parents[2]
SHERPA = "2.0.4"
ORT = "1.28.2"
# Windows DLLs from the pinned 1.3.0 distribution. The Mac build checks the
# original upstream dylib hashes in bootstrap.sh before applying its signature.
DLLS = {
    "sherpa-onnx-c-api": (SHERPA, "ed3560d8abd22766f97c873c00e51701fa92be2a2b9a20646e21a8cde681fb6a"),
    "onnxruntime": (ORT, "7f66f939a881baf4f46a2216496798edf4a1429878b646d12674aa62f27d8a25"),
}


def inventory(root=ROOT):
    benchmark = {}
    for line in (root / "tests/benchmarks/requirements.txt").read_text().splitlines():
        line = line.split("#", 1)[0].strip()
        if not line:
            continue
        match = re.fullmatch(r"([a-z0-9-]+)==([0-9]+[.][0-9]+[.][0-9]+)", line)
        if not match or match[1] in benchmark:
            raise ValueError(f"Expected one exact benchmark pin per package: {line}")
        benchmark[match[1]] = match[2]
    if not {"sherpa-onnx", "sherpa-onnx-core", "numpy"} <= benchmark.keys() or (
            benchmark["sherpa-onnx"] != benchmark["sherpa-onnx-core"]):
        raise ValueError("Missing benchmark dependency or mismatched sherpa-onnx-core")
    bootstrap = (root / "macos/bootstrap.sh").read_text()
    if f"tag=v{SHERPA}" not in bootstrap.splitlines():
        raise ValueError("Update the native inventory with macos/bootstrap.sh")
    # Query upstream release tags and equivalent published package versions.
    # Package matches may be binding-specific; investigate them before shipping.
    pins = {
        ("GIT", "https://github.com/k2-fsa/sherpa-onnx", "v" + SHERPA),
        ("GIT", "https://github.com/microsoft/onnxruntime", "v" + ORT),
        ("PyPI", "sherpa-onnx", SHERPA),
        ("PyPI", "onnxruntime", ORT),
        ("NuGet", "Microsoft.ML.OnnxRuntime", ORT),
    }
    pins.update(("PyPI", name, version) for name, version in benchmark.items())
    workflow = (root / ".github/workflows/desktop.yml").read_text()
    for action in re.findall(r"(?m)^\s*-\s*uses:\s*(.+)$", workflow):
        match = re.fullmatch(r"([\w.-]+/[\w.-]+)@[0-9a-f]{40} +# v(\d+\.\d+\.\d+)", action)
        if not match:
            raise ValueError(f"Pin the action by full SHA and document its release tag: {action}")
        pins.add(("GitHub Actions", match[1], match[2]))
    return sorted(pins)


def query(pins):
    body = {"queries": [{"package": {"ecosystem": eco, "name": name}, "version": version}
                        for eco, name, version in pins]}
    request = Request("https://api.osv.dev/v1/querybatch", data=json.dumps(body).encode(),
                      headers={"Content-Type": "application/json"})
    for attempt in range(3):
        try:
            with urlopen(request, timeout=30) as response:
                return json.load(response)
        except (OSError, ValueError):
            if attempt == 2:
                raise
            time.sleep(2 ** attempt)


def check(pins, response):
    results = response.get("results")
    if not pins or not isinstance(results, list) or len(results) != len(pins):
        raise ValueError("Missing or incomplete OSV response")
    findings = []
    for (eco, name, version), result in zip(pins, results):
        if not isinstance(result, dict) or result.keys() - {"vulns"}:
            raise ValueError(f"Incomplete or unexpected OSV result for {name}")
        issues = result.get("vulns", [])
        if not isinstance(issues, list):
            raise ValueError(f"Unexpected OSV vulnerability list for {name}")
        for issue in issues:
            findings.append(f"{eco} {name}@{version}: https://osv.dev/vulnerability/{issue['id']}")
    if findings:
        raise ValueError("OSV advisories require review:\n" + "\n".join(findings))


if __name__ == "__main__":
    pins = inventory()
    for pin in pins:
        print(*pin)
    check(pins, query(pins))
    print(f"No matching OSV advisories for {len(pins)} version queries.")
