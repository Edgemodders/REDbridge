import struct, sys, zlib
def read(path):
    d = open(path, 'rb').read(); p = 8; idat = b''
    while p < len(d):
        n, t = struct.unpack('>I4s', d[p:p+8]); body = d[p+8:p+8+n]; p += 12 + n
        if t == b'IHDR': w, h, depth, ctype, _, _, inter = struct.unpack('>IIBBBBB', body)
        elif t == b'IDAT': idat += body
    assert depth == 8 and inter == 0, (depth, inter)
    ch = {0: 1, 2: 3, 4: 2, 6: 4}[ctype]; raw = zlib.decompress(idat); stride = w * ch; out = []; prev = bytearray(stride); i = 0
    for y in range(h):
        f = raw[i]; line = bytearray(raw[i+1:i+1+stride]); i += 1 + stride
        for x in range(stride):
            a = line[x-ch] if x >= ch else 0; b = prev[x]; c = prev[x-ch] if x >= ch else 0
            if f == 1: line[x] = (line[x] + a) & 255
            elif f == 2: line[x] = (line[x] + b) & 255
            elif f == 3: line[x] = (line[x] + (a + b) // 2) & 255
            elif f == 4:
                pa, pb, pc = abs(b - c), abs(a - c), abs(a + b - 2 * c)
                line[x] = (line[x] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        out.append(bytes(line)); prev = line
    def rgba(px):  # every pixel as RGBA
        if ch == 4: return px
        if ch == 3: return px + (255,)
        if ch == 1: return (px[0],) * 3 + (255,)
        return (px[0],) * 3 + (px[1],)
    pix = [rgba(tuple(r[x*ch:(x+1)*ch])) for r in out for x in range(w)]
    return w, h, ctype, pix
if __name__ == '__main__':
    a, b = read(sys.argv[1]), read(sys.argv[2])
    print(f"{sys.argv[1].split('/')[-1]}: linux {a[0]}x{a[1]} type {a[2]}, windows {b[0]}x{b[1]} type {b[2]}")
    if a[:2] != b[:2]: sys.exit("size differs")
    diffs = [max(abs(x - y) for x, y in zip(p, q)) for p, q in zip(a[3], b[3])]
    print(f"  pixels {len(diffs)}, identical {sum(d == 0 for d in diffs)}, max difference {max(diffs)}, differing by more than 1: {sum(d > 1 for d in diffs)}")
