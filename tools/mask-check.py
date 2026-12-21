"""Masks with layers of several sizes (#29): project.import of a .masklist, read back by project.export.

usage: python -I tools/mask-check.py <REDbridge.exe> <out folder>

An .mlmask keeps two layer sizes only (the largest and the smallest). WolvenKit's importer writes a
layer at a third size wrong, so REDbridge scales such layers up to the largest before the import and
lists them in the answer's `mask.scaled`. This check builds layers of 64, 128 and 512 pixels, imports
them, exports the .mlmask again and compares every layer with what it should be: the 64 and 512
layers as they were, the 128 layer scaled to 512 the way REDbridge scales it. The format is lossy
(BC4 blocks), so a small difference is allowed. It also checks a list of two sizes (nothing scaled),
that the project's own files are untouched, and that no temporary folder is left.

No game files are read. Exit 0 when every check passes.
"""
import glob, hashlib, json, os, shutil, struct, subprocess, sys, tempfile, threading, zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from safe_dirs import fresh_dir  # noqa: E402

exe, out = sys.argv[1], sys.argv[2]
fresh_dir(out)  # refuses any folder these tools did not make (2026-12-20: the game folder was given here)
p = subprocess.Popen([exe], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                     stderr=open(os.path.join(out, "bridge.log"), "w", encoding="utf-8"))
n = 0
failed = 0


def call(method, params, limit=120):
    global n
    n += 1
    body = json.dumps({"jsonrpc": "2.0", "id": n, "method": method, "params": params}).encode()
    p.stdin.write(b"Content-Length: %d\r\n\r\n" % len(body) + body)
    p.stdin.flush()
    box = {}

    def read():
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

    t = threading.Thread(target=read, daemon=True)
    t.start()
    t.join(limit)
    if t.is_alive() or "error" in box:
        p.kill()
        print("FAIL:", box.get("error", f"no answer in {limit} s"))
        sys.exit(1)
    if "error" in box["msg"]:
        raise RuntimeError(json.dumps(box["msg"]["error"]))
    return box["msg"]["result"]


def check(name, ok, detail=""):
    global failed
    print(("ok   " if ok else "FAIL ") + name + (f" ({detail})" if detail else ""))
    if not ok:
        failed += 1


# --- PNG, 8-bit grayscale out; 8-bit gray, gray+alpha, RGB or RGBA in (first channel kept) ---

def write_png(path, w, h, pixels):
    raw = b"".join(b"\x00" + bytes(pixels[y * w:(y + 1) * w]) for y in range(h))

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 0, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b""))


def read_png(path):
    data = open(path, "rb").read()
    pos, idat, w = 8, b"", 0
    while pos < len(data):
        length, kind = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + length]
        if kind == b"IHDR":
            w, h, depth, color = struct.unpack(">IIBB", body[:10])
            if depth != 8 or color not in (0, 2, 4, 6):
                raise ValueError(f"{path}: depth {depth}, color type {color}")
        elif kind == b"IDAT":
            idat += body
        pos += 12 + length
    bpp = {0: 1, 2: 3, 4: 2, 6: 4}[color]
    raw = zlib.decompress(idat)
    stride = w * bpp
    rows, prev = [], bytearray(stride)
    for y in range(h):
        f = raw[y * (stride + 1)]
        line = bytearray(raw[y * (stride + 1) + 1:(y + 1) * (stride + 1)])
        for i in range(stride):
            a = line[i - bpp] if i >= bpp else 0
            b = prev[i]
            c = prev[i - bpp] if i >= bpp else 0
            if f == 1:
                line[i] = (line[i] + a) & 255
            elif f == 2:
                line[i] = (line[i] + b) & 255
            elif f == 3:
                line[i] = (line[i] + (a + b) // 2) & 255
            elif f == 4:
                pa, pb, pc = abs(b - c), abs(a - c), abs(a + b - 2 * c)
                line[i] = (line[i] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        rows.append(line[0::bpp])
        prev = line
    return w, h, b"".join(rows)


def scale_bilinear(src, sw, sh, dw, dh):
    """The same scaling as REDbridge's ScaleBilinear (pixel centres, edges clamped, round half to even)."""
    dst = bytearray(dw * dh)
    for y in range(dh):
        fy = min(max((y + 0.5) * sh / dh - 0.5, 0), sh - 1)
        y0 = int(fy)
        y1 = min(y0 + 1, sh - 1)
        ty = fy - y0
        for x in range(dw):
            fx = min(max((x + 0.5) * sw / dw - 0.5, 0), sw - 1)
            x0 = int(fx)
            x1 = min(x0 + 1, sw - 1)
            tx = fx - x0
            top = src[y0 * sw + x0] * (1 - tx) + src[y0 * sw + x1] * tx
            bottom = src[y1 * sw + x0] * (1 - tx) + src[y1 * sw + x1] * tx
            dst[y * dw + x] = min(max(round(top * (1 - ty) + bottom * ty), 0), 255)
    return bytes(dst)


def layer(size, kind):
    """Smooth layers, so the lossy blocks stay close; each kind differs from the others."""
    s = size - 1
    if kind == "x":
        return bytes(round(255 * x / s) for y in range(size) for x in range(size))
    if kind == "y":
        return bytes(round(255 * y / s) for y in range(size) for x in range(size))
    return bytes(round(255 * (x + y) / (2 * s)) for y in range(size) for x in range(size))


def diff(a, b):
    d = [abs(x - y) for x, y in zip(a, b)]
    return max(d), sum(d) / len(d)


def sha(path):
    return hashlib.sha256(open(path, "rb").read()).hexdigest()


def run(name, sizes):
    project = os.path.join(out, name)
    raw, archive, back = (os.path.join(project, d) for d in ("raw", "archive", "back"))
    folder = os.path.join(raw, "mask")
    os.makedirs(folder)
    layers, kinds = [], ["x", "y", "d", "x"]
    for i, size in enumerate(sizes):
        px = layer(size, kinds[i % len(kinds)])
        write_png(os.path.join(folder, f"layer_{i + 1}.png"), size, size, px)
        layers.append((size, px))
    masklist = os.path.join(folder, "test.masklist")
    with open(masklist, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(f"layer_{i + 1}.png" for i in range(len(sizes))) + "\n")
    before = {f: sha(f) for f in glob.glob(os.path.join(folder, "*"))}
    temps = set(glob.glob(os.path.join(tempfile.gettempdir(), "REDbridge-masklist-*")))

    result = call("project.import", {"file": masklist, "rawDir": raw, "archiveDir": archive})
    check(f"{name}: import ok", result["ok"] is True, json.dumps(result["written"]))
    mask = result.get("mask") or {}
    big = max(sizes)
    small = min(sizes)
    middle = [i for i, s in enumerate(sizes) if s not in (big, small)]
    check(f"{name}: sizes listed", sorted(mask.get("sizes", [])) == sorted({f"{s}x{s}" for s in sizes}), json.dumps(mask.get("sizes")))
    want = [{"file": f"layer_{i + 1}.png", "layer": i + 1, "from": f"{sizes[i]}x{sizes[i]}", "to": f"{big}x{big}"} for i in middle]
    check(f"{name}: scaled layers listed", mask.get("scaled") == want, json.dumps(mask.get("scaled")))
    check(f"{name}: the project's own files unchanged", before == {f: sha(f) for f in glob.glob(os.path.join(folder, "*"))})
    check(f"{name}: no temporary folder left", set(glob.glob(os.path.join(tempfile.gettempdir(), "REDbridge-masklist-*"))) <= temps)

    mlmask = os.path.join(archive, "mask", "test.mlmask")
    call("project.export", {"file": mlmask, "archiveDir": archive, "rawDir": back})
    lists = glob.glob(os.path.join(back, "**", "*.masklist"), recursive=True)
    check(f"{name}: exported again", len(lists) == 1, json.dumps(lists))
    if len(lists) != 1:
        return
    base = os.path.dirname(lists[0])
    files = [l.strip() for l in open(lists[0], encoding="utf-8") if l.strip()]
    # Layer 0 is the white layer WolvenKit adds; ours follow it.
    check(f"{name}: layer count", len(files) == len(sizes) + 1, f"{len(files)} files")
    for i, (size, px) in enumerate(layers):
        w, h, got = read_png(os.path.join(base, files[i + 1]))
        expect_size = big if i in middle else size
        expect = scale_bilinear(px, size, size, big, big) if i in middle else px
        if (w, h) != (expect_size, expect_size):
            check(f"{name}: layer {i + 1} size", False, f"{w}x{h}, wanted {expect_size}x{expect_size}")
            continue
        worst, mean = diff(got, expect)
        check(f"{name}: layer {i + 1} ({size} px{' scaled to ' + str(big) if i in middle else ''})",
              worst <= 24 and mean <= 3, f"{w}x{h}, max {worst}, mean {mean:.2f}")


try:
    run("three-sizes", [64, 128, 512, 64])
    run("two-sizes", [64, 512, 512])
finally:
    p.stdin.close()
    p.wait(30)

print("All passed" if failed == 0 else f"{failed} failed")
sys.exit(1 if failed else 0)
