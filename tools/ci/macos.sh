#!/bin/bash
# Run from a logged-in Apple Silicon macOS session (including macos-15).
# macos/test.sh uses real AppKit controls, a private pasteboard and fixture PCM.
set -euo pipefail
cd "$(dirname "$0")/../.."
export LANG=en_US.UTF-8
if [[ "$(uname -s)" != Darwin || "$(uname -m)" != arm64 ]]; then
  echo "The macOS release requires a native Apple Silicon runner." >&2
  exit 1
fi

logs=.build/macos/ci-logs
mkdir -p "$logs"
plutil -lint macos/Info.plist
bash macos/build.sh 2>&1 | tee "$logs/build.log"

# AppKit can exit successfully before any assertions if the GUI session
# isn't accessible. Require evidence in this invocation's log, never a cache.
suite() {
  local name="$1" marker
  shift
  echo "Running macOS $name"
  bash macos/test.sh "$name" 2>&1 | tee "$logs/$name.log"
  for marker in "$@"; do
    if ! grep -Fxq "$marker" "$logs/$name.log"; then
      echo "Missing $name completion marker '$marker'. Check AppKit, pasteboard and system voice availability." >&2
      exit 1
    fi
  done
}
suite quick "Controls PASS" "16000 Hz PASS" "44100 Hz PASS" "48000 Hz PASS" \
  "Silence, resume and intentional repetition PASS"
suite dual "Dual PASS"
suite flow "PASS"
python3 -B tools/ci/package_macos.py
