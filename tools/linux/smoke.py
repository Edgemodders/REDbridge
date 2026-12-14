"""A check of a linux-x64 REDbridge that needs no game, for CI (docs/linux.md).

    python3 -I tools/linux/smoke.py <publish folder> <scratch folder>

Starts <publish folder>/REDbridge without --game, then: a gradient PNG imported as a texture (the
DirectXTex shim's compression), the .xbm turned back into a PNG (its decompression) and compared,
the project packed into an .archive (Kraken, since no game Oodle) and the archive read back, a
16-bit interlaced PNG and a big-endian tiled 16-bit TIFF read sample for sample, and window.state
refused as Windows only.
Exits non-zero on the first failure.
"""
import json, os, shutil, struct, subprocess, sys, zlib

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
from pngcmp import read  # noqa: E402

W = H = 64


def write_png(path):
    rows = b"".join(b"\0" + bytes(c for x in range(W) for c in (x * 4, y * 4, 128, 255)) for y in range(H))
    def chunk(t, d): return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", W, H, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b""))


def px16(x, y):
    return ((x * 65535) // (W - 1), (y * 65535) // (H - 1), ((x * y) * 37) % 65536, 65535 - (x * 1000 + y * 7) % 65536)


def write_png16_interlaced(path):
    """A 16-bit RGBA PNG, Adam7 interlaced (StbImageSharp reads 16 bits as 8; Codecs.cs keeps them)."""
    passes = [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)]
    raw = b"".join(b"\0" + b"".join(struct.pack(">4H", *px16(x, y)) for x in range(x0, W, dx)) for x0, y0, dx, dy in passes for y in range(y0, H, dy))
    def chunk(t, d): return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", W, H, 16, 6, 0, 0, 1)) + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b""))


def write_tiff16_tiled(path, tile=32):
    """A big-endian TIFF: 16-bit RGB, 32x32 tiles, Deflate, horizontal prediction (WIC reads it on Windows)."""
    tiles = []
    for ty in range(0, H, tile):
        for tx in range(0, W, tile):
            raw = bytearray()
            for y in range(ty, ty + tile):
                prev = (0, 0, 0)
                for x in range(tx, tx + tile):
                    v = px16(x, y)[:3] if x < W and y < H else (0, 0, 0)
                    raw += struct.pack(">3H", *((v[c] - prev[c]) % 65536 for c in range(3)))
                    prev = v
            tiles.append(zlib.compress(bytes(raw)))
    tags = [(256, 4, [W]), (257, 4, [H]), (258, 3, [16, 16, 16]), (259, 3, [8]), (262, 3, [2]), (277, 3, [3]), (284, 3, [1]),
            (317, 3, [2]), (322, 3, [tile]), (323, 3, [tile]), (324, 4, [0] * len(tiles)), (325, 4, [len(t) for t in tiles])]
    heap_at = 8 + 2 + len(tags) * 12 + 4
    sizes = [len(v) * (2 if t == 3 else 4) for _, t, v in tags]
    data_at = heap_at + sum(n for n in sizes if n > 4)
    offsets = [data_at + sum(len(t) for t in tiles[:i]) for i in range(len(tiles))]
    entries, heap = b"", b""
    for (tag, typ, vals), n in zip(tags, sizes):
        vals = offsets if tag == 324 else vals
        packed = struct.pack(">" + ("H" if typ == 3 else "I") * len(vals), *vals)
        if n > 4:
            entries += struct.pack(">HHII", tag, typ, len(vals), heap_at + len(heap)); heap += packed
        else:
            entries += struct.pack(">HHI", tag, typ, len(vals)) + packed.ljust(4, b"\0")
    with open(path, "wb") as f:
        f.write(b"MM\0\x2a" + struct.pack(">I", 8) + struct.pack(">H", len(tags)) + entries + b"\0\0\0\0" + heap + b"".join(tiles))


def png16_samples(path):
    """A non-interlaced 16-bit PNG's colour type and samples."""
    d = open(path, "rb").read(); p = 8; idat = b""
    while p < len(d):
        n, t = struct.unpack(">I4s", d[p:p + 8]); body = d[p + 8:p + 8 + n]; p += 12 + n
        if t == b"IHDR": w, h, depth, ctype, _, _, inter = struct.unpack(">IIBBBBB", body)
        elif t == b"IDAT": idat += body
    assert depth == 16 and inter == 0, (depth, inter)
    spp = {0: 1, 2: 3, 4: 2, 6: 4}[ctype]; bpp = spp * 2; stride = w * bpp
    raw = zlib.decompress(idat); prev = bytearray(stride); i = 0; out = b""
    for y in range(h):
        f = raw[i]; line = bytearray(raw[i + 1:i + 1 + stride]); i += 1 + stride
        for x in range(stride):
            a = line[x - bpp] if x >= bpp else 0; b = prev[x]; c = prev[x - bpp] if x >= bpp else 0
            if f == 1: line[x] = (line[x] + a) & 255
            elif f == 2: line[x] = (line[x] + b) & 255
            elif f == 3: line[x] = (line[x] + (a + b) // 2) & 255
            elif f == 4:
                pa, pb, pc = abs(b - c), abs(a - c), abs(a + b - 2 * c)
                line[x] = (line[x] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        out += bytes(line); prev = line
    return ctype, struct.unpack(f">{len(out) // 2}H", out)


class Bridge:
    def __init__(self, exe):
        self.p = subprocess.Popen([exe], stdin=subprocess.PIPE, stdout=subprocess.PIPE)
        self.n = 0

    def call(self, method, **params):
        self.n += 1
        body = json.dumps({"jsonrpc": "2.0", "id": self.n, "method": method, "params": params}).encode()
        self.p.stdin.write(f"Content-Length: {len(body)}\r\n\r\n".encode() + body)
        self.p.stdin.flush()
        headers = {}
        while True:
            line = self.p.stdout.readline()
            if not line:
                raise RuntimeError(f"{method}: the bridge closed its output (exit {self.p.poll()})")
            if line == b"\r\n":
                break
            k, v = line.decode().split(":", 1)
            headers[k.strip().lower()] = v.strip()
        msg = json.loads(self.p.stdout.read(int(headers["content-length"])))
        if "error" in msg:
            raise RuntimeError(f"{method}: {msg['error'].get('message')}")
        return msg["result"]

    def close(self):
        self.p.stdin.close()
        self.p.wait(timeout=30)


def main():
    publish, scratch = (os.path.abspath(a) for a in sys.argv[1:3])
    shutil.rmtree(scratch, ignore_errors=True)
    raw, arc, packed = (os.path.join(scratch, d) for d in ("raw", "archive", "packed"))
    png = os.path.join(raw, "smoke", "gradient01.png")
    write_png(png)
    b = Bridge(os.path.join(publish, "REDbridge"))

    r = b.call("project.import", file=png, rawDir=raw, archiveDir=arc, texture="color")
    print("import:", r["texture"])
    xbm = os.path.join(arc, "smoke", "gradient01.xbm")
    assert os.path.isfile(xbm), f"no {xbm}"

    back = os.path.join(scratch, "back.png")
    b.call("texture.fileToPng", file=xbm, outFile=back)
    w, h, _, a = read(png)
    w2, h2, _, c = read(back)
    assert (w, h) == (w2, h2), f"size {w2}x{h2}, expected {w}x{h}"
    worst = max(abs(p - q) for pa, pb in zip(a, c) for p, q in zip(pa, pb))
    print(f"decoded: {w2}x{h2}, largest difference {worst}")
    assert worst <= 8, f"the decoded texture is {worst} away from the PNG (BC7 should be within a few)"

    r = b.call("project.pack", dir=arc, outDir=packed, modName="smoke")
    print("pack:", r["files"], "file(s),", r["bytes"], "bytes")
    r = b.call("archive.openMod", path=r["archive"])
    names = [i["name"] for i in r["items"]]
    print("openMod:", r["files"], "file(s):", names)
    assert any(n.replace("/", "\\").endswith("smoke\\gradient01.xbm") for n in names), "the packed archive does not list the texture"

    # 16-bit and TIFF reading (Codecs.cs): back as 16-bit RGBA, sample for sample.
    want = [v for y in range(H) for x in range(W) for v in px16(x, y)]
    for name, write, alpha in (("p16_interlaced.png", write_png16_interlaced, True), ("t16_tiled.tiff", write_tiff16_tiled, False)):
        src, out = os.path.join(scratch, name), os.path.join(scratch, name + ".view.png")
        write(src)
        b.call("texture.imageToPng", file=src, outFile=out)
        ctype, got = png16_samples(out)
        expect = want if alpha else [v if i % 4 != 3 else 65535 for i, v in enumerate(want)]
        assert ctype == 6 and list(got) == expect, f"{name}: colour type {ctype}, {sum(1 for p, q in zip(got, expect) if p != q)} samples differ"
        print(f"{name}: read as 16-bit RGBA, every sample kept")

    try:
        b.call("window.state")
        raise AssertionError("window.state answered on Linux")
    except RuntimeError as e:
        assert "Windows only" in str(e), str(e)
    print("window.state: refused, Windows only")

    b.close()
    print("smoke check passed")


if __name__ == "__main__":
    main()
