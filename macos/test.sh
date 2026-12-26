#!/bin/bash
set -euo pipefail
source "$(dirname "$0")/bootstrap.sh"
MODE="${1:-quick}"
LINK=(-Xlinker -rpath -Xlinker "$DEPS/lib")
CORE=(macos/Sources/Offline.swift macos/Sources/Utterance.swift)
# A process without AppKit services can exit with status 0 before the first
# assertion. Require the final marker as well as a successful exit code.
run_ui_test() {
  local program="$1" marker="$2"
  shift 2
  "$BUILD/$program" "$@" | tee "$BUILD/$program.log"
  if ! grep -Fxq "$marker" "$BUILD/$program.log"; then
    echo "$program did not finish. Run in a macOS user session with AppKit and pasteboard access." >&2
    return 1
  fi
}
case "$MODE" in
  quick|all)
    compile_swift "${LINK[@]}" macos/Sources/{HotKey,Card}.swift macos/Tests/Controls.swift -o "$BUILD/controls"
    run_ui_test controls "Controls PASS"
    # Test both the standard output rates and the native 16 kHz fixtures.
    for rate in 44100 48000; do
      afconvert -d LEI16@"$rate" -f WAVE tests/samples/q2.wav "$BUILD/at-$rate.wav"
    done
    compile_swift "${LINK[@]}" "${CORE[@]}" macos/Tests/Regression.swift -o "$BUILD/regression"
    "$BUILD/regression" "$MODEL"
    ;;
  dual|flow|bench) ;;
  *) echo 'Usage: macos/test.sh [quick|dual|flow|bench|all]' >&2; exit 1 ;;
esac
if [[ "$MODE" == dual || "$MODE" == all ]]; then
  compile_swift "${LINK[@]}" -D TESTING macos/Sources/*.swift macos/Tests/Dual.swift -o "$BUILD/dual"
  run_ui_test dual "Dual PASS" "$MODEL"
fi
if [[ "$MODE" != quick && "$MODE" != dual ]]; then
  python3 macos/Tests/cases.py
fi
if [[ "$MODE" == flow || "$MODE" == all ]]; then
  compile_swift "${LINK[@]}" -D TESTING macos/Sources/*.swift macos/Tests/Flow.swift -o "$BUILD/flow"
  run_ui_test flow "PASS" "$MODEL"
fi
if [[ "$MODE" == bench || "$MODE" == all ]]; then
  compile_swift "${LINK[@]}" -D ADAPTIVE -D BENCH "${CORE[@]}" macos/Tests/{Trials,Compare}.swift -o "$BUILD/trials"
  "$BUILD/trials" "$MODEL" 0,5,10 "$BUILD/cases/"*.wav > "$BUILD/fixed.jsonl"
  "$BUILD/trials" "$MODEL" 180-6-14,240-9-20,150-4-10 "$BUILD/cases/"*.wav > "$BUILD/auto.jsonl"
  python3 -B macos/Tests/score.py
fi
