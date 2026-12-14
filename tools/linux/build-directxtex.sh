#!/bin/sh
# Builds Microsoft's DirectXTex (MIT) for Linux into <work dir>, at the commits below, for build.sh.
#   tools/linux/build-directxtex.sh <work dir>
# Needs git, curl, cmake, ninja and g++. The commits are the ones the 2026-12-12 texture work and
# its in-game test (docs/linux.md) used; raise them together and run tools/linux/smoke.py after.
set -eu
DIRECTXTEX=ff64b719055b2a7fba3940f20e8e2ea330c05fc4
DIRECTXMATH=df93130cf34b844ade7edd47998ed57884369176
DIRECTX_HEADERS=bd514ce9b0c3504610e27a5d51a2f9c31063c281
# sal.h, the Windows annotation header DirectXTex includes, from .NET's PAL (MIT).
SAL_H=https://raw.githubusercontent.com/dotnet/runtime/v10.0.0/src/coreclr/pal/inc/rt/sal.h
SAL_H_SHA256=e26ee611231a859b5a800eb2e1606e7ca03b8e3981d7c98cf1ca20c89b658b68

mkdir -p "$1"
cd "$1"
fetch() { # repo commit
  if [ ! -d "$1/.git" ]; then git init -q "$1" && git -C "$1" remote add origin "https://github.com/microsoft/$1.git"; fi
  git -C "$1" fetch -q --depth 1 origin "$2"
  git -C "$1" checkout -q --detach FETCH_HEAD
}
fetch DirectXTex "$DIRECTXTEX"
fetch DirectXMath "$DIRECTXMATH"
fetch DirectX-Headers "$DIRECTX_HEADERS"

for r in DirectXMath DirectX-Headers; do
  cmake -S "$r" -B "build-$r" -G Ninja -DCMAKE_INSTALL_PREFIX="$PWD/prefix" \
    -DDXHEADERS_BUILD_TEST=OFF -DDXHEADERS_BUILD_GOOGLE_TEST=OFF -DBUILD_TESTING=OFF > /dev/null
  cmake --build "build-$r" > /dev/null
  cmake --install "build-$r" > /dev/null
done
curl -fsSL -o prefix/include/sal.h "$SAL_H"
echo "$SAL_H_SHA256  prefix/include/sal.h" | sha256sum -c --quiet

cmake -S DirectXTex -B build-tex -G Ninja -DCMAKE_BUILD_TYPE=Release -DCMAKE_PREFIX_PATH="$PWD/prefix" \
  -DBUILD_TOOLS=OFF -DBUILD_SAMPLE=OFF -DBUILD_DX11=OFF -DBUILD_DX12=OFF -DCMAKE_POSITION_INDEPENDENT_CODE=ON > /dev/null
cmake --build build-tex
echo "DirectXTex built in $PWD"
