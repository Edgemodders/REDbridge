"""Exercises the bridge over its real protocol: JSON-RPC 2.0, Content-Length framed, on stdio.

    python -I tools/probe.py <path to REDbridge.exe or .dll> "<Cyberpunk 2077 folder>" [out dir]
    npm run probe -- "<Cyberpunk 2077 folder>"        (same thing, using the Release build)

Standard library only. The bridge's stderr log is passed through.
"""
import json, math
import os
import shutil
import subprocess
import struct
import sys
import time
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from safe_dirs import fresh_dir  # noqa: E402  (empties only folders these tools made)


def write_png(path, size=256):
    """A plain RGBA PNG with a gradient, for the import checks."""
    rows = b"".join(b"\x00" + bytes(v for x in range(size) for v in (x % 256, y % 256, 128, 255)) for y in range(size))

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)

    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b""))


def local(relative):
    """A path the bridge answers relative to a project (source\\archive\\...), for this system's os.path."""
    return relative.replace("\\", os.sep)


def from_wine(value):
    """A bridge under Wine answers disk paths as Z:\\..., Wine's drive for /. Off Windows, turn them back
    into Linux paths (docs/linux.md, Paths). Depot paths such as base\\... have no drive and stay as they are."""
    if isinstance(value, str):
        return value[2:].replace("\\", "/") if value[:3] in ("Z:\\", "z:\\") else value
    if isinstance(value, list):
        return [from_wine(v) for v in value]
    if isinstance(value, dict):
        return {k: from_wine(v) for k, v in value.items()}
    return value


class Bridge:
    def __init__(self, exe, game):
        exe = os.path.abspath(exe)
        cmd = ([exe] if exe.lower().endswith(".exe") else ["dotnet", exe]) + ["--game", game]
        self.p = subprocess.Popen(cmd, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=sys.stderr)
        self.n = 0

    def call(self, method, **params):
        self.n += 1
        body = json.dumps({"jsonrpc": "2.0", "id": self.n, "method": method, "params": params}).encode()
        self.p.stdin.write(f"Content-Length: {len(body)}\r\n\r\n".encode() + body)
        self.p.stdin.flush()
        headers = {}
        while True:
            line = self.p.stdout.readline()
            if not line or line == b"\r\n":
                break
            k, v = line.decode().split(":", 1)
            headers[k.strip().lower()] = v.strip()
        msg = json.loads(self.p.stdout.read(int(headers["content-length"])))
        if "error" in msg:
            raise RuntimeError(f"{method}: {msg['error'].get('message')}")
        return from_wine(msg["result"]) if os.name != "nt" else msg["result"]

    def close(self):
        self.p.stdin.close()
        self.p.wait(timeout=30)


def main():
    exe, game = sys.argv[1], sys.argv[2]
    out = sys.argv[3] if len(sys.argv) > 3 else os.path.join(os.getcwd(), "probe-out")
    b = Bridge(exe, game)
    t = time.time()

    def step(name, fn):
        s = time.time()
        r = fn()
        text = str(r)
        print(f"[{time.time() - s:6.2f}s] {name}: {text if len(text) <= 600 else text[:600] + f' ... ({len(text):,} characters)'}")
        return r

    info = step("bridge.info", lambda: b.call("bridge.info"))
    assert info["gameLoaded"], "game not loaded"
    archives = step("archive.archives", lambda: [(a["name"], a["files"]) for a in b.call("archive.archives")][:4])
    page = step("archive.list base/characters", lambda: b.call("archive.list", prefix="base\\characters", limit=3))
    mods_dir = os.path.join(game, "archive", "pc", "mod")
    mod_archives = [f for f in (os.listdir(mods_dir) if os.path.isdir(mods_dir) else []) if f.lower().endswith(".archive")]
    if mod_archives:
        opened = step("archive.openMod " + mod_archives[0], lambda: b.call("archive.openMod", path=os.path.join(mods_dir, mod_archives[0]))["files"])
        print("   first:", [i["name"] for i in b.call("archive.openMod", path=os.path.join(mods_dir, mod_archives[0]))["items"][:3]])
    else:
        print("   archive.openMod: no mod archives in archive/pc/mod, skipped")
    print("   first:", [i["name"] for i in page["items"]])
    hits = step("archive.search .xbm", lambda: b.call("archive.search", query=".xbm", limit=5))
    step("hash.fnv1a64", lambda: b.call("hash.fnv1a64", value="base\\characters"))
    step("sound.events", lambda: (lambda r: (r["count"], r["events"][0]))(b.call("sound.events")))
    print("   ui_menu_value_up hashes to 2913248083:", any(e["name"] == "ui_menu_value_up" and e["hash"] == 2913248083 for e in b.call("sound.events")["events"]))
    banks = step("sound.banks (reads every bank)", lambda: (lambda r: (r["count"], r["objects"]))(b.call("sound.banks")))
    assert banks[0] > 0 and banks[1] > 0, "sound.banks found no banks or objects"
    graph = step("sound.graph ui_menu_value_up", lambda: b.call("sound.graph", events=["ui_menu_value_up", 2913248083, "no_such_event"]))
    assert graph["eventCount"] == 2 and graph["events"][0]["id"] == graph["events"][1]["id"] == 2913248083, "an event by name and by id should be the same"
    assert graph["events"][0]["media"] and graph["unknown"] == ["no_such_event"], "ui_menu_value_up should reach media, and an unknown name be listed"
    switches = step("sound.bankObjects sfx_container switch containers", lambda: b.call("sound.bankObjects", bank="sfx_container", types=[6]))
    read = [o for o in switches["objects"] if o.get("switch", {}).get("cases")]
    print(f"   {len(read)} of {switches['count']} switch containers with their cases read; layout failures: {sum(1 for o in switches['objects'] if o.get('note', '').startswith('Could not'))}")
    assert read and not any(o.get("note", "").startswith("Could not") for o in switches["objects"]), "switch containers should read"
    step("tweakdb.names (offset bits ignored)", lambda: b.call("tweakdb.names", ids=["0xABCDEF0BF5E188EC"]))
    step("tweakdb.types (loads TweakDB)", lambda: (lambda r: (r["file"], r["records"], r["types"][0]))(b.call("tweakdb.types")))
    step("tweakdb.flat Items.money.quality", lambda: b.call("tweakdb.flat", path="Items.money.quality")["value"])
    step("tweakdb.records Clothing", lambda: (lambda r: (r["total"], r["items"][0]))(b.call("tweakdb.records", type="Clothing", flats=["entityName", "displayName", "equipArea"], limit=1, resolveLocKeys=True)))
    converse = "base\\characters\\garment\\player_equipment\\feet\\s1_055_shoe__converse\\s1_055_pma_shoe__converse.mesh"
    items = step("mesh.items (Converse high-tops)", lambda: (lambda r: (len(r["items"]), len(r["looks"]), r["items"][0]["record"] if r["items"] else None))(b.call("mesh.items", path=converse)))
    print("   red_yellow_graphic is Items.CasualShoes_01_basic_01:", any(i["record"] == "Items.CasualShoes_01_basic_01" for i in b.call("mesh.items", path=converse, appearance="red_yellow_graphic")["items"]))

    ent = b.call("archive.list", prefix="base\\characters", limit=50)["items"]
    ent = next((i for i in ent if i["name"].endswith(".ent")), None) or next(iter(ent))
    j = step(f"cr2w.toJson {ent['name']}", lambda: b.call("cr2w.toJson", path=ent["name"], outFile=os.path.join(out, "file.json")))
    step("hash.resolve", lambda: b.call("hash.resolve", hash=ent["hash"]))
    step("cr2w.fromJson (round trip)", lambda: b.call("cr2w.fromJson", jsonFile=j["file"], outFile=os.path.join(out, "file.roundtrip.bin")))
    orig = step("archive.extract (original)", lambda: b.call("archive.extract", path=ent["name"], outFile=os.path.join(out, "file.original.bin")))
    print("   round trip bytes equal:", os.path.getsize(j["file"].replace("file.json", "file.roundtrip.bin")) == orig["bytes"])

    xbm = next((i for i in hits["items"] if i["name"].endswith(".xbm")), None)
    if xbm:
        step(f"texture.toPng {xbm['name']}", lambda: b.call("texture.toPng", path=xbm["name"], outFile=os.path.join(out, "texture.png")))

    # mesh.info and sector.build, for EDGEbuilder: a crate mesh, a crate entity and a light baked into a sector.
    crates = b.call("archive.search", query="cargo_crate", limit=200)["items"]
    mesh = next((i for i in crates if i["name"].endswith(".mesh")), None)
    ent = next((i for i in crates if i["name"].endswith(".ent")), None)
    if mesh and ent:
        mi = step(f"mesh.info {mesh['name']}", lambda: b.call("mesh.info", path=mesh["name"]))
        assert mi["type"] == "mesh" and mi["bounds"] and len(mi["bounds"]["min"]) == 3, mi
        ei = step(f"mesh.info {ent['name']}", lambda: b.call("mesh.info", path=ent["name"]))
        assert ei["type"] == "entity", ei
        print("   entity parts:", [(p["mesh"].split("\\")[-1], p["bounds"] is not None) for p in ei["parts"]][:4], "appearances:", ei["appearances"][:4])
        many = step("mesh.infoMany", lambda: b.call("mesh.infoMany", paths=[mesh["name"], ent["name"], "base\\nope.mesh"]))
        assert many[2]["error"] and not many[0]["error"], many
        scene = {
            "format": 1, "name": "Probe Scene", "game": "2.31",
            "objects": [
                {"id": "crate_a", "kind": "mesh", "resource": mesh["name"], "appearance": (mi["appearances"] or ["default"])[0],
                 "transform": {"position": [-1200.0, 1500.0, 20.0], "rotation": [0, 0, 0.3826834, 0.9238795], "scale": [1, 1, 1]}},
                {"id": "crate_b", "kind": "entity", "resource": ent["name"],
                 "transform": {"position": [-1198.0, 1500.0, 20.0], "rotation": [0, 0, 0, 1], "scale": [1, 1, 1]}, "streaming": {"primary": 120, "secondary": 100}},
                {"id": "lamp", "kind": "light", "props": {"type": "spot", "color": [255, 200, 120], "intensity": 800, "radius": 12, "outerAngle": 60},
                 "transform": {"position": [-1199.0, 1500.0, 23.0], "rotation": [0, 0, 0, 1], "scale": [1, 1, 1]}},
            ],
        }
        project = os.path.join(out, "project")
        os.makedirs(project, exist_ok=True)
        built = step("sector.build", lambda: b.call("sector.build", project=project, scene=scene))
        assert built["nodes"] == 3 and os.path.exists(built["sector"]) and os.path.exists(built["block"]) and os.path.exists(built["xl"]), built
        back = step("cr2w.fileToJson (the sector reads back)", lambda: b.call("cr2w.fileToJson", file=built["sector"]))
        root = json.loads(back["json"])["Data"]["RootChunk"]
        kinds = [n["Data"]["$type"] for n in root["nodes"]]
        data = root["nodeData"]["Data"]
        assert kinds == ["worldMeshNode", "worldEntityNode", "worldStaticLightNode"], kinds
        # Game 2.5's node-data record (worldCompiledNodeInstanceSetupInfo): one entry per node, in node order.
        assert len(data) == 3 and [d["nodeIdx"] for d in data] == ["0", "1", "2"], [d.get("nodeIdx") for d in data]
        assert data[1]["streamingDistance"] == 120 and data[1]["secondaryRefPointDistance"] == 100, data[1]
        crate_ref = b.call("hash.fnv1a64", value="edgebuilder/probe_scene/crate_a")["hash"]
        assert data[0]["globalNodeId"]["hash"] == crate_ref, (data[0]["globalNodeId"], crate_ref)
        print("   sector version", root["version"], "nodes", kinds, "crate_a at", data[0]["transform"]["position"], "streams from", data[0]["streamingRefPoint"])
        blockBack = step("cr2w.fileToJson (the block reads back)", lambda: b.call("cr2w.fileToJson", file=built["block"]))
        desc = json.loads(blockBack["json"])["Data"]["RootChunk"]["descriptors"]
        assert len(desc) == 1 and desc[0]["data"]["DepotPath"]["$value"].endswith("probe_scene.streamingsector"), desc
        # ArchiveXL's streaming: blocks: form in <name>.archive.xl, as EDGEbuilder's bake probe loaded in game 2.5 (issue #13).
        xl_lines = open(built["xl"], encoding="utf-8").read().strip().splitlines()
        assert built["xl"].endswith("probe_scene.archive.xl"), built["xl"]
        assert xl_lines[-3:] == ["streaming:", "  blocks:", "    - " + built["blockPath"]], xl_lines
        assert not os.path.exists(os.path.join(os.path.dirname(built["xl"]), "probe_scene.xl")), "the old probe_scene.xl is still there"
        print("   streaming box", built["streamingBox"], "xl:", xl_lines[-3:], "warnings:", built["warnings"])
        # sector.nodes reads the baked sector back from the project's loose files (issues #11 and #12).
        mine = step("sector.nodes (the baked sector, root)", lambda: b.call("sector.nodes", path=built["sectorPath"], root=os.path.join(project, "source", "archive")))
        assert [i["kind"] for i in mine["items"]] == ["worldMeshNode", "worldEntityNode", "worldStaticLightNode"], mine["items"]
        first = mine["items"][0]
        assert first["resource"] == mesh["name"] and first["ref"] == "edgebuilder/probe_scene/crate_a" and first["hash"] == crate_ref, first
        assert [round(v, 3) for v in first["transform"]["position"]] == [-1200.0, 1500.0, 20.0], first["transform"]
        assert mine["items"][1]["resource"] == ent["name"] and mine["items"][1]["streaming"] == {"primary": 120, "secondary": 100}, mine["items"][1]
        # A solid mesh (issue #15): the node EDGEbuilder's probe proved in game, and whether the mesh can be solid.
        assert isinstance(mi["hasCollision"], bool) and ei["hasCollision"] is None, (mi["hasCollision"], ei["hasCollision"])
        solid_scene = {"format": 1, "name": "Probe Solid", "objects": [
            {"id": "solid", "kind": "mesh", "resource": mesh["name"], "solid": True, "transform": {"position": [-1200.0, 1500.0, 20.0], "rotation": [0, 0, 0, 1], "scale": [1, 1, 1]}},
            {"id": "plain", "kind": "mesh", "resource": mesh["name"], "transform": {"position": [-1198.0, 1500.0, 20.0], "rotation": [0, 0, 0, 1], "scale": [1, 1, 1]}},
            {"id": "far", "kind": "mesh", "resource": mesh["name"], "streaming": {"primary": 120, "secondary": 96}, "transform": {"position": [-1196.0, 1500.0, 20.0], "rotation": [0, 0, 0, 1], "scale": [1, 1, 1]}},
            {"id": "far_solid", "kind": "mesh", "resource": mesh["name"], "solid": True, "streaming": {"primary": 150}, "transform": {"position": [-1194.0, 1500.0, 20.0], "rotation": [0, 0, 0, 1], "scale": [1, 1, 1]}},
        ]}
        solid = step("sector.build (solid: true)", lambda: b.call("sector.build", project=project, scene=solid_scene))
        assert any("no collision data" in w for w in solid["warnings"]) == (not mi["hasCollision"]), (mi["hasCollision"], solid["warnings"])
        solid_nodes = json.loads(b.call("cr2w.fileToJson", file=solid["sector"])["json"])["Data"]["RootChunk"]["nodes"]
        assert [n["Data"]["$type"] for n in solid_nodes] == ["worldInstancedDestructibleMeshNode", "worldMeshNode", "worldMeshNode", "worldInstancedDestructibleMeshNode"], solid_nodes
        node = solid_nodes[0]["Data"]
        assert node["simulationType"] == "Kinematic" and node["isDestructible"] == 0 and node["turnDynamicOnImpulse"] == 0, node
        assert node["mesh"]["DepotPath"]["$value"] == mesh["name"] and len(node["instanceTransforms"]) == 1, node
        # A scene's streaming distance is also a mesh's hide distance; without one the game decides (issue #16).
        hides = [n["Data"]["forceAutoHideDistance"] for n in solid_nodes]
        assert hides == [0, 0, 120, 150], hides
        print("   forceAutoHideDistance:", hides)
        print("   solid:", mesh["name"].split("\\")[-1], "has collision:", mi["hasCollision"], "warnings:", solid["warnings"])
        # Validation refuses a bad scene and writes nothing.
        try:
            b.call("sector.build", project=project, name="bad", scene={"format": 1, "objects": [{"id": "x", "kind": "mesh", "resource": "base\\nope.mesh"}, {"id": "x", "kind": "thing"}]})
            raise AssertionError("a bad scene was accepted")
        except RuntimeError as e:
            print("   bad scene refused:", str(e).splitlines()[0][:100], "...")
            assert not os.path.exists(os.path.join(project, "source", "archive", "edgebuilder", "bad"))

        # More kinds (2026-12-14): particles, effects, decals and occluders, and a light's hide distance,
        # with the defaults base-game 2.51 sectors hold. Game paths seen in 2.51's own sectors.
        at = lambda x, s=1: {"position": [x, 1510.0, 20.0], "rotation": [0, 0, 0, 1], "scale": [s, s, s]}
        kinds_scene = {"format": 1, "name": "Probe Kinds", "objects": [
            {"id": "lamp", "kind": "light", "props": {"type": "point", "radius": 6}, "transform": at(-1200.0)},
            {"id": "lamp_near", "kind": "light", "props": {"radius": 6, "autoHide": 20, "shadows": True}, "transform": at(-1199.0)},
            {"id": "flies", "kind": "particle", "resource": "base\\fx\\environment\\insects\\e_flies.particle", "transform": at(-1198.0)},
            {"id": "sparks", "kind": "effect", "resource": "base\\fx\\environment\\sparks\\e_sparks_cable_electric_failure_small_02.effect", "transform": at(-1197.0)},
            {"id": "dirt", "kind": "decal", "resource": "base\\surfaces\\textures\\decals\\dirt\\dirt_h.mi", "props": {"alpha": 0.5, "color": [1, 0.5, 0.25], "flipX": True}, "transform": at(-1196.0, 2)},
            {"id": "wall", "kind": "occluder", "props": {"type": "Exterior", "autoHideScale": 200}, "transform": at(-1195.0, 4)},
        ]}
        kb = step("sector.build (particle, effect, decal, occluder, lights)", lambda: b.call("sector.build", project=project, scene=kinds_scene))
        assert kb["nodes"] == 6 and not kb["warnings"], kb
        kroot = json.loads(b.call("cr2w.fileToJson", file=kb["sector"])["json"])["Data"]["RootChunk"]
        kn = [n["Data"] for n in kroot["nodes"]]
        kd = kroot["nodeData"]["Data"]
        assert [n["$type"] for n in kn] == ["worldStaticLightNode", "worldStaticLightNode", "worldStaticParticleNode", "worldEffectNode", "worldStaticDecalNode", "worldStaticOccluderMeshNode"], [n["$type"] for n in kn]
        # A light hides at 9 times its radius unless the scene says, and streams in 5 m beyond.
        assert kn[0]["autoHideDistance"] == 54 and kd[0]["streamingDistance"] == 59 and kn[0]["clampAttenuation"] == 1 and kn[0]["enableLocalShadows"] == 0, (kn[0]["autoHideDistance"], kd[0]["streamingDistance"])
        assert kn[1]["autoHideDistance"] == 20 and kd[1]["streamingDistance"] == 25 and kn[1]["enableLocalShadows"] == 1, kn[1]
        assert kn[2]["particleSystem"]["DepotPath"]["$value"] == kinds_scene["objects"][2]["resource"] and kn[2]["forcedAutoHideDistance"] == -1, kn[2]
        assert kd[2]["streamingDistance"] == 25 and kd[2]["nodeFlags"] == "FLAG_AllowForceStreamIn, FLAG_Building", kd[2]
        assert kn[3]["effect"]["DepotPath"]["$value"] == kinds_scene["objects"][3]["resource"] and kd[3]["streamingDistance"] == 30, (kn[3], kd[3])
        dec = kn[4]
        assert dec["material"]["DepotPath"]["$value"] == kinds_scene["objects"][4]["resource"] and dec["alpha"] == 0.5 and dec["horizontalFlip"] == 1, dec
        assert dec["diffuseColorScale"]["Green"] == 0.5 and dec["autoHideDistance"] == 25 and dec["forcedAutoHideDistance"] == 25 and kd[4]["streamingDistance"] == 30, dec
        occ = kn[5]
        assert occ["mesh"]["DepotPath"]["$value"] == "engine\\meshes\\editor\\box_occluder.w2mesh" and occ["occluderType"] == "Exterior" and occ["autohideDistanceScale"] == 200, occ
        assert kd[5]["scale"]["X"] == 4 and kd[5]["nodeFlags"] == "FLAG_AllowForceStreamIn, FLAG_Building, FLAG_AllowDistanceBoosting", kd[5]
        print("   streaming:", [d["streamingDistance"] for d in kd], "light hides at", [kn[0]["autoHideDistance"], kn[1]["autoHideDistance"]], "box:", kb["streamingBox"])
        kinds_back = step("sector.nodes (the kinds, root)", lambda: b.call("sector.nodes", path=kb["sectorPath"], root=os.path.join(project, "source", "archive")))
        assert [i["kind"] for i in kinds_back["items"]] == [n["$type"] for n in kn], kinds_back["items"]
        for bad, why in [({"id": "o", "kind": "occluder", "props": {"type": "Sometimes"}}, "occluder type"), ({"id": "p", "kind": "particle"}, "needs a resource")]:
            try:
                b.call("sector.build", project=project, name="bad_kind", scene={"format": 1, "objects": [dict(bad, transform=at(0.0))]})
                raise AssertionError(f"accepted: {bad}")
            except RuntimeError as e:
                assert why in str(e), str(e)
        print("   refused: a bad occluder type, a particle without its file")

        # Collision (2026-12-14): a collision object's shapes, and a box fitted to a mesh, as the game's
        # plain collision node; sizes as PhysX keeps them (half extents, radius, half length).
        turned = {"rotation": [0, 0, 0.3826834, 0.9238795], "scale": [1, 1, 1]}
        coll_scene = {"format": 1, "name": "Probe Collision", "objects": [
            {"id": "wall", "kind": "collision", "transform": dict(turned, position=[-1200.0, 1520.0, 20.0]), "props": {"material": "metal.physmat", "shapes": [
                {"type": "box", "size": [4, 0.5, 3], "position": [0, 0, 1.5]},
                {"type": "sphere", "radius": 0.75, "position": [3, 0, 0.75], "material": "wood.physmat"},
                {"type": "capsule", "radius": 0.3, "length": 2, "position": [-3, 0, 1.3]}]}},
            {"id": "crate", "kind": "mesh", "resource": mesh["name"], "props": {"collision": "box"}, "transform": dict(turned, position=[-1190.0, 1520.0, 20.0])},
            {"id": "odd", "kind": "collision", "props": {"preset": "Not A Preset", "material": "cheese.physmat"}, "transform": dict(turned, position=[-1185.0, 1520.0, 20.0])},
        ]}
        cb = step("sector.build (collision shapes, a mesh's fitted box)", lambda: b.call("sector.build", project=project, scene=coll_scene))
        assert cb["nodes"] == 4, cb
        assert any("'Not A Preset' is not one of the game's" in w for w in cb["warnings"]) and any("'cheese.physmat'" in w for w in cb["warnings"]) and len(cb["warnings"]) == 2, cb["warnings"]
        croot = json.loads(b.call("cr2w.fileToJson", file=cb["sector"])["json"])["Data"]["RootChunk"]
        cn = [n["Data"] for n in croot["nodes"]]
        cd = croot["nodeData"]["Data"]
        assert [n["$type"] for n in cn] == ["worldCollisionNode", "worldMeshNode", "worldCollisionNode", "worldCollisionNode"], [n["$type"] for n in cn]
        assert [d["nodeIdx"] for d in cd] == ["0", "1", "2", "3"], [d["nodeIdx"] for d in cd]
        # The game's collision setups are unrotated and unscaled, with no global id; the actor carries the turn.
        for d in (cd[0], cd[2]):
            assert d["transform"]["orientation"]["r"] == 1 and d["scale"]["X"] == 1 and d["globalNodeId"]["hash"] == "0" and d["nodeFlags"] == "FLAG_Building", d
        actor = cn[0]["compiledData"]["Data"]["Actors"][0]
        assert round(actor["Orientation"]["k"], 4) == 0.3827 and actor["Position"]["x"]["Bits"] == -1200 * 131072, actor["Orientation"]
        box, ball, pill = actor["Shapes"]
        assert box["ShapeType"] == "Box" and [box["Size"][k] for k in "XYZ"] == [2, 0.25, 1.5] and box["ProxyType"] == "CharacterObstacle", box
        assert box["Preset"]["$value"] == "World Static" and box["Materials"][0]["$value"] == "metal.physmat", box
        assert ball["ShapeType"] == "Sphere" and ball["Size"]["X"] == 0.75 and ball["Materials"][0]["$value"] == "wood.physmat", ball
        assert pill["ShapeType"] == "Capsule" and round(pill["Size"]["X"], 3) == 0.3 and pill["Size"]["Y"] == 1 and round(pill["Rotation"]["j"], 4) == -0.7071, pill
        assert cn[0]["numActors"] == 1 and cn[0]["numShapeInfos"] == 3 and cn[0]["numMaterials"] == 2 and cn[0]["lod"] == 1, cn[0]
        fitted = cn[2]["compiledData"]["Data"]["Actors"][0]["Shapes"][0]
        half = [(mi["bounds"]["max"][k] - mi["bounds"]["min"][k]) / 2 for k in range(3)]
        assert fitted["ShapeType"] == "Box" and all(abs(fitted["Size"][a] - h) < 1e-4 for a, h in zip("XYZ", half)), (fitted["Size"], half)
        print("   wall:", [s["ShapeType"] for s in actor["Shapes"]], "crate's box half extents:", [round(fitted["Size"][a], 3) for a in "XYZ"], "streaming:", [round(d["streamingDistance"], 1) for d in cd])
        coll_back = step("sector.nodes (collision, root)", lambda: b.call("sector.nodes", path=cb["sectorPath"], root=os.path.join(project, "source", "archive")))
        assert [i["kind"] for i in coll_back["items"]] == [n["$type"] for n in cn], coll_back["items"]
        for bad, why in [({"id": "c", "kind": "collision", "props": {"shapes": [{"type": "cone"}]}}, "not box, sphere or capsule"),
                         ({"id": "c", "kind": "collision", "props": {"shapes": [{"type": "box", "size": [1, 0, 1]}]}}, "size must be above 0"),
                         ({"id": "c", "kind": "light", "props": {"collision": "box"}}, "props.collision takes")]:
            try:
                b.call("sector.build", project=project, name="bad_collision", scene={"format": 1, "objects": [dict(bad, transform=at(0.0))]})
                raise AssertionError(f"accepted: {bad}")
            except RuntimeError as e:
                assert why in str(e), str(e)
        print("   refused: a cone, a flat box, a fitted box on a light")

        # Mod files (issue #12): mesh.info and sector.build read a project's loose files and a mod's archive.
        loose = os.path.join(project, "source", "archive")
        copy_mesh, copy_ent = "redbridge_probe\\crate_copy.mesh", "redbridge_probe\\crate_copy.ent"
        b.call("archive.extract", path=mesh["name"], outFile=os.path.join(loose, copy_mesh))
        b.call("archive.extract", path=ent["name"], outFile=os.path.join(loose, copy_ent))
        lm = step("mesh.info (loose file, root)", lambda: b.call("mesh.info", path=copy_mesh, root=loose))
        assert lm["type"] == "mesh" and lm["bounds"] == mi["bounds"] and lm["path"] == copy_mesh, lm
        le = step("mesh.info (loose entity, its parts from the game)", lambda: b.call("mesh.info", path=copy_ent.replace("\\", "/"), root=loose))
        assert le["type"] == "entity" and le["bounds"] == ei["bounds"] and all(p["error"] is None for p in le["parts"]), le
        missing = b.call("mesh.infoMany", paths=[copy_mesh, "redbridge_probe\\nope.mesh", "..\\..\\..\\scene.json"], root=loose)
        assert missing[0]["error"] is None and "nor in the game's archives" in missing[1]["error"] and missing[2]["error"], missing
        print("   not found:", missing[1]["error"][:90], "| outside the folder:", missing[2]["error"][:60])
        try:
            b.call("mesh.info", path=copy_mesh)
            raise AssertionError("a loose file was found without root")
        except RuntimeError as e:
            print("   without root:", str(e).splitlines()[0][:80])
        one = {"id": "copy", "kind": "mesh", "resource": copy_mesh, "transform": {"position": [-1200.0, 1505.0, 20.0], "rotation": [0, 0, 0, 1], "scale": [1, 1, 1]}}
        mod_built = step("sector.build (a loose mesh, root)", lambda: b.call("sector.build", project=project, name="probe_mod", root=loose, scene={"format": 1, "objects": [one]}))
        assert mod_built["nodes"] == 1 and not mod_built["warnings"], mod_built
        try:
            b.call("sector.build", project=project, name="probe_mod_nobounds", scene={"format": 1, "objects": [one]})
            raise AssertionError("a resource found nowhere, without bounds, was accepted")
        except RuntimeError as e:
            print("   no root, no bounds: refused:", str(e).splitlines()[1].strip()[:110])
        with_bounds = dict(one, bounds={"min": lm["bounds"]["min"], "max": lm["bounds"]["max"]})
        warned = b.call("sector.build", project=project, name="probe_mod_bounds", scene={"format": 1, "objects": [with_bounds]})
        assert warned["nodes"] == 1 and any("needs the mod" in w for w in warned["warnings"]), warned
        print("   no root, scene bounds: warning:", warned["warnings"][0][:110])

        # A mod archive in the game's mod folder with a mesh or entity the game does not have, if there is one.
        found = None
        for f in mod_archives:
            for item in b.call("archive.openMod", path=os.path.join(mods_dir, f))["items"]:
                if item["name"].endswith((".mesh", ".ent")) and not b.call("mesh.infoMany", paths=[item["name"]])[0]["error"] is None:
                    found = (os.path.join(mods_dir, f), item["name"])
                    break
            if found:
                break
        if found:
            am = step(f"mesh.info (from {os.path.basename(found[0])})", lambda: b.call("mesh.info", path=found[1], archive=found[0]))
            assert am["error"] is None and am["type"] in ("mesh", "entity"), am
            if am["parts"]:
                print("   parts:", [(p["mesh"].split("\\")[-1], p["bounds"] is not None, (p["error"] or "")[:50]) for p in am["parts"]][:5])
        else:
            print("   mesh.info from a mod archive: no mod mesh or entity outside the game's archives, skipped")
    else:
        print("   mesh.info / sector.build: no cargo_crate mesh and entity found, skipped")

    # sector.find and sector.nodes (issue #11, for EDGEbuilder's world map and inspector): the world's sectors and a sector's nodes.
    every = step("sector.find (reads both streaming blocks)", lambda: b.call("sector.find"))
    secs = every["sectors"]
    assert every["total"] > 20000 and {"exterior", "interior", "quest"} <= {s["kind"] for s in secs}, every["total"]
    assert {s["block"] for s in secs} == {"base", "ep1"}, {s["block"] for s in secs}
    gridded = [s for s in secs if s["grid"]]
    assert gridded and all(s["path"].endswith(f"_{s['level']}.streamingsector") for s in gridded), "a grid name and its level disagree"
    print(f"   {every['total']} sectors, {len(gridded)} with a grid; first:", {k: secs[0][k] for k in ("path", "kind", "grid", "level", "block", "archive")})
    near = step("sector.find (a box in Little China, exterior)", lambda: b.call("sector.find", box={"min": [-1700, 1200, 0], "max": [-1650, 1250, 50]}, kinds=["exterior"], levels=[0]))
    assert near["total"] > 0 and all(s["kind"] == "exterior" and s["level"] == 0 for s in near["sectors"]), near["total"]
    busiest = max(near["sectors"][:12], key=lambda s: b.call("sector.nodes", path=s["path"], kinds=["worldInstancedMeshNode"])["total"])
    nodes = step(f"sector.nodes {busiest['path'].split(chr(92))[-1]} (bounds)", lambda: b.call("sector.nodes", path=busiest["path"], bounds=True))
    items = nodes["items"]
    assert items and all(len(i["transform"]["position"]) == 3 and len(i["transform"]["rotation"]) == 4 for i in items)
    inst = [i for i in items if i["instances"]]
    assert inst, "no instanced mesh in the busiest sector"
    outside = 0
    for e in inst:
        mn, mx = e["bounds"]["min"], e["bounds"]["max"]
        outside += sum(1 for c in e["instances"] if any(c["position"][k] < mn[k] - 5 or c["position"][k] > mx[k] + 5 for k in range(3)))
    assert outside == 0, f"{outside} instanced copies lie outside the box the sector keeps for them"
    shown = [i for i in items if i["resource"]]
    print(f"   {nodes['total']} entries of {nodes['nodes']} nodes, {len(shown)} with a resource, {sum(len(i['instances']) for i in inst)} instanced copies, {sum(1 for i in items if i['ref'])} refs")
    only = b.call("sector.nodes", path=busiest["path"], kinds=["entityNode", "worldCookedStaticMeshNode"])
    assert only["items"] and {i["kind"] for i in only["items"]} <= {"worldEntityNode", "worldCookedStaticMeshNode"}, {i["kind"] for i in only["items"]}
    try:
        b.call("sector.nodes", path=mesh["name"] if mesh else "base\\nope.streamingsector")
        raise AssertionError("sector.nodes took a file that is not a sector")
    except RuntimeError as e:
        print("   not a sector:", str(e)[:90])

    # Variants with their ranges, and sectors that mods and projects add (issue #23, for REDcode's sector layers).
    withv = step("sector.find (variants)", lambda: (lambda r: (r["total"], sum(1 for s in r["sectors"] if s["variants"])))(b.call("sector.find", variants=True)))
    vsecs = [s for s in b.call("sector.find", variants=True, kinds=["exterior"])["sectors"] if s["variants"]]
    assert withv[0] == every["total"] and vsecs and all(isinstance(v["id"], str) and isinstance(v["rangeIndex"], int) for v in vsecs[0]["variants"]), withv
    ranged = b.call("sector.nodes", path=vsecs[0]["path"], ranges=True)
    rs = [i["range"] for i in ranged["items"]]
    assert rs == sorted(rs) and all(0 <= v["rangeIndex"] < ranged["ranges"] for v in vsecs[0]["variants"]), (rs[:10], ranged["ranges"])
    print(f"   {withv[1]} sectors with variants; {vsecs[0]['path'].split(chr(92))[-1]}: {ranged['ranges']} ranges, base {ranged['baseRange']}, variants", [(v["name"], v["rangeIndex"]) for v in vsecs[0]["variants"]][:4])
    from_mods = step("sector.find (sources: mods)", lambda: (lambda r: (r["total"], [(s["mod"], s["archive"]) for s in r["sectors"]][:3], r.get("warnings")))(b.call("sector.find", sources=["mods"])))
    if os.path.isdir(os.path.join(out, "project")):
        mine = step("sector.find (sources: project)", lambda: b.call("sector.find", sources=["project"], project=os.path.join(out, "project")))
        assert mine["total"] >= 1 and all(s["source"] == "project" and s["archive"] for s in mine["sectors"]), mine

    # Occluder copies, a box per copy and where each box came from (issue #25, from REDcode's sector overlaps).
    D = "base\\worlds\\03_night_city\\_compiled\\default\\"
    kn = step("sector.nodes exterior_-11_11_0_1 (bounds: occluder 899)", lambda: next(i for i in b.call("sector.nodes", path=D + "exterior_-11_11_0_1.streamingsector", bounds=True)["items"] if i["index"] == 899))
    assert kn["kind"] == "worldInstancedOccluderNode" and len(kn["instances"]) == 2 and kn["boundsFrom"] == "copies", kn
    assert abs(kn["instances"][0]["position"][0] + 1281.993) < 0.01 and len(kn["instanceBounds"]) == 2, kn["instances"]
    # Copy 0's matrix: x axis (-0.2845, 0.0275, 0), y axis (-0.3086, -3.1979, 0), z axis (0, 0, 8), place (-1281.993, 1524.8115, 25.462); mesh box +-0.001, +-0.5, +-0.5.
    assert all(abs(a - b2) < 0.01 for a, b2 in zip(kn["instanceBounds"][0]["min"] + kn["instanceBounds"][0]["max"], [-1282.1476, 1523.2125, 21.462, -1281.8384, 1526.4105, 29.462])), kn["instanceBounds"][0]
    occ = [i for i in b.call("sector.nodes", path=D + "exterior_-3_2_0_3.streamingsector", bounds=True)["items"] if i["kind"] == "worldInstancedOccluderNode"]
    assert len(occ) == 117 and all(i["instances"] and i["bounds"] and not all(abs(v) < 1e-4 for v in i["bounds"]["min"]) for i in occ), [i for i in occ if not i["bounds"]][:2]
    print(f"   exterior_-3_2_0_3: 117 occluders, {sum(len(i['instances']) for i in occ)} copies, none boxed at the origin")

    # Hide distances (from REDcode, a modder's report of 2026-11-29): a cooked node's are its inner node's.
    hid = step("sector.nodes exterior_-6_4_0_2 (hide)", lambda: len(b.call("sector.nodes", path=D + "exterior_-6_4_0_2.streamingsector")["items"]))
    hid = b.call("sector.nodes", path=D + "exterior_-6_4_0_2.streamingsector")["items"]
    prox = [i for i in hid if i["kind"] == "worldCookedGenericProxyMeshNode"]
    stat = [i for i in hid if i["kind"] == "worldCookedStaticMeshNode"]
    assert len(prox) == 682 and sum(1 for i in prox if i["hide"]["near"] > 0) == 677 and all(i["hide"]["far"] > 0 for i in prox), prox[0]
    assert stat and all(i["hide"]["near"] == 0 and i["hide"]["far"] > 0 for i in stat), stat[0]
    assert abs(hid[53]["hide"]["near"] - 15.5817) < 0.001 and abs(hid[53]["hide"]["far"] - 256.7429) < 0.001, hid[53]
    assert all("hide" not in i for i in hid if i["kind"] == "worldCookedCollisionNode")
    print(f"   exterior_-6_4_0_2: {len(prox)} proxy meshes, 677 hidden up close; entry 53 shows from {hid[53]['hide']['near']:.1f} to {hid[53]['hide']['far']:.1f} m")

    # The four sectors that did not read (issue #30, from REDcode's world index): three store a device's skill
    # checks as a container class WolvenKit's types do not expect, left empty; one has an occluder whose copies
    # read out of step, left out. Each answers with its entries and one warning saying what was left.
    hard = {
        "exterior_-21_-1_0_0": "WindowBlindersControllerPS.windowBlindersSkillChecks left empty",
        "exterior_-17_21_0_0": "AccessPointControllerPS.accessPointSkillChecks left empty",
        "exterior_-23_1_4_0": "WindowControllerPS.windowSkillChecks left empty",
        "ep1\\exterior_-40_-38_0_0": "the occluder's copies do not read as placements",
    }
    for sec, why in hard.items():
        got = step(f"sector.nodes {sec} (issue #30)", lambda: b.call("sector.nodes", path=D + sec + ".streamingsector", bounds=True))
        assert got["items"] and any(why in w for w in got["warnings"]), (len(got["items"]), got["warnings"])

    # cr2w inside parsed buffers (issue #24, from REDcode): an instanced mesh node's inner nodes and its transforms.
    kab = "base\\worlds\\03_night_city\\_compiled\\default\\exterior_-11_11_0_1.streamingsector"
    kdoc = b.call("cr2w.open", path=kab)["doc"]
    kbuf = step("cr2w.getNode (a worldInstancedMeshNodeBuffer)", lambda: (lambda n: (n["kind"], n["type"], [(c["name"], c["count"]) for c in n["children"]]))(b.call("cr2w.getNode", doc=kdoc, path="nodes.179.Data.buffer.Data")))
    assert kbuf == ("class", "worldInstancedMeshNodeBuffer", [("InnerNodes", 570), ("TransformRanges", 570)]), kbuf
    ktr = b.call("cr2w.getNode", doc=kdoc, path="nodes.179.Data.cookedWorldTransformsBuffer.Data")
    assert ktr["type"] == "WorldTransformsBuffer" and ktr["children"][0]["count"] == 2314, ktr
    kmesh = b.call("cr2w.getNode", doc=kdoc, path="nodes.179.Data.buffer.Data.InnerNodes.541.mesh")["value"]
    assert "wat_kab_building_f_ceiling" in kmesh["DepotPath"]["$value"], kmesh
    khits = step("cr2w.search (inside the buffer)", lambda: b.call("cr2w.search", doc=kdoc, query="wat_kab_building_f_ceiling", limit=1000))
    assert any(h["path"] == "nodes.179.Data.buffer.Data.InnerNodes.541.mesh" for h in khits["hits"]), khits["total"]
    ksaved = os.path.join(out, "kabuki.streamingsector")
    b.call("cr2w.save", doc=kdoc, outFile=ksaved)
    b.call("cr2w.close", doc=kdoc)
    korig = os.path.join(out, "kabuki.original.streamingsector")
    b.call("archive.extract", path=kab, outFile=korig)
    with open(korig, "rb") as f1, open(ksaved, "rb") as f2:
        # WolvenKit re-encodes a few bytes of a sector (header, some node fields), as 0.17.0 did: same size, not the same bytes.
        assert len(f1.read()) == len(f2.read()), "an unchanged save changed the sector's size"
    kdoc = b.call("cr2w.open", file=ksaved)["doc"]
    kinv = b.call("cr2w.patch", doc=kdoc, ops=[
        {"op": "replace", "path": "nodes.179.Data.buffer.Data.InnerNodes.541.forcedAutoHideDistance", "value": 123.5},
        {"op": "replace", "path": "nodes.179.Data.cookedWorldTransformsBuffer.Data.Transforms.0.scale.X", "value": 2.5},
    ])["inverse"]
    b.call("cr2w.save", doc=kdoc)
    b.call("cr2w.close", doc=kdoc)
    kdoc = b.call("cr2w.open", file=ksaved)["doc"]
    kback = [b.call("cr2w.getNode", doc=kdoc, path=q)["value"] for q in ("nodes.179.Data.buffer.Data.InnerNodes.541.forcedAutoHideDistance", "nodes.179.Data.cookedWorldTransformsBuffer.Data.Transforms.0.scale.X")]
    assert abs(kback[0] - 123.5) < 1e-3 and abs(kback[1] - 2.5) < 1e-4, kback
    b.call("cr2w.patch", doc=kdoc, ops=kinv)
    assert b.call("cr2w.getNode", doc=kdoc, path="nodes.179.Data.buffer.Data.InnerNodes.541.forcedAutoHideDistance")["value"] == kinv[1]["value"]
    b.call("cr2w.close", doc=kdoc)
    print("   patched inside both buffers, saved, read back, undone:", kback)

    # sector.build roads and cables (step 7 of the NCWE review, for EDGEmap): the game's bendable meshes laid along a curve.
    road_mesh = "base\\worlds\\03_night_city\\sectors\\_external\\road_meshes\\bended\\br_e574f02f_rt_1way_1lane_no_sidewalk_12m.mesh"
    cable_mesh = "base\\environment\\decoration\\electronics\\attachments\\cables\\bended_cables\\bended_mesh_r15_sub_20_triangle.mesh"
    roads_project = os.path.join(out, "roads-project")
    fresh_dir(roads_project)
    roads_scene = {"format": 1, "name": "Probe Roads", "objects": [
        {"id": "street", "kind": "road", "resource": road_mesh, "props": {"points": [[-1200, 1500, 20], [-1170, 1510, 21], [-1140, 1540, 22]]}},
        {"id": "wire", "kind": "cable", "resource": cable_mesh, "props": {"points": [[-1200, 1500, 30], [-1190, 1500, 28.5], [-1180, 1500, 30]]}},
    ]}
    rb = step("sector.build (road and cable)", lambda: b.call("sector.build", project=roads_project, scene=roads_scene))
    rroot = json.loads(b.call("cr2w.fileToJson", file=rb["sector"])["json"])["Data"]["RootChunk"]
    rtypes = [n["Data"]["$type"] for n in rroot["nodes"]]
    road_node = rroot["nodes"][rtypes.index("worldCookedBendedMeshNode")]["Data"]["buffer"]["Data"]
    cable_node = rroot["nodes"][rtypes.index("worldCookedCableMeshNode")]["Data"]["buffer"]["Data"]
    road_entries = [e for e in rroot["nodeData"]["Data"] if int(e["nodeIdx"]) == rtypes.index("worldCookedBendedMeshNode")]
    print(f"   nodes {rtypes}; road pieces {len(road_node['InnerNodes'])} of {road_node['InnerNodes'][0]['deformationDataCount']} frames; cable pieces {len(cable_node['InnerNodes'])} of {cable_node['InnerNodes'][0]['deformationDataCount']} frames")
    assert rtypes.count("worldCookedBendedMeshNode") == 1 and rtypes.count("worldCookedCableMeshNode") == 1 and rtypes.count("worldCollisionNode") == len(road_node["InnerNodes"]), rtypes
    assert sorted(e["instanceIndex"] for e in road_entries) == list(range(len(road_node["InnerNodes"]))), "each road piece needs its own entry"
    assert len(road_node["DeformationData"]) == sum(i["deformationDataCount"] for i in road_node["InnerNodes"]) and len(road_node["DeformedBoxes"]) == len(road_node["InnerNodes"])
    assert cable_node["InnerNodes"][0]["deformationDataCount"] == 21, "a game cable tube has 21 joints"
    try:
        b.call("sector.build", project=roads_project, name="bad", scene={"format": 1, "objects": [{"id": "r", "kind": "road", "resource": cable_mesh, "props": {"points": [[0, 0, 0], [10, 0, 0]]}}]})
        raise AssertionError("a cable tube taken as a road piece should be refused")
    except RuntimeError as e:
        assert "not a road piece" in str(e), e
        print("   a cable tube as a road: refused")

    # sector.build terrain (REDbridge #34): a 16-bit height PNG baked as the game's terrain collision cells.
    terrain_project = os.path.join(out, "terrain-project")
    fresh_dir(terrain_project)
    tw, th, tsp, tox, toy = 40, 30, 4.0, 1037.0, 2011.0
    theights = [20 + 0.05 * c * tsp + 3 * math.sin(r / 5) for r in range(th) for c in range(tw)]
    tlo, thi = min(theights), max(theights)
    trows = b"".join(b"\x00" + b"".join(struct.pack(">H", round((v - tlo) / (thi - tlo) * 65535)) for v in theights[r * tw:(r + 1) * tw]) for r in range(th))
    def pchunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)
    tpng = os.path.join(terrain_project, "heights.png")
    with open(tpng, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + pchunk(b"IHDR", struct.pack(">IIBBBBB", tw, th, 16, 0, 0, 0, 0)) + pchunk(b"IDAT", zlib.compress(trows)) + pchunk(b"IEND", b""))
    tb2 = step("sector.build (terrain)", lambda: b.call("sector.build", project=terrain_project, scene={"format": 1, "name": "Probe Terrain", "objects": [
        {"id": "ground", "kind": "terrain", "props": {"heights": "heights.png", "origin": [tox, toy], "spacing": tsp, "range": [tlo, thi]}}]}))
    troot = json.loads(b.call("cr2w.fileToJson", file=tb2["sector"])["json"])["Data"]["RootChunk"]
    tcells = [n["Data"] for n in troot["nodes"] if n["Data"]["$type"] == "worldTerrainCollisionNode"]
    twant = (int((tox + (tw - 1) * tsp) // 128) - int(tox // 128) + 1) * (int((toy + (th - 1) * tsp) // 128) - int(toy // 128) + 1)
    import base64
    tgeom = base64.b64decode(tcells[0]["heightfieldGeometry"]["Bytes"]) if tcells else b""
    print(f"   {len(tcells)} collision cells of {twant} expected; height field {tgeom[:8]}, {len(tgeom):,} bytes")
    assert len(tcells) == twant and tgeom[:8] == b"NXS\x01HFHF" and len(tgeom) == 86 + 264 * 264 * 4, "terrain cells"
    # #34 step 2: the same ground with a surface: a mesh per cell on the game's terrain layout, its textures and mask.
    tb3 = step("sector.build (terrain with a surface)", lambda: b.call("sector.build", project=terrain_project, scene={"format": 1, "name": "Probe Terrain", "objects": [
        {"id": "ground", "kind": "terrain", "props": {"heights": "heights.png", "origin": [tox, toy], "spacing": tsp, "range": [tlo, thi], "surface": True}}]}))
    troot = json.loads(b.call("cr2w.fileToJson", file=tb3["sector"])["json"])["Data"]["RootChunk"]
    tmeshes = [n["Data"] for n in troot["nodes"] if n["Data"]["$type"] == "worldTerrainMeshNode"]
    tarc = os.path.join(terrain_project, "source", "archive")
    tm = json.loads(b.call("cr2w.fileToJson", file=os.path.join(tarc, tmeshes[0]["meshRef"]["DepotPath"]["$value"]))["json"])["Data"]["RootChunk"] if tmeshes else None
    tlay = tm["renderResourceBlob"]["Data"]["header"]["renderChunkInfos"][0]["chunkVertices"]["vertexLayout"] if tm else {}
    tvals = {list(v.keys())[-1]: v[list(v.keys())[-1]] for v in tm["preloadLocalMaterialInstances"][0]["Data"]["values"]} if tm else {}
    tmask = json.loads(b.call("cr2w.fileToJson", file=os.path.join(tarc, tvals["MultilayerMask"]["DepotPath"]["$value"]))["json"])["Data"]["RootChunk"] if tvals else None
    tlayers = tmask["renderResourceBlob"]["renderResourceBlobPC"]["Data"]["header"]["numLayers"] if tmask else 0
    print(f"   {len(tmeshes)} surface meshes; layout {tlay.get('slotMask')}/{tlay.get('hash')}; mask layers {tlayers}")
    assert tmeshes and tlay.get("slotMask") == 129 and tlay.get("hash") == 508862805 and tlayers == 16, "terrain surface"

    # traffic.lanes and traffic.build (step 8 of the NCWE review): the game's lanes read, and written back with one more.
    tfolder = "base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\"
    tfiles = ["all.traffic_persistent", "all.lane_polygons", "all.lane_connections", "all.spatial_representation"]
    lanes_all = step("traffic.lanes", lambda: b.call("traffic.lanes", limit=20000))
    print(f"   {lanes_all['total']:,} lanes from {lanes_all['archive']}")
    traffic_project = os.path.join(out, "traffic-project")
    fresh_dir(traffic_project)
    step("traffic.build (no new lanes)", lambda: b.call("traffic.build", project=traffic_project, lanes=[])["written"])
    import hashlib
    for tf in tfiles:
        gpath = os.path.join(traffic_project, "game-" + tf)
        b.call("archive.extract", path=tfolder + tf, outFile=gpath)
        same = hashlib.sha256(open(gpath, "rb").read()).digest() == hashlib.sha256(open(os.path.join(traffic_project, "source", "archive", local(tfolder + tf)), "rb").read()).digest()
        assert same, f"{tf} with no new lanes should be the game's byte for byte"
    print("   no new lanes: all four files byte for byte the game's")
    drive = next(l for l in lanes_all["lanes"] if "Road" in l["flags"] and not {"TrafficDisabled", "Intersection", "NoAIDriving", "GPSOnly"} & set(l["flags"]) and len(l["points"]) >= 3)
    e1, e0 = drive["points"][-1], drive["points"][-2]
    dn = math.dist(e0, e1) or 1
    carry = [[e1[k] + (e1[k] - e0[k]) / dn * s for k in range(3)] for s in (0, 15, 30)]
    tb = step("traffic.build (a lane carrying on from a game lane)", lambda: b.call("traffic.build", project=traffic_project, lanes=[{"id": "probe_lane", "kind": "road", "points": carry, "prev": [{"game": drive["id"]}]}]))
    assert tb["added"] == 1 and tb["gameLanes"] == lanes_all["total"], tb
    tconn = json.loads(b.call("cr2w.fileToJson", file=os.path.join(traffic_project, "source", "archive", local(tfolder + tfiles[2])))["json"])["Data"]["RootChunk"]["data"]
    led = [int(o["laneIndex"]) for o in next(e for e in tconn if int(e["index"]) == drive["index"])["value"]["outlanes"]]
    assert lanes_all["total"] in led, "the game lane should lead into the new one"
    print("   the game lane leads into the new lane")

    # sector.build removals (issue #18, for EDGEbuilder's doors): ArchiveXL node deletions in the .xl, checked against the sector.
    rm_project = os.path.join(out, "removal-project")
    fresh_dir(rm_project)
    # ArchiveXL deletes node-data entries: a removal names sector.nodes' index, and expectedNodes is the entry count.
    with_hash = next((i for i in items if i["hash"] and i["kind"] != "worldEntityNode"), None)
    assert with_hash, "no node with a global id in the busiest sector"
    plain = next(i for i in items if i["index"] != with_hash["index"])
    sec = busiest["path"]
    entries = nodes["total"]
    wrong_kind = "worldEntityNode" if with_hash["kind"] != "worldEntityNode" else "worldStaticMeshNode"
    asked = [
        {"sector": sec, "index": with_hash["index"], "kind": with_hash["kind"], "hash": with_hash["hash"]},
        {"sector": sec.replace("\\", "/"), "index": plain["index"], "kind": plain["kind"].removeprefix("world")},
        {"sector": sec, "index": plain["index"], "kind": plain["kind"]},
        {"sector": sec, "index": with_hash["index"], "kind": wrong_kind},
        {"sector": sec, "index": with_hash["index"], "kind": with_hash["kind"], "hash": "0x1"},
        {"sector": sec, "index": entries, "kind": with_hash["kind"]},
        {"sector": "base\\worlds\\nope.streamingsector", "index": 0, "kind": "worldEntityNode"},
    ]
    only_rm = step("sector.build (removals only)", lambda: b.call("sector.build", project=rm_project, scene={"format": 1, "name": "Probe Removals", "objects": []}, removals=asked))
    assert only_rm["sector"] is None and only_rm["block"] is None and only_rm["xl"] and only_rm["nodes"] == 0, only_rm
    removed_at = sorted(r["index"] for r in only_rm["removed"])
    assert removed_at == sorted({with_hash["index"], plain["index"]}), only_rm["removed"]
    assert all(r["proxyOf"] is None for r in only_rm["removed"]), only_rm["removed"]
    assert {r["node"] for r in only_rm["removed"]} == {with_hash["node"], plain["node"]}, only_rm["removed"]
    whys = [r["why"] for r in only_rm["refused"]]
    assert len(whys) == 4, whys
    assert any("not a " + wrong_kind in w for w in whys), whys
    assert any("does not have the id 1:" in w for w in whys), whys
    assert any(f"has {entries} node-data entries" in w for w in whys), whys
    assert any(r["sector"].endswith("nope.streamingsector") for r in only_rm["refused"]), whys
    assert any("twice" in w for w in only_rm["warnings"]), only_rm["warnings"]
    xl = open(only_rm["xl"], encoding="utf-8").read()
    first = min(with_hash["index"], plain["index"])
    assert "blocks:" not in xl and f"  sectors:\n    - path: {sec}\n      expectedNodes: {entries}\n      nodeDeletions:\n        - index: {first}\n" in xl, xl
    print(f"   removed entries {removed_at}, refused {len(whys)}:", [w[:60] for w in whys])

    # An entity's proxy mesh goes with it (EDGEbuilder's D0: V's flat door, its proxy in exterior_-11_9_0_1, entry 254).
    # Found by its hash: game 2.51 rebuilt the door's sector (853 entries to 895; the door moved from entry 288 to 238).
    door_sec = "base\\worlds\\03_night_city\\_compiled\\default\\exterior_-22_19_1_0.streamingsector"
    door = b.call("sector.nodes", path=door_sec)
    door_entry = next(i for i in door["items"] if str(i["hash"]) == "6132383399567759307")
    door_at = door_entry["index"]
    assert door_entry["kind"] == "worldEntityNode" and door_entry["hash"], door_entry
    with_proxy = step("sector.build (V's door, with its proxy)", lambda: b.call("sector.build", project=rm_project, scene={"format": 1, "name": "Probe Door", "objects": []}, removals=[{"sector": door_sec, "index": door_at, "kind": "entityNode", "hash": door_entry["hash"]}]))
    proxies = [r for r in with_proxy["removed"] if r["proxyOf"]]
    assert any(r["sector"].endswith("exterior_-11_9_0_1.streamingsector") and r["index"] == 254 and r["kind"] == "worldEntityProxyMeshNode" for r in proxies), with_proxy["removed"]
    assert all(r["proxyOf"]["index"] == door_at for r in proxies), proxies
    door_xl = open(with_proxy["xl"], encoding="utf-8").read()
    assert f"expectedNodes: {door['total']}\n" in door_xl and "        - index: 254\n          type: worldEntityProxyMeshNode\n" in door_xl, door_xl
    print(f"   {door['total']} entries; proxies:", [(r["sector"].split(chr(92))[-1], r["index"]) for r in proxies])
    again = step("sector.build (V's door again, proxies kept)", lambda: b.call("sector.build", project=rm_project, scene={"format": 1, "name": "Probe Door", "objects": []}, removals=[{"sector": door_sec, "index": door_at, "kind": "entityNode"}]))
    assert len(again["removed"]) == len(with_proxy["removed"]), again["removed"]
    no_proxy = b.call("sector.build", project=rm_project, scene={"format": 1, "name": "Probe Door", "objects": []}, removals=[{"sector": door_sec, "index": door_at, "kind": "entityNode", "proxies": False}])
    assert len(no_proxy["removed"]) == 1 and "worldEntityProxyMeshNode" not in open(no_proxy["xl"], encoding="utf-8").read(), no_proxy
    none_left = step("sector.build (every removal refused)", lambda: b.call("sector.build", project=rm_project, scene={"format": 1, "name": "Probe Removals", "objects": []}, removals=asked[3:]))
    assert none_left["xl"] is None and not os.path.exists(only_rm["xl"]) and any("Nothing written" in w for w in none_left["warnings"]), none_left
    if mesh and ent:
        both = step("sector.build (objects and a removal)", lambda: b.call("sector.build", project=rm_project, scene=scene, removals=asked[:1]))
        both_xl = open(both["xl"], encoding="utf-8").read()
        assert both["sector"] and both["nodes"] == 3 and len(both["removed"]) == 1 and "  blocks:\n" in both_xl and "  sectors:\n" in both_xl, both_xl
        gone = step("sector.build (the same scene, objects gone)", lambda: b.call("sector.build", project=rm_project, scene={**scene, "objects": []}, removals=asked[:1]))
        assert gone["sector"] is None and not os.path.exists(both["sector"]) and any("earlier bake" in w for w in gone["warnings"]), gone

    # sector.build part removals and changes (step 3 of the NCWE review): ArchiveXL's instance and actor deletions and node mutations.
    # Found by kind in 2.51 sectors that hold an instanced mesh, a collision node, a destructible and a spawner.
    def first_of(path, kind, parts=None):
        got = b.call("sector.nodes", path=path)
        for i in got["items"]:
            if i["kind"] == kind and (parts is None or len(i.get(parts) or []) >= 3):
                return i, got["total"]
        raise AssertionError(f"no {kind} in {path}")
    ed_sec = "base\\worlds\\03_night_city\\_compiled\\default\\exterior_-37_-41_0_0.streamingsector"
    ed_im, ed_total = first_of(ed_sec, "worldInstancedMeshNode", "instances")
    ed_co, _ = first_of(ed_sec, "worldCookedCollisionNode", "actors")
    ed_st, _ = first_of(ed_sec, "worldCookedStaticMeshNode")
    de_sec = "base\\worlds\\03_night_city\\_compiled\\default\\exterior_-3_-14_2_0.streamingsector"
    ed_de, _ = first_of(de_sec, "worldInstancedDestructibleMeshNode", "instances")
    sp_sec = "base\\worlds\\03_night_city\\_compiled\\default\\exterior_-11_1_2_1.streamingsector"
    ed_sp, _ = first_of(sp_sec, "worldPopulationSpawnerNode")
    n_im, n_co, n_de = len(ed_im["instances"]), len(ed_co["actors"]), len(ed_de["instances"])
    assert all(len(a["position"]) == 3 and len(a["rotation"]) == 4 for a in ed_co["actors"]), ed_co["actors"][:2]
    st_at = ed_st["transform"]["position"]
    ed_removals = [
        {"sector": ed_sec, "index": ed_im["index"], "kind": ed_im["kind"], "instances": [0, 2]},
        {"sector": ed_sec, "index": ed_co["index"], "kind": ed_co["kind"], "actors": [1]},
        {"sector": ed_sec, "index": ed_co["index"], "kind": ed_co["kind"], "actors": [n_co]},
        {"sector": de_sec, "index": ed_de["index"], "kind": ed_de["kind"], "actors": [0]},
    ]
    ed_changes = [
        {"sector": ed_sec, "index": ed_st["index"], "kind": ed_st["kind"], "position": [st_at[0], st_at[1], st_at[2] + 5], "scale": [2, 2, 2]},
        {"sector": ed_sec, "index": ed_im["index"], "kind": ed_im["kind"], "instances": [{"index": 1, "position": [v + 1 for v in ed_im["instances"][1]["position"]]}]},
        {"sector": de_sec, "index": ed_de["index"], "kind": ed_de["kind"], "instances": [{"index": 1, "orientation": [0, 0, 0.7071068, 0.7071068]}]},
        {"sector": ed_sec, "index": ed_co["index"], "kind": ed_co["kind"], "actors": [{"index": 0, "position": [v + 0.5 for v in ed_co["actors"][0]["position"]]}]},
        {"sector": sp_sec, "index": ed_sp["index"], "kind": ed_sp["kind"], "record": "Character.Judy", "appearance": "judy_default"},
        {"sector": door_sec, "index": door_at, "kind": "entityNode", "position": [door_entry["transform"]["position"][0] + 2] + door_entry["transform"]["position"][1:], "orientation": [0, 0, 0.3826834, 0.9238795]},
        {"sector": ed_sec, "index": ed_st["index"], "kind": ed_st["kind"], "appearance": "x"},
        {"sector": ed_sec, "index": ed_co["index"] + 0, "kind": ed_co["kind"], "actors": [{"index": 2, "scale": [2, 2, 2]}]},
        {"sector": sp_sec, "index": ed_sp["index"], "kind": ed_sp["kind"]},
        {"sector": de_sec, "index": ed_de["index"], "kind": "worldStaticMeshNode", "position": [0, 0, 0]},
    ]
    eds = step("sector.build (part removals and changes)", lambda: b.call("sector.build", project=rm_project, scene={"format": 1, "name": "Probe Edits", "objects": []}, removals=ed_removals, changes=ed_changes))
    assert eds["sector"] is None and eds["xl"], eds
    by = {(r["sector"].split(chr(92))[-1], r["index"]): r for r in eds["removed"]}
    assert by[("exterior_-37_-41_0_0.streamingsector", ed_im["index"])]["instances"] == [0, 2], eds["removed"]
    assert by[("exterior_-37_-41_0_0.streamingsector", ed_co["index"])]["actors"] == [1], eds["removed"]
    rwhys = [r["why"] for r in eds["refused"]]
    assert len(rwhys) == 2 and any(f"has {n_co} actors, so there is no actor {n_co}" in w for w in rwhys) and any("has instances, not actors" in w for w in rwhys), rwhys
    ch = {(r["sector"].split(chr(92))[-1], r["index"]): r for r in eds["changed"]}
    assert ch[("exterior_-37_-41_0_0.streamingsector", ed_st["index"])]["what"] == ["position", "scale"], eds["changed"]
    assert ch[("exterior_-11_1_2_1.streamingsector", ed_sp["index"])]["what"] == ["appearance", "record"], eds["changed"]
    door_proxy = ch[("exterior_-11_9_0_1.streamingsector", 254)]
    assert door_proxy["proxyOf"]["index"] == door_at and door_proxy["kind"] == "worldEntityProxyMeshNode", door_proxy
    cwhys = [r["why"] for r in eds["refusedChanges"]]
    assert len(cwhys) == 4, cwhys
    assert any("in changes twice" in w for w in cwhys) and any("does not scale collision actors" in w for w in cwhys), cwhys
    assert any("nothing to change" in w for w in cwhys) and any("not a worldStaticMeshNode" in w for w in cwhys), cwhys
    exl = open(eds["xl"], encoding="utf-8").read()
    assert f"          expectedInstances: {n_im}\n          instanceDeletions: [0, 2]\n" in exl, exl
    assert f"          expectedActors: {n_co}\n          actorDeletions: [1]\n" in exl, exl
    assert f"          expectedInstances: {n_im}\n          instanceMutations:\n            - index: 1\n              position: [" in exl, exl
    assert f"          expectedActors: {n_co}\n          actorMutations:\n            - index: 0\n              position: [" in exl, exl
    assert "          scale: [2, 2, 2]\n" in exl and "          recordID: 'Character.Judy'\n" in exl and "          appearance: 'judy_default'\n" in exl, exl
    de_part = exl[exl.index("exterior_-3_-14_2_0"):]
    assert f"          expectedInstances: {n_de}\n          instanceMutations:\n            - index: 1\n              position: [" in de_part and "              orientation: [0, 0, 0.7071068, 0.7071068]\n" in de_part, de_part
    proxy_part = exl[exl.index("exterior_-11_9_0_1"):]
    assert "        - index: 254\n          type: worldEntityProxyMeshNode\n          position: [" in proxy_part, proxy_part
    assert f"expectedNodes: {ed_total}\n" in exl, exl
    # A change of an entry the same bake removes whole is refused.
    clash = b.call("sector.build", project=rm_project, scene={"format": 1, "name": "Probe Edits", "objects": []},
                   removals=[{"sector": ed_sec, "index": ed_st["index"], "kind": ed_st["kind"]}], changes=ed_changes[:1])
    assert [r["why"] for r in clash["refusedChanges"]] == [f"entry {ed_st['index']} is removed in this bake"], clash
    print(f"   removed parts of 2 entries, changed {len(eds['changed'])} (door's proxy moved with it), refused {len(rwhys)} + {len(cwhys)}")

    # sector.build copies (step 4 of the NCWE review): a game entry copied into the scene's sector, whole or turned from cooked into plain.
    def kinds_in(path):
        got = {}
        for i in b.call("sector.nodes", path=path)["items"]:
            got.setdefault(i["kind"], i)
        return got
    in_a, in_b = kinds_in(ed_sec), kinds_in(de_sec)
    copy_of = [
        ("worldCookedStaticMeshNode", ed_sec, in_a, "worldMeshNode"),
        ("worldInstancedMeshNode", ed_sec, in_a, "worldMeshNode"),
        ("worldCookedStaticDecalNode", de_sec, in_b, "worldStaticDecalNode"),
        ("worldStaticLightNode", de_sec, in_b, "worldStaticLightNode"),
        ("worldStaticSoundEmitterNode", de_sec, in_b, "worldStaticSoundEmitterNode"),
        ("worldEntityNode", de_sec, in_b, "worldEntityNode"),
        ("worldInstancedDestructibleMeshNode", de_sec, in_b, "worldInstancedDestructibleMeshNode"),
    ]
    copy_objs = []
    for n, (kind, path, got, _) in enumerate(copy_of):
        src = got[kind]
        frm = {"sector": path, "index": src["index"], "kind": kind, "hash": src["hash"]}
        if "Instanced" in kind:
            frm["instance"] = 0
        copy_objs.append({"id": f"copy{n}", "kind": "copy", "from": frm, "transform": {"position": [3.0 * n, 0, 0], "rotation": [0, 0, 0, 1], "scale": src["transform"]["scale"]}})
    copy_project = os.path.join(out, "copy-project")
    fresh_dir(copy_project)
    cp = step("sector.build (copies of 7 kinds of game entry)", lambda: b.call("sector.build", project=copy_project, scene={"format": 1, "name": "Probe Copies", "objects": copy_objs}))
    assert cp["nodes"] == len(copy_objs) and any("instance data" in w for w in cp["warnings"]), cp
    back = b.call("sector.nodes", path=cp["sectorPath"], root=os.path.join(copy_project, "source", "archive"))
    for item, (kind, path, got, made) in zip(back["items"], copy_of):
        src = got[kind]
        assert item["kind"] == made and item["resource"] == src["resource"], (kind, item, src)
        assert abs(item["streaming"]["primary"] - src["streaming"]["primary"]) < 0.01, (kind, item["streaming"], src["streaming"])
    # A plain node is copied whole: the light's node is the game's, value for value.
    b.call("cr2w.toJson", path=de_sec, outFile=os.path.join(out, "copy-src.json"))
    b.call("cr2w.fileToJson", file=cp["sector"], outFile=os.path.join(out, "copy-out.json"))
    src_root = json.load(open(os.path.join(out, "copy-src.json"), encoding="utf-8"))["Data"]["RootChunk"]
    out_root = json.load(open(os.path.join(out, "copy-out.json"), encoding="utf-8"))["Data"]["RootChunk"]
    light_src = src_root["nodes"][in_b["worldStaticLightNode"]["node"]]["Data"]
    light_out = out_root["nodes"][3]["Data"]
    assert json.dumps(light_src, sort_keys=True) == json.dumps(light_out, sort_keys=True), "the copied light differs from the game's"
    # #38: the copied entity's instance data keeps its part numbers (CruidDict), which the game matches to the template.
    cruid = lambda n: ((((n.get("instanceData") or {}).get("Data") or {}).get("buffer") or {}).get("Data") or {}).get("CruidDict")
    ent_src = src_root["nodes"][in_b["worldEntityNode"]["node"]]["Data"]
    ent_out = out_root["nodes"][5]["Data"]
    print(f"   the copied entity's part numbers: {cruid(ent_src)} -> {cruid(ent_out)}")
    assert cruid(ent_out) == cruid(ent_src), "the copied entity's CruidDict differs from the game's (#38)"
    bad_copies = [
        {"id": "c", "kind": "copy", "from": {"sector": ed_sec, "index": in_a["worldCookedCollisionNode"]["index"], "kind": "cookedCollisionNode"}, "transform": {}},
        {"id": "i", "kind": "copy", "from": {"sector": ed_sec, "index": in_a["worldInstancedMeshNode"]["index"], "kind": "instancedMeshNode"}, "transform": {}},
        {"id": "k", "kind": "copy", "from": {"sector": ed_sec, "index": in_a["worldInstancedMeshNode"]["index"], "kind": "entityNode"}, "transform": {}},
        {"id": "f", "kind": "copy", "transform": {}},
    ]
    try:
        b.call("sector.build", project=copy_project, scene={"format": 1, "name": "Probe Copies", "objects": bad_copies})
        raise AssertionError("bad copies were baked")
    except Exception as e:
        msg = str(e)
        assert "collision is not copied" in msg and "give from.instance" in msg and "not a worldEntityNode" in msg and "a copy needs from" in msg, msg
    print(f"   copied {len(copy_objs)} kinds, read back with their resources and streaming; the light's node equal to the game's; 4 bad copies refused")

    # loc.searchLines, loc.lines and loc.newLinesFile (issue #9, for EDGEquest): spoken lines with their voice-over and length.
    found = step("loc.searchLines 'choom' (builds the index)", lambda: (lambda r: (r["total"], r["items"][0]))(b.call("loc.searchLines", query="choom", language="en-us", limit=50)))
    assert found[0] > 0, found
    again = step("loc.searchLines 'need help' (index kept)", lambda: b.call("loc.searchLines", query="need help", language="en-us", limit=50))
    ids = [i["stringId"] for i in b.call("loc.searchLines", query="choom", language="en-us", limit=50)["items"]] + [i["stringId"] for i in again["items"]]
    lines = step(f"loc.lines ({len(ids)} ids)", lambda: b.call("loc.lines", stringIds=ids + ["1"], language="en-us"))
    assert len(lines) == len(ids) + 1 and all(l["female"] is not None and l["file"] for l in lines[:-1]) and lines[-1]["female"] is None, lines[-1]
    voiced = [l for l in lines if l["voice"] and l["length"]]
    assert voiced, "no line came back with a voice and a length"
    print(f"   {len(voiced)} of {len(ids)} voiced; first:", {k: voiced[0][k] for k in ("stringId", "male", "file", "index", "voice", "length", "otherVoices")})
    lines_project = os.path.join(out, "lines-project")
    fresh_dir(lines_project)
    os.makedirs(os.path.join(lines_project, "source", "resources"))
    with open(os.path.join(lines_project, "source", "resources", "probe.archive.xl"), "w", encoding="utf-8", newline="\n") as f:
        f.write("# kept as it is\nlocalization:\n  onscreens:\n    en-us: probe\\localization\\en-us.json\n")
    made = step("loc.newLinesFile", lambda: b.call("loc.newLinesFile", projectDir=lines_project, modName="Probe Lines", language="en-us"))
    xl_text = open(os.path.join(lines_project, local(made["xl"])), encoding="utf-8").read()
    assert made["created"] and made["xlWritten"] and "  subtitles:\n    en-us: probe_lines\\localization\\en-us\\subtitles\\probe_lines.json" in xl_text and xl_text.startswith("# kept as it is\n"), xl_text
    assert not b.call("loc.newLinesFile", projectDir=lines_project, modName="Probe Lines", language="en-us")["created"]
    # The project's own entry for a game stringId wins: copy the game file's entry into the project file with new text.
    target = voiced[0]
    game_json = json.loads(b.call("cr2w.toJson", path=target["file"])["json"])
    entries = game_json["Data"]["RootChunk"]["root"]["Data"]["entries"]
    mine = next(e for e in entries if str(e["stringId"]) == target["stringId"])
    mine["femaleVariant"] = mine["maleVariant"] = "REDbridge probe line"
    game_json["Data"]["RootChunk"]["root"]["Data"]["entries"] = [mine]
    b.call("cr2w.fromJson", outFile=os.path.join(lines_project, local(made["file"])), json=json.dumps(game_json))
    over = step("loc.lines with projectDir", lambda: b.call("loc.lines", stringIds=[target["stringId"]], language="en-us", projectDir=lines_project)[0])
    assert over["male"] == "REDbridge probe line" and over["source"] == "project" and over["voice"] == target["voice"], over
    hit = b.call("loc.searchLines", query="redbridge probe", language="en-us", projectDir=lines_project)
    assert hit["total"] == 1 and hit["items"][0]["stringId"] == target["stringId"], hit

    # project.import with a texture setup (issue #8, for EDGEmat): a new .xbm per preset, an object, and the plain default.
    tex_project = os.path.join(out, "texture-project")
    fresh_dir(tex_project)  # empties it in the long-path form: #31's files are past 260 characters
    raw, arc = os.path.join(tex_project, "source", "raw"), os.path.join(tex_project, "source", "archive")
    expected = {
        "color": ("TEXG_Generic_Color", "TCM_QualityColor", True),
        "normal": ("TEXG_Generic_Normal", "TCM_Normalmap", False),
        "grayscale": ("TEXG_Generic_Grayscale", "TCM_QualityR", False),
    }
    for preset, (group, compression, gamma) in expected.items():
        png = os.path.join(raw, "probe", f"plain_{preset}01.png")
        write_png(png)
        r = step(f"project.import texture={preset}", lambda: b.call("project.import", file=png, rawDir=raw, archiveDir=arc, texture=preset)["texture"])
        assert (r["group"], r["compression"], r["isGamma"], r["hasMipchain"]) == (group, compression, gamma, True), r
    png = os.path.join(raw, "probe", "plain_object01.png")
    write_png(png)
    r = step("project.import texture={group, compression, isGamma, hasMipchain}", lambda: b.call("project.import", file=png, rawDir=raw, archiveDir=arc, texture={"group": "TEXG_Generic_Normal", "compression": "TCM_Normalmap", "isGamma": False, "hasMipchain": False})["texture"])
    assert (r["group"], r["compression"], r["isGamma"], r["hasMipchain"]) == ("TEXG_Generic_Normal", "TCM_Normalmap", False, False), r
    # Re-imported without texture, it keeps the setup it has; with a texture, the texture wins.
    r = b.call("project.import", file=png, rawDir=raw, archiveDir=arc)["texture"]
    assert (r["group"], r["compression"], r["hasMipchain"]) == ("TEXG_Generic_Normal", "TCM_Normalmap", False), r
    r = b.call("project.import", file=png, rawDir=raw, archiveDir=arc, texture="color")["texture"]
    assert (r["group"], r["compression"], r["isGamma"]) == ("TEXG_Generic_Color", "TCM_QualityColor", True), r
    png = os.path.join(raw, "probe", "plain_default01.png")
    write_png(png)
    step("project.import (no texture: WolvenKit's default)", lambda: b.call("project.import", file=png, rawDir=raw, archiveDir=arc)["texture"])
    try:
        b.call("project.import", file=png, rawDir=raw, archiveDir=arc, texture="shiny")
        raise AssertionError("an unknown preset was accepted")
    except RuntimeError as e:
        print("   unknown preset refused:", str(e).splitlines()[0][:90], "...")
    # A picture whose whole path is 260 characters or more (issue #31): it read as "invalid data" before.
    deep = os.path.join(os.path.abspath(raw), "probe", *["long_folder_" + "x" * 28] * 6)
    long_png = os.path.join(deep, "deep_layer01.png")
    assert len(long_png) >= 260, len(long_png)
    os.makedirs("\\\\?\\" + deep, exist_ok=True)
    write_png("\\\\?\\" + long_png)
    with open("\\\\?\\" + os.path.join(deep, "deep_mask.masklist"), "w", encoding="utf-8", newline="") as f:
        f.write("deep_layer01.png\n")
    r = step(f"project.import, a picture at {len(long_png)} characters", lambda: b.call("project.import", file=long_png, rawDir=raw, archiveDir=arc))
    assert r["ok"] and any(w.endswith("deep_layer01.xbm") for w in r["written"]), r
    r = step("project.import, a .masklist whose layer is past 260 characters", lambda: b.call("project.import", file=os.path.join(deep, "deep_mask.masklist"), rawDir=raw, archiveDir=arc))
    assert r["ok"] and any(w.endswith("deep_mask.mlmask") for w in r["written"]), r

    # project.import with layout "template" (issue #36, for EDGEfx): a model over the game's particle mesh takes its
    # vertex layout, stream 4 included. The GLB's mesh needs a name: WolvenKit's import fails on a nameless one.
    fx_project = os.path.join(out, "fx-project")
    fresh_dir(fx_project)
    raw, arc = os.path.join(fx_project, "source", "raw"), os.path.join(fx_project, "source", "archive")
    os.makedirs(os.path.join(raw, "probe"), exist_ok=True)
    rows = lambda rs: b"".join(struct.pack("<" + "f" * len(r_), *r_) for r_ in rs)
    parts = [rows([(0, 0, 0), (0.2, 0, 0), (0, 0.2, 0.05)]), rows([(0, 0, 1)] * 3), rows([(1, 0, 0, 1)] * 3),
             rows([(0, 0), (1, 0), (0, 1)]), rows([(1, 1, 1, 1)] * 3), struct.pack("<3H", 0, 1, 2) + b"\x00\x00"]
    kinds = [("VEC3", 3), ("VEC3", 3), ("VEC4", 3), ("VEC2", 3), ("VEC4", 3), ("SCALAR", 3)]
    views, accs, blob = [], [], b""
    for i, (data, (typ, count)) in enumerate(zip(parts, kinds)):
        views.append({"buffer": 0, "byteOffset": len(blob), "byteLength": len(data) - (2 if typ == "SCALAR" else 0)})
        acc = {"bufferView": i, "componentType": 5123 if typ == "SCALAR" else 5126, "count": count, "type": typ}
        if i == 0:
            acc["min"], acc["max"] = [0, 0, 0], [0.2, 0.2, 0.05]
        accs.append(acc)
        blob += data
    gltf = {"asset": {"version": "2.0"}, "scene": 0, "scenes": [{"nodes": [0]}], "nodes": [{"name": "submesh_00_LOD_1", "mesh": 0}],
            "meshes": [{"name": "submesh_00_LOD_1", "primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1, "TANGENT": 2, "TEXCOORD_0": 3, "COLOR_0": 4}, "indices": 5, "material": 0}]}],
            "materials": [{"name": "default"}], "accessors": accs, "bufferViews": views, "buffers": [{"byteLength": len(blob)}]}
    js = json.dumps(gltf).encode()
    js += b" " * (-len(js) % 4)
    body_ = struct.pack("<II", len(js), 0x4E4F534A) + js + struct.pack("<II", len(blob), 0x004E4942) + blob
    with open(os.path.join(raw, "probe", "fx_piece.glb"), "wb") as f:
        f.write(struct.pack("<III", 0x46546C67, 2, 12 + len(body_)) + body_)
    r = step("project.import layout=template over fx_curved_plane.mesh", lambda: b.call("project.import", file=os.path.join(raw, "probe", "fx_piece.glb"), rawDir=raw, archiveDir=arc, template=r"base\fx\meshes\fx_curved_plane.mesh", layout="template"))
    lay = r["mesh"]["layout"]
    assert r["ok"] and lay["streamsAdded"] == [4] and lay["slotMask"] == 159 and lay["hash"] == 130679184 and lay["baseRenderMask"] == 4131, r
    assert "warnings" not in r["mesh"], r  # the GLB has a vertex colour: no warning

    # project.export for animation (issue #14, REDcode's A2): a mesh on its rig, an entity in one appearance, root motion.
    anim_project = os.path.join(out, "anim-project")
    fresh_dir(anim_project)
    raw, arc = os.path.join(anim_project, "source", "raw"), os.path.join(anim_project, "source", "archive")
    body = r"base\characters\common\base_bodies\man_average\t0_000_ma_base__full.mesh"
    deform = r"base\characters\base_entities\man_base\deformations_rigs\man_base_deformations.rig"
    man_rig = r"base\characters\base_entities\man_base\man_base.rig"
    clip = r"base\animations\quest\main_quests\prologue\q001\q001_00c_rescuing_girl\anim\synced\synced__q001_00c__male_average.anims"
    npc = r"ep1\characters\entities\corpo\corpo__ep1_traumateam_ma.ent"
    for p in (body, clip, npc):
        os.makedirs(os.path.dirname(os.path.join(arc, p)), exist_ok=True)
        b.call("archive.extract", path=p, outFile=os.path.join(arc, p))

    def glb_json(rel):
        with open(os.path.join(raw, local(rel)), "rb") as f:
            data = f.read()
        return json.loads(data[20:20 + struct.unpack_from("<I", data, 12)[0]])

    def joints_of(j):
        return {j["nodes"][i]["name"] for i in j["skins"][0]["joints"]}

    try:
        b.call("project.export", file=os.path.join(arc, body), archiveDir=arc, rawDir=raw, options={"rig": man_rig, "meshMaterials": False})
        raise AssertionError("a body on man_base.rig alone was accepted")
    except RuntimeError as e:
        assert "bones the rig lacks" in str(e), e
        print("   body on man_base.rig refused:", str(e)[:90], "...")
    r = step("project.export mesh rigs=[man_base, deformations]", lambda: b.call("project.export", file=os.path.join(arc, body), archiveDir=arc, rawDir=raw, options={"rigs": [man_rig, deform], "meshMaterials": False}))
    body_joints = joints_of(glb_json(next(w for w in r["written"] if w.endswith(".glb"))))
    assert {"Root", "Hips", "Spine", "LeftEye", "WeaponRight", "l_SHL_0_JNT"} <= body_joints, sorted(body_joints)[:20]
    r = step("project.export anims rootMotion=true", lambda: b.call("project.export", file=os.path.join(arc, clip), archiveDir=arc, rawDir=raw, options={"rootMotion": True}))
    j = glb_json(next(w for w in r["written"] if w.endswith(".glb")))
    land = next(a for a in j["animations"] if a["name"] == "synced__q001_00c_trauma_arrives_soldiers__land_v1__soldier_01")
    root = next(c for c in land["channels"] if j["nodes"][c["target"]["node"]]["name"] == "Root" and c["target"]["path"] == "translation")
    acc = j["accessors"][land["samplers"][root["sampler"]]["output"]]
    assert acc["count"] > 100 and acc["min"][2] < -10, acc
    clip_bones = {j["nodes"][c["target"]["node"]]["name"] for a in j["animations"] for c in a["channels"]}
    r = step("project.export ent appearance=paramedic", lambda: b.call("project.export", file=os.path.join(arc, npc), archiveDir=arc, rawDir=raw, options={"appearance": "corpo__traumateam_ma_paramedic__lvl1_01", "meshMaterials": False}))
    e = r["entity"]
    assert len(e["meshes"]) >= 20 and any(m["why"].startswith("the appearance's far proxy") for m in e["leftOut"]), e
    ent_joints = joints_of(glb_json(next(w for w in r["written"] if w.endswith(".ent.glb"))))
    assert clip_bones <= ent_joints, sorted(clip_bones - ent_joints)
    try:
        b.call("project.export", file=os.path.join(arc, npc), archiveDir=arc, rawDir=raw, options={"appearance": "no_such_look"})
        raise AssertionError("an unknown appearance was accepted")
    except RuntimeError as e:
        print("   unknown appearance refused:", str(e)[:90], "...")

    # 0.14.0 (#17): only chosen clips, anims.info, and archive.list by ending
    land_name = "synced__q001_00c_trauma_arrives_soldiers__land_v1__soldier_01"
    r = step("project.export anims animations=[one]", lambda: b.call("project.export", file=os.path.join(arc, clip), archiveDir=arc, rawDir=raw, options={"rootMotion": True, "animations": [land_name]}))
    assert [a["name"] for a in glb_json(next(w for w in r["written"] if w.endswith(".glb")))["animations"]] == [land_name]
    try:
        b.call("project.export", file=os.path.join(arc, clip), archiveDir=arc, rawDir=raw, options={"animations": ["no_such_clip"]})
        raise AssertionError("an unknown clip was accepted")
    except RuntimeError as e:
        assert "no_such_clip" in str(e), e
        print("   unknown clip refused:", str(e)[:90], "...")
    info = step("anims.info", lambda: b.call("anims.info", files=[clip, r"base\nothing.anims"])["items"])
    one = next(c for c in info[0]["clips"] if c["name"] == land_name)
    assert info[0]["rig"] and one["frames"] > 1 and one["duration"] > 0 and one["buffer"] in ("simd", "compressed"), one
    assert info[1]["error"] and not info[1]["clips"], info[1]
    page = step("anims.info whole game, first page", lambda: b.call("anims.info", limit=20))
    assert page["total"] > 10000 and len(page["items"]) == 20, page["total"]
    listed = step("archive.list extension=.anims", lambda: b.call("archive.list", extension=".anims", limit=5)["total"])
    assert listed == page["total"], (listed, page["total"])

    # 0.15.0 (#14, EDGEfab): .anims import from glTF. The GLB above holds the one land clip, with root motion.
    one_glb = os.path.join(raw, clip + ".glb")
    original = next(c for c in info[0]["clips"] if c["name"] == land_name)
    r = step("project.import .anims.glb over its set (keep)", lambda: b.call("project.import", file=one_glb, rawDir=raw, archiveDir=arc)["anims"])
    assert r["from"] == "existing" and r["updated"] == [land_name] and not r["added"] and not r["skipped"], r
    assert len(r["kept"]) == len(info[0]["clips"]) - 1 and len(r["clips"]) == len(info[0]["clips"]), (len(r["kept"]), len(r["clips"]))
    back = next(c for c in r["clips"] if c["name"] == land_name)
    print(f"   land clip: {original['duration']} s, {original['frames']} frames, {original['rootMotion']} -> {back['duration']} s, {back['frames']} frames, {back['rootMotion']}")
    assert abs(back["duration"] - original["duration"]) < 0.05 and back["rootMotion"], back
    new_glb = os.path.join(raw, "probe", "probe_land.anims.glb")
    os.makedirs(os.path.dirname(new_glb), exist_ok=True)
    shutil.copyfile(os.path.join(raw, local(clip + ".glb")), new_glb)
    try:
        b.call("project.import", file=new_glb, rawDir=raw, archiveDir=arc)
        raise AssertionError("a new .anims with no rig or template was accepted")
    except RuntimeError as e:
        assert "pass rig" in str(e), e
        print("   new set with no rig refused:", str(e)[:90], "...")
    r = step("project.import .anims.glb new on its rig", lambda: b.call("project.import", file=new_glb, rawDir=raw, archiveDir=arc, rig=info[0]["rig"])["anims"])
    assert r["from"] == "rig" and r["added"] == [land_name] and len(r["clips"]) == 1 and r["rig"].lower() == info[0]["rig"].lower(), r
    # No fallback frames on an imported clip: WolvenKit writes no fallback tables, and the game crashed
    # starting a clip that pointed into the empty ones (REDcode's animation Probe A, 2026-11-21).
    assert any(n.startswith("Fallback frames cleared on 1 imported clip") for n in r["notes"]), r["notes"]
    doc = b.call("cr2w.open", file=os.path.join(arc, "probe", "probe_land.anims"))["doc"]
    fb = b.call("cr2w.getNode", doc=doc, path="animations.0.Data.animation.Data.animBuffer.Data.fallbackFrameIndices")
    b.call("cr2w.close", doc=doc)
    assert fb["total"] == 0, fb
    print("   the imported clip has no fallback frames, and the import says so")
    # Round trip: the new set exported again moves its root as the game's clip does.
    r = step("project.export of the imported set", lambda: b.call("project.export", file=os.path.join(arc, "probe", "probe_land.anims"), archiveDir=arc, rawDir=raw, options={"rootMotion": True}))
    j2 = glb_json(next(w for w in r["written"] if w.endswith(".glb")))
    land2 = j2["animations"][0]
    root2 = next(c for c in land2["channels"] if j2["nodes"][c["target"]["node"]]["name"] == "Root" and c["target"]["path"] == "translation")
    acc2 = j2["accessors"][land2["samplers"][root2["sampler"]]["output"]]
    print(f"   root moves to z {acc['min'][2]:.2f} in the game's clip, {acc2['min'][2]:.2f} after the round trip")
    assert abs(acc2["min"][2] - acc["min"][2]) < 0.1, (acc["min"], acc2["min"])

    # #19 (REDcode's A3): anims.sync reads a synced clip's partner tracks; spline root motion in seconds.
    av_set = clip.replace("synced__q001_00c__male_average.anims", "synced__q001_00c__trauma_av.anims")
    av = "synced__q001_00c_trauma_arrives_soldiers__av"
    sync = step("anims.sync trauma_av", lambda: b.call("anims.sync", path=av_set))
    synced = [c for c in sync["clips"] if c["tracks"]]
    assert synced and all([t["name"] for t in c["tracks"]] == ["syncTrajectory", "syncTrajectory1"] for c in synced), [(c["name"], len(c["tracks"])) for c in sync["clips"]]
    track = next(c for c in sync["clips"] if c["name"] == av)["tracks"][0]
    assert track["translation"]["times"][-1] > 7 and len(track["translation"]["times"]) == len(track["translation"]["values"]), track["translation"]["times"][-1]
    assert all(abs(sum(x * x for x in q) - 1) < 1e-3 for q in track["rotation"]["values"])
    most = step("anims.sync male_average", lambda: max(len(c["tracks"]) for c in b.call("anims.sync", path=clip)["clips"]))
    assert most == 7, most
    try:
        b.call("anims.sync", path=av_set, clips=["no_such_clip"])
        raise AssertionError("anims.sync took an unknown clip")
    except RuntimeError as e:
        assert "no_such_clip" in str(e), e
    os.makedirs(os.path.dirname(os.path.join(arc, av_set)), exist_ok=True)
    b.call("archive.extract", path=av_set, outFile=os.path.join(arc, av_set))

    def root_times(rel, name):
        j = glb_json(rel)
        with open(os.path.join(raw, local(rel)), "rb") as f:
            data = f.read()
        bin_ = data[20 + struct.unpack_from("<I", data, 12)[0] + 8:]
        a = next(x for x in j["animations"] if x["name"] == name)
        ch = next(c for c in a["channels"] if j["nodes"][c["target"]["node"]]["name"] == "Root" and c["target"]["path"] == "translation")
        acc = j["accessors"][a["samplers"][ch["sampler"]]["input"]]
        bv = j["bufferViews"][acc["bufferView"]]
        return struct.unpack_from(f"<{acc['count']}f", bin_, bv.get("byteOffset", 0) + acc.get("byteOffset", 0))

    r = step("project.export spline root motion (the AV's take-off)", lambda: b.call("project.export", file=os.path.join(arc, av_set), archiveDir=arc, rawDir=raw, options={"rootMotion": True, "animations": [av]}))
    av_glb = next(w for w in r["written"] if w.endswith(".glb"))
    times = root_times(av_glb, av)
    print(f"   Root: {len(times)} keys, the last at {times[-1]:.3f} s of a 7.3 s clip")
    # WolvenKit 10.0.0-beta.1 keys these by fraction (its issue 3304); REDbridge scales them. If a
    # WolvenKit update fixes it, the last key comes out at 7.3 x 7.3: take REDbridge's scaling out.
    assert abs(times[-1] - 7.3) < 0.02, times[-1]
    imp = step("project.import of it (stored as linear)", lambda: b.call("project.import", file=os.path.join(raw, av_glb), rawDir=raw, archiveDir=arc)["anims"])
    assert next(c for c in imp["clips"] if c["name"] == av)["rootMotion"] == "animLinearCompressedMotionExtraction", imp["clips"]
    b.call("project.export", file=os.path.join(arc, av_set), archiveDir=arc, rawDir=raw, options={"rootMotion": True, "animations": [av]})
    again = root_times(av_glb, av)
    assert len(again) == len(times) and max(abs(x - y) for x, y in zip(times, again)) < 0.01, (len(times), len(again))
    print(f"   round trip: {len(again)} Root keys at the same times")

    # #20: a SIMD clip with extra joints (152 + 2: 156 columns stored, 152 read by WolvenKit's decoder).
    player_set = clip.replace("synced__q001_00c__male_average.anims", "synced__q001_00c__player_male.anims")
    sandra_set = clip.replace("synced__q001_00c__male_average.anims", "synced__q001_00c__female_average.anims")
    fpp = "synced__q001_00c_injector__fpp"
    os.makedirs(os.path.dirname(os.path.join(arc, player_set)), exist_ok=True)
    b.call("archive.extract", path=player_set, outFile=os.path.join(arc, player_set))
    r = step("project.export SIMD clip with sync joints", lambda: b.call("project.export", file=os.path.join(arc, player_set), archiveDir=arc, rawDir=raw, options={"animations": [fpp]}))
    pj_rel = next(w for w in r["written"] if w.endswith(".glb"))
    pj = glb_json(pj_rel)
    with open(os.path.join(raw, local(pj_rel)), "rb") as f:
        pdata = f.read()
    pbin = pdata[20 + struct.unpack_from("<I", pdata, 12)[0] + 8:]

    def first_value(anim, node, path):
        ch = next(c for c in anim["channels"] if pj["nodes"][c["target"]["node"]]["name"] == node and c["target"]["path"] == path)
        acc = pj["accessors"][anim["samplers"][ch["sampler"]]["output"]]
        bv = pj["bufferViews"][acc["bufferView"]]
        n = {"VEC3": 3, "VEC4": 4}[acc["type"]]
        return struct.unpack_from(f"<{2 * n}f", pbin, bv.get("byteOffset", 0) + acc.get("byteOffset", 0))

    fa = pj["animations"][0]
    spine_t = first_value(fa, "Spine", "translation")
    spine_s = first_value(fa, "Spine", "scale")
    hips_r = first_value(fa, "Hips", "rotation")
    print(f"   Spine translation {[round(x, 3) for x in spine_t[:3]]}, scale {[round(x, 3) for x in spine_s[:3]]}, Hips rotation keys 0 and 1 {[round(x, 3) for x in hips_r]}")
    assert abs(spine_t[0] - 0.103) < 0.01 and all(abs(x - 1) < 0.01 for x in spine_s[:3]), (spine_t, spine_s)
    assert max(abs(a - c) for a, c in zip(hips_r[:4], hips_r[4:])) < 0.05, hips_r
    sim = step("anims.sync SIMD clip", lambda: b.call("anims.sync", path=player_set, clips=[fpp])["clips"][0])
    assert [t["name"] for t in sim["tracks"]] == ["syncTrajectory", "syncTrajectory1"] and all(len(t["rotation"]["times"]) == 515 for t in sim["tracks"]), sim.get("error")
    assert sim.get("note") and "no translation" in sim["note"], sim
    sandra = b.call("anims.sync", path=sandra_set, clips=["synced__q001_00c_injector__sandra"])["clips"][0]
    mine, hers = sim["tracks"][1]["rotation"], sandra["tracks"][2]["rotation"]

    def near(k, t):
        i = min(range(len(k["times"])), key=lambda i: abs(k["times"][i] - t))
        return k["values"][i]

    def angle(qa, qb):
        ax, ay, az, aw = qa
        bx, by, bz, bw = qb
        w = aw * bw - ax * bx - ay * by - az * bz
        return 2 * math.degrees(math.acos(min(1, abs(w))))

    worst = max(angle(near(mine, t), near(hers, t)) for t in (0.5, 3, 6, 9, 12, 15))
    print(f"   the player's syncTrajectory1 against Sandra's syncTrajectory2: within {worst:.2f} deg of each other's inverse")
    assert worst < 1, worst

    # K4a: the key methods answer only a REDbridge started with --keys (tools/keys-check.mjs checks them).
    try:
        b.call("keys.list")
        raise AssertionError("keys.list answered a REDbridge started without --keys")
    except RuntimeError as e:
        assert "--keys" in str(e), e
        print("   keys.* off without --keys:", str(e)[:80], "...")

    b.close()
    print(f"done in {time.time() - t:.1f}s, outputs in {out}")


if __name__ == "__main__":
    main()
