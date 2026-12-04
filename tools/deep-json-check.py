"""Deep files (#28): cr2w.toJson of the deep deformation graphs, several times, on a given REDbridge.

usage: python -I tools/deep-json-check.py <REDbridge.exe> <out folder> [stack size hex for DOTNET_DefaultStackSize]
A small default stack makes a pool thread overflow every time, so the old build fails at once
and a build whose requests run on their own large stack passes.
"""
import json, os, subprocess, sys, time

exe, out = sys.argv[1], sys.argv[2]
env = dict(os.environ)
if len(sys.argv) > 3:
    env["DOTNET_DefaultStackSize"] = sys.argv[3]
GAME = r"E:\SteamLibrary\steamapps\common\Cyberpunk 2077"
FILES = [
    r"base\characters\base_entities\woman_base\deformations_rigs\woman_base_deformations.animgraph",
    r"base\characters\base_entities\man_base\deformations_rigs\man_base_deformations.animgraph",
]
p = subprocess.Popen([exe, "--game", GAME], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                     stderr=open(os.path.join(out, "bridge.log"), "w", encoding="utf-8"), env=env)
n = 0

def call(method, params):
    global n
    n += 1
    body = json.dumps({"jsonrpc": "2.0", "id": n, "method": method, "params": params}).encode()
    p.stdin.write(b"Content-Length: %d\r\n\r\n" % len(body) + body)
    p.stdin.flush()
    length = 0
    while True:
        line = p.stdout.readline()
        if not line:
            raise SystemExit(f"REDbridge ended (exit {p.wait()})")
        line = line.strip()
        if not line:
            break
        if line.lower().startswith(b"content-length:"):
            length = int(line.split(b":")[1])
    msg = json.loads(p.stdout.read(length))
    if "error" in msg:
        raise RuntimeError(msg["error"])
    return msg["result"]

ok = 0
for round_ in range(3):
    for f in FILES:
        t = time.time()
        r = call("cr2w.toJson", {"path": f, "outFile": os.path.join(out, f"{round_}-{os.path.basename(f)}.json")})
        print(f"round {round_ + 1}: {os.path.basename(f)} {r['bytes'] / 1e6:.1f} MB in {time.time() - t:.1f} s")
        ok += 1
p.stdin.close()
p.wait(30)
print(f"passed: {ok} of {3 * len(FILES)}")
