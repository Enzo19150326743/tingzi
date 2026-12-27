"""Offline dependency checks, including negative cases for both release ZIPs."""
import io
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
from zipfile import ZipFile

import assemble
import dependencies as deps


class DependencyTests(unittest.TestCase):
    def test_real_inventory_covers_benchmarks_native_and_workflow(self):
        pins = deps.inventory()
        self.assertEqual(pins, sorted(set(pins)))
        self.assertIn(("PyPI", "sherpa-onnx-core", deps.SHERPA), pins)
        self.assertIn(("NuGet", "Microsoft.ML.OnnxRuntime", deps.ORT), pins)
        self.assertIn(("GIT", "https://github.com/k2-fsa/sherpa-onnx", "v" + deps.SHERPA), pins)
        self.assertTrue(any(eco == "GitHub Actions" and name == "actions/checkout"
                            for eco, name, _ in pins))

    def test_unpinned_packages_and_actions_fail_closed(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            requirements = root / "tests/benchmarks/requirements.txt"
            bootstrap = root / "macos/bootstrap.sh"
            workflow = root / ".github/workflows/desktop.yml"
            for path in (requirements, bootstrap, workflow):
                path.parent.mkdir(parents=True)
                path.write_bytes((deps.ROOT / path.relative_to(root)).read_bytes())
            data = requirements.read_text()
            for line in ["numpy>=2", "numpy==2.0.0", "some-package"]:
                with self.subTest(line=line):
                    requirements.write_text(data + line + "\n")
                    with self.assertRaises(ValueError):
                        deps.inventory(root)
            requirements.write_text(data)
            workflow.write_text("- uses: actions/checkout@main\n")
            with self.assertRaises(ValueError):
                deps.inventory(root)

    def test_advisory_or_incomplete_response_blocks_build(self):
        pins = [("PyPI", "fixture", "1.0.0")]
        deps.check(pins, {"results": [{}]})
        with self.assertRaisesRegex(ValueError, "fixture@1.0.0.*TEST-1"):
            deps.check(pins, {"results": [{"vulns": [{"id": "TEST-1"}]}]})
        for results in [None, [], [{}] * 2, [None], [{"vulns": {}}],
                        [{"next_page_token": "more"}], [{"error": "not available"}]]:
            with self.subTest(results=results), self.assertRaises(ValueError):
                deps.check(pins, {"results": results})

    @patch.object(deps.time, "sleep")
    @patch.object(deps, "urlopen", side_effect=TimeoutError)
    def test_network_failure_is_not_a_clean_audit(self, opener, sleep):
        with self.assertRaises(TimeoutError):
            deps.query([("PyPI", "fixture", "1.0.0")])
        self.assertEqual(opener.call_count, 3)

    def test_both_archives_must_match_audited_versions_and_dll_pins(self):
        for wrong in ("", "dll", "dylib", "hash"):
            with self.subTest(wrong=wrong), ZipFile(io.BytesIO(), "w") as win, ZipFile(io.BytesIO(), "w") as mac:
                hashes = {}
                for stem, (version, sha) in deps.DLLS.items():
                    marker = b"\0" + version.encode() + b"\0"
                    win.writestr(stem + ".dll", marker if wrong != "dll" else b"\0old\0")
                    mac.writestr(assemble.APP + "Frameworks/lib" + stem + ".dylib",
                                 marker if wrong != "dylib" else b"\0old\0")
                    hashes[stem + ".dll"] = sha if wrong != "hash" else "0" * 64
                if wrong:
                    with self.assertRaises(SystemExit):
                        assemble.verify_runtimes(win, mac, hashes)
                else:
                    assemble.verify_runtimes(win, mac, hashes)
