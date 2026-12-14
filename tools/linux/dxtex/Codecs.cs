// The image formats StbImageSharp leaves out, for what WIC gives DirectXTex on Windows: 16-bit PNG
// (read and write), TIFF (read and write) and the EXIF colour space of JPEG and TIFF files. Pixels are
// rows packed tight in a DXGI layout: R8_UNORM, R16_UNORM, R8G8B8A8_UNORM or R16G16B16A16_UNORM, the
// 16-bit ones little-endian. No dependencies but .NET.
using System.Buffers.Binary;
using System.IO.Compression;

namespace DirectXTexNet;

/// <summary>A decoded image: its size, its DXGI format (without sRGB) and its rows, packed.</summary>
internal sealed record Pixels(int Width, int Height, DXGI_FORMAT Format, byte[] Data)
{
    public int BytesPerPixel => Format switch
    {
        DXGI_FORMAT.R8_UNORM => 1,
        DXGI_FORMAT.R16_UNORM => 2,
        DXGI_FORMAT.R8G8B8A8_UNORM => 4,
        DXGI_FORMAT.R16G16B16A16_UNORM => 8,
        _ => throw new ArgumentException($"no packed layout for {Format}"),
    };

    /// <summary>Grey to RGBA at the same depth, as WIC_FLAGS_FORCE_RGB asks.</summary>
    public Pixels ToRgba()
    {
        if (Format is not (DXGI_FORMAT.R8_UNORM or DXGI_FORMAT.R16_UNORM)) return this;
        var b = Format == DXGI_FORMAT.R8_UNORM ? 1 : 2;
        var n = Width * Height;
        var d = new byte[n * 4 * b];
        for (var i = 0; i < n; i++)
        {
            for (var c = 0; c < 3; c++) Buffer.BlockCopy(Data, i * b, d, (i * 4 + c) * b, b);
            for (var k = 0; k < b; k++) d[(i * 4 + 3) * b + k] = 0xFF;
        }
        return new Pixels(Width, Height, b == 1 ? DXGI_FORMAT.R8G8B8A8_UNORM : DXGI_FORMAT.R16G16B16A16_UNORM, d);
    }
}

internal static class Codecs
{
    public static bool IsPng(byte[] b) => b.Length > 8 && b[0] == 0x89 && b[1] == (byte)'P' && b[2] == (byte)'N' && b[3] == (byte)'G';
    public static bool IsJpeg(byte[] b) => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8;
    public static bool IsTiff(byte[] b) => b.Length > 8 && ((b[0] == (byte)'I' && b[1] == (byte)'I' && b[2] == 42 && b[3] == 0) || (b[0] == (byte)'M' && b[1] == (byte)'M' && b[2] == 0 && b[3] == 42));

    /// <summary>A PNG's bit depth from IHDR.</summary>
    public static int PngDepth(byte[] b) => IsPng(b) && b.Length > 25 ? b[24] : 0;

    // ---------- PNG, 16 bits a sample ----------

    /// <summary>
    /// A 16-bit PNG as WIC reads it for DirectXTex: grey with no tRNS as R16_UNORM, anything else
    /// (grey and alpha, RGB, RGBA, grey or RGB with a tRNS colour) as R16G16B16A16_UNORM.
    /// Interlaced (Adam7) files too.
    /// </summary>
    public static Pixels DecodePng16(byte[] b)
    {
        int w = 0, h = 0, type = 0, interlace = 0;
        ushort[]? trns = null;
        using var idat = new MemoryStream();
        var p = 8;
        while (p + 8 <= b.Length)
        {
            var n = (int)BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(p));
            var t = System.Text.Encoding.ASCII.GetString(b, p + 4, 4);
            var d = b.AsSpan(p + 8, n);
            if (t == "IHDR")
            {
                w = BinaryPrimitives.ReadInt32BigEndian(d);
                h = BinaryPrimitives.ReadInt32BigEndian(d[4..]);
                if (d[8] != 16) throw new InvalidDataException("not a 16-bit PNG");
                type = d[9];
                interlace = d[12];
            }
            else if (t == "tRNS")
            {
                trns = new ushort[n / 2];
                for (var i = 0; i < trns.Length; i++) trns[i] = BinaryPrimitives.ReadUInt16BigEndian(d[(i * 2)..]);
            }
            else if (t == "IDAT") idat.Write(d);
            else if (t == "IEND") break;
            p += 12 + n;
        }
        var spp = type switch { 0 => 1, 2 => 3, 4 => 2, 6 => 4, _ => throw new InvalidDataException($"PNG colour type {type} at 16 bits") };
        idat.Position = 0;
        using var z = new ZLibStream(idat, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        var data = raw.ToArray();

        var samples = new ushort[w * h * spp];
        var bpp = spp * 2;
        var pos = 0;
        void Pass(int x0, int y0, int dx, int dy)
        {
            var pw = (w - x0 + dx - 1) / dx;
            var ph = (h - y0 + dy - 1) / dy;
            if (pw <= 0 || ph <= 0) return;
            var stride = pw * bpp;
            var prev = new byte[stride];
            var cur = new byte[stride];
            for (var y = 0; y < ph; y++)
            {
                var filter = data[pos++];
                Buffer.BlockCopy(data, pos, cur, 0, stride);
                pos += stride;
                Unfilter(filter, cur, prev, bpp);
                for (var x = 0; x < pw; x++)
                {
                    var o = (((y0 + y * dy) * w) + x0 + x * dx) * spp;
                    for (var c = 0; c < spp; c++) samples[o + c] = (ushort)((cur[x * bpp + c * 2] << 8) | cur[x * bpp + c * 2 + 1]);
                }
                (prev, cur) = (cur, prev);
            }
        }
        if (interlace == 0) Pass(0, 0, 1, 1);
        else
        {
            Pass(0, 0, 8, 8); Pass(4, 0, 8, 8); Pass(0, 4, 4, 8); Pass(2, 0, 4, 4); Pass(0, 2, 2, 4); Pass(1, 0, 2, 2); Pass(0, 1, 1, 2);
        }

        if (type == 0 && trns is null) return new Pixels(w, h, DXGI_FORMAT.R16_UNORM, ToBytes(samples));
        var rgba = new ushort[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            ushort r, g, bl, a = 0xFFFF;
            switch (type)
            {
                case 0: r = g = bl = samples[i]; if (trns is { Length: >= 1 } && samples[i] == trns[0]) a = 0; break;
                case 4: r = g = bl = samples[i * 2]; a = samples[i * 2 + 1]; break;
                case 2:
                    r = samples[i * 3]; g = samples[i * 3 + 1]; bl = samples[i * 3 + 2];
                    if (trns is { Length: >= 3 } && r == trns[0] && g == trns[1] && bl == trns[2]) a = 0;
                    break;
                default: r = samples[i * 4]; g = samples[i * 4 + 1]; bl = samples[i * 4 + 2]; a = samples[i * 4 + 3]; break;
            }
            rgba[i * 4] = r; rgba[i * 4 + 1] = g; rgba[i * 4 + 2] = bl; rgba[i * 4 + 3] = a;
        }
        return new Pixels(w, h, DXGI_FORMAT.R16G16B16A16_UNORM, ToBytes(rgba));
    }

    private static void Unfilter(byte filter, byte[] cur, byte[] prev, int bpp)
    {
        for (var i = 0; i < cur.Length; i++)
        {
            int a = i >= bpp ? cur[i - bpp] : 0, up = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
            cur[i] = filter switch
            {
                0 => cur[i],
                1 => (byte)(cur[i] + a),
                2 => (byte)(cur[i] + up),
                3 => (byte)(cur[i] + ((a + up) >> 1)),
                4 => (byte)(cur[i] + Paeth(a, up, c)),
                _ => throw new InvalidDataException($"PNG filter {filter}"),
            };
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static byte[] ToBytes(ushort[] s)
    {
        var d = new byte[s.Length * 2];
        for (var i = 0; i < s.Length; i++) BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(i * 2), s[i]);
        return d;
    }

    // ---------- EXIF colour space ----------

    /// <summary>A JPEG's EXIF ColorSpace (tag 40961) in its APP1 segment, or null.</summary>
    public static int? JpegColorSpace(byte[] b)
    {
        var p = 2;
        while (p + 4 <= b.Length && b[p] == 0xFF)
        {
            var marker = b[p + 1];
            if (marker is 0xD9 or 0xDA) break;
            var len = (b[p + 2] << 8) | b[p + 3];
            if (marker == 0xE1 && len > 8 && p + 2 + len <= b.Length && b.AsSpan(p + 4, 6).SequenceEqual("Exif\0\0"u8))
            {
                return TiffColorSpace(b.AsSpan(p + 10, len - 8).ToArray());
            }
            p += 2 + len;
        }
        return null;
    }

    /// <summary>The EXIF ColorSpace in a TIFF structure (a TIFF file, or a JPEG's EXIF block), or null.</summary>
    public static int? TiffColorSpace(byte[] b)
    {
        try
        {
            var t = new TiffReader(b);
            var exif = t.First(34665);
            if (exif is null) return null;
            var sub = t.ReadIfd((int)exif.Value);
            return sub.TryGetValue(40961, out var cs) ? (int)t.Values(cs)[0] : null;
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>The JPEG with an APP1 EXIF block holding ColorSpace = 1 (sRGB) after its SOI, as WIC writes for an sRGB image.</summary>
    public static byte[] JpegWithSrgb(byte[] jpeg)
    {
        // "Exif\0\0", then a little-endian TIFF header, IFD0 (at 8) holding the Exif IFD's offset, the Exif IFD (at 26)
        // holding ColorSpace; each IFD one entry and a zero next-IFD offset.
        var tiff = new byte[8 + 2 + 12 + 4 + 2 + 12 + 4];
        "II"u8.CopyTo(tiff);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(2), 42);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(4), 8);
        Entry(tiff, 8, 34665, 4, 26);
        Entry(tiff, 26, 40961, 3, 1);
        var app1 = new byte[4 + 6 + tiff.Length];
        app1[0] = 0xFF; app1[1] = 0xE1;
        BinaryPrimitives.WriteUInt16BigEndian(app1.AsSpan(2), (ushort)(2 + 6 + tiff.Length));
        "Exif\0\0"u8.CopyTo(app1.AsSpan(4));
        tiff.CopyTo(app1, 10);
        var o = new byte[jpeg.Length + app1.Length];
        o[0] = 0xFF; o[1] = 0xD8;
        app1.CopyTo(o, 2);
        Buffer.BlockCopy(jpeg, 2, o, 2 + app1.Length, jpeg.Length - 2);
        return o;

        static void Entry(byte[] t, int at, ushort tag, ushort type, uint value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(at), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(at + 2), tag);
            BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(at + 4), type);
            BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(at + 6), 1);
            if (type == 3) BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(at + 10), (ushort)value);
            else BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(at + 10), value);
            BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(at + 14), 0);
        }
    }

    // ---------- TIFF ----------

    /// <summary>
    /// The first image of a TIFF, as WIC reads it for DirectXTex: 8 or 16 bits a sample, chunky,
    /// in strips or tiles; no compression, LZW, Deflate or PackBits; horizontal prediction; grey
    /// (either polarity) as R8 or R16, grey with alpha, RGB and RGBA as RGBA at their depth, an
    /// 8-bit palette as 8-bit RGBA. Premultiplied alpha is kept as stored (DirectXTex does not
    /// convert it either). Floating point, CMYK, YCbCr, 1-bit and separate planes refuse.
    /// </summary>
    public static Pixels DecodeTiff(byte[] b)
    {
        var t = new TiffReader(b);
        var ifd = t.ReadIfd(t.FirstIfd);
        uint One(int tag, uint fallback) => ifd.TryGetValue(tag, out var e) ? t.Values(e)[0] : fallback;
        uint[]? Many(int tag) => ifd.TryGetValue(tag, out var e) ? t.Values(e) : null;

        var w = (int)One(256, 0);
        var h = (int)One(257, 0);
        var bits = Many(258) ?? [1];
        var compression = One(259, 1);
        var photometric = One(262, 1);
        var spp = (int)One(277, 1);
        var planar = One(284, 1);
        var predictor = One(317, 1);
        var sampleFormat = One(339, 1);
        var depth = (int)bits[0];
        if (w <= 0 || h <= 0) throw new InvalidDataException("TIFF without a size");
        if (bits.Any(x => x != depth) || depth is not (8 or 16)) throw new NotSupportedException($"TIFF with {string.Join("/", bits)} bits a sample (8 or 16 on Linux)");
        if (sampleFormat != 1) throw new NotSupportedException("TIFF with floating point or signed samples (unsigned integers on Linux)");
        if (planar != 1 && spp > 1) throw new NotSupportedException("TIFF with separate colour planes");
        if (photometric is not (0 or 1 or 2 or 3)) throw new NotSupportedException($"TIFF photometric interpretation {photometric} (grey, RGB or palette on Linux)");
        if (predictor is not (1 or 2)) throw new NotSupportedException($"TIFF predictor {predictor}");
        if (photometric == 3 && depth != 8) throw new NotSupportedException("TIFF palette of other than 8 bits");

        var bps = depth / 8;
        var samples = new ushort[w * h * spp];
        void Place(byte[] chunk, int x0, int y0, int cw, int ch)
        {
            var row = cw * spp;
            for (var y = 0; y < ch; y++)
            {
                if (y0 + y >= h) break;
                var line = new ushort[row];
                for (var i = 0; i < row; i++)
                {
                    var o = (y * row + i) * bps;
                    line[i] = o + bps > chunk.Length ? (ushort)0 : bps == 1 ? chunk[o] : t.Le ? BinaryPrimitives.ReadUInt16LittleEndian(chunk.AsSpan(o)) : BinaryPrimitives.ReadUInt16BigEndian(chunk.AsSpan(o));
                }
                if (predictor == 2)
                {
                    var mask = depth == 8 ? 0xFF : 0xFFFF;
                    for (var i = spp; i < row; i++) line[i] = (ushort)((line[i] + line[i - spp]) & mask);
                }
                var n = Math.Min(cw, w - x0) * spp;
                Array.Copy(line, 0, samples, ((y0 + y) * w + x0) * spp, n);
            }
        }

        if (Many(322) is { } tw && Many(323) is { } th && Many(324) is { } toff)
        {
            var counts = Many(325) ?? throw new InvalidDataException("TIFF tiles without byte counts");
            int tileW = (int)tw[0], tileH = (int)th[0], across = (w + tileW - 1) / tileW;
            for (var i = 0; i < toff.Length; i++)
            {
                var chunk = Decompress(b, (int)toff[i], (int)counts[i], compression, tileW * tileH * spp * bps);
                Place(chunk, i % across * tileW, i / across * tileH, tileW, tileH);
            }
        }
        else
        {
            var offs = Many(273) ?? throw new InvalidDataException("TIFF without strips or tiles");
            var counts = Many(279) ?? throw new InvalidDataException("TIFF strips without byte counts");
            var rps = (int)Math.Min(One(278, (uint)h), (uint)h);
            for (var i = 0; i < offs.Length; i++)
            {
                var rows = Math.Min(rps, h - i * rps);
                if (rows <= 0) break;
                var chunk = Decompress(b, (int)offs[i], (int)counts[i], compression, rows * w * spp * bps);
                Place(chunk, 0, i * rps, w, rows);
            }
        }

        var max = depth == 8 ? 0xFF : 0xFFFF;
        var colours = photometric == 2 ? 3 : 1;
        var hasAlpha = spp > colours;
        if (photometric is 0 or 1 && !hasAlpha)
        {
            if (photometric == 0) for (var i = 0; i < samples.Length; i++) samples[i] = (ushort)(max - samples[i]);
            return depth == 8
                ? new Pixels(w, h, DXGI_FORMAT.R8_UNORM, samples.Select(s => (byte)s).ToArray())
                : new Pixels(w, h, DXGI_FORMAT.R16_UNORM, ToBytes(samples));
        }
        ushort[]? map = photometric == 3 ? Many(320)?.Select(v => (ushort)v).ToArray() ?? throw new InvalidDataException("TIFF palette without a colour map") : null;
        var outDepth = photometric == 3 ? 8 : depth;
        var rgba = new ushort[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            var s = i * spp;
            ushort r, g, bl;
            if (photometric == 2) { r = samples[s]; g = samples[s + 1]; bl = samples[s + 2]; }
            else if (photometric == 3)
            {
                var k = samples[s];
                r = (ushort)(map![k] >> 8); g = (ushort)(map[256 + k] >> 8); bl = (ushort)(map[512 + k] >> 8);
            }
            else { r = g = bl = photometric == 0 ? (ushort)(max - samples[s]) : samples[s]; }
            rgba[i * 4] = r; rgba[i * 4 + 1] = g; rgba[i * 4 + 2] = bl;
            rgba[i * 4 + 3] = hasAlpha ? samples[s + colours] : (ushort)(outDepth == 8 ? 0xFF : 0xFFFF);
        }
        return outDepth == 8
            ? new Pixels(w, h, DXGI_FORMAT.R8G8B8A8_UNORM, rgba.Select(s => (byte)s).ToArray())
            : new Pixels(w, h, DXGI_FORMAT.R16G16B16A16_UNORM, ToBytes(rgba));
    }

    private static byte[] Decompress(byte[] b, int offset, int count, uint compression, int expected)
    {
        if (offset < 0 || count < 0 || offset + count > b.Length) throw new InvalidDataException("TIFF strip or tile outside the file");
        var src = b.AsSpan(offset, count);
        switch (compression)
        {
            case 1:
                return src.ToArray();
            case 5:
                return Lzw(src, expected);
            case 8 or 32946:
            {
                using var z = new ZLibStream(new MemoryStream(src.ToArray()), CompressionMode.Decompress);
                using var o = new MemoryStream();
                z.CopyTo(o);
                return o.ToArray();
            }
            case 32773:
            {
                var o = new List<byte>(expected);
                for (var i = 0; i < src.Length && o.Count < expected;)
                {
                    var n = (sbyte)src[i++];
                    if (n >= 0) { for (var k = 0; k <= n && i < src.Length; k++) o.Add(src[i++]); }
                    else if (n != -128 && i < src.Length) { var v = src[i++]; for (var k = 0; k < 1 - n; k++) o.Add(v); }
                }
                return o.ToArray();
            }
            default:
                throw new NotSupportedException($"TIFF compression {compression} (none, LZW, Deflate or PackBits on Linux)");
        }
    }

    /// <summary>TIFF's LZW: codes from 9 to 12 bits, most significant bit first, Clear 256, End 257, widths changing one code early.</summary>
    private static byte[] Lzw(ReadOnlySpan<byte> src, int expected)
    {
        if (src.Length >= 2 && src[0] == 0 && (src[1] & 1) != 0) throw new NotSupportedException("TIFF with the old LZW (before TIFF 6)");
        var prefix = new int[4096];
        var suffix = new byte[4096];
        var first = new byte[4096];
        var length = new int[4096];
        for (var i = 0; i < 256; i++) { prefix[i] = -1; suffix[i] = (byte)i; first[i] = (byte)i; length[i] = 1; }
        var o = new List<byte>(expected);
        var stack = new byte[4096];
        int next = 258, width = 9, old = -1;
        long bitBuf = 0;
        int bitCount = 0, p = 0;
        while (true)
        {
            while (bitCount < width && p < src.Length) { bitBuf = (bitBuf << 8) | src[p++]; bitCount += 8; }
            if (bitCount < width) break;
            var code = (int)((bitBuf >> (bitCount - width)) & ((1 << width) - 1));
            bitCount -= width;
            if (code == 257) break;
            if (code == 256)
            {
                next = 258; width = 9; old = -1;
                continue;
            }
            int emit;
            if (code < next) emit = code;
            else if (code == next && old >= 0) emit = -1;
            else throw new InvalidDataException("TIFF LZW code out of range");
            if (old >= 0 && next < 4096)
            {
                prefix[next] = old;
                suffix[next] = emit >= 0 ? first[emit] : first[old];
                first[next] = first[old];
                length[next] = length[old] + 1;
                next++;
            }
            var c = emit >= 0 ? emit : next - 1;
            var len = length[c];
            for (var k = len - 1; k >= 0; k--) { stack[k] = suffix[c]; c = prefix[c]; }
            for (var k = 0; k < len; k++) o.Add(stack[k]);
            old = emit >= 0 ? emit : next - 1;
            if (next + 1 >= (1 << width) && width < 12) width++;
        }
        return o.ToArray();
    }

    /// <summary>
    /// A baseline TIFF of one strip, uncompressed, little-endian, as WIC's encoder would hold the
    /// pixels: grey or RGBA (unassociated alpha), 8 or 16 bits; an Exif IFD with ColorSpace = 1 when sRGB.
    /// </summary>
    public static byte[] EncodeTiff(Pixels px, bool srgb)
    {
        var grey = px.Format is DXGI_FORMAT.R8_UNORM or DXGI_FORMAT.R16_UNORM;
        var depth = px.Format is DXGI_FORMAT.R8_UNORM or DXGI_FORMAT.R8G8B8A8_UNORM ? 8 : 16;
        var spp = grey ? 1 : 4;
        var entries = new List<(ushort Tag, ushort Type, uint[] Values)>
        {
            (256, 4, [(uint)px.Width]),
            (257, 4, [(uint)px.Height]),
            (258, 3, Enumerable.Repeat((uint)depth, spp).ToArray()),
            (259, 3, [1]),
            (262, 3, [grey ? 1u : 2u]),
            (273, 4, [0]), // the strip's offset, set below
            (277, 3, [(uint)spp]),
            (278, 4, [(uint)px.Height]),
            (279, 4, [(uint)px.Data.Length]),
            (282, 5, [72, 1]),
            (283, 5, [72, 1]),
            (284, 3, [1]),
            (296, 3, [2]),
        };
        if (!grey) entries.Add((338, 3, [2]));
        if (srgb) entries.Add((34665, 4, [0])); // the Exif IFD's offset, set below

        static int Size(ushort type) => type switch { 3 => 2, 4 => 4, 5 => 8, _ => 1 };
        int Count(ushort type, uint[] v) => type == 5 ? v.Length / 2 : v.Length;
        var ifdSize = 2 + entries.Count * 12 + 4;
        var extra = entries.Sum(e => Count(e.Type, e.Values) * Size(e.Type) > 4 ? Count(e.Type, e.Values) * Size(e.Type) : 0);
        var exifAt = 8 + ifdSize + extra;
        var exifSize = srgb ? 2 + 12 + 4 : 0;
        var dataAt = exifAt + exifSize;
        var o = new byte[dataAt + px.Data.Length];
        "II"u8.CopyTo(o);
        BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(2), 42);
        BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(4), 8);
        BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(8), (ushort)entries.Count);
        var at = 10;
        var heap = 8 + ifdSize;
        foreach (var (tag, type, values0) in entries)
        {
            var values = tag == 273 ? [(uint)dataAt] : tag == 34665 ? [(uint)exifAt] : values0;
            var n = Count(type, values);
            BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(at), tag);
            BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(at + 2), type);
            BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(at + 4), (uint)n);
            var size = n * Size(type);
            var dst = size > 4 ? heap : at + 8;
            if (size > 4)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(at + 8), (uint)heap);
                heap += size;
            }
            for (var i = 0; i < values.Length; i++)
            {
                if (type == 3) BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(dst + i * 2), (ushort)values[i]);
                else BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(dst + i * 4), values[i]);
            }
            at += 12;
        }
        BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(at), 0);
        if (srgb)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(exifAt), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(exifAt + 2), 40961);
            BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(exifAt + 4), 3);
            BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(exifAt + 6), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(exifAt + 10), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(exifAt + 14), 0);
        }
        // Little-endian 16-bit samples are already TIFF's II order.
        px.Data.CopyTo(o, dataAt);
        return o;
    }

    /// <summary>A 8- or 16-bit, grey or RGBA PNG, with DirectXTex's colour-space chunk: sRGB (intent 0) or gAMA 1.0.</summary>
    public static byte[] EncodePng(Pixels px, bool srgb)
    {
        var grey = px.Format is DXGI_FORMAT.R8_UNORM or DXGI_FORMAT.R16_UNORM;
        var depth = px.Format is DXGI_FORMAT.R8_UNORM or DXGI_FORMAT.R8G8B8A8_UNORM ? 8 : 16;
        if (!grey && depth == 8) return Png.Encode(px.Data, px.Width, px.Height, srgb);
        var row = px.Width * px.BytesPerPixel;
        var be = new byte[px.Data.Length];
        if (depth == 16)
        {
            for (var i = 0; i < be.Length; i += 2) { be[i] = px.Data[i + 1]; be[i + 1] = px.Data[i]; }
        }
        else px.Data.CopyTo(be, 0);
        return Png.Encode(be, px.Width, px.Height, srgb, row, depth, grey ? 0 : 6);
    }
}

/// <summary>Reads a TIFF structure's IFDs (classic TIFF, either byte order).</summary>
internal sealed class TiffReader
{
    public sealed record Entry(int Tag, int Type, int Count, int ValueAt)
    {
        public uint Value { get; init; }
    }

    private readonly byte[] _b;
    public bool Le { get; }
    public int FirstIfd { get; }

    public TiffReader(byte[] b)
    {
        _b = b;
        Le = b[0] == (byte)'I';
        if (U16(2) == 43) throw new NotSupportedException("BigTIFF");
        if (U16(2) != 42) throw new InvalidDataException("not a TIFF structure");
        FirstIfd = (int)U32(4);
    }

    private ushort U16(int o) => Le ? BinaryPrimitives.ReadUInt16LittleEndian(_b.AsSpan(o)) : BinaryPrimitives.ReadUInt16BigEndian(_b.AsSpan(o));
    private uint U32(int o) => Le ? BinaryPrimitives.ReadUInt32LittleEndian(_b.AsSpan(o)) : BinaryPrimitives.ReadUInt32BigEndian(_b.AsSpan(o));

    private static int Size(int type) => type switch { 1 or 2 or 6 or 7 => 1, 3 or 8 => 2, 4 or 9 or 11 => 4, 5 or 10 or 12 => 8, _ => 1 };

    public Dictionary<int, Entry> ReadIfd(int at)
    {
        var d = new Dictionary<int, Entry>();
        var n = U16(at);
        for (var i = 0; i < n; i++)
        {
            var e = at + 2 + i * 12;
            int tag = U16(e), type = U16(e + 2), count = (int)U32(e + 4);
            var valueAt = count * Size(type) > 4 ? (int)U32(e + 8) : e + 8;
            d[tag] = new Entry(tag, type, count, valueAt) { Value = type == 3 ? U16(e + 8) : U32(e + 8) };
        }
        return d;
    }

    public Entry? First(int tag) => ReadIfd(FirstIfd).TryGetValue(tag, out var e) ? e : null;

    public uint[] Values(Entry e)
    {
        var v = new uint[e.Count];
        for (var i = 0; i < e.Count; i++)
        {
            v[i] = e.Type switch
            {
                1 or 7 => _b[e.ValueAt + i],
                3 => U16(e.ValueAt + i * 2),
                4 => U32(e.ValueAt + i * 4),
                _ => throw new InvalidDataException($"TIFF tag {e.Tag} of type {e.Type}"),
            };
        }
        return v;
    }
}
