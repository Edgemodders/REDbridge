# Tests

REDbridge's tests: the scripts in `tools/` that need no game, and the tests run in the game. The open in-game tests are also on the owner's Current Tests page, and the dashboard's RB refs name them.

## Scripts (no game)

| Script | What it checks | Run |
|---|---|---|
| `tools/probe.py` | Every method family over the real protocol against the installed game, read only: archives, CR2W documents, textures, imports and exports, sector reads and `sector.build` (every scene kind, removals, changes, copies, roads and cables, terrain), traffic, sound banks, keys off | `npm run probe -- "<Cyberpunk 2077 folder>"` |
| `tools/concurrency-check.py` | Bursts of requests sent at once are all answered with no error (#32) | `python -I tools/concurrency-check.py src/REDbridge/bin/Release/net10.0/REDbridge.exe "<Cyberpunk 2077 folder>"` |
| `tools/mask-check.py` | A masklist of three layer sizes imports with every layer at the largest size (#29) | `python -I tools/mask-check.py <REDbridge.exe> <a new scratch folder>` |
| `tools/keys-check.mjs` | The key store, both ways against REDnode's `keys.mjs` (K4a) | `node tools/keys-check.mjs <REDbridge.exe>` |
| `tools/window-check.mjs` | `window.*` against two Electron stand-ins (#22, #26, #37: in front at dock, back in place at undock). Its two windows show on screen for about 10 seconds and it presses two key chords: run it when nobody is using the desktop | `node tools/window-check.mjs <REDbridge.exe> <electron.exe>` |
| `tools/deep-json-check.py` | Deep files convert to JSON on the big stack (#28) | `python -I tools/deep-json-check.py <REDbridge.exe> <a scratch out folder> [rounds]` |
| `tools/capture-check.mjs` | `window.capture` against an Electron stand-in whose page moves (#35): pictures at the rate asked, JPEGs no wider than `maxWidth`, a resize followed, the stop, and the window closing. Its window shows for about 20 seconds | `node tools/capture-check.mjs <REDbridge.exe> <electron.exe>` |
| `tools/surface-check.py` | A terrain's surface (#34 step 2): meshes on the game's terrain layout, every vertex on the ground, the material's textures written, the UVs inside them, a 16-layer mask, layer 0 refused | `python -I tools/surface-check.py <REDbridge.exe> "<game folder>" <a new scratch folder>` |
| `tools/cruid-check.py` | A copied entity keeps its instance data's part numbers, CruidDict (#38) | `python -I tools/cruid-check.py <REDbridge.exe> "<game folder>" <a new scratch folder>` |

The game folder, its `Cyberpunk 2077.bak` copy and EDGEdeck's library are only ever places these scripts read. A script empties only a folder it made, marked `.redbridge-scratch` (`tools/safe_dirs.py`, `tools/safe-dirs.mjs`).

## RB5: building into the game's world

### First run (2026-12-15, REDbridge Scene Test, main e329054)

In the hall outside V's apartment door (H10, V at -1392.3, 1273.0, 123.1). Steps 2 to 9 passed: flies (particle), sparks (effect), the green floor patch (decal), the invisible block (collision), the solid crate (a mesh with a fitted collision box), and three copies of the game's own things (gloves from a cooked mesh's part, a bin, a crate). Step 1, the red light, was not seen: baked lights lit no light channel then, fixed in 0.25.0. Steps 10 to 13, the edits of the game's own things, could not be judged: the steps did not lead to the objects.

### Second run (not run yet)

| | |
|---|---|
| Build | REDbridge main 456859e; REDbridge Scene Test 2 (`redbridge_scene_test_2.archive`, 7,286,784 bytes, and `redbridge_scene_test_2.archive.xl`), built by REDbridge's session's `rb5v2-build.py`; in the game since 2026-12-30 12:11 (EDGEweb's deploy, on the owner's yes) |
| Source | `E:\Modding\Cyberpunk 2077\Projects\REDbridgeSceneTest2` (outside every repo; its README lists what the mod holds) |
| Needs | Game 2.51, RED4ext, ArchiveXL, REDnode 0.106.1 or later; a save near H10; a REDnode test session the owner allows in the game |
| After | The mod comes out at the next deploy with the game closed: it replaces the game's whole traffic files |

| # | Do | Should see | Pin at |
|---|---|---|---|
| 1 | In the hall outside V's apartment door, pin the light | Look: is the hall lit red near V's door? | -1392.3, 1272.0, 124.9 |
| 2 | Look at the grey bin by the fence (interior_-22_19_1_1 entry 90) and the CAUTION sign above it (interior_-44_39_3_0 entry 697) | Look: does the bin float at chest height, under a sign three times its old size? | -1395.19, 1276.24, 124.58 |
| 3 | Look south along the hall, where the rubbish bag (entry 398, now given the cargo crate's mesh) and the barrel (entry 462, removed) stood | Look: is there a crate where the bag was, and no rusty barrel beside it? | -1393.42, 1267.65, 123.10 |
| 4 | Move V to Dogtown's plaza, about (-1937, -2764, 80) | Look: is there an asphalt road across the plaza (along y = -2778, 45 m) that V can stand on? | -1937.5, -2778, 79.75 |
| 5 | Look up over the plaza | Look: does a cable sag across the plaza (along y = -2786, 87 m high at its ends, 84.5 m in the middle)? | -1937.5, -2786, 84.5 |
| 6 | Walk V north from (-1923, -2752) into the ramp of terrain collision (x -1935 to -1911, y -2750 to -2726), which nothing draws | Look: does V walk up into the air, about 6 m over 24 m? | -1923, -2750, 79.7 and -1923, -2726, 85.7 |
| 7 | Move V to the street below H10 (z 22.9), looking north along lane #6774, for up to 3 minutes | Look: does a northbound car swing about 3.5 m to the east and back (the new lane leaves #6774 15 m in and rejoins it at 55 m)? | about -1388.1, 1301.0, 22.9 |

Who can run it: a session driving through REDnode's MCP tools (`test_session_start`, then `game_teleport`, `world_pin`, `game_input` and `game_image` through `test_call`) runs every step once the owner allows the test session in the game; the owner answers each Look, from the game or from the pictures.

#### Second run: results (2026-12-30, 13:42 to 13:52, EDGEweb's script, REDnode 0.106.3, game 2.51)

Five of seven as expected; steps 4 and 7 failed on the test's places, not on what REDbridge wrote. EDGEweb's full answer is in the Current Tests page's `handoffs/RB5-S2-r1`.

| # | Result | Seen |
|---|---|---|
| 1 | Passed | The hall lit strongly red; the light at (-1392.3, 1272, 124.9). Lighting every channel and the world fixed the first run's unseen light |
| 2 | Passed | Bin 90 floats at 124.58. Sign 697 reads scale 3 (box 1.17 x 1.26 m) at the same height, behind the bin rather than above it, so the bin hides most of it |
| 3 | Passed | Bag 398 draws the cargo crate, tilted as the bag was; barrel 462 is gone (scale 0, moved to z -2000 by ArchiveXL) |
| 4 | Failed (placement) | The road is there (a cooked road node, streamed and visible, its collision at 79.75), but the game's ground is higher along y -2778 (80.09, rock at 81.99), so only its north edge shows |
| 5 | Passed | One cable, sagging across the plaza |
| 6 | Passed | V walked up the ramp from (-1931.3, -2745.9, 80.74) to (-1931.3, -2736.4, 83.11), stopped there by a steel beam of the game's; rays hit the terrain node at 80.95, 82.20 and 83.45 m, the slope as built. The start (-1923, -2752) has no ground, and at x -1932 the ramp begins with a 0.58 m edge: start at (-1932, -2753) and jump |
| 7 | Failed (placement) | Cars take the new lane: a pickup and a van stood on its line at (-1389.2, 1296.0) and (-1390.7, 1290.7). But the 3.5 m swing ran over the east kerb and its railing; the pickup knocked the railing down and stopped on it, the van queued behind, so the way back was not seen |

#### Third run (not run yet): steps 4 and 7 placed again

| | |
|---|---|
| Build | REDbridge main 456859e; REDbridge Scene Test 3 (`redbridge_scene_test_3.archive`, 7,282,688 bytes, and its `.xl`), built by `rb5v3-build.py`; in EDGEdeck's library as `redbridge-scene-test-3`, off. It replaces Scene Test 2 (both replace the traffic files): Scene Test 2 comes out at the same deploy |
| Source | `E:\Modding\Cyberpunk 2077\Projects\REDbridgeSceneTest3` |

| # | Do | Should see | Pin at |
|---|---|---|---|
| 4 | Move V to Dogtown's plaza, about (-1926, -2768, 80) | Look: is there an asphalt road 24 m long along y = -2768 (x -1938 to -1914), on the flat paving, that V can stand on? | -1926, -2768, 79.66 |
| 7 | Move V to the street below H10 (z 22.9), looking north along lane #6774, for up to 3 minutes | Look: does a northbound car swing about 1.5 m east and back into its lane (the new lane leaves #6774 15 m in and rejoins it at 55 m, inside the lane's own 5 m)? | about -1390.0, 1301.2, 22.9 |

#### Third run: results (2026-12-30, 17:40 to 17:59, EDGEweb's script; Scene Test 3 in the game since 17:31, on the owner's yes)

Both steps as expected. With steps 1, 2, 3, 5 and 6 of the second run, **RB5 has passed** (all seven steps). EDGEweb's answer is in the Current Tests page's `handoffs/RB5-S3-r1`.

| # | Result | Seen |
|---|---|---|
| 4 | Passed | At (-1920, -2768) V stands on the road at z 79.66: asphalt with white edge lines, flat on the paving (sand of the game's covers its middle, and a digger of the game's stands over its west part) |
| 7 | Passed | Over 4 minutes no northbound car stopped or hit the railing, and nothing queued 20 minutes later; a car was on the old lane 5 m past the detour's end. The 1.5 m swing itself was not measured (thin traffic); the second run saw cars take the lane within half a metre of its line |

Scene Test 3 comes out of the game at the next closing.

## #36: a model over the game's particle mesh (EDGEfx's runs)

The offline part is in the probe (`project.import layout=template over fx_curved_plane.mesh`). The in-game part is EDGEfx's own test, FX35, run by EDGEweb's script on 2026-12-30 (REDnode 0.107.0, game 2.51, REDbridge from main 719e366), one particle emitter per step:

| Step | Mesh in the emitter | Drew? |
|---|---|---|
| 10 | EDGEfx's piece, imported with `layout: "template"` | No: its GLB had no vertex colour |
| 12 | `fx_curved_plane.mesh`, byte for byte, at a new path | Yes |
| 13 | `fx_curved_plane.mesh` exported by REDbridge and imported back with `layout: "template"` | Yes |
| 14 | EDGEfx's triangle | No |
| 15 | The triangle with a white vertex colour | Yes |
| 18 | The white triangle without `layout: "template"` | Yes |

So a particle mesh draws without the layout; what it needs is a vertex colour, since the import writes none as zeros, alpha 0. Since 9339633 the import warns about that in `mesh.warnings`. Still to run: EDGEfx's 20-piece burst that crashed before, retested at about 03:00 on 2026-12-31.

## EDGEweb's runs

| When | Commit | What | Result |
|---|---|---|---|
| 2027-01-01 night | 894b1b6, built from source in a scratch worktree | `tools/cruid-check.py`, `tools/surface-check.py`, `tools/probe.py`, against the game's files read only | All passed. `window-check.mjs` and `capture-check.mjs` not run: they need someone at the desktop |

## #37: the docked window in front, and back in place (REDcode's check with the real game)

Offline: `tools/window-check.mjs` passes (main 4843039). With the real game, REDcode's Game view on a build of REDbridge from main (4843039 or later, or 0.27.0):

| Step | Do | Should see |
|---|---|---|
| 1 | Start the game in windowed mode, then click VS Code so the game is behind it. Note where the game window is | The game window is behind VS Code |
| 2 | Open REDcode's Game view (Run Game in Tab), with REDcode's own bring-to-front call taken out | The game shows in the tab at once, not a black tab; VS Code keeps the focus |
| 3 | Close the Game view tab (undock) | The game window goes back to where it was in step 1, at its size, and the answer's `restored` is `place and size` |
| 4 | Dock again, change the game's resolution in its settings, then undock | The window goes back to step 1's top-left corner at its new size, on screen; `restored` starts with `place (` |

## #38: a copy keeps its parts' numbers (REDcode's check in the game)

Offline: `tools/cruid-check.py` and the probe pass (main 3b03ffa). In the game, REDcode's Ad Editor on a build from main (3b03ffa or later, or 0.27.0):

| Step | Do | Should see |
|---|---|---|
| 1 | Copy a street stand with an ad through `sector.build` (`kind: "copy"`), with REDcode's ad named in its instance data, without REDcode putting the part numbers back by hand | The copy's `CruidDict` is the original's (`cr2w.fileToJson`) |
| 2 | Pack the project, deploy it, and look at the copy in the game | The copy shows REDcode's ad, not its template's |
