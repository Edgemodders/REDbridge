# Changelog

What changed in each REDbridge release, for the tools that use it (REDcode, EDGEdeck, EDGEbuilder) and for modders. The GitHub release of each version takes its notes from its section here.

How to keep it:

- With each change a client or modder would notice, add a line under **Unreleased**, in its group: **New**, **Changed**, **Fixed** or **Other**. One change per line, in the commit that makes the change. Leave out what only the probe sees.
- Before a release, raise `<Version>` in `src/REDbridge/REDbridge.csproj`, rename **Unreleased** to `## <version> (<date>)` and start a new empty **Unreleased** above it. The release workflow stops before releasing anything if the version has no section.
- Links are full URLs.
- `npm run release:notes` prints the GitHub notes: how to install, the section, and the WolvenKit version it is built with.
- Sections up to 0.10.0 were copied from their GitHub releases; they predate the groups and keep the old name, REDdeck.

## Unreleased

### New

- `window.capture` sends live JPEG pictures of a window, the game's by default, as `window.picture` notifications (`seq`, `width`, `height`, the window's own size, `cut` while `window.dock`'s region is set, `minimized`, and the JPEG in base64), at most `fps` a second (30 by default), at most `maxWidth` wide, at JPEG `quality` 0.8, with no cursor and, on Windows 11, no yellow border; `window.captureStop` stops them and `window.captureEnded { reason }` says when they end (issue #35: https://github.com/Edgemodders/REDbridge/issues/35, for EDGEfactory's Game block). Through Windows.Graphics.Capture; no input, no change to the window, nothing on disk. Behind `--windows`, like the other window methods. Checked with `tools/capture-check.mjs` against an Electron stand-in; not yet tried with the game. Written from the findings of EDGEfactory's trial (MIT).
- `window.dock` puts the docked window in front of its owner without taking the focus, so a game that ran behind VS Code no longer leaves the tab black, and `window.undock` puts it back where it was before docking, at its size too unless its client size changed while docked (issue #37: https://github.com/Edgemodders/REDbridge/issues/37, from REDcode). The answer's `before` is the place kept and `restored` says what was put back; `place` on `window.dock` carries a place over from a REDbridge that stopped while docked. A dock over a dock keeps the first one's place. Checked with `tools/window-check.mjs` against Electron stand-ins.

### Fixed

- A copied entity keeps its instance data's part numbers (issue #38: https://github.com/Edgemodders/REDbridge/issues/38, from REDcode). `sector.build` gave every part of a copy a new random number, and the game, which matches each part to a component of the entity's template by that number, then ignored what the sector said of them: a light's strength and colour, a mesh's look, the ad on a screen. WolvenKit's copy of the instance data leaves the numbers behind; REDbridge now puts them back.

### Other

- REDbridge is built for Windows' own target (`net10.0-windows10.0.22000.0`, running on Windows 10 1809 and later), which `window.capture` needs. The build folder stays `bin\Release\net10.0`, and the download is about 25 MB larger (Windows' API projections).

## 0.26.0 (2026-12-31)

### New

- `sound.banks`, `sound.graph` and `sound.bankObjects` read the game's Wwise sound banks (issue #33: https://github.com/Edgemodders/REDbridge/issues/33, for EDGEwave). `sound.graph` resolves events across banks: each event's actions, every media id its play actions reach, and the containers and sounds between them, with the switch or state group a switch container follows and the children each value plays, the game parameter and curves of a blend container's layers, and each sound's media id and whether it is streamed. `sound.bankObjects` lists one bank's objects as plain records. Read only, from the game's archives when asked. Details in the README's Sound banks. Checked against game 2.51's 204 banks: for 17,625 events the sounds reached match the game's own `sfx_container.opusinfo` exactly.
- `sector.build` lays roads and cables: a `road` or `cable` object names one of the game's bendable meshes (a road piece from `road_meshes\bended`, a cable tube from `bended_cables`) and `props.points`, world places it runs through, and the bake splits the curve into whole lengths of the mesh and bends each by one frame per bone, as the game bends its own. Written as 2.51 keeps them: one cooked road node and one cooked cable node holding every piece, each piece with its own entry. A road gets collision boxes along its curve (`collision: false` leaves them out; `collisionMaterial`, `collisionThickness`, `collisionPreset`), and `banking` raises its right edge. Details in the README's Roads and cables. One of the game's own road pieces and cable pieces laid again through their points comes out with the game's frames. Seen in the game on 2.51 (2026-12-30): a cable as laid, and a road V stands on. The curve and the split are adapted from NCWE-CE (by the Open//77 team, GPL-3.0-only, at commit fc1c9a5); the frames follow 2.51's own roads and cables.
- `traffic.lanes` reads the game's traffic lanes (the paths its cars and pedestrians follow) from the copy the game loads, with each lane's identity, points, width, speed, flags and links, in a box if asked. `traffic.build` writes the game's four traffic files into a project with new lanes added, each linked to other new lanes or to game lanes by their identity, and the game lanes it joins linked back. The files replace the game's whole traffic, so only one mod's lanes can be installed at a time until EDGEdeck merges them at deploy. Details in the README's Traffic lanes. With no new lanes the files come out byte for byte the game's. Seen in the game on 2.51 (2026-12-30): cars took a new lane and came back onto the game's own. The lane writing is adapted from NCWE-CE (by the Open//77 team, GPL-3.0-only, at commit fc1c9a5).
- `sector.build` bakes terrain collision (issue #34: https://github.com/Edgemodders/REDbridge/issues/34, for EDGEmap and EDGEworld): a `terrain` object takes a greyscale height PNG with its `origin`, `spacing` and `range`, and becomes the game's own terrain collision, one height field per 128 m square, so V stands and walks on it and cars drive on it. Outside the grid there is no ground. The far stand-in comes later. One of the game's own cells baked again from a PNG comes back within 1 mm. In the game on 2.51 (2026-12-30), V walked up a ramp of it. Details in the README's Terrain.
- A `terrain` object's `surface` adds what is seen (issue #34, step 2): one mesh per 128 m cell with ground, made as game 2.51 makes its own terrain meshes (positions only, the game's terrain layout and material, `multilayered_terrain.mt` with its 16-layer terrain setup), a colour texture, a normal texture worked out from the heights, and a layer mask, with layers named by the setup's own names and painted by greyscale PNGs. Details in the README's Terrain. Checked offline; not yet seen in the game.
- `project.import` takes `layout: "template"` for a model imported over a template mesh (issue #36: https://github.com/Edgemodders/REDbridge/issues/36, for EDGEfx): the imported mesh gets the template's whole vertex layout, streams WolvenKit leaves out filled with zeros, and the template's layout hash and render masks, which a particle mesh such as `base\fx\meshes\fx_curved_plane.mesh` needs. The answer's `mesh.layout` says which streams were added. Details in the README's Mesh import. Checked against the game's particle mesh. In the game (EDGEfx, 2.51, 2026-12-30) a particle emitter drew a mesh imported with it, and a plain import too: the layout is not needed to draw. An effect of 20 emitters, each with a different imported mesh, crashed the game that night with or without the layout, while one-emitter effects with the same meshes played; the cause is not known yet (the number of emitters or of different meshes), and EDGEfx is narrowing it down.
- A model import warns, in the answer's `mesh.warnings`, about each submesh whose GLB has no vertex colour (`COLOR_0`): its colour stream is written as zeros, alpha 0, and a particle material draws it fully transparent. Found by EDGEfx in the game (issue #36).

### Other

- Seen in the game on 2.51 (2026-12-30, REDbridge's RB5 test): 0.25.0's light channels (a baked light now lights), and its in-place edits of the game's own things: a single copy moved, a mesh scaled, a mesh given another mesh, and an entry removed.

### Fixed

- Requests sent to one bridge at the same moment, as several tools sharing REDcode's bridge do while a VS Code window loads, could fail with "Operations that change non-concurrent collections must have exclusive access" (issue #32: https://github.com/Edgemodders/REDbridge/issues/32). Requests now run one at a time, in the order they come, still on a thread with a large stack (#28). A long request such as `project.pack` now holds the others until it ends. `tools/concurrency-check.py` sends bursts of requests at once: before the fix, about one burst in five failed.
- `sector.build` warns when a scene holds `removals` or `changes`: they are parameters of `sector.build` beside the scene, and inside it they were dropped without a word.

## 0.25.0 (2026-12-22)

### New

- `sector.build` copies the game's own things into a scene's sector: a scene object of kind `copy` names a game entry in `from` (`sector`, `index`, `kind`, `hash`, and `instance` for one copy of an instanced mesh), and the bake places a copy at the object's transform. Entities, lights, sound emitters, particles, effects, decals, occluders and plain meshes are copied whole, with every value the game gave them; a cooked mesh's or decal's part, and one copy of an instanced mesh, become a plain mesh or decal node with the part's values. A copy streams in at its original's distance. Collision is not copied. Details in the README's "Copies of the game's own things". Seen in the game on 2.51 (2026-12-15, REDbridge's own test): a cooked mesh's part, one copy of a destructible and an entity, each where it was placed.
- `sector.build` changes the game's own world in place, through ArchiveXL's node mutations written into the same `.archive.xl`: `changes` moves, turns or scales a node of the game's sectors, gives it another resource, appearance or (for a population spawner) record, and moves single copies of an instanced mesh or single actors of a collision node. Each change is checked against its sector as removals are, and a moved entity's proxy meshes move with it. A removal with `instances` or `actors` removes only those copies or collision actors. `sector.nodes` lists a collision entry's actors with their world places. All places are world places, as `sector.nodes` gives them. Details in the README's "Editing the game's own world". Removals of single copies, of single collision actors and of whole entries were seen in the game on 2.51 (2026-12-22, EDGEbuilder's R0: ArchiveXL applied each, with no warning). Moves, scales and new resources, appearances and records are checked by the probe on 2.51, not yet in the game.
- `sector.build` bakes collision: a `collision` object of boxes, spheres and capsules, each with its size in metres, place, turn and physics material, under one of the game's collision presets (`World Static` by default), written as the game's own collision node. A mesh or entity with `props.collision: "box"` gets a collision box fitted to its bounds. A preset or material the game's lists do not have is written with a warning. Details in the README's Scene kinds. Seen in the game on 2.51 (2026-12-15, REDbridge's own test): a box V stands on and a mesh with a fitted box V cannot walk through. The collision writing is adapted from NCWE-CE (by the Open//77 team, GPL-3.0-only), at the same commit as below.
- `sector.build` bakes four more kinds of scene object: `particle` (a `.particle` file), `effect` (an `.effect`), `decal` (a decal material, `.mi`, projected through the object's box) and `occluder` (one of the game's occluder meshes, the editor box by default, sized by the object's scale). Each kind's `props` and defaults are listed in the README's Scene kinds, taken from what the game's own 2.51 sectors hold. Seen in the game on 2.51 (2026-12-15, REDbridge's own test): a particle, an effect and a decal; an occluder draws nothing, so it was not judged. The node writing is adapted from NCWE-CE (Night City World Editor, by the Open//77 team, GPL-3.0-only): https://github.com/Open2077/NCWE-CE at commit fc1c9a5.

### Fixed

- `project.import` reads a picture whose whole path is 260 characters or more (issue #31: https://github.com/Edgemodders/REDbridge/issues/31). Such a picture, or a `.masklist` layer, failed with "contains invalid data or has an invalid color space", though the picture was fine: the path was too long for the reader. It is now opened through Windows' long-path form, and `texture.imageToPng` too.

### Changed

- A baked light now hides at 9 times its radius (15 to 400 m) and streams in 5 m beyond that, as most of the game's 2.51 lights do. Before, it took WolvenKit's default hide distance of 5 m and streamed in at 40 m. `autoHide` sets the distance. New light props: `autoHide`, `shadows` (false) and `clampAttenuation` (true, as most of the game's lights have). A baked light now lights every light channel and the world, the most common set on the game's own point lights that light the world; before, it lit none, and the first in-game test did not see it (that this was the cause is unverified until a retest).

## 0.24.0 (2026-12-14)

### Fixed

- A mask with layers of three or more sizes no longer imports with a wrong layer (issue #29: https://github.com/Edgemodders/REDbridge/issues/29). An `.mlmask` keeps two sizes, the largest and the smallest, and WolvenKit's importer wrote any layer at a third size wrong. `project.import` of a `.masklist` now scales such layers up to the largest size before the import, and its answer's new `mask` lists the sizes and each layer it scaled. Two sizes or one import as before.
- `sector.nodes` reads the four game sectors it failed on (issue #30: https://github.com/Edgemodders/REDbridge/issues/30), found by REDcode's world index. Three store a device's skill checks as a container class that WolvenKit's types do not expect (an access point's, a window's and a window blind's): that one property is now left empty and named in `warnings`, and the rest of the sector reads, where before the whole sector failed with "is not a CR2W file". This applies to `sector.nodes` only, never to a document opened for editing, where a save would lose the property. The fourth, `ep1\exterior_-40_-38_0_0`, has an instanced occluder whose copies WolvenKit reads out of step, as numbers no placement has (some infinite), which made the whole answer fail with "An error occured during serialization". Such copies are now left out with a warning naming the entry, and the occluder keeps its own box.

## 0.23.0 (2026-12-04)

### Fixed

- A deep file no longer ends REDbridge with `Stack overflow.` (issue #28: https://github.com/Edgemodders/REDbridge/issues/28). `cr2w.toJson` of `woman_base_deformations.animgraph` nests about 800 calls deep in WolvenKit's JSON writer, which a thread-pool thread's stack held only sometimes. Every request now runs on a thread of its own with a 256 MB stack, reserved and used only as deep as a call goes.

## 0.22.0 (2026-11-30)

### New

- **A self-contained build for Linux under Proton**: each release now carries `REDbridge-<version>-win-x64-selfcontained.zip` beside the usual zip. It is the same bridge with .NET 10 inside, for a Proton or Wine prefix, where .NET cannot be installed. REDnode's Get REDbridge takes it under Proton. REDcode, EDGEdeck and REDnode on Windows still take the usual `-win-x64.zip`. Under Proton in the game's prefix the whole probe passes. The route and every run are in https://github.com/Edgemodders/REDbridge/blob/main/docs/linux.md.
- **`window.reclip`** (issue #26: https://github.com/Edgemodders/REDbridge/issues/26), for REDcode's Game view: it clears the docked game window's region at once and sets it again after `holdMs` (100 by default), as hiding and showing the Game view tab does. Call it just before the game changes its resolution: a size change made while the region was set did not always show at the new size. A change of the game window's size now does the same by itself.

### Fixed

- The window methods read sizes per monitor on every call's thread, not only on the docking thread, and say in the log when Windows refuses per-monitor DPI awareness for the process (it then fell back to system awareness with no word). With monitors at different scales, a system-aware reading is off by the scales' ratio (issue #26).

## 0.21.0 (2026-11-29)

### New

- **Occluder copies and a box per copy in `sector.nodes`** (issue #25: https://github.com/Edgemodders/REDbridge/issues/25), for REDcode's sector overlaps. A `worldInstancedOccluderNode`'s copies now come back in `instances`, read from the matrices in its buffer (one per copy: its axes with their scale, and its place), and with `bounds: true` its box covers them. Before, such a node got one box at its entry's place, the origin, which stretched a sector's box by more than a kilometre. With `bounds: true`, every node with copies (instanced meshes, instanced destructible meshes, occluders) also gets `instanceBounds`, each copy's mesh box at its place, in the order of `instances`. Every entry now says where its box came from in `boundsFrom`: `group` (the box the sector keeps for an instanced mesh's copies), `copies` (the copies' mesh boxes together), `mesh` (the mesh's box at the entry's place), `node` (the node's own world box) or `none`. A `.w2mesh` resource now gives a box too.
- **Hide distances in `sector.nodes`**, for REDcode's sector view (a modder's report: many proxy meshes are the world's geometry from a distance). Each entry whose node keeps them gets `hide: { near, far }`, in metres: `near` is `nearAutoHideDistance`, closer than which the game hides the mesh (a proxy that stands in for detail from far; 0 for a mesh that shows up close too), and `far` is `forcedAutoHideDistance` (`forceAutoHideDistance` on the older node classes), farther than which it is hidden. A cooked node's are its inner node's, so each entry has its own. Either is `null` when the node has no such value, and `hide` is left out when it has neither.

## 0.20.0 (2026-11-26)

### New

- **A sector's variants and the sectors mods add** (issue #23: https://github.com/Edgemodders/REDbridge/issues/23), for REDcode's sector layers. `sector.find { variants: true }` lists each sector's variants by name in place of their count, each with `id`, `parent`, `rangeIndex`, `enabledByDefault` and `nodeRef` (ids as text); `sector.nodes { ranges: true }` gives each entry its `range`, with `baseRange` (the range every variant keeps, 0 in the game's sectors) and the number of `ranges`. `sector.find { sources: ["game", "mods", "project"] }` adds the sectors installed mods add through ArchiveXL `.xl` files under `streaming: blocks:` (read from `archive\pc\mod`, each with `source: "mod"`, `mod` its `.xl`, `block` its streaming block and `archive` the mod archive that holds it), and those a project's own `.xl` files add (`project`, the project's folder). The default is the game's sectors alone, as before; every sector now says its `source`. An `.xl` that cannot be read, or a block found in no mod archive, comes back in `warnings`.
- **Inside parsed buffers in the CR2W editor** (issue #24: https://github.com/Edgemodders/REDbridge/issues/24): `cr2w.getNode`, `getNodes`, `search` and `patch` walk into the buffers WolvenKit parses into its own classes, such as a cooked node's `worldInstancedMeshNodeBuffer` (`InnerNodes`, `TransformRanges`) and `cookedWorldTransformsBuffer`'s `WorldTransformsBuffer` (`Transforms`), and the other `IParseableBuffer` types (`CGIDataBuffer`, the facial setup buffers, `CookedInstanceTransformsBuffer`, ...). They answer as kind `class`, their fields by the names WolvenKit's JSON uses, arrays paged as elsewhere; a path below them reads, searches and patches with the same inverse for undo, and a save writes the change through WolvenKit's buffer writers. A buffer's fields can be replaced but not removed. Before, such a buffer was one `value` of up to a few MB, and nothing in it could be searched or patched.

- **The game in an editor tab** (`window.find`, `window.dock`, `window.undock`, `window.state`; issue #22: https://github.com/Edgemodders/REDbridge/issues/22): `window.dock` keeps a window, such as the game's (`W2ViewportClass`), on a VS Code webview found by its page title through UI Automation. The window is owned by VS Code's window, its frame taken off, placed at the webview's corner (centred when the webview is bigger) and never resized, clipped to the webview, hidden while the webview is not shown, and put back if it moves or gets its frame again. A release key (Ctrl+Alt+Backspace by default) frees the pointer and gives the focus to VS Code. `inset` (`{ left, top, right, bottom }` in real pixels) leaves part of the webview free, such as a status line: the window is centred and clipped inside the rest. A window that stops answering Windows (`IsHungAppWindow`, as while the game loads) has its owner cleared until it answers again and is not touched meanwhile, since calls on it would wait and UI Automation on VS Code's window blocked while it was owned; `window.state` says `hung`. The release key taps Alt before giving VS Code the focus (Windows refused it otherwise) and keeps the pointer free for a second, since the game clips it again; the focus counts Windows' stand-in window (class `Ghost`) while the game does not answer. At undock the frame taken off is put back around the same client area. Notifications: `window.released`, `window.lost`, `window.focus`, `window.shown`, `window.hung`, `window.answering`. **Off unless REDbridge is started with `--windows`**, so a REDbridge lent to others (REDnode's host) cannot move other programs' windows. Windows only. For REDcode's Game view.

## 0.19.0 (2026-11-22)

### New

- **Uthana in the key store:** `keys.list` and `keys.info` name the service `uthana` (Uthana, for REDcode's made animations), and `UTHANA_API_KEY` wins over its saved key, as each service's variable does.

### Fixed

- **An imported animation no longer crashes the game when it starts.** `project.import` of an `.anims.glb` now clears `fallbackFrameIndices` on each clip it writes, and says so in its notes. WolvenKit copies those from the game clip's extras but writes none of the set's fallback tables (https://github.com/WolvenKit/WolvenKit/issues/1425), so in a new set the clip pointed into empty tables, and the game crashed as it started (REDcode's animation Probe A, 2026-11-21). With them cleared, as the game's own additive clips have them, the clips play in the game. Clips kept from the original set keep theirs.

## 0.18.0 (2026-11-21)

### New

- **The shared key store** (`keys.get`, `keys.set`, `keys.delete`, `keys.info`, `keys.list`): the player's AI service keys in `%APPDATA%\Edgemodders\keys`, the files REDnode's in-game Keys window keeps, read and written with Windows DPAPI in .NET, no PowerShell. An environment variable (`OPENAI_API_KEY` and the rest) still wins. `keys.get` with `tool` records which tool read a key in `used-by.json`, as REDnode does; `keys.info` and `keys.list` answer what a Keys view shows, never the key. **Off unless REDbridge is started with `--keys`**, so a client that lends its REDbridge to others (REDnode's host) cannot pass a key on. For REDcode as the keeper of every EDGE tool's keys (K4a; design: https://edgemodders.github.io/REDcode/design/keys.html).

## 0.17.0 (2026-11-20)

### New

- `anims.sync({ path, clips })` reads the sync tracks of a synced animation set's clips: the extra joints past the rig's own (`syncTrajectory`, `syncTrajectory1`, ...), each a partner's Root as seen from this member's Root at the same moment, which WolvenKit's glTF export leaves out. Each track answers `translation` and `rotation` as `{ times, values }`: times in seconds, values in glTF axes as the GLB's own joints, constant keys as one key at time 0. `path` is a game path, a hash or an `.anims` file; without `clips`, every clip. A clip with no extra joints answers `tracks: []`. SIMD clips are read too; a SIMD buffer may hold only rotations for its sync joints, and then the clip's `note` says so and the track's `translation` is empty: place that member from its partner's track for it. For REDcode's synced sets (issues #19 and #20: https://github.com/Edgemodders/REDbridge/issues/19, https://github.com/Edgemodders/REDbridge/issues/20).

### Fixed

- `project.export` of an `.anims` with `rootMotion` writes spline root motion (`animSplineCompressedMotionExtraction`) keyed in seconds. WolvenKit 10.0.0-beta.1 keyed it by the clip's fraction, so the motion played in the clip's first second: the Trauma Team AV's 7.3 s flight in `synced__q001_00c_trauma_arrives_soldiers__av` now ends at 7.3 s. Reported to WolvenKit: https://github.com/WolvenKit/WolvenKit/issues/3304 (issue #19).
- `project.import` of an `.anims.glb` with a spline root motion clip stores its root motion as linear (`animLinearCompressedMotionExtraction`), keyed in seconds, and says so in `notes`. WolvenKit's spline encoder wrote every joint's keys into the root motion, so the imported clip could not be exported or read again ("Motion extraction in joint 1"). Reported to WolvenKit: https://github.com/WolvenKit/WolvenKit/issues/3305. Whether the game plays such a clip as it played the spline one is unverified (issue #19).
- `project.export` of a SIMD animation clip with extra joints (a synced clip's sync joints) no longer collapses the skeleton. The game stores such a buffer's rotations for every joint, the extra ones too, padded to a multiple of 4; WolvenKit 10.0.0-beta.1 reads them padded from the rig's joints alone, so when the two differ (152 + 2 joints) every frame after the first was read from the wrong place: translations zero, a scale of about 0.19 on every bone, rotations flipping to identity. The buffer is now laid out as WolvenKit reads it before the export (in memory; the file is untouched). Seen on `synced__q001_00c_injector__fpp`; reported to WolvenKit: https://github.com/WolvenKit/WolvenKit/issues/3306 (issue #20: https://github.com/Edgemodders/REDbridge/issues/20).

## 0.16.0 (2026-11-19)

### New

- `sector.build` takes `removals`: node-data entries of the game's own sectors to remove, each `{ sector, index, kind, hash, proxies }` (`index` as `sector.nodes` gives it, `kind` the class of the node the entry places), written as ArchiveXL node deletions (`streaming: sectors:` with `expectedNodes`, the sector's entry count, and `nodeDeletions`) into the scene's `.archive.xl`. Each is checked against the sector first: the entry in range, its node of that class, and with a hash, the entry's own global id. One that fails is not written and comes back in `refused` with why; what was written is in `removed`, with the node and id. An entity's proxy meshes, which the game shows while the entity is not there, are removed with it (`proxyOf` in `removed`; `proxies: false` keeps them); the first search around a place reads a few hundred sectors (about 30 to 40 s), and what it finds is kept in `%LOCALAPPDATA%\REDbridge\cache` for that game version. A scene with removals and no objects writes only the `.xl`, and removes the sector and block of an earlier bake. For EDGEbuilder's doors (issue #18: https://github.com/Edgemodders/REDbridge/issues/18), in the form its D0 probe found ArchiveXL 1.28.8 takes in game. EDGEbuilder's D1b test passed in game on 2026-11-19 with this build: its bake of V's door and the elevator door wrote four deletions, the two doors and the two stand-ins REDbridge found (one in an interior sector), and both doorways stayed open with EDGEbuilder off.

## 0.15.0 (2026-11-18)

### New

- **`.anims` import from glTF** (issue #14, https://github.com/Edgemodders/REDbridge/issues/14, for EDGEfab's F7b-1): `project.import` of a `<name>.anims.glb` (or `.gltf`) writes `<name>.anims` through WolvenKit's ImportAnims, where it used to refuse it as a mesh with no mesh to import over.
  - Where the set comes from: with `keep` (the default), the set already at the target is imported over, and its clips the GLB lacks stay. For a new set, pass `template` (an `.anims` to start from, a game path or a file) or the new `rig` (a game rig: an empty set on it). `keep: false` starts again from the template or rig.
  - The answer's `anims` gives the set as written (`clips`, as `anims.info` reads them, and `rig`), with `from`, `updated`, `added`, `kept`, `skipped` (each with why) and WolvenKit's `notes`.
  - A GLB WolvenKit cannot take writes nothing, and the error says why: a joint the rig lacks, a morph (weights) channel, two clips with one name, root motion it cannot encode.
  - Checked on game 2.5: a clip exported with `rootMotion: true` and imported back keeps its length, frame count and root motion. Its root moves 14.10 m both before and after. WolvenKit stores the root motion as `animLinearCompressedMotionExtraction` whatever the game's clip used. Whether the game plays an imported clip is unverified.
  - Example:

    ```json
    { "method": "project.import", "params": { "file": "<project>/source/raw/mymod/jump.anims.glb", "rawDir": "<project>/source/raw", "archiveDir": "<project>/source/archive", "rig": "base\\characters\\base_entities\\man_base\\man_base.rig" } }
    ```

## 0.14.0 (2026-11-16)

### New

- **`anims.info`** (issues #14 and #17, https://github.com/Edgemodders/REDbridge/issues/14, https://github.com/Edgemodders/REDbridge/issues/17, for EDGEdir's animation index): the clips of animation sets without decoding any, each with its name, `duration`, `frames`, `fps`, `type` (`Normal` or additive), `rootMotion` (the motion extraction's type, or null), `buffer` (`compressed` or `simd`) and `joints`, with the set's `rig`. Give `files` (game paths or hashes), or none for every `.anims` in the game a page at a time (`offset`, `limit` up to 1,000). A file that does not read answers its `error`, and the rest still answer. On game 2.5: 14,028 sets, about 16 ms a set, so the whole game in about 4 minutes.

  ```json
  { "method": "anims.info", "params": { "files": ["base\\animations\\quest_custom\\q001\\q001_00c_rescuing_girl\\q001_00c_trauma_arrives\\q001_00c_trauma_arrives_male_average.anims"] } }
  ```
- **`options.animations` for `project.export`** of an `.anims` (#17): only the named clips go into the glTF, the same glTF as before otherwise. A name the set lacks is refused with the name and the set's clip count. Only the chosen clips are decoded (the file is still read whole): one clip of `generic_male_average__stand__2h_on_sides__01.anims` exports in 1 s as 150 KB, the whole set in 7 s as 42 MB.
- **`extension` for `archive.list`** (#17): only files with that ending, any case, with or without the dot (`".anims"`). `total` and the pages count only those: the game's 14,028 `.anims` in three pages of 5,000, the first in about 3 s.

## 0.13.0 (2026-11-15)

### New

- **`project.export` for animation** (part of issue #14, https://github.com/Edgemodders/REDbridge/issues/14, for REDcode's animation viewer, step A2). Three new `options`, checked on game 2.5:
  - `rig` (or `rigs`, a list) for a `.mesh`: the mesh skinned on that rig's skeleton, the whole skeleton in the GLB. A game path or a `.rig` file on disk or under `archiveDir`. Several rigs are joined into one skeleton. A body needs its deformations rig (a garment likely too, unverified), `base\characters\base_entities\man_base\deformations_rigs\man_base_deformations.rig` (or `woman_base`), which has the animation bones (`Root`, `Hips`, `Spine`, ...) and the muscle bones. Add `man_base.rig` in `rigs` for the six bones only it has (`LeftEye`, `RightEye`, `WeaponLeft`, `WeaponRight`, `Trajectory`, `reference_joint`). A mesh with bones the rig lacks is refused with their names, where WolvenKit wrote a GLB that failed to save.
  - `appearance` for a `.ent`: one `<name>.ent.glb` with the entity in that appearance (its name, the `.app` appearance's name, or `"default"` for the first). Every rig the entity's animated components name (a character's body, deformations and face rigs) is joined into one skeleton. Skinned meshes of the entity, its appearance and the appearance's parts are on it, with a morph target's base mesh unmorphed. Rigid meshes (a vehicle's body, doors, engine and steering wheel, a character's weapon) hang under the bone their slot names, so they follow it. The answer's `entity` lists the appearance, the rigs, the joint count, each mesh with what it is on (`skin`, `bone <name>`, another component, or `root`), and what was left out with why: the appearance's far proxy, which would cover the real meshes, components switched off in the appearance, and files not in the archives. A Trauma Team paramedic comes out as 22 meshes on 512 joints, an Archer Hella as 21 parts on 51.
  - `rootMotion: true` for an `.anims`: the root motion on the `Root` node's translation and rotation channels, which WolvenKit's default export leaves out, so a clip moves through the scene. The clip's `extras.rootMotionType` then names the encoding (`TransformSplineSparseFrames`, `TransformLinearSparseFrames`, ...); without it, it says `Unknown`.

  ```json
  { "method": "project.export", "params": { "file": "<project>/source/archive/ep1/characters/entities/corpo/corpo__ep1_traumateam_ma.ent", "archiveDir": "<project>/source/archive", "rawDir": "<project>/source/raw", "options": { "appearance": "corpo__traumateam_ma_paramedic__lvl1_01", "meshMaterials": false } } }
  ```

### Other

- Not in this release from issue #14: `.anims` import, `anims.info` and rig import, for EDGEfab later. Not done in an entity export: a skinned component's chunk mask (submeshes it hides; rigid ones keep theirs) and each component's mesh appearance; the materials are the mesh's own. A vehicle's shadow-only mesh (`body_shadow`) is kept, since nothing in the component marks it.
- WolvenKit 10.0.0-beta.1's multi-mesh export fails without materials (it saves an empty material list). With `meshMaterials: false`, REDbridge runs the same steps itself.

## 0.12.1 (2026-11-08)

### Changed

- **`sector.build`: a mesh's `streaming.primary` is also its hide distance** (issue #16, https://github.com/Edgemodders/REDbridge/issues/16). Mesh nodes, solid ones too, get `forceAutoHideDistance` set to the scene's `streaming.primary`, since the game otherwise hides a small mesh by its size whatever its streaming distance says (200 crates at 120 m vanished at about 60 m). With no `streaming` it stays 0 and the game decides, so bakes by size are as before.

## 0.12.0 (2026-11-05)

### New

- **`sector.find` and `sector.nodes`** (issue #11, https://github.com/Edgemodders/REDbridge/issues/11), for EDGEbuilder's world map, sector view and in-game inspector.
  - `sector.find({ box?, kinds?, levels? })` lists the streaming sectors of Night City's two streaming blocks, the base game's and Phantom Liberty's (26,347 in game 2.5): each with its path, kind (`exterior`, `interior`, `quest`, `navigation`, `alwaysLoaded`), grid and level from names like `exterior_-12_-7_0_1`, streaming box, the block that lists it, the archive it is in and its number of variants. Optionally only those whose box meets `box`, of the given kinds and levels. The list is read once per bridge, in about 2.5 s, and kept: later calls take milliseconds.
  - `sector.nodes(path, { kinds?, bounds?, archive?, root? })` lists one sector's placed things, one item per node-data entry: the node's class, its reference path when known, its global node id, the resource it shows (mesh, entity template, decal material, effect, ...) and appearance, the world transform, its streaming ranges, and for instanced meshes one world placement per copy. Game 2.5's cooked nodes hold several meshes each; every item names its own. With `bounds: true` every mesh item has a world box (each mesh read once per bridge); instanced meshes always have the one the sector keeps. `archive` and `root` read a mod's sector, as for `mesh.info`.

  ```json
  { "method": "sector.find", "params": { "box": { "min": [-1700, 1200, 0], "max": [-1650, 1250, 50] }, "kinds": ["exterior"] } }
  { "method": "sector.nodes", "params": { "path": "base\\worlds\\03_night_city\\_compiled\\default\\exterior_-25_18_0_0.streamingsector", "bounds": true } }
  ```

  Phantom Liberty's sectors have their own paths (`...\default\ep1\...`), so none replaces a base sector of the same path in 2.5 (`replaces` is false for all). Mod sectors are read by `sector.nodes` only; `sector.find` lists the game's.
- **`mesh.info`, `mesh.infoMany` and `sector.build` read mods** (issue #12, https://github.com/Edgemodders/REDbridge/issues/12), for EDGEbuilder's Browse of mod assets. Two optional parameters name where to look before the game's archives: `archive`, a mod's `.archive` anywhere on disk, and `root`, a folder of loose files laid out as in an archive, such as a REDcode project's `source\archive`. The answer is the same as for a game file, and an entity's parts are looked up the same way, so a part may be in the mod or in the game.

  ```json
  { "method": "mesh.infoMany", "params": { "paths": ["edgefab\\chair\\chair.mesh"], "archive": "E:\\...\\archive\\pc\\mod\\edgefab_chair.archive" } }
  { "method": "mesh.infoMany", "params": { "paths": ["edgefab\\chair\\chair.mesh"], "root": "E:\\...\\MyMod\\source\\archive" } }
  ```

  The archive is opened for the call and closed after it, so REDcode or WolvenKit can pack the mod again in between; reading a mod archive's index takes a few milliseconds.
- **A solid mesh in `sector.build`** (issue #15, https://github.com/Edgemodders/REDbridge/issues/15), for EDGEbuilder's Solid switch. `"solid": true` on a scene's mesh writes a kinematic `worldInstancedDestructibleMeshNode` in place of `worldMeshNode`: it stops V, bullets, melee and cars, stays put, looks the same and takes an appearance. EDGEbuilder's bake probe proved this node in game 2.5, and `sector.build` writes the same bytes. Without `solid`, a bake stays as it was. A mesh with no collision data still bakes, with a warning that names it, since it shows but is not solid; `solid` on an entity or a light is a warning too, and they bake as usual.

  ```json
  { "id": "crate", "kind": "mesh", "resource": "base\\...\\cargo_crate_a.mesh", "solid": true, "transform": { } }
  ```

- **`mesh.info` and `mesh.infoMany` say `hasCollision`** (issue #15): true when a mesh has `meshMeshParamPhysics`, so an editor can say before a bake which objects cannot be solid. An entity's is null.
- **An entity's part that could not be read** now says why, in the part's new `error` field, and has no bounds.

### Changed

- **`sector.build` takes a resource that is not in the game's archives** when the scene gives the object's `bounds`: a warning names the resource, so an editor can say which mods the bake needs. Without bounds, or without `archive` or `root` that has it, it is still refused, and the message says what to give.

- **`sector.build` writes the `.xl` in ArchiveXL's `streaming: blocks:` form** (issue #13, https://github.com/Edgemodders/REDbridge/issues/13), the form EDGEbuilder's bake probe loaded in game 2.5 with ArchiveXL 1.28.6, instead of a resource patch of the world's `all.streamingblock`:

  ```yaml
  streaming:
    blocks:
      - edgebuilder\<name>\<name>.streamingblock
  ```

- **The file is now `<name>.archive.xl`**, so it sits beside `<name>.archive` when the project is packed under that mod name. A `<name>.xl` written by an earlier `sector.build` is removed, with a warning, so the block is not added twice; one that REDbridge did not write is left alone.

### Fixed

- **`cr2w.search` finds a material's values** (REDcode issue #20, https://github.com/Edgemodders/REDcode/issues/20): a search for `mlsetup`, a setup's file name or `MultilayerSetup` now finds them in a mesh's `localMaterialBuffer.materials.<n>.values`, where it found nothing before. A hit's preview is `MultilayerSetup: <path>`.
- **`mesh.items` finds outfit sets, glasses, helmets, masks and more** (REDcode issue #17, https://github.com/Edgemodders/REDcode/issues/17): 23 of the 229 appearance files it reads were skipped, because some of their looks have no component list at all. Among them both outfit sets (`outfit\set_01.app`, base game and Phantom Liberty), every pair of glasses, several helmets and masks, food, drinks and two cyberware. The cop jacket's mesh now gives `Items.Cop_01_Set_Jacket` in its two looks, where it gave nothing.
- **`cr2w.search` previews end with the file name**: a long preview is cut in the middle, not at the end, and a reference shows its path alone, without its type and hash.

## 0.11.0 (2026-10-26)

### Changed

- **Reads game 2.5** (issue #10): built with WolvenKit 10.0.0-beta.1, WolvenKit's first build with support for game 2.5, instead of 9.1.0. All 3,041 quest streaming sectors of 2.5 read; 9.1.0 failed 262 of them because they hold node classes new in 2.5. The game's CR2W version did not change: 2.31's files are version 195 (0xC3) too. In other file types the JSON only gains the fields 2.5 added, such as `boundingBoxLocalBoundsOverride` on skinned mesh components and `astcQuality` in texture setups; no field was renamed or dropped in the types compared (30 file types, 5 files each).
- **Game 2.31's streaming sectors no longer read right.** WolvenKit 10.0.0-beta.1 reads node data and instanced mesh transforms only in 2.5's form. On a 2.31 install, 383 of 3,054 quest sectors fail ("Non-zero padding bytes found"), the others come back with wrong `nodeData` entries, and `worldInstancedMeshNode` loses its transforms. Every other method still passes the probe and REDcode's smoke test on 2.31.
- **A streaming sector's `nodeData` has new field names** in `cr2w.*` JSON. WolvenKit 10 reads each entry as the game's `worldCompiledNodeInstanceSetupInfo`, with one entry per node in node order:

  | Was (WolvenKit 9.1) | Now |
  |---|---|
  | `NodeIndex` (wrong on 2.5) | `nodeIdx`, a number as text |
  | `Position`, `Orientation` | `transform.position`, `transform.orientation` |
  | `Scale` | `scale` |
  | `Pivot` | `secondaryRefPointPosition` |
  | `Bounds.Min`, `Bounds.Max` | `streamingRefPoint`, `preboostStreamingRefPoint`: never bounds |
  | `Id` | `patchedNode` |
  | `QuestPrefabRefHash`, resolved to the node path | `globalNodeId.hash`, a number only. It is WolvenKit's NodeRef hash: FNV-1a 64 of the path with every `#` left out |
  | `UkHash1` | `proxyMeshId.hash` |
  | `CookedPrefabData` | `externalInplaceResourceHash` |
  | `MaxStreamingDistance`, `UkFloat1` | `secondaryRefPointDistance`, `streamingDistance` |
  | `Uk10` to `Uk14` | `nodeFlags`, `streamingPriority`, `todvisMask`, `instanceIndex`, `dataGroup` |
- **`sector.build` writes game 2.5 sectors**: version 68 and 2.5's node-data record, with the node flags, streaming priority and reference points of base-game 2.5 mesh, entity and light nodes. The scene format and the result are unchanged. Not yet tried in the game.

### New

- **Spoken lines in `loc.*`** (issue #9, for EDGEquest): the subtitles of the base game and Phantom Liberty, read offline from `localization\<language>\subtitles\**\*.json`, with their voice-over files and lengths. A scene line's `locstringId.ruid` is the line's `stringId`. The first call per language builds an index in about 3 s; searches after it take a few milliseconds.
  - **`loc.lines(stringIds, language, projectDir?)`**: one result per stringId (decimal text), with both texts, the subtitle file and the row (`index`) in it, `voice` (the `.wem` paths from `voiceovermap.json` and `voiceovermap_1.json`), `length` (seconds, from `stringidvariantlengthsreport.json`) and `otherVoices` (the helmet, holocall and rewinded maps that have it).
  - **`loc.searchLines(query, language, limit, projectDir?)`**: lines with every word of the query in either text, or the stringId given as a number, as `{ total, items }`.
  - **`loc.projectLinesFiles(projectDir, language)`** and **`loc.newLinesFile(projectDir, modName, language)`**: a project's subtitle files, and an empty one when it has none, written to `source/archive/<mod>/localization/<language>/subtitles/<mod>.json` and named in its `.xl` under `localization: subtitles:` without rewriting the rest of the file.
  - With a project folder, the project's own subtitle entries win over the game's, as for onscreens: the files its `.xl` files name under `localization: subtitles:`, and any under `source/archive` in a `<language>\subtitles` folder.
- **`project.import` takes a `texture` setup** (issue #8, for EDGEmat) for the `.xbm` an image import writes. It is a preset, `"color"` (`TEXG_Generic_Color`, `TCM_QualityColor`, gamma on), `"normal"` (`TEXG_Generic_Normal`, `TCM_Normalmap`) or `"grayscale"` (`TEXG_Generic_Grayscale`, `TCM_QualityR`, `TRF_Grayscale`), or a texture group name, or an object `{ group, compression, rawFormat, isGamma, hasMipchain, isStreamable }` whose missing fields come from the group's defaults in WolvenKit. Given, it wins over an existing texture's setup. Without it, imports work as before.
- **`project.import` reports the texture setup** it wrote, read back from the `.xbm`, as `texture: { group, compression, rawFormat, isGamma, hasMipchain, isStreamable }`.
- **`mesh.items(path, appearance?, language?)`**, for REDcode's Find Items in the mesh viewer: the TweakDB item records whose look shows a mesh, found backwards along the chain from record to factory `.csv` to root `.ent` to `.app` look to mesh. Each item has its record, type, display name, `appearanceName`, the mesh appearance it shows, the `.app` and its look, and the root entity with its entries for that look (`s1_casual_01_basic_01_&Male`). `looks` lists every `.app` look that shows the mesh, also those no item reaches. With `appearance`, only the looks that show that mesh appearance. The first call builds an index from file headers in under a second after TweakDB loads; a call after it takes a fraction of a second. Covers items that pick their look by `appearanceName` (clothing: 2,375 records in game 2.5); weapons, which pick theirs by visual tags, are not found, nor a mesh that only a part entity holds.

## 0.10.0 (2026-10-16)

New in 0.10.0: **`loc.*`**, the game's on-screen texts (LocKeys), read offline from each language's `onscreens.json` in the base game and Phantom Liberty. REDcode's LocKeys view and its `loc_*` MCP tools use them.
- **`loc.languages`** lists the 19 languages the game has text for, and which of the base game and Phantom Liberty have each.
- **`loc.search`** finds entries by `LocKey#123` or a number, a secondary key, or words that must all be in the text.
- **`loc.get`** looks entries up by key, for hovers and for showing the text beside a `LocKey#...` value.
- Every entry carries its onscreens file and its row in that file, so a client can open it there.
- With a project folder, the project's own onscreens files win over the game's, as ArchiveXL makes them do in game. These are the files its `.xl` files name under `localization: onscreens:`, and any under `source/archive` in a `<language>\onscreens` folder.
- **`loc.projectFiles`** lists a project's onscreens files for a language.
- **`loc.newFile`** makes one when there is none. It writes `source/archive/<mod>/localization/<language>.json` and names it in the project's `.xl`, adding lines without rewriting the rest of the file.

## 0.9.0 (2026-10-16)

New in 0.9.0:
- **`sound.importWavs`** (issue #6) overrides game sound effects in a project from WAV files named after the sound's hash (`832549876.wav`).
  - It writes the changed `.opuspak` files and a new `sfx_container.opusinfo` into the project's `source/archive`, and earlier overrides there stay.
  - Each WAV is encoded with opus-tools the way WolvenKit's sound import does it, on a copy, so the original file is left alone.
- **`project.import` takes a `template`** (issue #5), for turning a GLB into a new asset.
  - WolvenKit only imports a model over an existing `.mesh`. The template, a game path or a `.mesh` on disk, is copied to the target first.
  - Each appearance is then sized to the new submesh count, and the result reports the submeshes, the GLB's material names per submesh, the material entries and the appearances.
  - The README has a table of what a mesh import keeps.
- **WolvenKit now comes from its NuGet packages** (`WolvenKit.Core`, `.RED4`, `.Common`, `.Modkit` 9.1.0) instead of a submodule build. The output is the same apart from WolvenKit's debug symbols, so the zip is smaller.

## 0.8.0 (2026-10-15)

New in 0.8.0: **TweakDB, read offline** from the game's `r6/cache/tweakdb_ep1.bin`, or `tweakdb.bin` when there is none. The first TweakDB call loads it in about 12 s.
- `tweakdb.types`: the record types with their counts.
- `tweakdb.records`: records by type or path prefix, paged, each with the flats you ask for. Short type names such as `Clothing` work, and subtypes are included.
- `tweakdb.record`: one record with every flat.
- `tweakdb.flat`: one flat by path.
- `tweakdb.search`: records whose path contains every word.
- `tweakdb.names`: ids to paths. It needs no load and ignores offset bits (issue #3).

In flat values, record links are paths and LocKeys are `{ key, text }`, with the text filled in when `resolveLocKeys` is set (issue #4).

New in 0.7.2: `sound.events`, the sound event names WolvenKit knows, with their Wwise hashes. They name the event groups in `sfx_container.opusinfo`.

## 0.7.1 (2026-10-14)

New in 0.7.1:
- `archive.extractFromMod`: extracts resources, by game path or hash, from any `.archive` on disk, such as a mod in REDdeck's library, the way `archive.extractMany` does for the game's archives. No game needed. A resource that is missing or fails is listed, and the rest are extracted. REDcode's `redcode.extractToProject` uses it so REDdeck can add resources from a mod's archives to the open project.

## 0.7.0 (2026-10-14)

New in 0.7.0, for REDcode's Export and Import:
- `project.export`: a game file under a project's `source/archive` to the same path under `source/raw` through WolvenKit's exporter (glTF for meshes with their material textures, an image for textures, WAV for sounds, and the other types WolvenKit converts), returning every file written. Types WolvenKit cannot export are refused instead of having their buffers dumped. WolvenKit's per-process memory of exported files is cleared first, so exporting the same file twice works.
- `project.import`: a raw file back into `source/archive`. A re-imported texture keeps all its settings: the bridge hands WolvenKit the existing texture's setup, as WolvenKit's import dialog does, and restores the flags its import settings cannot carry.
- `texture.imageToPng`: a plain TGA, DDS, TIFF, BMP, JPG or PNG to PNG, for viewing raw textures.

## 0.6.1 (2026-10-14)

New in 0.6.1, for REDcode's Pack:
- `project.pack`: packs a folder (a project's `source/archive`) into `<modName>.archive` through WolvenKit's packer, the same archive WolvenKit's Pack writes, and reports the paths with capital letters or spaces, the warning WolvenKit gives because the game may not resolve them. Checked against a WolvenKit pack of the same project: same resources, same sizes.

## 0.6.0 (2026-10-13)

New in 0.6.0, for EDGEbuilder:
- `mesh.info` and `mesh.infoMany`: a mesh's bounding box and appearance names, or an entity template's mesh components with their offsets and the union of their boxes.
- `sector.build`: bakes an EDGEbuilder scene (format 1, see https://edgemodders.github.io/EDGEbuilder/scene.html) into a `worldStreamingSector` with mesh, entity and light nodes, a `worldStreamingBlock` with the streaming box, and an ArchiveXL `.xl` that patches the block into the world, written into a REDcode project. Verified by the probe against the game's files; not yet loaded in the game.

## 0.5.1 (2026-10-13)

Since 0.4.0:

- 0.5.0: document sessions for REDcode's CR2W editor: `cr2w.open`, `cr2w.getNode`, `cr2w.getNodes`, `cr2w.patch` (JSON Patch with the inverse for undo), `cr2w.save`, `cr2w.close`, `cr2w.search`, `cr2w.describeType`, `cr2w.createInstance`. Small array elements carry their value inline.
- 0.5.1: `texture.toPng` and `texture.fileToPng` write the image the right way up. Game textures are stored bottom-up and WolvenKit flips them on export; 0.5.0 did not, so textures showed upside down and atlas rectangles sat on the wrong rows.

## 0.4.0 (2026-10-13)

Methods: info, archive.list, archive.extract, archive.openMod, cr2w.read, project.* (see README).
