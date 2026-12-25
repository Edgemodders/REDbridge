"""Many requests sent at once, without waiting for answers, as several clients sharing one bridge do while a VS Code
window loads (issue #32). Every one must be answered, none with an error. Reads only; writes nothing.

    python -I tools/concurrency-check.py <path to REDbridge.exe> "<Cyberpunk 2077 folder>" [runs]

Before the fix, about one run in five of the type burst failed with "Operations that change non-concurrent
collections must have exclusive access" (cr2w.describeType's cache written by two requests at once).
"""
import json
import os
import subprocess
import sys
import time

TYPES = ["CMesh", "entEntityTemplate", "worldStreamingSector", "appearanceAppearanceResource", "CBitmapTexture", "worldNode",
         "worldMeshNode", "worldEntityNode", "entMeshComponent", "physicsColliderBox", "CMaterialInstance", "animAnimSet",
         "gameJournalResource", "inkWidgetLibraryResource", "questQuestResource", "scnSceneResource", "Multilayer_Setup",
         "Multilayer_Mask", "CMatrix", "Box", "worldInstancedMeshNode", "worldCollisionNode", "worldStaticLightNode",
         "worldDecalNode", "entAnimatedComponent", "entSlotComponent", "gameItemComponent", "animRig", "rendRenderMeshBlob", "CName"]
MESH = "base\\environment\\decoration\\containers\\barrel\\drum\\barrel_drum_a.mesh"


def burst(exe, game, calls):
    p = subprocess.Popen([exe, "--game", game], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
    for i, (method, params) in enumerate(calls, 1):
        body = json.dumps({"jsonrpc": "2.0", "id": i, "method": method, "params": params}).encode()
        p.stdin.write(f"Content-Length: {len(body)}\r\n\r\n".encode() + body)
    p.stdin.flush()
    answers, errors = set(), []
    while len(answers) < len(calls):
        headers = {}
        while True:
            line = p.stdout.readline()
            if not line or line == b"\r\n":
                break
            k, v = line.decode().split(":", 1)
            headers[k.strip().lower()] = v.strip()
        if not headers:
            break
        msg = json.loads(p.stdout.read(int(headers["content-length"])))
        if "id" not in msg:
            continue
        answers.add(msg["id"])
        if "error" in msg:
            errors.append(f"{calls[msg['id'] - 1][0]}: {msg['error'].get('message', '')[:160]}")
    p.stdin.close()
    p.wait(timeout=60)
    return len(answers), errors


def main():
    exe, game = os.path.abspath(sys.argv[1]), sys.argv[2]
    runs = int(sys.argv[3]) if len(sys.argv) > 3 else 5
    mixed = []
    for _ in range(8):
        mixed += [("archive.tree", {"path": "base\\environment\\decoration\\containers"}), ("cr2w.toJson", {"path": MESH}),
                  ("mesh.info", {"path": MESH}), ("sound.events", {}), ("tweakdb.flat", {"path": "Items.money.quality"})]
    bursts = [("types", [("cr2w.describeType", {"type": t}) for t in TYPES * 4])] * runs + [("mixed", mixed)]
    failed = 0
    for name, calls in bursts:
        start = time.time()
        answered, errors = burst(exe, game, calls)
        ok = answered == len(calls) and not errors
        failed += not ok
        print(f"{'PASS' if ok else 'FAIL'} {name}: {answered} of {len(calls)} answered in {time.time() - start:.1f} s" + (f"; {errors[0]}" if errors else ""))
    print("FAILED:", failed if failed else "none")
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
