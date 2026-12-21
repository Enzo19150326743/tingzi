#!/bin/bash
# Source this script from the repository's macOS build / test entry points.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
ROOT="$PWD"
BUILD="$ROOT/.build/macos"
DEPS="$BUILD/deps"
MODEL="$DEPS/model"
mkdir -p "$MODEL" "$DEPS/lib"
check() { echo "$1  $2" | shasum -a 256 -c - >/dev/null; }
fetch() {
  if [[ ! -f "$2" ]]; then
    curl --fail --location --silent --show-error --retry 3 -o "$2.partial" "$1"
    check "$3" "$2.partial"
    mv "$2.partial" "$2"
  fi
  check "$3" "$2"
}
tag=v2.0.4
fetch "https://raw.githubusercontent.com/k2-fsa/sherpa-onnx/$tag/sherpa-onnx/c-api/c-api.h" "$DEPS/c-api.h" 584fab7e0a2e5efc2655fcf181f5949bf2fb506fbec0994c042cdf57b3ed277b
fetch "https://github.com/k2-fsa/sherpa-onnx/releases/download/$tag/sherpa-onnx-$tag-osx-arm64-shared-no-tts-lib.tar.bz2" "$DEPS/sherpa.tar.bz2" 2862e2cbd00c5a94e1a939b48f56b9d15f3a7361535e63deb92937d1928539b5
fetch "https://raw.githubusercontent.com/Gilgamesh-J/X-ASR/838297cd47fed858e6cf72eaf5a52f948a3edd73/LICENSE" "$DEPS/LICENSE-X-ASR.txt" c71d239df91726fc519c6eb72d318ec65820627232b2f796219e87dcf35d0ab4
if [[ ! -f "$DEPS/lib/libsherpa-onnx-c-api.dylib" || ! -f "$DEPS/lib/libonnxruntime.dylib" ]]; then
  tar -xjf "$DEPS/sherpa.tar.bz2" --strip-components 1 -C "$DEPS"
fi
check 3567d114f7299d559993e536d605a6f46d7bc9d2542004accc80ee9bf5457f0b "$DEPS/lib/libonnxruntime.dylib"
check 5c25bff7285fecacdbbb0a6b7be4e9eb3240b9e234adf9f00c34823992f88505 "$DEPS/lib/libsherpa-onnx-c-api.dylib"
if [[ ! -f "$MODEL/tokens.txt" ]]; then
  if [[ -f app/model/tokens.txt ]]; then
    cp app/model/{*.onnx,tokens.txt} "$MODEL/"
  else
    zip="$DEPS/tingzi-1.0.0-win-x64.zip"
    if [[ ! -f "$zip" ]]; then
      gh release download v1.0.0 --repo Enzo19150326743/tingzi --pattern "$(basename "$zip")" --dir "$DEPS"
    fi
    check 99a5ac6c2e9d93f4c6b0a58a147dafa3eb0bf767bf49378bcf5511cc0cfda0e4 "$zip"
    unzip -joq "$zip" 'model/*.onnx' 'model/tokens.txt' -d "$MODEL"
  fi
fi
check 72f47405d3c1033bebccbef82f90071e7b4ba3e71b9c986f2b74244b25723aed "$MODEL/decoder-epoch-99-avg-1.onnx"
check 7f6aa62056efd8af9da13e0faa81cd3f284d2fb2e3b63de56fd2dfd3450910dc "$MODEL/encoder-epoch-99-avg-1.int8.onnx"
check aedb7fa697b2ab43f20499826fff7c997eea7d67db77be97769aeeeb726e63b3 "$MODEL/joiner-epoch-99-avg-1.int8.onnx"
check b818a60878b9aae978cbb8ad594acbd403d76d1af2e31ef4197c84e2dbdba27c "$MODEL/tokens.txt"
FLAGS=(-swift-version 5 -O -whole-module-optimization -target arm64-apple-macosx14.2 -module-cache-path "${SWIFT_MODULE_CACHE:-$BUILD/cache}")
compile_swift() {
  swiftc "${FLAGS[@]}" -import-objc-header "$DEPS/c-api.h" -L"$DEPS/lib" -lsherpa-onnx-c-api "$@"
}
