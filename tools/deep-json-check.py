"""Deep files (#28): cr2w.toJson of the deep deformation graphs, many times, on a given REDbridge.

usage: python -I tools/deep-json-check.py <REDbridge.exe> <out folder> [rounds, default 10]

WolvenKit's JSON writer nests hundreds of calls for woman_base_deformations.animgraph. On a
thread-pool thread that overflows only sometimes: here never in the first round, now and then
after a few. So the check repeats. DOTNET_DefaultStackSize does not change a pool thread's
stack, so it cannot force the overflow (an earlier version of this check assumed it did).

A bridge that overflows prints "Stack overflow." and then hangs while Windows writes its
report, so each call has a time limit; on a miss the log is read for the overflow, the bridge
is ended, and the check fails. Exit 0 only when every conversion came back.
"""
import json, os, subprocess, sys, threading, time

exe, out = sys.argv[1], sys.argv[2]
rounds = int(sys.argv[3]) if len(sys.argv) > 3 else 10
GAME = r"E:\SteamLibrary\steamapps\common\Cyberpunk 2077"
FILES = [
    r"base\characters\base_entities\woman_base\deformations_rigs\woman_base_deformations.animgraph",
    r"base\characters\base_entities\man_base\deformations_rigs\man_base_deformations.animgraph",
]
os.makedirs(out, exist_ok=True)
log_path = os.path.join(out, "bridge.log")
p = subprocess.Popen([exe, "--game", GAME], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                     stderr=open(log_path, "w", encoding="utf-8"))
n = 0


def read_answer(box):
    try:
        length = 0
        while True:
            line = p.stdout.readline()
            if not line:
                box["error"] = f"REDbridge ended (exit {p.poll()})"
                return
            line = line.strip()
            if not line:
                break
            if line.lower().startswith(b"content-length:"):
                length = int(line.split(b":")[1])
        box["msg"] = json.loads(p.stdout.read(length))
    except Exception as e:  # noqa: BLE001
        box["error"] = str(e)


def overflowed():
    try:
        return "Stack overflow." in open(log_path, encoding="utf-8", errors="replace").read()
    except OSError:
        return False


def fail(why):
    p.kill()
    print(f"FAIL after {ok} conversions: {why}{' (Stack overflow. in its log)' if overflowed() else ''}")
    sys.exit(1)


def call(method, params, limit=120):
    global n
    n += 1
    body = json.dumps({"jsonrpc": "2.0", "id": n, "method": method, "params": params}).encode()
    p.stdin.write(b"Content-Length: %d\r\n\r\n" % len(body) + body)
    p.stdin.flush()
    box = {}
    t = threading.Thread(target=read_answer, args=(box,), daemon=True)
    t.start()
    t.join(limit)
    if t.is_alive():
        fail(f"no answer in {limit} s")
    if "error" in box:
        fail(box["error"])
    if "error" in box["msg"]:
        fail(json.dumps(box["msg"]["error"]))
    return box["msg"]["result"]


ok = 0
for r in range(rounds):
    for f in FILES:
        t0 = time.time()
        target = os.path.join(out, f"deep-{os.path.basename(f)}.json")
        res = call("cr2w.toJson", {"path": f, "outFile": target})
        print(f"round {r + 1}: {os.path.basename(f)} {res['bytes'] / 1e6:.1f} MB in {time.time() - t0:.1f} s")
        ok += 1
p.stdin.close()
try:
    p.wait(30)
except subprocess.TimeoutExpired:
    p.kill()
for f in FILES:
    try:
        os.remove(os.path.join(out, f"deep-{os.path.basename(f)}.json"))
    except OSError:
        pass
print(f"passed: {ok} of {rounds * len(FILES)}")
