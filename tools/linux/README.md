# Native Linux: textures (2026-12-12)

Not yet part of the release build (CI does not build it). Results and the plan: [docs/linux.md](../../docs/linux.md), "The native build, second look".

WolvenKit's `DirectXTexNet.dll` (a managed front) loads `lib/DirectXTexNetImpl.dll` (C++/CLI, Windows-only) from its static initialiser. On Linux, this folder's `DirectXTexNetImpl.dll` takes that file's place: C# over `libdxtshim.so`, a C surface over Microsoft's DirectXTex built for Linux. WolvenKit does not change; REDbridge has a few Linux-only lines (`Program.cs`, `LinuxFixups` in `BridgeApi.Modkit.cs`).

| File | What |
|---|---|
| `dxtex/dxtshim.cpp` | The C surface over DirectXTex (load and save DDS and TGA, convert, compress, decompress, flip, mips, format queries) |
| `dxtex/Impl.cs` | `TexHelperImpl` and `ScratchImageImpl`, the members WolvenKit's texture path uses; PNG written by hand as 8-bit RGBA |
| `dxtex/Wic.cs` | What WIC does on Windows: images read with StbImageSharp, PNG written by `Impl.cs`, JPEG and BMP with StbImageWriteSharp |
| `dxtex/make-stubs.py` | Writes `Stubs.g.cs` from `StubGen.cs`'s output, leaving out every member marked `// impl:` in the folder's `.cs` files |
| `build.sh` | Builds the shim and the implementation and puts them into a `linux-x64` publish (after DirectXTex is built, below) |
| `dxtex/Stubs.g.cs` | Every other abstract member, refusing; made by `StubGen.cs` |
| `dxtex/StubGen.cs` | Prints the overrides from the real `DirectXTexNet.dll` (run it as a console program with the dll's path) |
| `pngcmp.py` | Compares two PNGs pixel for pixel (standard library only) |

## Build (Linux)

```sh
# DirectXTex and its headers (MIT), CMake from pip if the system has none
git clone --depth 1 https://github.com/microsoft/DirectXTex.git
git clone --depth 1 https://github.com/microsoft/DirectXMath.git
git clone --depth 1 https://github.com/microsoft/DirectX-Headers.git
for r in DirectXMath DirectX-Headers; do cmake -S $r -B build-$r -G Ninja -DCMAKE_INSTALL_PREFIX=$PWD/prefix -DDXHEADERS_BUILD_TEST=OFF -DDXHEADERS_BUILD_GOOGLE_TEST=OFF -DBUILD_TESTING=OFF && cmake --build build-$r && cmake --install build-$r; done
curl -o prefix/include/sal.h https://raw.githubusercontent.com/dotnet/runtime/main/src/coreclr/pal/inc/rt/sal.h
cmake -S DirectXTex -B build-tex -G Ninja -DCMAKE_BUILD_TYPE=Release -DCMAKE_PREFIX_PATH=$PWD/prefix -DBUILD_TOOLS=OFF -DBUILD_SAMPLE=OFF -DBUILD_DX11=OFF -DBUILD_DX12=OFF -DCMAKE_POSITION_INDEPENDENT_CODE=ON
cmake --build build-tex

# The shim (standard headers before DirectXTex's: the sal.h stub breaks them otherwise)
g++ -std=c++17 -O2 -fPIC -shared -fopenmp -DUSING_DIRECTX_HEADERS -Iprefix/include -Iprefix/include/directx -Iprefix/include/dxguids -Iprefix/include/wsl/stubs -IDirectXTex/DirectXTex dxtex/dxtshim.cpp build-tex/lib/libDirectXTex.a -o libdxtshim.so

# The implementation, against WolvenKit's DirectXTexNet.dll from NuGet
dotnet build dxtex/DirectXTexNetImpl.csproj -c Release -o out
```

Into a `linux-x64` publish of REDbridge: `out/DirectXTexNetImpl.dll` over `lib/DirectXTexNetImpl.dll`, `libdxtshim.so` beside `REDbridge`, and `lib/Ijwhost.dll` and `lib/texconv.dll` removed.

Or, once DirectXTex is built in a folder `<dx>` as above: `tools/linux/build.sh <dx> <publish folder>`.
