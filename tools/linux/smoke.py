"""A check of a linux-x64 REDbridge that needs no game, for CI (docs/linux.md).

    python3 -I tools/linux/smoke.py <publish folder> <scratch folder>

Starts <publish folder>/REDbridge without --game, then: a gradient PNG imported as a texture (the
DirectXTex shim's compression), the .xbm turned back into a PNG (its decompression) and compared,
the project packed into an .archive (Kraken, since no game Oodle) and the archive read back, and
window.state refused as Windows only.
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
