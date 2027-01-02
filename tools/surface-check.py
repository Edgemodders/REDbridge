"""Checks sector.build's terrain surface (REDbridge #34 step 2): a small ground of two cells, baked with surface: true,
and with a layer and a colour; reads back the meshes, their material, the textures and the nodes.
Usage: python -I tools/surface-check.py <REDbridge.exe> <game folder, read only> <scratch folder>
Writes only into the scratch folder (made fresh by this run)."""
import base64, json, math, os, struct, sys, zlib

exe, game, out = os.path.abspath(sys.argv[1]), sys.argv[2], os.path.abspath(sys.argv[3])
if "steamapps" in out.lower() or "edgedek" in out.lower():
    sys.exit("refusing: the output folder looks like a game or library folder")
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from probe import Bridge  # noqa: E402
from safe_dirs import fresh_dir  # noqa: E402
fresh_dir(out)

fails = []
def check(name, ok, detail=""):
    print(("PASS " if ok else "FAIL ") + name + (f": {detail}" if detail else ""))
    if not ok:
        fails.append(name)

def png(path, w, h, values, bits=16):
    fmt = ">H" if bits == 16 else ">B"
    rows = b"".join(b"\x00" + b"".join(struct.pack(fmt, v) for v in values[y * w:(y + 1) * w]) for y in range(h))
    def chunk(k, d):
        return struct.pack(">I", len(d)) + k + d + struct.pack(">I", zlib.crc32(k + d) & 0xFFFFFFFF)
    open(path, "wb").write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, bits, 0, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(rows, 6)) + chunk(b"IEND", b""))

def png_rgb(path, w, h, rgb):
    rows = b"".join(b"\x00" + bytes(rgb) * w for _ in range(h))
    def chunk(k, d):
        return struct.pack(">I", len(d)) + k + d + struct.pack(">I", zlib.crc32(k + d) & 0xFFFFFFFF)
    open(path, "wb").write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(rows, 6)) + chunk(b"IEND", b""))

# A ground 256 m by 128 m, 4 m apart (65 x 33 samples), at two whole cells: a ramp east plus a bump.
ox, oy, sp, W, H = -12800.0, 0.0, 4.0, 65, 33
lo_m, hi_m = 10.0, 30.0
def metres(c, r_from_south):
    x, y = c * sp, r_from_south * sp
    return 10 + x / 256 * 15 + 5 * math.exp(-((x - 64) ** 2 + (y - 64) ** 2) / 800)
vals = []
for prow in range(H):  # row 0 north
    rs = H - 1 - prow
    for c in range(W):
        vals.append(round((metres(c, rs) - lo_m) / (hi_m - lo_m) * 65535))
heights = os.path.join(out, "ground.png")
png(heights, W, H, vals)
weights = os.path.join(out, "grass.png")
png(weights, W, H, [255] * (W * H), bits=8)
colour = os.path.join(out, "colour.png")
png_rgb(colour, 8, 8, (120, 110, 90))

def grid_at(x, y):
    gx, gy = (x - ox) / sp, (y - oy) / sp
    c0, s0 = min(int(gx), W - 2), min(int(gy), H - 2)
    fc, fs = gx - c0, gy - s0
    hh = lambda c, s: lo_m + (hi_m - lo_m) * vals[(H - 1 - s) * W + c] / 65535
    return (hh(c0, s0) * (1 - fc) + hh(c0 + 1, s0) * fc) * (1 - fs) + (hh(c0, s0 + 1) * (1 - fc) + hh(c0 + 1, s0 + 1) * fc) * fs

b = Bridge(exe, game)
game_mesh = json.loads(b.call("cr2w.toJson", path=r"base\worlds\03_night_city\sectors\_global\terrain\terrain_aaayaai_cell_16358_16363.mesh")["json"])["Data"]["RootChunk"]
g_lay = game_mesh["renderResourceBlob"]["Data"]["header"]["renderChunkInfos"][0]["chunkVertices"]["vertexLayout"]

for label, surface in (("default", True), ("a layer and a colour", {"layers": [{"layer": "grass_green_01", "weights": weights}], "color": colour})):
    proj = os.path.join(out, "project-" + ("a" if surface is True else "b"))
    os.makedirs(proj)
    scene = {"format": 1, "name": "Surface Check", "objects": [{"id": "ground", "kind": "terrain", "props": {
        "heights": heights, "origin": [ox, oy], "spacing": sp, "range": [lo_m, hi_m], "surface": surface}}]}
    built = b.call("sector.build", project=proj, scene=scene)
    print(f"[{label}] nodes {built['nodes']}, warnings {built['warnings']}")
    root = json.loads(b.call("cr2w.fileToJson", file=built["sector"])["json"])["Data"]["RootChunk"]
    nodes = [n["Data"] for n in root["nodes"]]
    meshes = [n for n in nodes if n["$type"] == "worldTerrainMeshNode"]
    check(f"[{label}] two surface nodes (the cells with ground) beside the collision cells (every cell the grid touches: 6)", len(meshes) == 2 and sum(n["$type"] == "worldTerrainCollisionNode" for n in nodes) == 6, f"{[n['$type'] for n in nodes]}")
    arc = os.path.join(proj, "source", "archive")
    for n in meshes:
        idx = nodes.index(n)
        e = next(e for e in root["nodeData"]["Data"] if int(e["nodeIdx"]) == idx)
        rel = n["meshRef"]["DepotPath"]["$value"]
        mx, my = e["transform"]["position"]["X"], e["transform"]["position"]["Y"]
        check(f"[{label}] {os.path.basename(rel)}: flags as the game's terrain meshes", "FLAG_Terrain" in e["nodeFlags"] and "FLAG_Culling_IsCullable" in e["nodeFlags"], e["nodeFlags"])
        m = json.loads(b.call("cr2w.fileToJson", file=os.path.join(arc, rel))["json"])["Data"]["RootChunk"]
        blob = m["renderResourceBlob"]["Data"]
        h = blob["header"]
        buf = base64.b64decode(blob["renderBuffer"]["Bytes"])
        lay = h["renderChunkInfos"][0]["chunkVertices"]["vertexLayout"]
        check(f"[{label}] layout is the game's terrain layout", lay["slotMask"] == g_lay["slotMask"] and lay["hash"] == g_lay["hash"] and lay["elements"] == g_lay["elements"])
        qs, qo = h["quantizationScale"], h["quantizationOffset"]
        worst, count, tris_ok = 0.0, 0, True
        for c in h["renderChunkInfos"]:
            off = c["chunkVertices"]["byteOffsets"]["Elements"][0]
            nv = c["numVertices"]
            for v in range(nv):
                sx, sy, sz, sw = struct.unpack_from("<4h", buf, off + 8 * v)
                x, y, z = qo["X"] + sx / 32767 * qs["X"], qo["Y"] + sy / 32767 * qs["Y"], qo["Z"] + sz / 32767 * qs["Z"]
                worst = max(worst, abs(z - grid_at(mx + x, my + y)))
                count += 1
            io = h["indexBufferOffset"] + c["chunkIndices"]["teOffset"]
            ix = struct.unpack_from(f"<{c['numIndices']}H", buf, io)
            tris_ok &= max(ix) < nv and len(ix) % 3 == 0
        check(f"[{label}] every vertex lies on the ground (within 2 cm)", worst < 0.02, f"{count} vertices, worst {worst * 100:.2f} cm")
        check(f"[{label}] indices stay inside their chunks", tris_ok)
        bb = m["boundingBox"]
        check(f"[{label}] bounds are the cell (±64 m)", bb["Min"]["X"] == -64 and bb["Max"]["Y"] == 64)
        vals_ = {list(v.keys())[-1]: v[list(v.keys())[-1]] for v in m["preloadLocalMaterialInstances"][0]["Data"]["values"]}
        paths = {k: vals_[k]["DepotPath"]["$value"] for k in ("BaseColor", "GlobalNormal", "MultilayerMask")}
        check(f"[{label}] the material names the surface's textures, and they were written", all(os.path.exists(os.path.join(arc, p)) for p in paths.values()), json.dumps(paths))
        uv = vals_["UVGenScaleOffset"]
        u_lo, u_hi = -64 * uv["X"] + uv["Z"], 64 * uv["X"] + uv["Z"]
        v_lo, v_hi = 64 * uv["Y"] + uv["W"], -64 * uv["Y"] + uv["W"]
        check(f"[{label}] the cell's UVs fall inside the textures", -1e-4 <= u_lo < u_hi <= 1 + 1e-4 and -1e-4 <= v_lo < v_hi <= 1 + 1e-4, f"u {u_lo:.3f}..{u_hi:.3f}, v {v_lo:.3f}..{v_hi:.3f}")
    mask = json.loads(b.call("cr2w.fileToJson", file=os.path.join(arc, paths["MultilayerMask"]))["json"])["Data"]["RootChunk"]
    mh = mask["renderResourceBlob"]["renderResourceBlobPC"]["Data"]["header"]
    check(f"[{label}] the mask has the setup's 16 layers", mh["numLayers"] == 16, json.dumps({k: mh[k] for k in ("numLayers", "maskWidth", "maskHeight")}))
    nx = json.loads(b.call("cr2w.fileToJson", file=os.path.join(arc, paths["GlobalNormal"]))["json"])["Data"]["RootChunk"]
    check(f"[{label}] the normal texture is set up as a normal map", nx["setup"]["compression"] == "TCM_Normalmap", nx["setup"]["compression"])
proj = os.path.join(out, "project-c")
os.makedirs(proj)
try:
    b.call("sector.build", project=proj, scene={"format": 1, "name": "Surface Check", "objects": [{"id": "ground", "kind": "terrain", "props": {
        "heights": heights, "origin": [ox, oy], "spacing": sp, "range": [lo_m, hi_m], "surface": {"layers": [{"layer": 0, "weights": weights}]}}}]})
    check("refused: weights for layer 0, the base", False)
except RuntimeError as e:
    check("refused: weights for layer 0, the base", "the base" in str(e), str(e)[:200])
b.close()
print("FAILED:", fails if fails else "none")
