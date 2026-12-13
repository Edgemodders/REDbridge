#!/bin/sh
# Builds libdxtshim.so and DirectXTexNetImpl.dll and puts them into a linux-x64 publish of REDbridge.
#   tools/linux/build.sh <DirectXTex work dir, see README> <REDbridge linux-x64 publish dir>
set -eu
here=$(cd "$(dirname "$0")" && pwd)
dx=$1
out=$2
g++ -std=c++17 -O2 -fPIC -shared -fopenmp -DUSING_DIRECTX_HEADERS \
  -I"$dx/prefix/include" -I"$dx/prefix/include/directx" -I"$dx/prefix/include/dxguids" -I"$dx/prefix/include/wsl/stubs" -I"$dx/DirectXTex/DirectXTex" \
  "$here/dxtex/dxtshim.cpp" "$dx/build-tex/lib/libDirectXTex.a" -o "$out/libdxtshim.so"
dotnet build "$here/dxtex/DirectXTexNetImpl.csproj" -c Release -o "$dx/impl-out" -v quiet -nologo
cp "$dx/impl-out/DirectXTexNetImpl.dll" "$out/lib/DirectXTexNetImpl.dll"
rm -f "$out/lib/Ijwhost.dll" "$out/lib/texconv.dll"
echo "built into $out"
