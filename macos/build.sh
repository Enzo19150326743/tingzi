#!/bin/bash
set -euo pipefail
source "$(dirname "$0")/bootstrap.sh"
app="$BUILD/听字.app"
mkdir -p "$app/Contents/"{MacOS,Frameworks,Resources/Model,Resources/Licenses}
cp macos/Info.plist "$app/Contents/"
cp "$MODEL/"{encoder-epoch-99-avg-1.int8.onnx,decoder-epoch-99-avg-1.onnx,joiner-epoch-99-avg-1.int8.onnx,tokens.txt} "$app/Contents/Resources/Model/"
cp docs/licenses/*.txt "$DEPS/LICENSE-X-ASR.txt" "$app/Contents/Resources/Licenses/"
cp tests/samples/q0.wav "$app/Contents/Resources/sample.wav"
cp "$DEPS/lib/"{libonnxruntime,libsherpa-onnx-c-api}.dylib "$app/Contents/Frameworks/"
for lib in "$app/Contents/Frameworks/"*.dylib; do codesign -f -s - "$lib"; done
if [[ ! -f "$BUILD/Tingzi.icns" || macos/Tools/Icon.swift -nt "$BUILD/Tingzi.icns" ]]; then
  swiftc "${FLAGS[@]}" macos/Tools/Icon.swift -o "$BUILD/icon"
  (cd "$BUILD"; ./icon; mkdir -p Tingzi.iconset
   for n in 16 32 128 256 512; do
      sips -z "$n" "$n" icon.png --out "Tingzi.iconset/icon_${n}x${n}.png" >/dev/null
      sips -z "$((2*n))" "$((2*n))" icon.png --out "Tingzi.iconset/icon_${n}x${n}@2x.png" >/dev/null
   done
   iconutil -c icns Tingzi.iconset)
fi
cp "$BUILD/Tingzi.icns" "$app/Contents/Resources/"
compile_swift macos/Sources/*.swift -Xlinker -rpath -Xlinker @executable_path/../Frameworks -o "$app/Contents/MacOS/Tingzi"
codesign --force --sign - --identifier local.zxz.tingzi "$app"
codesign --verify --strict --deep "$app"
echo "$app"
