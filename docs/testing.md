# Tests

REDbridge's tests: the scripts in `tools/` that need no game, and the tests run in the game. The open in-game tests are also on the owner's Current Tests page, and the dashboard's RB refs name them.

## Scripts (no game)

| Script | What it checks | Run |
|---|---|---|
| `tools/probe.py` | Every method family over the real protocol against the installed game, read only: archives, CR2W documents, textures, imports and exports, sector reads and `sector.build` (every scene kind, removals, changes, copies, roads and cables, terrain), traffic, sound banks, keys off | `npm run probe -- "<Cyberpunk 2077 folder>"` |
| `tools/concurrency-check.py` | Bursts of requests sent at once are all answered with no error (#32) | `python -I tools/concurrency-check.py src/REDbridge/bin/Release/net10.0/REDbridge.exe "<Cyberpunk 2077 folder>"` |
| `tools/mask-check.py` | A masklist of three layer sizes imports with every layer at the largest size (#29) | `python -I tools/mask-check.py <REDbridge.exe> <a new scratch folder>` |
| `tools/keys-check.mjs` | The key store, both ways against REDnode's `keys.mjs` (K4a) | `node tools/keys-check.mjs <REDbridge.exe>` |
| `tools/window-check.mjs` | `window.*` against two Electron stand-ins (#22, #26) | `node tools/window-check.mjs <REDbridge.exe> <electron.exe>` |
| `tools/deep-json-check.py` | Deep files convert to JSON on the big stack (#28) | `python -I tools/deep-json-check.py <REDbridge.exe> <a scratch out folder> [rounds]` |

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

The steps match the Current Tests page and the dashboard's RB5.
