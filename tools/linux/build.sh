#!/bin/sh
# Turns a linux-x64 publish of REDbridge into the Linux build: builds libdxtshim.so and
# DirectXTexNetImpl.dll into it, and takes out the Windows-only files.
#   tools/linux/build.sh <DirectXTex work dir, from build-directxtex.sh> <REDbridge linux-x64 publish dir>
set -eu
here=$(cd "$(dirname "$0")" && pwd)
dx=$(cd "$1" && pwd)
out=$(cd "$2" && pwd)
wk=$(sed -n 's:.*<WolvenKitVersion>\(.*\)</WolvenKitVersion>.*:\1:p' "$here/../../src/REDbridge/REDbridge.csproj")

# The shim. libstdc++ and libgcc linked in, and libgomp (OpenMP, GCC runtime library exception)
# shipped beside it and found through $ORIGIN, so the shim needs only the C library from the
# system: the build machine's glibc or newer (CI builds on Ubuntu 22.04, glibc 2.35, and checks it).
g++ -std=c++17 -O2 -fPIC -shared -fopenmp -w -DUSING_DIRECTX_HEADERS \
  -I"$dx/prefix/include" -I"$dx/prefix/include/directx" -I"$dx/prefix/include/dxguids" -I"$dx/prefix/include/wsl/stubs" -I"$dx/DirectXTex/DirectXTex" \
  "$here/dxtex/dxtshim.cpp" "$dx/build-tex/lib/libDirectXTex.a" \
  -static-libstdc++ -static-libgcc -Wl,-rpath,'$ORIGIN' -o "$out/libdxtshim.so"
cp "$(g++ -print-file-name=libgomp.so.1)" "$out/libgomp.so.1"

# The managed implementation, against the DirectXTexNet.dll of the WolvenKit REDbridge is built with.
dotnet build "$here/dxtex/DirectXTexNetImpl.csproj" -c Release -p:WolvenKitVersion="$wk" -o "$dx/impl-out" -v quiet -nologo
cp "$dx/impl-out/DirectXTexNetImpl.dll" "$out/lib/DirectXTexNetImpl.dll"

# Windows-only: the C++/CLI texture host and its texconv, the Windows natives (Linux uses
# libkraken.so and libwwtools.so), LAME for NAudio, macOS's Kraken, and opus-tools' .exe files
# (sound import on Linux is not built yet, docs/linux.md).
rm -f "$out/lib/Ijwhost.dll" "$out/lib/texconv.dll" "$out/kraken.dll" "$out/wwtools.dll" \
  "$out/libmp3lame.32.dll" "$out/libmp3lame.64.dll" "$out/libkraken.dylib" "$out"/opus-tools/*.exe
rmdir "$out/opus-tools" 2>/dev/null || true
echo "built into $out"
