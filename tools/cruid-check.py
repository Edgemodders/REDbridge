"""#38: a copied entity keeps its instance data's part numbers (CruidDict). Finds game entity nodes with instance data
chunks in one sector, copies two through sector.build, and compares CruidDict with the originals'.
Usage: python -I tools/cruid-check.py <REDbridge.exe> <game folder, read only> <scratch folder>
Writes only into the scratch folder (made fresh)."""
import json, os, sys

exe, game, out = os.path.abspath(sys.argv[1]), sys.argv[2], os.path.abspath(sys.argv[3])
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from probe import Bridge  # noqa: E402
from safe_dirs import fresh_dir  # noqa: E402
fresh_dir(out)

fails = []
def check(name, ok, detail=""):
    print(("PASS " if ok else "FAIL ") + name + (f": {detail}" if detail else ""))
    if not ok:
        fails.append(name)

def cruids(node):
    idata = node.get("instanceData") or {}
    d = (idata.get("Data") or {}).get("buffer", {}).get("Data") or {}
    return d.get("CruidDict")

b = Bridge(exe, game)
sector = r"base\worlds\03_night_city\_compiled\default\exterior_-22_19_1_0.streamingsector"
root = json.loads(b.call("cr2w.toJson", path=sector)["json"])["Data"]["RootChunk"]
nodes = root["nodes"]
found = []
for e_index, e in enumerate(root["nodeData"]["Data"]):
    n = nodes[int(e["nodeIdx"])]["Data"]
    cd = cruids(n)
    if cd and len(cd) >= 2 and n["$type"] in ("worldEntityNode", "worldDeviceNode"):
        found.append((e_index, n, cd))
    if len(found) >= 2:
        break
print("entries with instance data chunks:", [(i, n["$type"], len(cd)) for i, n, cd in found])
check("the sector has entity nodes with instance data chunks", len(found) >= 1)
objs = []
for k, (i, n, _) in enumerate(found):
    objs.append({"id": f"copy{k}", "kind": "copy", "from": {"sector": sector, "index": i, "kind": n["$type"][5].lower() + n["$type"][6:]},
                 "transform": {"position": [-1920 + 3 * k, -2768, 80], "rotation": [0, 0, 0, 1], "scale": [1, 1, 1]}})
proj = os.path.join(out, "project")
os.makedirs(proj)
built = b.call("sector.build", project=proj, scene={"format": 1, "name": "Cruid Check", "objects": objs})
print("warnings:", built["warnings"])
mine = json.loads(b.call("cr2w.fileToJson", file=built["sector"])["json"])["Data"]["RootChunk"]
copied = [nn["Data"] for nn in mine["nodes"] if nn["Data"]["$type"] in ("worldEntityNode", "worldDeviceNode")]
for (i, n, cd), c in zip(found, copied):
    check(f"entry {i} ({n['$type']}): the copy keeps its CruidDict", cruids(c) == cd, f"{list(cd.values())[:3]} vs {list((cruids(c) or {}).values())[:3]}")
b.close()
print("FAILED:", fails if fails else "none")
