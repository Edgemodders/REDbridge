# Native Linux: textures and sound tools (2026-12-12)

Built by the release workflow's `linux` job into `REDbridge-<version>-linux-x64.zip` (since 2026-12-14, on the `linux-native` branch until it is merged). Results and the plan: [docs/linux.md](../../docs/linux.md), "The native build, second look".

WolvenKit's `DirectXTexNet.dll` (a managed front) loads `lib/DirectXTexNetImpl.dll` (C++/CLI, Windows-only) from its static initialiser. On Linux, this folder's `DirectXTexNetImpl.dll` takes that file's place: C# over `libdxtshim.so`, a C surface over Microsoft's DirectXTex built for Linux. WolvenKit does not change; REDbridge has a few Linux-only lines (`Program.cs`, `LinuxFixups` in `BridgeApi.Modkit.cs`).

| File | What |
|---|---|
| `dxtex/dxtshim.cpp` | The C surface over DirectXTex (load and save DDS and TGA, convert, compress, decompress, flip, mips, format queries) |
| `dxtex/Impl.cs` | `TexHelperImpl` and `ScratchImageImpl`, the members WolvenKit's texture path uses; the PNG writer (8 or 16 bits, grey or RGBA) |
| `dxtex/Wic.cs` | What WIC does on Windows: which reader and writer each file takes, DirectXTex's colour-space rules. 8-bit PNG, JPEG and BMP read with StbImageSharp; JPEG and BMP written with StbImageWriteSharp |
| `dxtex/Codecs.cs` | 16-bit PNG reading, TIFF reading and writing, the EXIF colour space of JPEG and TIFF, no dependencies |
| `dxtex/make-stubs.py` | Writes `Stubs.g.cs` from `StubGen.cs`'s output, leaving out every member marked `// impl:` in the folder's `.cs` files |
| `build-directxtex.sh` | Builds DirectXTex, DirectXMath and DirectX-Headers for Linux at pinned commits, with .NET's `sal.h` checked by its hash |
| `build.sh` | Builds the shim and the implementation into a `linux-x64` publish and takes out the Windows-only files (after `build-directxtex.sh`) |
| `build-opus-tools.sh` | Builds opus-tools' `opusenc` and `opusdec` (0.2, on libopus 1.3, from Xiph's release tarballs checked by hash) into the publish's `opus-tools/`, for `sound.importWavs` |
| `smoke.py` | A check of a Linux build that needs no game: a PNG imported as a texture, decoded back and compared, packed and read back. CI runs it |
| `dxtex/Stubs.g.cs` | Every other abstract member, refusing; made by `StubGen.cs` |
| `dxtex/StubGen.cs` | Prints the overrides from the real `DirectXTexNet.dll` (run it as a console program with the dll's path) |
| `keys-check.py` | Checks `keys.*` on the Secret Service (19 checks), in the login keyring with throwaway `redbridge-check-*` services it removes after. Needs a desktop session, so not in CI |
| `pngcmp.py` | Compares two PNGs pixel for pixel (standard library only) |

## Build (Linux)

What the workflow's `linux` job runs (needs git, curl, cmake, ninja, g++ and the .NET SDK):

```sh
tools/linux/build-directxtex.sh /tmp/dx
dotnet publish src/REDbridge/REDbridge.csproj -c Release -r linux-x64 --self-contained true -o out
tools/linux/build.sh /tmp/dx out
tools/linux/build-opus-tools.sh /tmp/opus out
python3 -I tools/linux/smoke.py out /tmp/smoke
```

The shim links libstdc++ and libgcc in and carries `libgomp.so.1` (OpenMP) beside it, found through `$ORIGIN`, so it needs only the system's C library: glibc 2.35 or newer when built on Ubuntu 22.04, as CI does (the job checks it). Building on a newer system raises that floor (glibc 2.38 and later rename some C functions).

The steps by hand, for reading: `build-directxtex.sh` clones the three Microsoft repositories, builds and installs DirectXMath and DirectX-Headers into `prefix/`, fetches `sal.h` into `prefix/include`, and builds DirectXTex without its tools, samples or Direct3D parts. `build.sh` compiles `dxtex/dxtshim.cpp` against it (standard headers before DirectXTex's: the `sal.h` stub breaks them otherwise), builds `dxtex/DirectXTexNetImpl.csproj` against the `DirectXTexNet.dll` of REDbridge's `WolvenKitVersion`, puts `DirectXTexNetImpl.dll` over `lib/DirectXTexNetImpl.dll` and `libdxtshim.so` beside `REDbridge`, and removes `lib/Ijwhost.dll`, `lib/texconv.dll`, `kraken.dll`, `wwtools.dll`, the LAME dlls, `libkraken.dylib` and opus-tools' `.exe` files.
