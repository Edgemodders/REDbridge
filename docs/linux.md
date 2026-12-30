---
title: Linux
---

# REDbridge on Linux

**Status: the Proton route for REDnode in the game (the owner, 2026-12-05); a native build for EDGEkit reopened on 2026-12-12 ([second look](#the-native-build-second-look-2026-12-12)).** Linux runs the Windows build under Proton or Wine ([below](#proton-the-windows-build-under-wine)). REDbridge's side shipped in 0.22.0 (the self-contained zip), and REDnode's Get REDbridge passed under Proton in the game on 2026-11-30. Still untested: the items under "Not yet tried" below. REDcode and EDGEdeck starting REDbridge on Linux is their own work, asked for through `request` issues when the owner wants it. The native build (L1 to L3) is the fallback, only if Linux is wanted for automated checks or servers.

The owner wanted Linux support (2026-11-06). A spike that day found that most of a native Linux build runs with no code changes, and textures are the blocker.

## Proton: the Windows build under Wine

**Decided 2026-11-29: try this first.** One Windows build for every client, run under Wine on Linux:

- REDnode runs inside the game, so under Proton it already starts `REDbridge.exe` in the game's Wine prefix.
- REDcode and EDGEdeck are TypeScript in VS Code, which runs natively on Linux. Only REDbridge would run under Wine, started by them through Proton's `wine`.
- DirectXTexNet runs under Wine 11 and Proton 11 (below): textures to and from PNG and `.xbm` work, with no L2. The whole probe passes under both against the game. Not yet checked: the game loading what it makes.

### The self-contained build

`REDbridge-<version>-win-x64-selfcontained.zip`: `dotnet publish -r win-x64 --self-contained true`, with .NET inside, so no .NET 10 has to be installed in a prefix. Built beside the usual zip in `build.yml` and `release.yml` (job `selfcontained`). **Since 2026-11-29 (the owner's go) a release carries both zips:** `release.yml`'s `release` job waits for both builds and attaches both. Its name must not end in `win-x64.zip`: REDcode (`bridgeUpdater.ts`), EDGEdeck and REDnode on Windows (`bridge-install.js`) take the first release asset matching `/win-x64\.zip$/`; REDnode under Proton takes `/win-x64-selfcontained\.zip$/` (REDnode's `proton` branch).

What it holds beyond the usual zip (0.21.0, built on Linux): 270 files and 168 MB unpacked against 104 files and 122 MB. The extra 189 files (about 101 MB) are the .NET 10 runtime: its engine (`coreclr.dll`, `clrjit.dll`, `hostfxr.dll`, `hostpolicy.dll`, `System.Private.CoreLib.dll` and the rest), 165 `System.*` and 6 `Microsoft.*` libraries, and `msquic.dll`. The usual zip's SQLite builds for 21 other platforms (`runtimes/`) are left out; the Windows x64 SQLite and ClearScript V8 sit at the root.

### Which prefix

The game's own Proton prefix, `steamapps/compatdata/1091500/pfx`, run with Proton's `wine` and `WINEPREFIX` set to it. Then REDbridge started from VS Code and the one REDnode starts in the game share one `%LOCALAPPDATA%\REDnode\bridge` install, one key store (`%APPDATA%\Edgemodders\keys`) and one sector cache (`%LOCALAPPDATA%\REDbridge\cache`).

### Paths

Every prefix maps `Z:` to `/`, so `Z:\home\you\proj` is `/home/you/proj`. A client on Linux would translate disk paths only (depot paths such as `base\...` stay as they are):

| Direction | Change |
|---|---|
| To REDbridge | Put `Z:` before the Linux path. .NET under Wine should take forward slashes (`Z:/home/you/proj`); with REDbridge's working folder on `Z:`, a plain `/home/you/proj` may resolve there too. Both unverified |
| From REDbridge | Drop `Z:` and turn `\` into `/` |

Extra drive letters (a symlink in `<prefix>/dosdevices/`, such as `g:` to the game folder) are a fallback only if long `Z:\` paths or Windows-layout checks cause trouble.

### What the clients would need (REDcode, as read on 2026-11-29)

| Where | Now | Under Wine |
|---|---|---|
| `bridgeClient.ts` spawn | Starts `REDbridge.exe` | Start it through Proton's `wine` with `WINEPREFIX`; translate paths |
| `bridgeUpdater.ts` unzip | PowerShell `Expand-Archive` | An unzip that works on Linux |
| `bridgeUpdater.ts` running bridges | `Get-CimInstance`; already skipped off Windows | Unchanged |
| `bridgeUpdater.ts` .NET check | `dotnet --list-runtimes` | Not needed with the self-contained build |
| `library.ts` game version | PowerShell `VersionInfo` | Another way, or the fallback |
| `gameView.ts` | Windows only already | Unchanged |

EDGEdeck and REDnode's install code have not been read for this yet.

### Checks to run under Proton

1. The self-contained `REDbridge.exe` starts in the game's prefix and answers `bridge.info`.
2. `texture.*` and image imports (DirectXTexNet under Wine).
3. `tools/linux-check.py` or the probe through Wine against the Steam install, compared with Windows.
4. Disk paths: `Z:\...`, `Z:/...` and plain `/...` in and out.
5. `project.pack`'s archive loads in the game under Proton.
6. `sound.importWavs` (`opusenc.exe` under Wine).
7. `keys.*` with `--keys` (Wine's DPAPI).
8. REDnode's **Get REDbridge** installs into the prefix.

### First run under Wine (2026-11-29)

| | |
|---|---|
| Build | REDbridge 0.21.0 (the `proton` branch), `dotnet publish -c Release -r win-x64 --self-contained true` **on Linux** (.NET SDK 10.0.404), 168 MB, every file the Windows build check lists present |
| Wine | 11.0, the Flatpak `org.winehq.Wine` `stable-26.08`, its own prefix, nothing installed in it |
| Check | `tools/wine-check.py`, no game |

| Method | Under Wine |
|---|---|
| Start, `bridge.info` | Works: 6 s the first time (the prefix is made), 1.2 s after |
| `hash.fnv1a64` | Works, the same hash as Python's FNV-1a 64 |
| `texture.imageToPng` (TGA and PNG in) | **Works.** It goes through WolvenKit's `RedImage` and DirectXTexNet, the type that failed on native Linux |
| Paths | `Z:\...`, `Z:/...` and a plain `/mnt/...` all work in; answers come back as `Z:\...` |
| `project.import` of a PNG with `color`, `normal`, `grayscale` | **Works:** `.xbm` files with `TCM_QualityColor`, `TCM_Normalmap`, `TCM_QualityR` and mipmaps |
| `texture.fileToPng` of those `.xbm` files, `cr2w.fileToJson` | Work |
| `project.pack` of the `.xbm` files, `archive.openMod` of the archive | Work: 3 files listed back with their names |
| `keys.set`, `keys.get` with `--keys` (scratch store) | Work. The file holds Wine's DPAPI blob (`Wine Crypt3` in its header), so a key stored under Wine reads only under Wine, not on Windows |

The log says "Oodle couldn't be loaded. Using Kraken.dll instead" at each pack: with no game folder there is no game Oodle. Whether a game folder under Wine gives Oodle is unverified.

### The probe against the game, under Wine and under Proton (2026-11-29)

The game (Steam build 26161058, game 2.5) installed through the Steam Flatpak. `tools/probe.py` ran in full, exit 0, with the same build as above:

| | Wine 11.0 Flatpak, its own prefix | Proton Experimental 11.0 (20261123b), the game's prefix |
|---|---|---|
| Result | Passed, 68.4 s | Passed, 109.1 s |
| Game loaded | 57 archives, 592,071 files in 5.4 s, **the game's Oodle** (no Kraken) | The same |
| TweakDB | 14.8 s | 14.4 s |
| Exports | Real folders: no file name with a backslash in 46 files (the native build's L1 fault does not happen) | The same |

The last Windows probe took 52.5 s. Everything in the probe passed: archives, CR2W round trips, documents, `texture.toPng`, texture imports with every preset, mesh info, sector find, nodes and build (V's door with its proxy, 39 s the first time, then cached in the prefix's `%LOCALAPPDATA%\REDbridge\cache`), TweakDB, on-screen texts and spoken lines, mesh, entity and animation exports, `.anims` imports, `anims.sync`.

The probe needed two changes, both a client's work on Linux, not the bridge's: answers' `Z:\...` paths turned back into Linux paths (`from_wine`), and project-relative answers such as `source\resources\probe.archive.xl` joined with `/` (`local`). REDcode and EDGEdeck need the same two.

### Starting REDbridge with Proton

Proton Experimental 11's wine needs glibc 2.38, and the dev PC's Pop!_OS 22.04 has 2.35. Do not upgrade the system glibc. What was tried:

| How | Result |
|---|---|
| `proton run REDbridge.exe` on the host | `GLIBC_2.38 not found` |
| Steam Linux Runtime 4's `_v2-entry-point --verb=run -- proton run REDbridge.exe`, in the Steam Flatpak | Starts, but no answer: `proton run` goes through Proton's `steam.exe` (unverified that it drops stdio, but nothing came back), and the bridge hung |
| `_v2-entry-point --verb=run -- <Proton>/files/bin/wine REDbridge.exe` | Starts and loads the game, then stdin is closed at once ("Client disconnected"): the runtime's container, started from the Flatpak, passes no stdin |
| **Proton's wine in the Steam Flatpak, no runtime container** | **Works.** The Flatpak's runtime has glibc 2.44 |

```sh
S=~/.var/app/com.valvesoftware.Steam/.local/share/Steam
flatpak run --env=WINEPREFIX="$S/steamapps/compatdata/1091500/pfx" --env=WINEDEBUG=-all \
  --cwd=<bridge dir> --command="$S/steamapps/common/Proton - Experimental/files/bin/wine" \
  com.valvesoftware.Steam <bridge dir>/REDbridge.exe [--game <Linux path>]
```

The Steam Flatpak sees `/mnt` and its own folders. A bridge or project elsewhere needs `flatpak override --user --filesystem=<path> com.valvesoftware.Steam`. With Steam installed natively rather than as a Flatpak, the same command without `flatpak run` should need a host glibc of 2.38 or later, or Steam Linux Runtime with stdin; unverified.

**Not yet tried:** `sound.importWavs`, a mesh export with materials and their images (the probe exports with `meshMaterials: false`), the game loading an archive or a texture made under Wine or Proton, REDnode's Get REDbridge inside the prefix, and the bridge running while the game runs in the same prefix. Under Wine and Proton textures work, so L2 is not needed for this route.

**On the Linux dev PC (2026-11-29), before the run above:** no Wine, no .NET SDK (both since installed, see [dev setup](dev-setup.html), section 7). Steam is the Flatpak (`~/.var/app/com.valvesoftware.Steam`); its library has `Cyberpunk 2077` and `Proton - Experimental` folders and a `compatdata/1091500` prefix, but all three were empty, so the game and Proton are not downloaded.

## The native build, second look (2026-12-12)

The owner asked again (2026-12-12): can REDbridge run natively on Linux, as a separate version if it must break something, so that EDGEkit works fully on Linux? Measured on the Linux dev PC with the game installed (Steam build 27201887, newer than the 26161058 of the runs above), not WSL. Both builds ran from main (0.23.0, WolvenKit 10.0.0-beta.1): a native `linux-x64` self-contained build, and the Windows self-contained build under the Wine Flatpak as the reference. Each ran a scratch copy of the probe whose assertions report and carry on, and a scratch check of what the probe leaves out.

**Verdict: possible, with no WolvenKit fork.** Everything but textures, sound import and keys already works natively or needs small path fixes. Textures have a clean way in (below). Two things stay Windows-only by nature: `window.*` (REDcode's Game view) and DPAPI keys, which need a Linux key backend.

| Area | Native Linux | Windows build under Wine |
|---|---|---|
| Start, archives (57, 592,108 files), hashes, TweakDB, `loc.*`, `mesh.*`, `sector.find`, `sector.nodes`, documents, `cr2w.*` | Pass | Pass |
| `anims.*`, `.anims` import and export, rigged and entity mesh exports | Pass | Pass |
| `sector.build` | **Two path bugs**, fixed on `linux-native` (below) | Pass |
| A resaved sector | Same JSON, **different size**: WolvenKit compresses with Kraken when the game's Oodle DLL cannot load ("Oodle couldn't be loaded. Using Kraken.dll instead") | Same size |
| `project.pack`, read back with `archive.openMod` | Pass (Kraken). The game loads it (textures, 2026-12-14) | Pass |
| `texture.toPng`, `texture.fileToPng` | Fail: `The type initializer for 'DirectXTexNet.TexHelper' threw an exception` | Pass (same PNG from both) |
| `texture.imageToPng`, `project.import` of a PNG | Fail: `[RedImage] ... contains invalid data` | Pass |
| `project.export` of an `.xbm` | **Answers success and writes nothing** | Pass |
| `project.export` of a mesh with materials | 23 files, **0 images**, 21 files named with `\` | 104 files, 79 images |
| `sound.importWavs` | Cannot run: WolvenKit ships `opusenc.exe` and `opusdec.exe` only | Not run |
| `keys.*` (with `--keys`) | Refused clearly: "Shared keys are kept with Windows DPAPI: set the environment variable instead". **Since 2026-12-14 the Secret Service** ([Keys](#keys-2026-12-14)) | Pass (earlier) |
| `window.*` | Windows-only (UI Automation, Win32 windows). Since 2026-12-14 a clear refusal, checked before `--windows` | n/a |

The V's door checks failed in both builds: the game update moved entry 288 (now a `worldCookedStaticMeshNode`). The probe needs the door's new entry; not a Linux matter.

### Paths

Depot paths (`base\...`) and disk paths were mixed through `Path.Combine` in places, which on Linux joins with `/`. **Audited on 2026-12-14** (`linux-native`): every path call in the 25 source files (139 lines). `Paths.cs` holds the rules:

| Helper | What | Used by |
|---|---|---|
| `Paths.Disk` | A disk path from a client; off Windows `\` is taken as a separator (a `\` in a Linux file name is never wanted here). No change on Windows | Every method parameter that names a file or folder: `--game`, `archive.load`, `extract`/`extractMany`/`extractFromMod` outputs, `openMod`, `cr2w.*` files, `texture.*`, `project.pack`/`import`/`export`, `sound.importWavs`, `sector.build`/`find`, every `loc.*` `projectDir`, `archive`/`root` (mesh, sector), the disk branch of `anims.sync`'s `path`, an `.anims` import's `template` and `rig` |
| `Paths.Under` | A depot path as a file under a folder | `sector.build`'s sector, block and stale-bake files, `root` lookups, a project's `.xl` localization files, a `rig` under `archiveDir` |
| `Paths.FindUnder` | The same, finding a file whose name differs only in case off Windows (depot paths ignore case, Linux file names do not) | `root` lookups (mesh.info, sector.build, sector.nodes) |

Left as they are, checked: depot paths built with `\` (sector, loc and subtitle `.xl` entries), hashes taken after `/` becomes `\`, and WolvenKit's backslash file names, which `LinuxFixups` moves (textures, above). Relative disk paths the bridge answers (`project.import`'s and `export`'s files, `loc.*`'s `file` and `xl`, a mod `.xl`'s name in `sector.find`) use the system's separator, `/` on Linux. A client must not take them as depot paths. Checked natively: a `\`-joined `outFile` for `archive.extract` and `texture.toPng`, and `mesh.info` on a loose `Redbridge_Probe/Crate_Copy.mesh` asked for as `redbridge_probe\crate_copy.mesh`. The whole probe passed natively (only the Kraken size check soft-failing) and with the Windows build under Wine (all pass).

### Textures: a replacement for DirectXTexNet's implementation

WolvenKit uses DirectXTex in five files of `WolvenKit.Common` only (`RedImage.cs`, `RedImage.Lut.cs`, `DDS/DDSUtils.cs`, `DDS/Texconv.cs`, `Extensions/TexHelperExtensions.cs`), about 40 distinct calls: format queries (`IsCompressed`, `IsSRGB`, `BitsPerPixel`, `ComputePitch`), DDS and TGA load and save, `Convert`, `Compress`, `Decompress`, `FlipRotate`, `CopyRectangle`, `Initialize2D`, `MakeSRGB`/`MakeLinear`, and WIC load and save (PNG, JPEG and the like) with `GetWICCodec`. Modkit reaches textures only through those.

DirectXTexNet (MIT, github.com/deng0/DirectXTexNet) is two parts. `DirectXTexNet.dll` (22 KB, managed, any platform) holds the API as abstract classes (`TexHelper`, 113 abstract members, and `ScratchImage`) and loads the class `DirectXTexNet.TexHelperImpl` from a file named `DirectXTexNetImpl.dll` with `AssemblyLoadContext.LoadFromAssemblyPath`; `TexHelper.LoadInstanceFrom(path)` is public. `DirectXTexNetImpl.dll` is C++/CLI and Windows-only. So a Linux build can keep WolvenKit and the managed front as they are and ship its own `DirectXTexNetImpl.dll`: managed C#, `TexHelperImpl` and a `ScratchImage`, backed by

- Microsoft's DirectXTex (MIT) built for Linux, through a small C shim. Its CMake has a non-Windows path (DirectXMath and DirectX-Headers as packages, no WIC); BC1 to BC7 compression runs on the CPU. **Built on the Linux dev PC on 2026-12-12** (DirectXTex of 2026-12-10, g++ 11, OpenMP, 5 s; DirectXMath needs the `sal.h` stub from dotnet/runtime, MIT; the C++ standard headers go before DirectXTex's, since the stub's macros break them when included after). A scratch C++ check on a 512 x 512 image with 10 mips: BC1 66 ms (44.7 dB), BC3 53 ms (44.7 dB), BC5 52 ms, BC7 4.9 s (56.2 dB), each saved to DDS in memory, loaded back with its 10 mips and decompressed; TGA round trip exact; sRGB conversion and flips work. BC7 on the CPU is slow; whether WolvenKit's Windows path is faster is unverified;
- a managed codec for what WIC does on Windows (PNG first; JPEG, BMP and TIFF as WolvenKit's import accepts them); candidates StbImageSharp/StbImageWriteSharp or ImageSharp, licenses to check.

Only the ~40 calls WolvenKit makes need real bodies; the rest can refuse. Checked against the Windows build under Wine on the same PC, file for file (PNG pixels, `.xbm` and DDS bytes, mesh exports' images). This also fixes images in mesh exports, which go through `RedImage`.

### The texture spike (2026-12-12)

Built on the `linux-native` branch, code in [tools/linux](https://github.com/Edgemodders/REDbridge/tree/linux-native/tools/linux): a managed `DirectXTexNetImpl.dll` (`TexHelperImpl` and `ScratchImageImpl`: 49 members written, the other 63 generated to refuse) over `libdxtshim.so` (36 C functions over DirectXTex). **No change to WolvenKit or to REDbridge's code:** WolvenKit's `DirectXTexNet.dll` loads `lib/DirectXTexNetImpl.dll` in its static initialiser (an explicit `LoadInstanceFrom` comes too late, since calling it runs that initialiser first), so the Linux build only puts its own file there.

Run natively against the game, compared with the Windows build under Wine (`tools/linux/pngcmp.py`):

| | Native, with the spike |
|---|---|
| `texture.toPng`, `texture.fileToPng` (a 512 x 512 BC normal map) | Pass; **all 262,144 pixels identical** to the Windows build's |
| `project.export` of an `.xbm` | Pass; identical pixels |
| Mesh export with materials | 17 images: every multilayer mask (`masksset_0` to `_15`) and the default, identical pixels. **The 62 `.xbm` textures are missing**: WolvenKit's `Uncook.UncookXBM` saves through `Texconv.ConvertFromDdsAndSave`, which throws `NotImplementedException` off Windows (below) |
| `texture.imageToPng`, `project.import` of a PNG | Not in the spike: reading PNG (WIC's part on Windows) is not written yet |

**WolvenKit's own Windows checks.** `WolvenKit.Common/DDS/Texconv.cs` guards eight functions with `RuntimeInformation.IsOSPlatform(OSPlatform.Windows)` and throws otherwise (`GetMetadataFromTGAFile`, `GetMetadataFromDDSFile`, `GetMetadataFromDDSMemory`, `ComputeRowPitch`, `ComputeSlicePitch`, `ConvertFromDdsAndSave`, `ConvertFromDds`, `ConvertToDds`); their bodies call `TexHelper` only, so with an implementation loaded the guards are all that stops them. `Uncook.UncookInkAtlas` returns false off Windows. Of these, only `ConvertFromDdsAndSave` is called (by `UncookXBM`, so by every texture in a mesh export with materials, and WolvenKit's own `.xbm` export). Ways round, best first: a pull request to WolvenKit removing the guards (small, and right for WolvenKit too); meanwhile REDbridge exporting the material textures itself after the mesh export (its `.xbm` path works); a runtime patch of the method (Harmony) as a last resort.

### Textures after the spike (2026-12-12)

Built the same day on `linux-native`. The whole probe and the scratch check of the rest now pass natively, textures included. The only failure left is the Kraken size check (above). The Windows build from the same commit still passes the whole probe under Wine.

- **Image reading and writing (WIC's part):** `tools/linux/dxtex/Wic.cs`. It reads with StbImageSharp (PNG, JPEG, BMP, TGA, GIF, PSD; public domain or MIT) and writes PNG itself (sRGB chunk, or gAMA 1.0 for linear, as DirectXTex's WIC code). JPEG and BMP are written with StbImageWriteSharp; TIFF and the other codecs refuse. sRGB is read from the PNG's sRGB chunk or gAMA 45455, as WIC does. (Since 2026-12-14 TIFF, 16-bit PNG and the EXIF colour space too: [the gaps closed](#texture-gaps-closed-2026-12-14).) The Linux `REDbridge.csproj` references both packages (only for `linux-x64`), since an assembly loaded from `lib/` resolves its dependencies from REDbridge's own list.
- **Conversions through WIC:** WolvenKit converts with `TEX_FILTER_FORCE_WIC`, and WIC knows no sRGB, so on Windows a conversion between an sRGB format and a linear one only relabels the pixels. DirectXTex's own conversion changes the values instead (the first native import came out with 128 turned into 188). The shim's `dxt_convert_wic` copies WIC: it converts as if both formats were linear and relabels.
- **GPU compression:** `RedImage.Compress` asks Direct3D 11 for the GPU, and on Linux loading `d3d11.dll` throws. `Program.cs` sets WolvenKit's own `s_deviceNotSupported` switch off Windows, so BC6H and BC7 go to DirectXTex's CPU path.
- **The guard on `ConvertFromDdsAndSave`, without patching WolvenKit:** off Windows, `project.export` asks WolvenKit for DDS (which needs no conversion). Afterwards `LinuxFixups` in `BridgeApi.Modkit.cs` converts the new DDS files to the format asked for through `RedImage`, as `ConvertFromDdsAndSave` does on Windows. It does the same for a single `.xbm` export.
- **File names with `\`:** WolvenKit joins depot paths to folders (`MlmaskTools`' layer folders, the material files). `LinuxFixups` moves each file where Windows would have put it, and rewrites the `.masklist` lines the same way.
- **Paths in `sector.build`'s stale-bake removal**, fixed with the other two (above).

Compared with the Windows build under Wine on the same PC:

| | Native | Notes |
|---|---|---|
| `project.import` of the probe's 256 x 256 gradient PNG, preset `color` | Same setup (group, compression, gamma, mips). Decoded: 38,030 of 65,536 pixels identical, none more than 2 apart | BC7 from DirectXTex on the CPU against the GPU encoder under Wine. The `.xbm` is 6,597 bytes against 5,222 (Kraken and the encoder) |
| Mesh export with materials (`s1_001_wa_boot__dawn.mesh`, PNG) | **104 files at the same 104 paths**. 79 images: 67 identical, 12 within 2 per channel. GLB byte-identical. Both `.masklist` files identical | The 21 JSON files differ only in `MaterialRepo` (the folder), `ExportedDateTime` and line endings (LF on Linux) |
| `texture.imageToPng`, `.xbm` export | Pass | |

Left for textures: JPEG's EXIF sRGB flag and 16-bit PNG (read as 8-bit), TIFF writing. All closed on 2026-12-14 (below).

### In game (2026-12-14)

**Passed: the game loads a natively built, Kraken-compressed archive and shows its textures.** Built on the laptop with the native linux-x64 build (`bin/linux-test/make-testmod2.py`, git-ignored): five main-menu textures extracted, recoloured into magenta and cyan stripes, imported with `project.import` (TEXG_Generic_UI, DXTAlpha or QualityColor, gamma) and packed with `project.pack` into one 3.1 MB archive, all through Kraken ("Oodle couldn't be loaded"). Played in game 2.51 under Proton Experimental (Steam Flatpak), with RED4ext 1.32.0, Codeware 1.22.0, ArchiveXL 1.29.0, TweakXL 1.13.0, redscript 0.5.32 and REDnode 0.97.0.

| What | Result |
|---|---|
| `menu_background_pl` (4K, 1080p and 720p copies) | **Striped in game** (the owner): the main menu background and its update thumbnails |
| `expansion_logo` (4K and 1080p copies) | Unchanged in game. A first build replaced only the 4K copy; the game picks a copy by resolution (1920 x 1200 here uses `_1080p`). The second build replaced both, and the white "Phantom Liberty" text still showed, so that text is drawn from somewhere else (not looked for). The atlas holds the Phantom Liberty purchase panel (QR code, Songbird), which a player who owns the expansion may never see |

So the native texture path (decode, import with DirectXTex on the CPU, pack with Kraken) gives files the game uses. Not checked in game: a natively resaved CR2W file other than a texture (such as a `sector.build` sector).

### Sound import (2026-12-14)

`sound.importWavs` runs `opusenc` and `opusdec`. WolvenKit ships only Windows `.exe` files (opus-tools 0.2 on libopus 1.3-rc2), so the Linux zip carries its own: `tools/linux/build-opus-tools.sh` builds opus-tools 0.2 on libopus 1.3, libopusenc 0.2.1, opusfile 0.12 and libogg 1.3.5 (Xiph release tarballs, checked by SHA-256) into `opus-tools/`, the libraries linked in, needing only the system's C library. opusinfo (GPL-2.0) is not built. The bridge takes `opus-tools/opusenc` beside it, else, off Windows, `opusenc` on `PATH` (a distribution's opus-tools package). If the zip's two lost their exec bits (an extension that unzips without the zip's permissions and makes only `REDbridge` executable), the bridge sets them again before running them (2026-12-29). Arguments now go as a list rather than one quoted string.

The audit missed one path here: the sound banks' folder was `Path.Combine(archiveDir, @"base\sound\soundbanks")`, one folder named with backslashes on Linux. Now `Paths.Under`.

The probe got a sound import step (both platforms): the first sound in the game's `sfx_container.opusinfo` replaced by a half-second 440 Hz tone, the index read back.

| | Linux (native) | Windows build under Wine |
|---|---|---|
| `sound.importWavs` of sound 331177022 | Pass, 0.11 s | Pass, 1.08 s |
| Decoded length in the index | 44,196 bytes | 44,196 bytes |
| `sfx_container.opusinfo` | Same except the moved sound's stream length and the offsets after it in its pack | |
| The Opus stream | 21 bytes longer: the vendor tag says `libopus 1.3, libopusenc 0.2.1` against `libopus 1.3-rc2, libopusenc 0.2` | |

Unverified in game: that the game plays a sound imported on Linux (the same hand test as on Windows, EDGEwave's).

### Texture gaps closed (2026-12-14)

Three gaps were listed. A fourth turned up: StbImageSharp reads no TIFF, so a `.tiff` import and `texture.imageToPng` of one failed on Linux, not only TIFF writing. `tools/linux/dxtex/Codecs.cs` (no dependencies) now does what WIC does for DirectXTex, by DirectXTex's own rules (`DirectXTexWIC.cpp`):

| | Linux now | As on Windows |
|---|---|---|
| 16-bit PNG | Grey as `R16_UNORM`, anything else (grey and alpha, RGB, RGBA, a tRNS colour) as `R16G16B16A16_UNORM`; interlaced too | WIC's 16bppGray and 64bppRGBA |
| TIFF reading | First image; 8 or 16 bits; strips or tiles; none, LZW, Deflate, PackBits; horizontal prediction; either byte order; grey, grey and alpha, RGB, RGBA, 8-bit palette. Refused with a message: floating point, CMYK, YCbCr, 1-bit, separate planes, BigTIFF | WIC reads more (floating point, CMYK) |
| TIFF writing | Baseline, uncompressed, one strip; grey or RGBA at 8 or 16 bits; alpha kept | WIC's encoder |
| PNG writing | Grey stays grey, 16 bits stay 16 (was always 8-bit RGBA) | The same |
| EXIF colour space (tag 40961) | Read from JPEG (APP1) and TIFF: 1 is sRGB, another value linear, none leaves it to `DEFAULT_SRGB`; written into JPEG and TIFF for an sRGB image | The same |

**And a Linux bug in export:** `project.export` of an `.xbm` with `textureFormat` wrote PNG whatever was asked. The Linux branch (WolvenKit writes DDS off Windows, REDbridge converts it after) picked the mesh material format whenever `withMaterials` was set, which it is by default. It now picks the material format only for a `.mesh`.

**Checks (Linux laptop):**

- 19 test images through both builds, the Windows one under Wine as the reference (Wine's WIC): 16-bit PNGs (grey, RGB, grey and alpha, RGB with tRNS, RGBA interlaced); TIFFs (RGB none, RGBA LZW, RGB Deflate, RGBA PackBits, RGB LZW with prediction, grey LZW, palette, 16-bit grey Deflate; written by hand: big-endian 16-bit RGB in 32x32 tiles with Deflate and prediction, big-endian strips with PackBits); JPEGs with EXIF sRGB, uncalibrated and none. `texture.imageToPng`: **identical pixels, bit depth and channels on every PNG and TIFF**; JPEG within 3 (the two decoders, as before). `project.import` then `texture.fileToPng`: each build as near the source as the other (BC7 from the two builds differs by up to 26 on these test images; palette 22 on Linux, 35 under Wine).
- Exports of one texture as PNG, TIFF, JPEG and BMP: all four formats now; pixels within 9 of Wine's. Wine's TIFF and BMP drop the alpha; Linux keeps it, as DirectXTex asks of Windows (BMP's V5 header; WIC's TIFF encoder takes RGBA). Unverified on a real Windows PC.
- Wine's WIC writes no `sRGB`/`gAMA` chunk and no EXIF, so the colour-space chunks and tags follow DirectXTex's source, not Wine: the JPEG with EXIF sRGB came out with an `sRGB` chunk, the uncalibrated and plain ones with `gAMA` 1.0.
- A round trip of every writer through DirectXTexNet's API (R16, R16G16B16A16, R8, R8G8B8A8 sRGB, as TIFF and PNG, read back): identical pixels and formats; PIL reads every TIFF, and the sRGB one has ColorSpace 1.
- The smoke check (CI) adds a 16-bit interlaced PNG and the big-endian tiled 16-bit TIFF, both read back sample for sample. The full probe against game 2.51: exit 0, 61.9 s, only the known Kraken size soft fail.

### Keys (2026-12-14)

DPAPI is Windows only, so on Linux `keys.*` keep each key in the desktop's **Secret Service**: GNOME Keyring (Pop!_OS, Ubuntu, Fedora) or KWallet 5.97 and later, the store browsers and VS Code use on Linux. Encrypted at rest with the login password and unlocked at login, as DPAPI is. `SecretService.cs` calls libsecret (`libsecret-1.so.0`, on every GNOME and KDE desktop) through its non-variadic calls, since .NET cannot call C varargs on Linux. One item per service in the login keyring, labelled `Edgemodders key: <name>`, with the attributes `xdg:schema = org.edgemodders.Key` and `service = <id>`, so a modder can set one with no tool:

    secret-tool store --label='Edgemodders key: gemini' xdg:schema org.edgemodders.Key service gemini

(`secret-tool` is in the `libsecret-tools` package.) Unchanged from Windows: the environment variable wins, `used-by.json` in the keys folder (`~/.config/Edgemodders/keys` on Linux, or `EDGEMODDERS_KEYS_DIR`), the answers' shapes. A key from the store still answers `source: "file"`, meaning the shared store, so REDcode's Keys view needs no change; `unreadable` is always false on Linux. No cache: each read is one D-Bus call, so a key another tool sets is seen at once. With no Secret Service (a bare window manager, a server), the methods answer an error that says to set the environment variable.

Not shared with the game's Proton prefix: REDnode in the game keeps its keys with Wine's DPAPI inside the prefix (`keys.mjs`), a separate store. The environment variables reach both.

`tools/linux/keys-check.py` ran on the Linux laptop (GNOME Keyring 40, libsecret 0.20.5): 19 of 19 passed (refused without `--keys`; set, get, info, list, replace, delete; another REDbridge reading and setting the same key; the variable winning; bad keys and ids refused; nothing left behind). A check over D-Bus outside libsecret found one item per service with both attributes and the label, and none after delete. The Windows build compiles unchanged; its file code is the same.

### What a native Linux version takes

| Piece | Work | Estimate (rough) |
|---|---|---|
| Spike: one `.xbm` to PNG through a Linux `DirectXTexNetImpl.dll` | **Done 2026-12-12**: identical pixels (above) | done |
| Textures: image reading, import, WolvenKit's guard, the comparison | **Done 2026-12-12** (above) | done |
| Textures: CI building `libdxtshim.so` | **Done 2026-12-14**: the release workflow's `linux` job (below) | done |
| Textures: the small gaps left (JPEG EXIF sRGB, 16-bit PNG, TIFF writing) | **Done 2026-12-14** ([the gaps closed](#texture-gaps-closed-2026-12-14)); TIFF reading was missing too, and a Linux export ignored `textureFormat` | done |
| Paths: the depot/disk helper, the audit, `\` from clients | **Done 2026-12-14** (`Paths.cs`, [Paths](#paths)) | done |
| Sound import: Linux `opusenc`/`opusdec` (opus-tools, BSD), shipped or from the system | **Done 2026-12-14** ([Sound import](#sound-import-2026-12-14)) | done |
| Keys: a Linux backend (Secret Service through `secret-tool`/libsecret, or a file the user owns) readable by the other tools' Linux key code | **Done 2026-12-14**: the Secret Service through libsecret ([Keys](#keys-2026-12-14)) | done |
| Release: a `REDbridge-<version>-linux-x64.zip` with `REDbridge` at its root; clients choose by platform | **Built 2026-12-14** on `linux-native`: the release workflow's `linux` job (Ubuntu 22.04) builds DirectXTex at pinned commits (`tools/linux/build-directxtex.sh`), publishes self-contained (.NET inside, 69 MB zipped), runs `tools/linux/build.sh`, checks the files and the shim's glibc (2.35 at most), runs `tools/linux/smoke.py` (no game) and zips. Each release attaches it once the branch is merged. First run 49347022387 (2026-12-14) passed; its zip, unpacked on the Linux laptop (Pop!_OS 22.04), passed the smoke check and the whole probe against game 2.51 (63.7 s, only the known Kraken size check soft-failing). No change for Windows clients; no client fetches it yet | done |
| `window.*`: refuse on Linux with a clear message | **Done 2026-12-14**: all five answer "for Windows only ... Run the game in its own window", with or without `--windows` (which logs a warning off Windows); the smoke check tests it. REDcode's Game view stays Windows-only (docking another app's window is X11-only on Linux, not Wayland) | done |
| Does the game load Kraken output? | **Yes, 2026-12-14**: a native-packed archive of natively imported textures showed in game ([above](#in-game-2026-12-14)). A natively saved sector is still untried | done for textures |

**REDbridge's Linux items are done (2026-12-14).** Before `linux-native` merges into main, the owner tests a full Linux EDGEkit build (the Code - OSS app) with this branch's Linux zip: asked of EDGEkit in https://github.com/Edgemodders/EDGEkit/issues/11 (a `linux` branch, a build-only workflow making `.deb`, `.rpm` and `.tar.gz`, and the extensions' Linux changes). Earlier estimate, kept for the record: about **2 weeks** left for REDbridge (estimated 2 to 4 weeks after the spike; the texture work took a day). No breaking change for Windows: the Linux version is an extra zip.

### Native or Wine, for EDGEkit

Both are possible. The extensions (REDcode, EDGEdeck, EDGEmat, EDGEwave, EDGEfab, EDGEdir, EDGEquest, EDGEhack) find `REDbridge.exe`, take the `win-x64` zip and `spawn` it; each needs a Linux branch either way.

| | Windows build under Wine | Native build |
|---|---|---|
| REDbridge work | None (works today, textures included) | About 2 weeks left (textures done) |
| What the modder installs | Wine (a system Wine; Proton's needs Steam's runtime, see above) | Nothing more |
| Extension work | Start through `wine`, translate `Z:\...` both ways, find the prefix | Pick the Linux zip and the executable name |
| Speed | Probe 64.5 s here (Wine 11), 109 s under Proton | Probe 59.7 s |
| Risk | Wine versions differ between distributions | The texture output must match Windows' |

Recommended: the native build, for EDGEkit on Linux (the spike passed); the Wine route stays for REDnode in the game under Proton, as it is.

## The spike

| | |
|---|---|
| Date | 2026-11-06 |
| Build | REDbridge 0.12.0, WolvenKit 10.0.0-beta.1, `dotnet publish -c Release -r linux-x64 --self-contained true` (148 MB), from a copy of the source |
| Where it ran | WSL 2, Ubuntu 24.04, reading the Windows install of game 2.5 at `/mnt/e/...` |
| Check | `tools/linux-check.py`, on Linux and on Windows, comparing the files each wrote |
| Code changed | None |

**Not tested:** a real Linux install, a game under Proton, and the game loading an archive packed on Linux.

## What works and what does not

| Area | On Linux |
|---|---|
| `archive.*`, `hash.*`, `sound.events`, `tweakdb.*`, `loc.*`, `mesh.items`, `mesh.info`, `sector.find`, `sector.nodes`, `sector.build` | Work |
| `archive.extract` | Works. A mesh and a texture came out byte for byte the same as on Windows |
| `cr2w.toJson`, `cr2w.fromJson`, documents | Work. The JSON differs from Windows only in its export time and line endings. A rebuilt mesh is 3% larger (306,637 bytes, 296,907 on Windows, where it matches the original exactly), since it is compressed with Kraken rather than the game's Oodle; the Windows build reads it back to the same JSON |
| `project.pack` | Works. A file's id is the hash of its path with backslashes, as the game wants. The Windows build reads the archive back byte for byte |
| `project.export` of a mesh | Works, with two faults. The `.glb` is the same size as on Windows. **41 of the 43 files land in one folder with backslashes in their names** (`base\surfaces\...json`). **The images are missing:** 150 files on Windows, 43 on Linux, 105 of the difference images |
| `project.import` of a `.glb` | Works |
| `texture.toPng`, `texture.fileToPng`, `texture.imageToPng`, `project.import` of an image | **Fail:** `The type initializer for 'DirectXTexNet.TexHelper' threw an exception`, or RedImage calling a valid PNG invalid |
| `sound.importWavs` | **Not reached:** the check's sound id was made up. It starts `opus-tools/opusenc.exe`, so it should fail on real Linux. Under WSL an `.exe` still starts, so WSL cannot show this |

## The plan

Effort figures are rough estimates.

### L1: a Linux build without textures (1 to 2 days)

- Add a `linux-x64` zip to the release workflow. Keep the `*-win-x64.zip` name and `REDbridge.exe` as they are, since every client looks for them.
- ~~Fix the backslash file names~~: done in the bridge (`LinuxFixups`, 2026-12-12; the path audit, 2026-12-14).
- ~~Use Linux `opus-tools` for `sound.importWavs`~~: done 2026-12-14, shipped in the zip, the system's as a fallback ([Sound import](#sound-import-2026-12-14)).
- Make texture calls fail with a clear message rather than a type initializer error.
- Verify the origin and license of `libkraken.so` before shipping it (open in [dev setup](dev-setup.html)).
- Test a Linux-packed archive in the game.
- ~~Drop what Linux does not use from its zip~~: done by `tools/linux/build.sh` (2026-12-14): `lib/Ijwhost.dll`, `lib/texconv.dll`, `kraken.dll`, `wwtools.dll`, the LAME dlls, `libkraken.dylib`, `opus-tools/*.exe`.

### L2: textures (1 to 3 weeks)

WolvenKit's texture code calls DirectXTexNet, a C++/CLI library that runs only on Windows (`lib/DirectXTexNetImpl.dll`, `lib/Ijwhost.dll`, `lib/texconv.dll`). It is used directly in nine WolvenKit files, mainly `RedImage.cs` (1,055 lines), `RedImage.Lut.cs` and `DDS/Texconv.cs`, and in Modkit's `Uncook.cs`, `Import.cs` and the mlmask tools.

| Option | Gives | Cost |
|---|---|---|
| Change WolvenKit: a cross-platform texture library behind the same calls, sent upstream | Everything, including images in mesh exports | Needs upstream to accept it, or a fork. REDbridge now uses WolvenKit's NuGet packages, so a fork means building them |
| Our own texture code in REDbridge, for `texture.*` and image imports | PNG conversion both ways | Mesh exports still lack images. Our `.xbm` output must satisfy the game |

Recommended, unverified: try changing WolvenKit first. Candidates to look at: DirectXTex's own Linux build through a small C shim, and a managed BC encoder such as BCnEncoder.NET. Check their licenses, formats (the game uses BC1 to BC7) and that their output matches, against the Windows build.

### L3: the tools that start it (2 to 4 days)

REDcode (`bridgeUpdater.ts`, `bridgeClient.ts`), EDGEdeck (`bridgeInstall.ts`, `bridgeClient.ts`) and REDnode (`bridge-install.js`, `redbridge.js`) look for `REDbridge.exe` and the `win-x64` zip by name. REDcode also lists running bridges through PowerShell. A search found Windows-specific code in EDGEmat, EDGEbuilder, EDGEwave and REDsave too; how much of it concerns REDbridge is unverified.

Each tool needs: pick the zip for the platform, the executable's name, a .NET lookup (or a self-contained build), and Linux game folders (Steam's `steamapps/common`).

## Open questions

- **What is Linux for?** Automated checks and servers need only L1. Modders on Linux using EDGEdeck or REDcode need all three, since EDGEmat and texture previews depend on textures.
- **REDnode under Proton:** its plugin and host run inside the game's Windows environment, so it wants the Windows build rather than this one. Whether that build runs there is untested; see [Proton](#proton-the-windows-build-under-wine).
- **Self-contained or not:** 148 MB with .NET inside, against asking players to install .NET 10.
- **Does the game accept Kraken's output?** Yes for an archive of textures (2026-12-14, [in game](#in-game-2026-12-14)). A Kraken-compressed sector or mesh is still untried.
