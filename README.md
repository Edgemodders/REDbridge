<p align="center">
  <img src="docs/assets/brand/banner.png" alt="REDbridge: hosts WolvenKit's engine behind JSON-RPC for REDcode and AI assistants. Engine WolvenKit C#, protocol JSON-RPC over stdio, clients REDcode and MCP." width="100%">
</p>

<p align="center">
  <a href="https://edgemodders.github.io/REDbridge/"><img src="docs/assets/brand/badges/docs.svg" alt="docs: read the docs"></a>
  <img src="docs/assets/brand/badges/status.svg" alt="status: 0.26.0 released">
  <img src="docs/assets/brand/badges/wolvenkit.svg" alt="WolvenKit: 10.0 beta">
  <img src="docs/assets/brand/badges/dotnet.svg" alt=".NET: 10">
  <a href="LICENSE"><img src="docs/assets/brand/badges/license.svg" alt="license: GPL-3.0"></a>
</p>

The engine host for [REDcode](https://github.com/Edgemodders/REDcode), a Cyberpunk 2077 modding IDE built on VS Code.

REDbridge runs [WolvenKit](https://github.com/WolvenKit/WolvenKit)'s headless C# libraries in a local process and exposes them over JSON-RPC: archive browsing, CR2W files as JSON and back, texture, mesh and audio conversion, TweakDB queries, on-screen texts and spoken lines, import, export and packing. REDcode's extension was its first client. [EDGEdeck](https://github.com/Edgemodders/EDGEdeck) (conflicts inside mod archives), [REDnode](https://github.com/Edgemodders/REDnode) (sound names in the Sound Tools, and `kernel.bridge()` for mods) and other Edgemodders tools use it too. AI assistants reach the same methods through REDcode's MCP server, `redcode-mcp`, which starts the bridge and talks to it over stdio as the extension does.

**[Read the docs](https://edgemodders.github.io/REDbridge/)** &middot; [REDcode](https://github.com/Edgemodders/REDcode) &middot; [REDnode](https://github.com/Edgemodders/REDnode)

> [!NOTE]
> **Status: 0.26.0 released on 2026-12-31**, and in use: [0.26.0](https://github.com/Edgemodders/REDbridge/releases/tag/v0.26.0) is built with WolvenKit 10.0.0-beta.1, for game **2.5** and **2.51**. 0.26.0 lays roads and cables ([Roads and cables](#roads-and-cables)), reads and writes the game's traffic lanes ([Traffic lanes](#traffic-lanes)), bakes terrain: its collision, seen in the game, and its surface, not yet seen there ([Terrain](#terrain), [issue #34](https://github.com/Edgemodders/REDbridge/issues/34)), reads the game's Wwise sound banks ([Sound banks](#sound-banks), [issue #33](https://github.com/Edgemodders/REDbridge/issues/33)), gives a model imported over a particle mesh the template's vertex layout and warns about a missing vertex colour ([issue #36](https://github.com/Edgemodders/REDbridge/issues/36)), and answers requests sent at the same moment one at a time ([issue #32](https://github.com/Edgemodders/REDbridge/issues/32)). 0.25.0 builds more of the world and edits the game's own: `sector.build` bakes particles, effects, decals, occluders and collision (boxes, spheres, capsules, and a box fitted to a mesh or entity), places copies of the game's own things, and changes or removes the game's own objects in place, single copies of an instanced mesh and single collision actors included ([Scene kinds](#scene-kinds), [Copies of the game's own things](#copies-of-the-games-own-things), [Editing the game's own world](#editing-the-games-own-world)); and `project.import` reads a picture whose path is 260 characters or more ([issue #31](https://github.com/Edgemodders/REDbridge/issues/31)). 0.24.0 imports a mask whose layers come in three or more sizes without a wrong layer: the in-between layers are scaled up to the largest first, and the answer's `mask` says which ([issue #29](https://github.com/Edgemodders/REDbridge/issues/29)); and `sector.nodes` reads the four game sectors it failed on, naming in `warnings` what it left out ([issue #30](https://github.com/Edgemodders/REDbridge/issues/30)). 0.23.0 converts very deep files, such as the body deformation graphs, without ending with a stack overflow ([issue #28](https://github.com/Edgemodders/REDbridge/issues/28)). Each release now carries a self-contained build too (`-win-x64-selfcontained.zip`, .NET inside) for Linux under Proton, which REDnode's Get REDbridge takes there ([docs/linux.md](docs/linux.md)). 0.21.0's `sector.nodes` gives each mesh the distances at which the game hides it (`hide`: a stand-in mesh for distance goes up close, detail goes from far), reads an instanced occluder's copies, and gives a box per copy and where each box came from ([issue #25](https://github.com/Edgemodders/REDbridge/issues/25)), for REDcode's sector view. 0.20.0 reads and patches inside parsed buffers in the CR2W editor, such as a sector's instanced mesh nodes ([issue #24](https://github.com/Edgemodders/REDbridge/issues/24)); lists a sector's variants with their ranges, and the sectors mods and projects add ([issue #23](https://github.com/Edgemodders/REDbridge/issues/23)); and can keep the game's window docked on a VS Code webview for REDcode's Game view (`window.*`, off unless REDbridge is started with `--windows`; [issue #22](https://github.com/Edgemodders/REDbridge/issues/22)). 0.19.0 names Uthana in the key store, and an animation imported from glTF no longer crashes the game when it starts (its fallback frames are cleared, for REDcode's Animation Tools). 0.18.0 keeps the EDGE tools' shared AI service keys (`keys.*`, decrypted in .NET, off unless REDbridge is started with `--keys`), for REDcode's Keys view. 0.17.0 reads a synced animation set's sync tracks, the partners' places that WolvenKit's export leaves out (`anims.sync`), and writes spline root motion in seconds, for REDcode's synced sets ([issue #19](https://github.com/Edgemodders/REDbridge/issues/19)). 0.16.0 removes things from the game's own world: `sector.build`'s `removals` writes ArchiveXL node deletions, each checked against its sector, and takes an entity's stand-in meshes with it, for EDGEbuilder's doors ([issue #18](https://github.com/Edgemodders/REDbridge/issues/18)). 0.15.0 imports an animation set from glTF (`project.import` of a `<name>.anims.glb`: over the set already there, from a template, or new on a game rig), answering which clips it updated, added, kept and skipped, for EDGEfab ([issue #14](https://github.com/Edgemodders/REDbridge/issues/14)). 0.14.0 reads the game's animation sets without decoding them (`anims.info`: each clip's name, length, frames, type, root motion and rig, per file or for all 14,028 sets in pages), exports only the clips you name from an `.anims` (`options.animations`), and lists files by their ending (`archive.list` with `extension`), for EDGEdir's animation index ([issue #17](https://github.com/Edgemodders/REDbridge/issues/17)). 0.13.0's `project.export` writes a mesh skinned on its rig, a whole character or vehicle in one appearance on one skeleton, and an animation with its root motion ([issue #14](https://github.com/Edgemodders/REDbridge/issues/14)). Game 2.31's streaming sectors no longer read right with it; use 0.10.0 (WolvenKit 9.1.0) for those. See [issue #10](https://github.com/Edgemodders/REDbridge/issues/10) and the [changelog](CHANGELOG.md). `tools/probe.py` runs every method against a real install.

## Get REDbridge

Players and modders rarely install REDbridge by hand. The tools that use it fetch it for you:

| Tool | How | Where it goes |
|---|---|---|
| REDcode (VS Code) | Command **REDcode: Install REDbridge**, later **Update REDbridge** | REDcode's storage; it sets `redcode.bridgePath` |
| EDGEdeck (VS Code) | **Get REDbridge** in its view, or the command of that name | EDGEdeck's storage (`edgedeck.bridgePath` empty means that copy) |
| REDnode (in the game) | The Mod Manager's **Get REDbridge** button | `%LOCALAPPDATA%\REDnode\bridge`, with .NET 10 per user |

REDnode also finds the copy in EDGEdeck's or REDcode's storage, so one install serves all three. To install by hand, download `REDbridge-<version>-win-x64.zip` from [Releases](https://github.com/Edgemodders/REDbridge/releases) and unzip it anywhere. It needs the .NET 10 runtime (`winget install --id Microsoft.DotNet.Runtime.10 -e`) and Windows x64.

## How it works

```
 VS Code (REDcode extensions)      REDbridge (.NET 10)                 WolvenKit libraries
 ┌───────────────────────────┐     ┌────────────────────────────┐     ┌────────────────────┐
 │ archive browser           │     │ JSON-RPC 2.0 over stdio    │     │ RED4: CR2W, archives│
 │ CR2W editor               │◄───►│ method groups: archive,    │◄───►│ Common: JSON, DDS   │
 │ import / export / pack    │     │ cr2w, texture, project,    │     │ Modkit: glTF, pack  │
 │ AI assistants via MCP     │     │ tweakdb, sound, loc, hash  │     │ Core: Oodle, hashes │
 └───────────────────────────┘     └────────────────────────────┘     └────────────────────┘
                                    big outputs (PNG, glTF, WAV) go to files the client names; RPC returns paths
```

Every method, by group. Each name is `<group>.<method>`, for example `archive.list`.

| Method group | Methods | Backed by |
|---|---|---|
| `bridge` | info: the bridge's version, its WolvenKit version, the game folder and whether its archives are loaded | |
| `archive` | load (a game folder, when the bridge was started without one), archives, list, search, tree, extract, extractMany, openMod and extractFromMod (a mod's .archive anywhere on disk, no game needed) | WolvenKit.RED4 |
| `cr2w` | toJson, fromJson, fileToJson; document sessions: open, getNode, getNodes, search, patch, save, close, documents, describeType, createInstance | WolvenKit.RED4, WolvenKit.Common |
| `texture` | toPng (a game texture), fileToPng (an `.xbm` on disk), imageToPng (a plain TGA, DDS, TIFF, BMP, JPG or PNG to PNG, for viewing). Meshes to glTF and sounds to WAV go through `project.export` | WolvenKit.Common |
| `mesh` | info, infoMany: a mesh's or an entity template's bounds and appearance names, for an asset index; from the game, a mod's `.archive` (`archive`) or a folder of loose files (`root`, such as a project's `source\archive`) | WolvenKit.RED4 |
| `sector` | build: an EDGEbuilder scene into a streaming sector, a streaming block and an ArchiveXL file in a REDcode project; its resources may be in a mod's `.archive` or a folder of loose files too (`archive`, `root`); `removals` removes node-data entries of the game's own sectors through ArchiveXL's node deletions in the same file, each checked against its sector first, an entity with its proxy meshes, or only some copies or collision actors (0.25.0); `changes` changes the game's own nodes in place (0.25.0, see Editing the game's own world), and `copy` objects place copies of the game's own things in a new sector (0.25.0, see Copies of the game's own things);  find: the game's streaming sectors with their boxes, filtered by a box, kinds and levels; nodes: one sector's placed things with world transforms, resources, references and streaming ranges, instanced meshes unpacked into one placement per copy | WolvenKit.RED4 |
| `project` | pack (a folder into `<modName>.archive` through WolvenKit's packer, with warnings for paths with capital letters or spaces); export (a file under `source/archive` to the same path under `source/raw`: glTF, an image, WAV and so on) and import (back again, an existing texture keeping all its settings; a GLB over a `template` mesh for a new asset, 0.9.0; an image with a `texture` setup, a preset `color`, `normal` or `grayscale` or the setup's fields, reporting the setup written), each listing the files written | WolvenKit.Modkit |
| `tweakdb` | types, records (by type, subtypes included, or path prefix, with chosen flats and LocKey text), record, flat, search, names (ids to paths, no load needed). Read offline from the game's `tweakdb_ep1.bin`, loaded on the first call in about 12 s | WolvenKit.RED4 |
| `sound` | events: the sound event names WolvenKit knows, with their Wwise hashes, which name the event groups in `sfx_container.opusinfo`; importWavs: override game sound effects in a project from `<hash>.wav` files, writing the changed `.opuspak` files and a new index into its `source/archive` (0.9.0) | WolvenKit.Modkit's `soundEvents.json`, `OpusInfo` and opus-tools |
| `loc` | languages, search (by LocKey, secondary key or words in the texts), get (by LocKey or secondary key): the on-screen texts of the base game and Phantom Liberty, read offline, with a project's own onscreens files laid over them (the ones its `.xl` files name, and any under a language folder); projectFiles (those files for a language); newFile (an empty onscreens file for a project, named in an `.xl`). Spoken lines (for EDGEquest): lines (by stringId, a scene line's `locstringId.ruid`, with the subtitle texts, the `.wem` voice-over files from the voice-over maps and the lengths), searchLines (by words in the texts), projectLinesFiles and newLinesFile (a project's subtitle files, named in an `.xl` under `localization: subtitles:`), with a project's own subtitle files laid over the game's in the same way | WolvenKit.RED4 |
| `hash` | fnv1a64, resolve | WolvenKit.Core |
| `keys` | get, set, delete, info, list: the shared key store in `%APPDATA%\Edgemodders\keys` (0.18.0). Off unless REDbridge was started with `--keys` | .NET's DPAPI (`System.Security.Cryptography.ProtectedData`) |
| `window` | find, dock, undock, state: keeps a window (the game's) on a VS Code webview found by its title, owned, clipped, never resized, with a release key, an `inset` and the owner cleared while the window does not answer; notifications `window.released`, `window.lost`, `window.focus`, `window.shown`, `window.hung`, `window.answering`. Docking puts the window in front of its owner without the focus; undocking puts it back where it was before docking, its size too unless its client size changed meanwhile, and says so in `restored` (`before` keeps the place; `place` on `window.dock` carries one over from an earlier REDbridge; issue #37, on `main`). `window.capture` sends live JPEG pictures of a window as `window.picture` notifications, with `window.captureStop` and `window.captureEnded` (issue #35, on `main`). Off unless REDbridge was started with `--windows` | user32, UI Automation through COM |
| `script` | not planned: REDcode dropped its script runner | |

## Talking to the bridge

For a client of your own. REDcode's [`bridgeClient.ts`](https://github.com/Edgemodders/REDcode/blob/main/extensions/redcode/src/bridgeClient.ts) (MIT, no VS Code imports) is a working example.

| What | How |
|---|---|
| Start | `REDbridge.exe [--game "<Cyberpunk 2077 folder>"]`. Without `--game`, the `REDBRIDGE_GAME` environment variable is used. A per-user .NET needs `DOTNET_ROOT` set for the process (see the [setup guide](https://edgemodders.github.io/REDbridge/dev-setup.html#net-runtime-location)) |
| Protocol | JSON-RPC 2.0 on stdin and stdout, each message framed with a `Content-Length` header, as language servers do. Parameters by name, keys in camelCase |
| Log | stderr. Nothing else writes to stdout |
| No game | Methods that read the game's files answer "No game loaded" until `archive.load` is called. `archive.openMod`, `archive.extractFromMod`, `hash.*`, `tweakdb.names`, `sound.events`, `project.pack`, `cr2w.fileToJson`, `cr2w.fromJson` and `cr2w.open` with a `file` need no game |
| Stop | Close stdin; the bridge exits when the client disconnects |

## Mesh import

A GLB or glTF becomes a `.mesh` only over an existing one: WolvenKit's importer has no direct mesh import. For a new asset, `project.import` takes a `template`, a game path or a `.mesh` on disk, which it copies to the target first. A mesh already at the target is imported over as it is, so re-imports keep later changes. What a GLB import does to the mesh, from WolvenKit 9.1.0's `MeshImportTools.ImportMesh` (checked against the game's files, not yet in the game):

| Part of the mesh | After the import |
|---|---|
| Geometry | From the GLB: one submesh per node with a mesh, sorted by node name, its first primitive. The GLB must have normals and tangents (Blender: export Tangents) and triangles; a node name with `LOD_1`, `LOD_2`, `LOD_4` or `LOD_8` sets its LOD |
| Bounds | Recomputed from the GLB |
| Material entries and the materials | The template's, unchanged. The GLB's materials are ignored, unless a `.Material.json` WolvenKit wrote lies beside it |
| Appearances | The template's names. Each one's `chunkMaterials` is sized to the new submesh count by the bridge, since WolvenKit leaves it as it was: a submesh keeps the material at its index, or the last one |
| Rig and bones | The template's bone set, grown from the GLB's skin when its joints carry rotations |
| Garment support | Rebuilt from the GLB when garment-support data is in it |

The result's `mesh` field reports the submesh count, the GLB's material names per submesh (the materials for EDGEmat to make), the mesh's material entries, its appearances and what was resized. WolvenKit's own GLB exports name their materials `Default`. A GLB whose mesh has no name fails in WolvenKit's import with "Value cannot be null (Parameter 'input')": name it, as WolvenKit's own exports do (`submesh_00_LOD_1`). A submesh whose GLB has no vertex colour (`COLOR_0`) gets a colour stream of zeros, alpha 0 included, so a material that reads vertex colour, such as a particle material, draws it fully transparent; the answer's `mesh.warnings` names each such submesh. Give the GLB a white vertex colour where that matters. Found by EDGEfx in the game on 2.51 (2026-12-30, [issue #36](https://github.com/Edgemodders/REDbridge/issues/36)): a piece with no vertex colour drew nothing in a particle emitter, and the same piece with a white one drew, with or without `layout`.

WolvenKit writes only the vertex streams the GLB carries, with its own layout: no layout hash and no render masks. Some of the game's shaders want more. The particle mesh `base\fx\meshes\fx_curved_plane.mesh` has a fifth stream (destruction indices and a paint value, all zeros in the game's own) that WolvenKit leaves out ([issue #36](https://github.com/Edgemodders/REDbridge/issues/36), for EDGEfx). With `layout: "template"`, `project.import` gives the imported mesh the template's vertex layout after WolvenKit's import: the template's streams in its order, each on a 16-byte boundary, the GLB's data copied into the streams it filled and zeros in the ones it did not, the template's layout hash and render masks, and the index data after the vertices at a 1024-byte boundary, as the game's particle mesh keeps it. Every vertex element the import wrote must be in the template's layout with the same size, or the import stops. The answer's `mesh.layout` says which streams were added (`streamsAdded`), the hash, slot mask and render masks written, and how many chunks. Checked against the file the game's particle mesh is. In the game (EDGEfx, 2026-12-30) a particle emitter drew a mesh imported with `layout: "template"`, and drew a plain import too: the layout is not needed for a particle mesh to draw, and is kept for matching the game's own meshes. An effect of 20 emitters, each with a different imported mesh, crashed the game the same night with or without the layout, while one-emitter effects with the same meshes played; the cause is not known yet (the number of emitters or of different meshes).

## Texture import

An image imported over an existing `.xbm` keeps that texture's setup. A new one gets WolvenKit's plain defaults (`TEXG_Generic_Color`, `TCM_None`, gamma off), unless `project.import` is given a `texture` setup. The presets use the defaults WolvenKit gives each texture group (`CommonFunctions.TextureSetupFromTextureGroup`, WolvenKit 9.1.0):

| `texture` | Group | Compression | Raw format | Gamma | Mipmaps |
|---|---|---|---|---|---|
| `"color"` | `TEXG_Generic_Color` | `TCM_QualityColor` | `TRF_TrueColor` | on | on |
| `"normal"` | `TEXG_Generic_Normal` | `TCM_Normalmap` | `TRF_TrueColor` | off | on |
| `"grayscale"` | `TEXG_Generic_Grayscale` | `TCM_QualityR` | `TRF_Grayscale` | off | on |

A texture group name works the same way (`"TEXG_Generic_Data"`). An object, `{ "group": "TEXG_Generic_Normal", "compression": "TCM_Normalmap", "isGamma": false, "hasMipchain": true }`, sets any of `group`, `compression`, `rawFormat`, `isGamma`, `hasMipchain` and `isStreamable`; the rest come from its group. A given setup wins over the existing texture's. The result's `texture` is the setup read back from the `.xbm`. Checked by the probe against WolvenKit's reader, not yet in the game.

## Mask import

`project.import` of a `.masklist` (one image a line, relative to the list) writes an `.mlmask`. An `.mlmask` keeps its layers at two sizes only, the largest layer's and the smallest's, as the game's own masks do. WolvenKit's importer writes a layer at any third size wrong. So when a list has three sizes or more, REDbridge scales each layer that is neither the largest nor the smallest size up to the largest (bilinear) before the import (issue #29). The project's own images are not changed. The result's `mask` says what happened:

```jsonc
"mask": {
  "sizes": ["64x64", "128x128", "512x512"],
  "scaled": [{ "file": "layer_2.png", "layer": 2, "from": "128x128", "to": "512x512" }]
}
```

`layer` is the layer's index in the `.mlmask`. That counts the white layer 0 WolvenKit adds when the first file's name does not end in `_0`. With two sizes or one, `scaled` is empty. Checked by `tools/mask-check.py` (an import read back with `project.export`), not yet in the game.

## Scene kinds

`sector.build` bakes each object of an [EDGEbuilder scene](https://edgemodders.github.io/EDGEbuilder/scene.html) into a node of its `kind`. Its `props` set the node's own values. The defaults are what the game's own 2.51 sectors hold for each kind (read on 2026-12-14). Without `streaming.primary`, the node streams in at the distance given here.

| `kind` | `resource` | `props` (defaults) | Streams in at |
|---|---|---|---|
| `mesh` | a `.mesh` | `collision: "box"` adds a collision box fitted to its bounds, with `collisionPreset` and `collisionMaterial`; `solid: true` on the object bakes the mesh itself as one that stops V | 11 × its size, 40 to 400 m |
| `entity` | an `.ent` | `collision: "box"`, as a mesh | 11 × its size, 40 to 400 m |
| `light` | none | `type` (`point`, `spot`, `area`), `color` [r, g, b] 0 to 255, `intensity` (100), `radius` (5), `innerAngle` (30), `outerAngle` (45), `ev` (0), `temperature` (-1), `autoHide` (9 × radius, 15 to 400 m), `shadows` (false), `clampAttenuation` (true) | `autoHide` + 5 m |
| `particle` | a `.particle` | `autoHide` (-1, the game decides), `autoHideRange` (2), `emissionRate` (0) | 25 m |
| `effect` | an `.effect` | `streamingOverride` (0) | 30 m |
| `decal` | a decal material, `.mi` | `alpha` (1), `color` [r, g, b] 0 to 1 (white), `autoHide` (25), `flipX`, `flipY`, `stretch` (false), `roughnessScale` (1), `normalThreshold` (1) | `autoHide` + 5 m |
| `occluder` | a mesh; the game's editor box by default | `type` (`Default`, `None`, `Detail`, `MinorInterior`, `MajorInterior`, `Exterior`), `autoHideScale` (0 to 255, 255) | 11 × its size, 40 to 400 m |
| `collision` | none | `shapes` (one 1 m box), `preset` (`World Static`), `material` (`concrete.physmat`) | 11 × its size, 40 to 400 m |
| `copy` | none: `from` names a game entry | `collision: "box"` on a copy of a mesh or entity | its original's distance |
| `road` | a road piece the game bends (`...\road_meshes\bended\br_*.mesh`) | `points` (required: world places the road runs through), `banking` (0, degrees, raising the right edge), `collision` (true), `collisionMaterial` (`asphalt.physmat`), `collisionThickness` (0.5), `collisionPreset` (`World Static`) | 250 m |
| `cable` | a cable tube the game hangs (`...\cables\bended_cables\*.mesh`) | `points` (required: world places the cable hangs through, its sag included) | π × each piece's box diagonal, at least 27 m |
| `terrain` | none | `heights` (required: a greyscale PNG of 8 or 16 bits, row 0 at the north edge; a path, or one relative to the project), `origin` (required: the world x and y of its south-west corner), `spacing` (required: metres between samples), `range` (required: [low, high], the heights in metres that 0 and the PNG's top stand for), `material` (`dirt.physmat`), `collision` (true) | 443 m |

A decal projects through its node's box, and the editor box occluder fills it, so the object's `scale` is its size in metres.

A `collision` object is the game's own collision node: invisible shapes that stop V, people, bullets and cars, placed, turned and scaled with the object. Each shape is in the object's own space, sizes in full metres:

```jsonc
"shapes": [
  { "type": "box", "size": [4, 0.5, 3], "position": [0, 0, 1.5] },
  { "type": "sphere", "radius": 0.75, "position": [3, 0, 0.75], "material": "wood.physmat" },
  { "type": "capsule", "radius": 0.3, "length": 2, "axis": "z" }   // length: its straight part; axis x, y or z (z, upright)
]
```

Each shape may also take a `rotation` (a quaternion, x y z w). `preset` is one of the game's collision presets (`engine\physics\collision_presets.json`: `World Static`, `Block Player and Vehicles`, `Player Blocker` and the rest) and `material` one of its physics materials (`base\physics\physicsmaterials.physmatlib`, the footstep and bullet surface: `concrete.physmat`, `metal.physmat`, `wood.physmat` and the rest); a name the game's lists do not have is written as given, with a warning. The game keeps its own collision only cooked (`worldCookedCollisionNode`); 2.51's own shapes hold the same records, so the values here follow them. Checked by the probe (each kind written and read back), and seen in the game on 2.51 on 2026-12-15: a particle, an effect, a decal, a collision box V stands on, and a mesh with a fitted box V cannot walk through. An occluder draws nothing, so it was not judged. A light did not show in that test; baked lights now light every channel and the world, as the game's own do, which is unverified until a retest.

### Roads and cables

A `road` or `cable` lays one of the game's bendable meshes along a curve through `props.points` (world places; the object's transform is not used). The curve is split into whole lengths of the mesh, stretched evenly to fit, and each piece is bent by one frame per bone of the mesh's rig, as the game bends its own: a road piece (bones `RoadBone0` and on) keeps its section upright on a slope, and a cable (joints `joint1` and on) hangs in the plane of its points.

```jsonc
{ "id": "street", "kind": "road", "resource": "base\\worlds\\03_night_city\\sectors\\_external\\road_meshes\\bended\\br_e574f02f_rt_1way_1lane_no_sidewalk_12m.mesh",
  "props": { "points": [[-11073, -137, 41], [-11020, -120, 41], [-10990, -80, 42]] } },
{ "id": "wire", "kind": "cable", "resource": "base\\environment\\decoration\\electronics\\attachments\\cables\\bended_cables\\bended_mesh_r15_sub_20_triangle.mesh",
  "props": { "points": [[-11000, -100, 50], [-10990, -100, 48.5], [-10980, -100, 50]] } }
```

Written as game 2.51 keeps its own: one cooked road node holding every road piece of the scene and one cooked cable node holding every cable piece, each piece with a node-data entry of its own, with the values 2.51's own roads and cables hold. The game cooks no collision for its roads, so a road gets collision boxes along its curve, one per frame span, its top at the curve, unless `collision` is false. A mesh not rigged for bending is refused. Checked on 2.51: one of the game's own road pieces and cable pieces, laid again through their frame points, comes out with the game's frames (points within 0.2 cm, axes within 1 degree; REDbridge's session, 2026-12-22), and the probe bakes a road and a cable and reads them back. Seen in the game on 2.51 (2026-12-30, RB5's second run): a cable sagging as laid; a road V stands on, flat on the paving (the third run, after the second laid it below the game's ground). EDGEmap's road spike saw one cooked road node from a mod's sector bend as laid out on 2.5 (several such nodes in one sector broke apart, which is why every piece goes into one node). Junctions between roads, traffic and the game's road markings are not made.

### Terrain

A `terrain` object bakes a ground shaped outside the game (issue #34, for EDGEmap and EDGEworld) as the game keeps its own ground's collision on 2.51: one terrain collision node per 128 m square of the world's 128 m grid that the ground touches, each a PhysX height field of 264 x 264 samples 0.5 m apart. The heights are read from the PNG between its samples, so a grid of 4 m comes out smooth. Places outside the grid are holes, so the ground stops where the grid does. The collision is what V stands and walks on and cars drive on; `surface` adds what is seen (below); the far stand-in comes later.

```jsonc
{ "id": "ground", "kind": "terrain",
  "props": { "heights": "terrain\\hk.heights.png", "origin": [-12600, -600], "spacing": 4, "range": [-5, 80], "material": "dirt.physmat" } }
```

Checked on 2.51: one of the game's own terrain cells, written out as a PNG and baked again, comes back with the game's header and every sample within 1 mm, its node where the game's stands; the probe bakes a ground and reads it back. Seen in the game on 2.51 (2026-12-30, RB5's second run): V walked up a ramp of terrain collision that nothing draws, and rays hit it at the heights built. A cell is about 280 KB, so a scene holds at most 400 cells (about 2.5 km square). The height field's layout follows what NCWE-CE (by the Open//77 team, GPL-3.0-only, at commit fc1c9a5) documents.

**The surface** (`props.surface`, step 2 of #34) is what is seen, made as game 2.51 makes its own ground (read from its terrain cell meshes under `base\worlds\03_night_city\sectors\_global\terrain\`): one `worldTerrainMeshNode` per 128 m cell with ground in it, and its mesh, a regular grid at the PNG's spacing (0.5 m at the finest) with positions only, on the game's terrain vertex layout. Its look is a local instance of the game's terrain material, `multilayered_terrain.mt`, with the game's 16-layer terrain setup, a colour texture, a normal texture worked out from the heights, and a layer mask. Each cell's UVs come from its positions and map its part of the three textures, which cover the whole grid and are written beside the meshes (`edgebuilder\<scene>\terrain\<id>\`) through WolvenKit's importers.

| `surface` | Does |
|---|---|
| `true` | The setup's layer 0, `soil_sandy_01`, over the whole ground, in a neutral colour |
| `{ "layers": [{ "layer": "grass_green_01", "weights": "grass.png" }], "color": "colour.png", "mlsetup": "..." }` | Each layer named (its name in the setup, or its index 1 to 15) shows where its greyscale PNG is white, over the base layer 0; `color` is a colour PNG over the whole grid; `mlsetup` a layer setup of your own in place of the game's |

The layers: 0 `soil_sandy_01` (the base, which takes no weights), 1 `asphalt_old_01`, 2 `sand_loose_01`, 3 `mud_01`, 4 `sand_dry_cracked_01`, 5 `sand_compressed_01`, 6 `grass_green_01`, 7 `grass_dry_01`, 8 `asphalt_old_fractured_01`, 9 `gravel_01`, 10 `grass_scrub_01`, 11 `cliff_rock_01`, 12 `cliff_rock_02`, 13 `soil_rocky_01`, 14 `rock_debris_01`, 15 `trash_01`. A colour or weights PNG should be a multiple of 4 pixels on each side, as block compression needs. Checked offline on 2.51: every vertex lies on the ground within 0.02 cm, the layout, flags and mask are the game's, and each cell's UVs fall inside the textures. Not yet seen in the game; the texture's orientation and the normal texture's convention are unverified until then. The game keeps each cell's textures inside its mesh; REDbridge keeps one set per ground beside the meshes (unverified that the game draws it so).

### Traffic lanes

The game's cars and pedestrians follow lanes kept for the whole world in four files under `base\worlds\03_night_city\sectors\_generated\traffic\` (lanes, their outlines, their links and a spatial index). ArchiveXL cannot change them in part, so a mod that adds lanes ships whole copies of those files: two such mods overwrite each other, and a mod built from Phantom Liberty's copy differs from one built from the base game's. Merging every installed mod's lanes into the player's own copy at deploy is planned for EDGEdeck; until then, one mod's lanes at a time.

| Method | Does |
|---|---|
| `traffic.lanes { box?, limit? }` | The game's lanes from the copy the game loads (`archive` names it): each lane's `index`, its identity `id` (`node`, `lane`, `sequence`, `reversed`, which stays the same when lanes move in the arrays), `points`, `width`, `maxSpeed` (metres a second, unverified), `flags`, `length`, `out` and `in` links. `box` keeps the lanes whose centre line enters it |
| `traffic.build { project, lanes }` | Writes the four files into the project's `source\archive` with the new lanes added. Each lane: `id`, `points` (world places, in the way it runs), `kind` (`road` or `pavement`), `width`, `speed`, `flags` and `next`/`prev` links, each `{ "lane": "<an id of this call>" }` or `{ "game": <a lane's id from traffic.lanes> }`. A new lane is modelled on the first game lane it links to (its width, speed, crowd and road material data), joins that lane's network, and the game lane gets the link too |

```jsonc
// traffic.build: a lane carrying on from a game lane's end
{ "project": "C:\\Mods\\MyRoad", "lanes": [
  { "id": "my_road_east", "kind": "road", "points": [[-1450, -950, 12], [-1420, -948, 12], [-1390, -940, 12.5]],
    "prev": [{ "game": { "node": "11538120692485943070", "lane": 0, "sequence": 0, "reversed": false } }] } ] }
```

Checked on 2.51 by the probe: with no new lanes the four files come out byte for byte the game's, and a lane carrying on from a game lane is linked both ways. Seen in the game on 2.51 (2026-12-30, RB5's second run): cars took a new lane that left a game lane and swung aside, and with a swing that stays inside the lane no car stopped or queued, one seen back on the old lane past its end (the swing itself not measured that run). Not written: the game's traffic collision, null area and lane spot files, and the spatial index's cell table, so whether the game's traffic finds lanes far from its own is unverified. Those files then count one lane fewer than the four written; with a lane added this way, traffic elsewhere looked normal by eye on 2026-12-30 (two streets, in City Center and Little China; not a proof for the whole city). The lane writing is adapted from NCWE-CE (by the Open//77 team, GPL-3.0-only, at commit fc1c9a5).

### Copies of the game's own things

A `copy` object places a copy of something already in the game's world, at the object's own transform. `from` names the game entry as `sector.nodes` gives it, and for an instanced mesh or instanced destructible mesh, which of its copies (`instance`, the look; the place is the object's):

```jsonc
{ "id": "lamp2", "kind": "copy",
  "from": { "sector": "base\\worlds\\...\\exterior_-3_-14_2_0.streamingsector", "index": 15, "kind": "staticLightNode", "hash": "..." },
  "transform": { "position": [x, y, z], "rotation": [0, 0, 0, 1], "scale": [1, 1, 1] } }
```

| The game entry places | The copy |
|---|---|
| an entity, a light, a sound emitter, a particle, an effect, a plain decal, an occluder, a plain mesh, a destruction node | the node itself, copied whole with every value the game gave it (an entity keeps its appearance and instance data, a light its colour and shape, a sound emitter its events) |
| a cooked mesh's part (`worldCookedStaticMeshNode`) or one copy of an instanced mesh | a plain mesh node with the part's mesh, appearance, hide distance and shadow settings |
| a cooked decal's part (`worldCookedStaticDecalNode`) | a plain decal node with the part's material, alpha, colour, flips and hide distances; give the object the original's `scale`, which is the decal's size |
| one copy of an instanced destructible mesh | the destructible node with that one copy |
| collision, proxy meshes, terrain, navigation and the rest | refused, with why: give a mesh copy `props.collision: "box"`, or add a `collision` object |

A copy streams in at its original's distance unless the object gives `streaming`, takes a new node id of its own, and is never culled always (some cooked entries carry that flag). An entity copied with instance data (a device's or door's own settings) is written with a warning: whether a copied device works in the game is unverified. Checked by the probe on game 2.51 (seven kinds read back; a copied light's node equal to the game's, value for value), and seen in the game on 2026-12-15: a cooked mesh's part, one copy of a destructible and an entity, each where it was placed.

## Editing the game's own world

`sector.build` also edits the game's own sectors in place, written into the same `.archive.xl` for ArchiveXL to apply as each sector loads. Each edit names a node-data entry as `sector.nodes` gives it: `sector`, `index`, `kind` (its node's class) and, when it has one, `hash` (its global id). It is checked against the game's sector before anything is written; one that fails comes back with why, and the rest of the bake goes on. ArchiveXL applies them only while the sector has the same count of entries, each node the same class and the same count of copies or actors, so a game update that changes a sector turns the edits off instead of hitting the wrong thing.

`removals` takes an entry away, an entity with its proxy meshes (the stand-ins the game shows from far). With `instances` or `actors`, only those go:

```jsonc
"removals": [
  { "sector": "base\\worlds\\...\\exterior_-37_-41_0_0.streamingsector", "index": 56, "kind": "instancedMeshNode", "instances": [0, 2] },
  { "sector": "...", "index": 64, "kind": "cookedCollisionNode", "actors": [1] }
]
```

`changes` changes an entry, all places in the world as `sector.nodes` gives them:

```jsonc
"changes": [
  { "sector": "...", "index": 44, "kind": "cookedStaticMeshNode", "position": [x, y, z], "orientation": [0, 0, 0.38, 0.92], "scale": [2, 2, 2] },
  { "sector": "...", "index": 238, "kind": "entityNode", "appearance": "default", "resource": "base\\...\\other.ent" },
  { "sector": "...", "index": 140, "kind": "populationSpawnerNode", "record": "Character.Judy" },
  { "sector": "...", "index": 56, "kind": "instancedMeshNode", "instances": [{ "index": 1, "position": [x, y, z] }] },
  { "sector": "...", "index": 64, "kind": "cookedCollisionNode", "actors": [{ "index": 0, "position": [x, y, z], "orientation": [0, 0, 0, 1] }] }
]
```

| Part | Takes | Notes |
|---|---|---|
| The entry | `position`, `orientation` (a quaternion), `scale` | Scale 0 hides it. A moved entity's proxy meshes move with it (`proxies: false` leaves them); a resized or restyled one keeps its proxies' old size or look, with a warning. |
| `resource` | meshes, entities, decals, effects, occluders, foliage, terrain | Another mesh, entity template, decal material or effect. One that is not in the game's archives (or the `archive` or `root` given) is written with a warning: the game then needs the mod that has it. |
| `appearance` | meshes, entities, population spawners, destruction nodes, foliage | |
| `record` | population spawners | The TweakDB record of who it spawns. |
| `instances` | instanced meshes, instanced destructible meshes | Each copy's `position`, `orientation`, `scale` (no scale on a destructible's copies). |
| `actors` | collision nodes, plain and cooked | Each actor's `position` and `orientation`; ArchiveXL does not scale actors. `sector.nodes` lists a collision entry's actors with their places. |

The answer's `changed` and `refusedChanges` list them as `removed` and `refused` list removals. Shape by shape removal inside a collision actor is not offered: ArchiveXL cannot apply it on the current game. ArchiveXL's proxy counts (`nbNodesUnderProxyDiff`) are not written: since ArchiveXL 1.25 a removed node is hidden in place and still counted, so a proxy needs no change. Checked by the probe against game 2.51's sectors, as ArchiveXL's own source reads the file. Seen in the game on 2.51 on 2026-12-22 (EDGEbuilder's R0): removals of single copies, of single collision actors and of whole entries, each applied by ArchiveXL with no warning. Seen in the game on 2.51 on 2026-12-30 (RB5's second run): a copy of an instanced mesh moved, a cooked mesh scaled three times, an instanced destructible given another mesh, and a whole entry removed. New appearances and records are not yet tried in the game.

## Sound banks

The game's sound events live in Wwise sound banks (`.bnk`, 204 of them on 2.51). Three methods read them, read only, from the game's archives when asked (issue #33, for EDGEwave's audio search). Ids stay Wwise ids; an event is named where `sound.events` knows its name.

| Method | Answers |
|---|---|
| `sound.banks` | Each bank's path, archive, size, Wwise id, version, chunks, media kept inside it, and its objects counted by kind |
| `sound.graph { events?, outFile? }` | Events resolved across banks. Each event: its actions (`kind`, `name` for play, stop, set state and set switch, `target`, and a set action's `group` and `value`), every `media` id its play actions reach whatever the switches say, and `missing` for ids no bank defines. `nodes`: every container and sound between them, with the banks that define it, its parent and children, a sound's `media` (the opuspak entry or `.wem`, `stream`: `bank`, `prefetch` or `streamed`), a switch container's `switch` (the `switch` or `state` group it follows, its default, and the children each value plays), a blend container's `layers` (the game parameter each follows and each child's volume curve over it), and a music track's `sources`. `events` takes ids (numbers, or decimal or 0x text) and event names. With no events, every event (about 23,500) into `outFile`; more than 200 go only into `outFile` |
| `sound.bankObjects { bank, outFile?, types? }` | One bank's objects as plain records, the raw way in: `bank` is its path, file name or name; `types` keeps only those object types; more than 2,000 go only into `outFile` |

```jsonc
// sound.graph { "events": ["ui_menu_value_up"] }
{ "eventCount": 1, "nodeCount": 1,
  "events": [{ "id": 2913248083, "name": "ui_menu_value_up", "banks": ["base\\sound\\soundbanks\\sfx_container.bnk"],
               "actions": [{ "id": 391371679, "kind": 1027, "name": "play", "target": 414951601, "targetIsBus": false }],
               "media": [439494209] }],
  "nodes": { "414951601": { "id": 414951601, "type": 2, "kind": "sound", "parent": 953719022,
                            "sound": { "media": 439494209, "stream": "streamed", "plugin": "0x10001", "size": 19296 } } } }
```

The reader is REDbridge's own, written from the layout the game's banks show. Checked against game 2.51: every one of the 204,910 objects is read with no layout failure, every switch container's cases and blend container's layers end where their object ends, every output bus a sound names is a bus, and for 17,625 events the sounds reached are exactly those the game's own `sfx_container.opusinfo` groups under the event (2,111 reach more, since the graph follows every switch; 822 have more in the index). What is not read yet: a music switch's decision tree (its children are listed), and the names of action kinds other than the four above (each carries its raw `kind`). About 600 events play an object that no bank defines; they list it in `missing`.

## Repository layout

| Path | Contents |
|---|---|
| `docs/` | Documentation site |
| `tools/brand/` | Generates the banner, badges and icon |
| `src/REDbridge/` | The bridge: host, RPC surface, stderr logger |
| `tools/probe.py` | Stdlib Python client that runs every method over the real protocol |
| `tools/keys-check.mjs` | Checks the `keys` methods against REDnode's `keys.mjs`, in a scratch key folder with test keys |
| `tools/window-check.mjs` | Checks the `window` methods against two Electron stand-in windows (`tools/window-stand.cjs`) |
| `tools/mask-check.py` | Imports masks with layers of two and three sizes and reads them back (issue #29); no game files needed |
| `tools/wolvenkit-source.mjs` | Fetches WolvenKit's source at the version the bridge uses into `external/WolvenKit`, for reading (`npm run wolvenkit:source`) |
| `tools/dotnet.mjs` | Finds the .NET SDK for the npm scripts |
| `tools/release-notes.mjs` | Prints a release's GitHub notes from `CHANGELOG.md` (`npm run release:notes`) |
| `CHANGELOG.md` | What changed in each release |

## Build

```powershell
git clone https://github.com/Edgemodders/REDbridge.git
cd REDbridge
npm run build:full                              # restore, then build
npm run probe -- "<Cyberpunk 2077 folder>"      # exercise every method against a game install
```

WolvenKit comes from its own NuGet packages (`WolvenKit.Core`, `.RED4`, `.Common`, `.Modkit`), at the version in `WolvenKitVersion` in `src/REDbridge/REDbridge.csproj`. Dependabot opens a pull request for each new WolvenKit release, the Build workflow checks that it compiles, and the probe is run against the game before it is merged. Later, `npm run update` pulls and rebuilds, and `npm run build` rebuilds after local changes. The scripts only wrap `dotnet` and `git`; `package.json` shows the exact commands. Needs the .NET 10 SDK, Node and Python 3. Details, including the per-user SDK route without administrator rights, are in the [setup guide](https://edgemodders.github.io/REDbridge/dev-setup.html).

## Roadmap

- **C0 Decide.** Build WolvenKit's headless libraries locally and confirm what the bridge references. Agree the approach with the WolvenKit team.
- **C1 Bridge MVP.** `archive.list`, `cr2w.toJson`, `cr2w.fromJson`, `texture.toPng`, `hash.*` over stdio. Proves the data path with REDcode.
- **C2 to C4.** Method groups for browsing, editing, import, export and packing, as REDcode's extensions need them.
- **C5.** Methods for REDcode's viewers: audio (`sound.events`, 0.7.2) TweakDB (`tweakdb.*`, 0.8.0) and LocKeys (`loc.*`, 0.10.0). No script host: REDcode dropped its script runner (agents and MCP tools cover it). The MCP server lives in REDcode as [`redcode-mcp`](https://github.com/Edgemodders/REDcode/tree/main/packages/redcode-mcp), MIT, over stdio.

Phases follow the REDcode roadmap.

## Compatibility goals

REDbridge pins a WolvenKit version and tracks its releases. Changes that make WolvenKit's libraries easier to host are sent upstream. Windows only for now, because WolvenKit's texture tooling is. Each release is checked against one game version, 2.31 for now, 2.5 next; a game patch can change file formats until WolvenKit catches up.

## Legal

REDbridge links WolvenKit's libraries, which are GPL-3.0, so REDbridge is GPL-3.0 (version 3 only). REDcode's extensions talk to it only over stdio and keep their own license.

Parts of REDbridge are adapted from [NCWE-CE](https://github.com/Open2077/NCWE-CE) (Night City World Editor), by the Open//77 team, GPL-3.0-only. Each such file keeps a notice naming NCWE and the commit it came from: `src/REDbridge/BridgeApi.SectorKinds.cs` (the scene kinds above) and `src/REDbridge/BridgeApi.SectorCollision.cs` (collision objects). This repository contains no game files and no data extracted from them. Single-player modding only.

## License

[GPL-3.0-only](LICENSE)
