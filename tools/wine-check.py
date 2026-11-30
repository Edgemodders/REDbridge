"""Starts REDbridge.exe under the Wine Flatpak (org.winehq.Wine) and runs the methods that need no game
over JSON-RPC: hashes, images to PNG with three path forms, PNG to .xbm and back, packing, a mod archive,
and the key store with a made-up key in <test dir>/keys. For the proton branch: docs/linux.md.

    python3 -I tools/wine-check.py <bridge dir> <test dir>

<bridge dir> is a self-contained win-x64 publish. Both folders must be visible to the Flatpak
(flatpak override --user --filesystem=<path> org.winehq.Wine). Writes only under <test dir>.
"""
import json
import os
import struct
import subprocess
import sys
import time
import zlib

bridge_dir, test_dir = sys.argv[1:3]
os.makedirs(test_dir, exist_ok=True)


def win(p):
    return "Z:" + p.replace("/", "\\")


env = dict(os.environ, WINEDEBUG="-all")
keys_dir = os.path.join(test_dir, "keys")
os.makedirs(keys_dir, exist_ok=True)
cmd = ["flatpak", "run", "--env=WINEDEBUG=-all", f"--env=EDGEMODDERS_KEYS_DIR={win(keys_dir)}", f"--cwd={bridge_dir}", "org.winehq.Wine", win(os.path.join(bridge_dir, "REDbridge.exe")), "--keys"]
log = open(os.path.join(test_dir, "bridge.log"), "wb")
t0 = time.time()
proc = subprocess.Popen(cmd, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=log, env=env)
next_id = 0


def call(method, **params):
    global next_id
    next_id += 1
    body = json.dumps({"jsonrpc": "2.0", "id": next_id, "method": method, "params": params}).encode()
    proc.stdin.write(b"Content-Length: %d\r\n\r\n" % len(body) + body)
    proc.stdin.flush()
    while True:
        length = None
        while True:
            line = proc.stdout.readline()
            if not line:
                raise RuntimeError("bridge closed stdout")
            line = line.strip()
            if not line:
                break
            if line.lower().startswith(b"content-length:"):
                length = int(line.split(b":")[1])
        msg = json.loads(proc.stdout.read(length))
        if msg.get("id") == next_id:
            return msg


def show(name, msg):
    if "error" in msg:
        print(f"FAIL {name}: {msg['error'].get('message')}")
        return None
    print(f"ok   {name}: {json.dumps(msg['result'])[:300]}")
    return msg["result"]


def png(path, w=8, h=8):
    raw = b"".join(b"\x00" + b"".join(bytes([(x * 32) % 256, (y * 32) % 256, 128, 255]) for x in range(w)) for y in range(h))
    def chunk(t, d):
        return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
    data = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b"")
    open(path, "wb").write(data)


def tga(path, w=8, h=8):
    head = struct.pack("<BBBHHBHHHHBB", 0, 0, 2, 0, 0, 0, 0, 0, w, h, 32, 8)
    px = b"".join(bytes([128, (y * 32) % 256, (x * 32) % 256, 255]) for y in range(h) for x in range(w))
    open(path, "wb").write(head + px)


info = show("bridge.info", call("bridge.info"))
print(f"     started and answered in {time.time() - t0:.1f} s")

r = show("hash.fnv1a64", call("hash.fnv1a64", value="base\\gameplay\\gui\\test.inkatlas"))
h = 0xCBF29CE484222325
for b in "base\\gameplay\\gui\\test.inkatlas".encode():
    h = ((h ^ b) * 0x100000001B3) & 0xFFFFFFFFFFFFFFFF
if r:
    print(f"     matches Python's FNV-1a 64: {r.get('hex', '').lower() == f'0x{h:016x}'}")

png(os.path.join(test_dir, "in.png"))
tga(os.path.join(test_dir, "in.tga"))
for label, src, out in [
    ("imageToPng tga, Z:\\ paths", win(os.path.join(test_dir, "in.tga")), win(os.path.join(test_dir, "out1.png"))),
    ("imageToPng png, Z:/ paths", "Z:" + os.path.join(test_dir, "in.png"), "Z:" + os.path.join(test_dir, "out2.png")),
    ("imageToPng tga, plain Linux paths", os.path.join(test_dir, "in.tga"), os.path.join(test_dir, "out3.png")),
]:
    res = show(label, call("texture.imageToPng", file=src, outFile=out))
    if res:
        name = out.replace("Z:", "").replace("\\", "/")
        print(f"     written on Linux: {os.path.exists(name)} ({name})")

mod = os.path.join(test_dir, "mod")
os.makedirs(os.path.join(mod, "base", "test"), exist_ok=True)
open(os.path.join(mod, "base", "test", "hello.txt"), "w").write("hello from Linux\n")
show("project.pack", call("project.pack", dir=win(mod), outDir=win(os.path.join(test_dir, "packed")), modName="winetest"))
print(f"     archive on Linux: {os.listdir(os.path.join(test_dir, 'packed')) if os.path.isdir(os.path.join(test_dir, 'packed')) else 'none'}")


def gradient_png(path, w=64, h=64):
    raw = b"".join(b"\x00" + b"".join(bytes([x * 4, y * 4, (x ^ y) * 4 % 256, 255]) for x in range(w)) for y in range(h))
    def chunk(t, d):
        return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
    open(path, "wb").write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b""))

proj = os.path.join(test_dir, "proj")
raw_dir = os.path.join(proj, "source", "raw")
arc_dir = os.path.join(proj, "source", "archive")
for preset in ["color", "normal", "grayscale"]:
    d = os.path.join(raw_dir, "winetest", "tex")
    os.makedirs(d, exist_ok=True)
    gradient_png(os.path.join(d, f"t_{preset}.png"))
    res = show(f"project.import png -> xbm ({preset})", call("project.import", file=win(os.path.join(d, f"t_{preset}.png")), rawDir=win(raw_dir), archiveDir=win(arc_dir), texture=preset))
    xbm = os.path.join(arc_dir, "winetest", "tex", f"t_{preset}.xbm")
    if os.path.exists(xbm):
        show(f"texture.fileToPng ({preset} xbm)", call("texture.fileToPng", file=win(xbm), outFile=win(os.path.join(test_dir, f"back_{preset}.png"))))
        j = call("cr2w.fileToJson", file=win(xbm))
        if "error" in j:
            show("cr2w.fileToJson", j)
        else:
            txt = json.dumps(j["result"])
            fmt = [k for k in ("TCM_QualityColor", "TCM_Normalmap", "TCM_None", "TCM_DXTNoAlpha") if k in txt]
            print(f"ok   cr2w.fileToJson ({preset} xbm): compression {fmt}")
show("project.pack (xbm)", call("project.pack", dir=win(arc_dir), outDir=win(os.path.join(test_dir, "packed2")), modName="winetex"))
show("archive.openMod", call("archive.openMod", path=win(os.path.join(test_dir, "packed2", "winetex.archive"))))

show("keys.set (test key, scratch store)", call("keys.set", service="anthropic", key="sk-ant-test-not-a-real-key-0000"))
g = call("keys.get", service="anthropic")
msg = g.get("error", {}).get("message") or "same key back"; ok = g.get("result", {}).get("key") == "sk-ant-test-not-a-real-key-0000"; print(("ok   " if ok else "FAIL ") + "keys.get round trip: " + msg)
print(f"     key file: {os.listdir(keys_dir)}")

proc.stdin.close()
proc.wait(timeout=60)
print(f"exit {proc.returncode}")
