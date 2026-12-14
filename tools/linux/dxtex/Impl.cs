// Spike: DirectXTexNet's implementation for Linux, in C#, over libdxtshim.so (DirectXTex built for Linux).
// The members the spike needs are written here; Stubs.g.cs (generated) refuses the rest.
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace DirectXTexNet;

internal static unsafe class Native
{
    private const string Lib = "dxtshim";

    [StructLayout(LayoutKind.Sequential)]
    public struct Meta { public long Width, Height, Depth, ArraySize, MipLevels; public uint MiscFlags, MiscFlags2, Format, Dimension; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Img { public long Width, Height; public uint Format; public long RowPitch, SlicePitch; public IntPtr Pixels; }

    [DllImport(Lib)] public static extern void dxt_free(IntPtr s);
    [DllImport(Lib)] public static extern void dxt_meta(IntPtr s, out Meta m);
    [DllImport(Lib)] public static extern long dxt_image_count(IntPtr s);
    [DllImport(Lib)] public static extern int dxt_image(IntPtr s, long idx, out Img i);
    [DllImport(Lib)] public static extern IntPtr dxt_pixels(IntPtr s);
    [DllImport(Lib)] public static extern long dxt_pixels_size(IntPtr s);
    [DllImport(Lib)] public static extern long dxt_compute_index(IntPtr s, long mip, long item, long slice);
    [DllImport(Lib)] public static extern IntPtr dxt_load_dds(IntPtr data, long size, uint flags, out Meta m, out int hr);
    [DllImport(Lib)] public static extern IntPtr dxt_load_tga(IntPtr data, long size, out Meta m, out int hr);
    [DllImport(Lib)] public static extern IntPtr dxt_init2d(uint fmt, long w, long h, long arraySize, long mips, uint cpFlags, out int hr);
    [DllImport(Lib)] public static extern IntPtr dxt_init3d(uint fmt, long w, long h, long depth, long mips, uint cpFlags, out int hr);
    [DllImport(Lib)] public static extern IntPtr dxt_mipmaps3d(IntPtr s, uint filter, long levels, out int hr);
    [DllImport(Lib)] public static extern IntPtr dxt_decompress(IntPtr s, long idx, uint fmt, out int hr);
    [DllImport(Lib)] public static extern IntPtr dxt_convert(IntPtr s, long idx, uint fmt, uint filter, float threshold, out int hr);
    [DllImport(Lib)] public static extern IntPtr dxt_convert_wic(IntPtr s, long idx, uint fmt, uint filter, float threshold, out int hr);
    [DllImport(Lib)] public static extern int dxt_override_format(IntPtr s, uint fmt);
    [DllImport(Lib)] public static extern IntPtr dxt_flip(IntPtr s, long idx, uint flags, out int hr);
    [DllImport(Lib)] public static extern IntPtr dxt_compress(IntPtr s, long idx, uint fmt, uint flags, float threshold, out int hr);
    [DllImport(Lib)] public static extern IntPtr dxt_premultiply(IntPtr s, long idx, uint flags, out int hr);
    [DllImport(Lib)] public static extern IntPtr dxt_mipmaps(IntPtr s, long idx, uint filter, long levels, out int hr);
    [DllImport(Lib)] public static extern IntPtr dxt_copy_empty_mips(IntPtr s, long levels, uint fmt, uint cpFlags, int zero, out int hr);
    [DllImport(Lib)] public static extern int dxt_save_dds(IntPtr s, long idx, uint flags, out IntPtr data, out long size, out int hr);
    [DllImport(Lib)] public static extern int dxt_save_tga(IntPtr s, long idx, out IntPtr data, out long size, out int hr);
    [DllImport(Lib)] public static extern void dxt_free_bytes(IntPtr data);
    [DllImport(Lib)] public static extern int dxt_is_valid(uint f);
    [DllImport(Lib)] public static extern int dxt_is_compressed(uint f);
    [DllImport(Lib)] public static extern int dxt_is_packed(uint f);
    [DllImport(Lib)] public static extern int dxt_is_video(uint f);
    [DllImport(Lib)] public static extern int dxt_is_planar(uint f);
    [DllImport(Lib)] public static extern int dxt_is_palettized(uint f);
    [DllImport(Lib)] public static extern int dxt_is_depth_stencil(uint f);
    [DllImport(Lib)] public static extern int dxt_is_srgb(uint f);
    [DllImport(Lib)] public static extern int dxt_is_typeless(uint f, int partial);
    [DllImport(Lib)] public static extern int dxt_has_alpha(uint f);
    [DllImport(Lib)] public static extern long dxt_bits_per_pixel(uint f);
    [DllImport(Lib)] public static extern long dxt_bits_per_color(uint f);
    [DllImport(Lib)] public static extern uint dxt_make_srgb(uint f);
    [DllImport(Lib)] public static extern uint dxt_make_linear(uint f);
    [DllImport(Lib)] public static extern uint dxt_make_typeless(uint f);
    [DllImport(Lib)] public static extern int dxt_compute_pitch(uint f, long w, long h, out long row, out long slice, uint flags);
    [DllImport(Lib)] public static extern int dxt_copy_rectangle(in Img src, long x, long y, long w, long h, in Img dst, uint filter, long xOff, long yOff);

    public static IntPtr Check(IntPtr p, int hr, string what) =>
        p != IntPtr.Zero ? p : throw new COMException($"DirectXTex {what} failed", hr);

    public static TexMetadata ToMeta(in Meta m) =>
        new((int)m.Width, (int)m.Height, (int)m.Depth, (int)m.ArraySize, (int)m.MipLevels, (TEX_MISC_FLAG)m.MiscFlags, (TEX_MISC_FLAG2)m.MiscFlags2, (DXGI_FORMAT)m.Format, (TEX_DIMENSION)m.Dimension);

    public static Img ToImg(Image i) => new() { Width = i.Width, Height = i.Height, Format = (uint)i.Format, RowPitch = i.RowPitch, SlicePitch = i.SlicePitch, Pixels = i.Pixels };

    /// <summary>A native buffer handed back as the UnmanagedMemoryStream DirectXTexNet returns, freed when the stream is.</summary>
    public static UnmanagedMemoryStream Stream(IntPtr data, long size) => new NativeStream(data, size);

    private sealed class NativeStream : UnmanagedMemoryStream
    {
        private IntPtr _data;
        public NativeStream(IntPtr data, long size) : base((byte*)data, size) => _data = data;
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (_data != IntPtr.Zero) { dxt_free_bytes(_data); _data = IntPtr.Zero; }
        }
    }

    public static UnmanagedMemoryStream FromBytes(byte[] bytes)
    {
        var p = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, p, bytes.Length);
        return new HGlobalStream(p, bytes.Length);
    }

    private sealed class HGlobalStream : UnmanagedMemoryStream
    {
        private IntPtr _data;
        public HGlobalStream(IntPtr data, long size) : base((byte*)data, size) => _data = data;
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (_data != IntPtr.Zero) { Marshal.FreeHGlobal(_data); _data = IntPtr.Zero; }
        }
    }
}

/// <summary>WIC's container GUIDs, and the PNG writer.</summary>
internal static class Png
{
    public static readonly Guid Bmp = new("0af1d87e-fcfe-4188-bdeb-a7906471cbe3");
    public static readonly Guid Png_ = new("1b7cfaf4-713f-473c-bbcd-6137425faeaf");
    public static readonly Guid Ico = new("a3a860c4-338f-4c17-919a-fba4b5628f21");
    public static readonly Guid Jpeg = new("19e4a5aa-5662-4fc5-a0c0-1758028e1057");
    public static readonly Guid Tiff = new("163bcc30-e2e9-4f0b-961d-a3e9fdb788a3");
    public static readonly Guid Gif = new("1f8a5601-7d4d-4cbd-9c82-1bc8d4eeb9a5");
    public static readonly Guid Wmp = new("57a37caa-367a-4540-916b-f183c5093a4b");
    public static readonly Guid Heif = new("e1e62521-6787-405b-a339-500715b5763f");

    private static readonly uint[] Crc = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    private static void Chunk(Stream s, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> len = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(len, (uint)data.Length);
        s.Write(len);
        var t = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(t);
        s.Write(data);
        var c = 0xFFFFFFFFu;
        foreach (var b in t) c = Crc[(c ^ b) & 0xFF] ^ (c >> 8);
        foreach (var b in data) c = Crc[(c ^ b) & 0xFF] ^ (c >> 8);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(len, ~c);
        s.Write(len);
    }

    /// <summary>
    /// A PNG with DirectXTex's colour-space chunk: sRGB (intent 0) or gAMA 1.0. By default 8-bit RGBA;
    /// <paramref name="row"/>, <paramref name="depth"/> and <paramref name="colorType"/> (0 grey, 6 RGBA)
    /// for others, the rows already in PNG's byte order.
    /// </summary>
    public static byte[] Encode(byte[] rgba, int w, int h, bool srgb, int row = 0, int depth = 8, int colorType = 6)
    {
        if (row == 0) row = w * 4;
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (var y = 0; y < h; y++)
            {
                z.WriteByte(0);
                z.Write(rgba, y * row, row);
            }
        }
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr, w);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
        ihdr[8] = (byte)depth; ihdr[9] = (byte)colorType;
        Chunk(png, "IHDR", ihdr);
        if (srgb)
        {
            Chunk(png, "sRGB", [0]);
        }
        else
        {
            var gama = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(gama, 100000);
            Chunk(png, "gAMA", gama);
        }
        Chunk(png, "IDAT", raw.ToArray());
        Chunk(png, "IEND", ReadOnlySpan<byte>.Empty);
        return png.ToArray();
    }
}

public sealed partial class TexHelperImpl : TexHelper
{
    private static Exception NS(string what = "") => new NotSupportedException($"DirectXTexNet on Linux (spike): {what} is not implemented");

    // impl: SetOmpMaxThreadCount(Int32)
    public override void SetOmpMaxThreadCount(int maxThreadCount) { }
    // impl: IsValid(DXGI_FORMAT)
    public override bool IsValid(DXGI_FORMAT fmt) => Native.dxt_is_valid((uint)fmt) != 0;
    // impl: IsCompressed(DXGI_FORMAT)
    public override bool IsCompressed(DXGI_FORMAT fmt) => Native.dxt_is_compressed((uint)fmt) != 0;
    // impl: IsPacked(DXGI_FORMAT)
    public override bool IsPacked(DXGI_FORMAT fmt) => Native.dxt_is_packed((uint)fmt) != 0;
    // impl: IsVideo(DXGI_FORMAT)
    public override bool IsVideo(DXGI_FORMAT fmt) => Native.dxt_is_video((uint)fmt) != 0;
    // impl: IsPlanar(DXGI_FORMAT)
    public override bool IsPlanar(DXGI_FORMAT fmt) => Native.dxt_is_planar((uint)fmt) != 0;
    // impl: IsPalettized(DXGI_FORMAT)
    public override bool IsPalettized(DXGI_FORMAT fmt) => Native.dxt_is_palettized((uint)fmt) != 0;
    // impl: IsDepthStencil(DXGI_FORMAT)
    public override bool IsDepthStencil(DXGI_FORMAT fmt) => Native.dxt_is_depth_stencil((uint)fmt) != 0;
    // impl: IsSRGB(DXGI_FORMAT)
    public override bool IsSRGB(DXGI_FORMAT fmt) => Native.dxt_is_srgb((uint)fmt) != 0;
    // impl: IsTypeless(DXGI_FORMAT,Boolean)
    public override bool IsTypeless(DXGI_FORMAT fmt, bool partialTypeless) => Native.dxt_is_typeless((uint)fmt, partialTypeless ? 1 : 0) != 0;
    // impl: HasAlpha(DXGI_FORMAT)
    public override bool HasAlpha(DXGI_FORMAT fmt) => Native.dxt_has_alpha((uint)fmt) != 0;
    // impl: BitsPerPixel(DXGI_FORMAT)
    public override int BitsPerPixel(DXGI_FORMAT fmt) => (int)Native.dxt_bits_per_pixel((uint)fmt);
    // impl: BitsPerColor(DXGI_FORMAT)
    public override int BitsPerColor(DXGI_FORMAT fmt) => (int)Native.dxt_bits_per_color((uint)fmt);
    // impl: ComputePitch(DXGI_FORMAT,Int32,Int32,Int64,Int64,CP_FLAGS)
    public override void ComputePitch(DXGI_FORMAT fmt, int width, int height, out long rowPitch, out long slicePitch, CP_FLAGS flags)
    {
        var hr = Native.dxt_compute_pitch((uint)fmt, width, height, out rowPitch, out slicePitch, (uint)flags);
        if (hr < 0) throw new COMException("ComputePitch failed", hr);
    }
    // impl: MakeSRGB(DXGI_FORMAT)
    public override DXGI_FORMAT MakeSRGB(DXGI_FORMAT fmt) => (DXGI_FORMAT)Native.dxt_make_srgb((uint)fmt);
    // impl: MakeLinear(DXGI_FORMAT)
    public override DXGI_FORMAT MakeLinear(DXGI_FORMAT fmt) => (DXGI_FORMAT)Native.dxt_make_linear((uint)fmt);
    // impl: MakeTypeless(DXGI_FORMAT)
    public override DXGI_FORMAT MakeTypeless(DXGI_FORMAT fmt) => (DXGI_FORMAT)Native.dxt_make_typeless((uint)fmt);
    // impl: Initialize2D(DXGI_FORMAT,Int32,Int32,Int32,Int32,CP_FLAGS)
    public override ScratchImage Initialize2D(DXGI_FORMAT fmt, int width, int height, int arraySize, int mipLevels, CP_FLAGS flags) =>
        new ScratchImageImpl(Native.Check(Native.dxt_init2d((uint)fmt, width, height, arraySize, mipLevels, (uint)flags, out var hr), hr, "Initialize2D"));
    // impl: Initialize3D(DXGI_FORMAT,Int32,Int32,Int32,Int32,CP_FLAGS)
    public override ScratchImage Initialize3D(DXGI_FORMAT fmt, int width, int height, int depth, int mipLevels, CP_FLAGS flags) =>
        new ScratchImageImpl(Native.Check(Native.dxt_init3d((uint)fmt, width, height, depth, mipLevels, (uint)flags, out var hr), hr, "Initialize3D"));
    // impl: LoadFromDDSMemory(IntPtr,Int64,DDS_FLAGS,TexMetadata)
    public override ScratchImage LoadFromDDSMemory(IntPtr pSource, long size, DDS_FLAGS flags, out TexMetadata metadata)
    {
        var s = Native.Check(Native.dxt_load_dds(pSource, size, (uint)flags, out var m, out var hr), hr, "LoadFromDDSMemory");
        metadata = Native.ToMeta(m);
        return new ScratchImageImpl(s);
    }
    // impl: LoadFromDDSFile(String,DDS_FLAGS,TexMetadata)
    public override unsafe ScratchImage LoadFromDDSFile(string szFile, DDS_FLAGS flags, out TexMetadata metadata)
    {
        var bytes = File.ReadAllBytes(szFile);
        fixed (byte* p = bytes) return LoadFromDDSMemory((IntPtr)p, bytes.Length, flags, out metadata);
    }
    // impl: LoadFromTGAMemory(IntPtr,Int64)
    public override ScratchImage LoadFromTGAMemory(IntPtr pSource, long size) =>
        new ScratchImageImpl(Native.Check(Native.dxt_load_tga(pSource, size, out _, out var hr), hr, "LoadFromTGAMemory"));
    // impl: LoadFromTGAFile(String)
    public override unsafe ScratchImage LoadFromTGAFile(string szFile)
    {
        var bytes = File.ReadAllBytes(szFile);
        fixed (byte* p = bytes) return LoadFromTGAMemory((IntPtr)p, bytes.Length);
    }
    // impl: CopyRectangle(Image,Int32,Int32,Int32,Int32,Image,TEX_FILTER_FLAGS,Int32,Int32)
    public override void CopyRectangle(Image srcImage, int srcX, int srcY, int srcWidth, int srcHeight, Image dstImage, TEX_FILTER_FLAGS filter, int xOffset, int yOffset)
    {
        var hr = Native.dxt_copy_rectangle(Native.ToImg(srcImage), srcX, srcY, srcWidth, srcHeight, Native.ToImg(dstImage), (uint)filter, xOffset, yOffset);
        if (hr < 0) throw new COMException("CopyRectangle failed", hr);
    }
    // impl: GetWICCodec(WICCodecs)
    public override Guid GetWICCodec(WICCodecs codec) => codec switch
    {
        WICCodecs.BMP => Png.Bmp,
        WICCodecs.JPEG => Png.Jpeg,
        WICCodecs.PNG => Png.Png_,
        WICCodecs.TIFF => Png.Tiff,
        WICCodecs.GIF => Png.Gif,
        WICCodecs.WMP => Png.Wmp,
        WICCodecs.ICO => Png.Ico,
        WICCodecs.HEIF => Png.Heif,
        _ => Guid.Empty,
    };
}

public sealed partial class ScratchImageImpl : ScratchImage
{
    private IntPtr _s;

    internal ScratchImageImpl(IntPtr s) => _s = s;

    private static Exception NS(string what = "") => new NotSupportedException($"DirectXTexNet on Linux (spike): ScratchImage.{what} is not implemented");

    private IntPtr S => _s != IntPtr.Zero ? _s : throw new ObjectDisposedException(nameof(ScratchImage));

    private ScratchImageImpl Wrap(IntPtr p, int hr, string what) => new(Native.Check(p, hr, what));

    // impl: IsDisposed
    public override bool IsDisposed => _s == IntPtr.Zero;

    public override void Dispose()
    {
        Free();
        GC.SuppressFinalize(this);
    }

    private void Free()
    {
        if (_s != IntPtr.Zero) { Native.dxt_free(_s); _s = IntPtr.Zero; }
    }

    ~ScratchImageImpl() => Free();

    // impl: GetImageCount()
    public override int GetImageCount() => (int)Native.dxt_image_count(S);
    // impl: ComputeImageIndex(Int32,Int32,Int32)
    public override int ComputeImageIndex(int mip, int item, int slice) => (int)Native.dxt_compute_index(S, mip, item, slice);
    // impl: GetImage(Int32)
    public override Image GetImage(int idx)
    {
        if (Native.dxt_image(S, idx, out var i) == 0) throw new IndexOutOfRangeException($"image {idx}");
        return new Image((int)i.Width, (int)i.Height, (DXGI_FORMAT)i.Format, i.RowPitch, i.SlicePitch, i.Pixels, this);
    }
    // impl: GetImage(Int32,Int32,Int32)
    public override Image GetImage(int mip, int item, int slice) => GetImage(ComputeImageIndex(mip, item, slice));
    // impl: GetMetadata()
    public override TexMetadata GetMetadata()
    {
        Native.dxt_meta(S, out var m);
        return Native.ToMeta(m);
    }
    // impl: GetPixels()
    public override IntPtr GetPixels() => Native.dxt_pixels(S);
    // impl: GetPixelsSize()
    public override long GetPixelsSize() => Native.dxt_pixels_size(S);
    // impl: OwnsData()
    public override bool OwnsData() => true;
    // impl: CreateCopyWithEmptyMipMaps(Int32,DXGI_FORMAT,CP_FLAGS,Boolean)
    public override ScratchImage CreateCopyWithEmptyMipMaps(int levels, DXGI_FORMAT fmt, CP_FLAGS flags, bool zeroOutMipMaps) =>
        Wrap(Native.dxt_copy_empty_mips(S, levels, (uint)fmt, (uint)flags, zeroOutMipMaps ? 1 : 0, out var hr), hr, "CreateCopyWithEmptyMipMaps");
    // impl: Decompress(Int32,DXGI_FORMAT)
    public override ScratchImage Decompress(int imageIndex, DXGI_FORMAT format) => Wrap(Native.dxt_decompress(S, imageIndex, (uint)format, out var hr), hr, "Decompress");
    // impl: Decompress(DXGI_FORMAT)
    public override ScratchImage Decompress(DXGI_FORMAT format) => Wrap(Native.dxt_decompress(S, -1, (uint)format, out var hr), hr, "Decompress");
    // impl: Convert(Int32,DXGI_FORMAT,TEX_FILTER_FLAGS,Single)
    public override ScratchImage Convert(int imageIndex, DXGI_FORMAT format, TEX_FILTER_FLAGS filter, float threshold) =>
        ConvertAt(imageIndex, format, filter, threshold);
    // impl: Convert(DXGI_FORMAT,TEX_FILTER_FLAGS,Single)
    public override ScratchImage Convert(DXGI_FORMAT format, TEX_FILTER_FLAGS filter, float threshold) =>
        ConvertAt(-1, format, filter, threshold);

    /// <summary>FORCE_WIC: as WIC on Windows, sRGB is ignored (dxt_convert_wic); otherwise DirectXTex's own conversion.</summary>
    private ScratchImage ConvertAt(int index, DXGI_FORMAT format, TEX_FILTER_FLAGS filter, float threshold)
    {
        int hr;
        var p = (filter & TEX_FILTER_FLAGS.FORCE_WIC) != 0
            ? Native.dxt_convert_wic(S, index, (uint)format, (uint)filter, threshold, out hr)
            : Native.dxt_convert(S, index, (uint)format, (uint)filter, threshold, out hr);
        return Wrap(p, hr, "Convert");
    }
    // impl: OverrideFormat(DXGI_FORMAT)
    public override bool OverrideFormat(DXGI_FORMAT f) => Native.dxt_override_format(S, (uint)f) != 0;
    // impl: FlipRotate(Int32,TEX_FR_FLAGS)
    public override ScratchImage FlipRotate(int imageIndex, TEX_FR_FLAGS flags) => Wrap(Native.dxt_flip(S, imageIndex, (uint)flags, out var hr), hr, "FlipRotate");
    // impl: FlipRotate(TEX_FR_FLAGS)
    public override ScratchImage FlipRotate(TEX_FR_FLAGS flags) => Wrap(Native.dxt_flip(S, -1, (uint)flags, out var hr), hr, "FlipRotate");
    // impl: Compress(DXGI_FORMAT,TEX_COMPRESS_FLAGS,Single)
    public override ScratchImage Compress(DXGI_FORMAT format, TEX_COMPRESS_FLAGS compress, float threshold) =>
        Wrap(Native.dxt_compress(S, -1, (uint)format, (uint)compress, threshold, out var hr), hr, "Compress");
    // impl: GenerateMipMaps(TEX_FILTER_FLAGS,Int32)
    public override ScratchImage GenerateMipMaps(TEX_FILTER_FLAGS filter, int levels) =>
        Wrap(Native.dxt_mipmaps(S, -1, (uint)(filter & ~TEX_FILTER_FLAGS.FORCE_WIC), levels, out var hr), hr, "GenerateMipMaps");
    // impl: PremultiplyAlpha(Int32,TEX_PMALPHA_FLAGS)
    public override ScratchImage PremultiplyAlpha(int imageIndex, TEX_PMALPHA_FLAGS flags) =>
        Wrap(Native.dxt_premultiply(S, imageIndex, (uint)flags, out var hr), hr, "PremultiplyAlpha");
    // impl: PremultiplyAlpha(TEX_PMALPHA_FLAGS)
    public override ScratchImage PremultiplyAlpha(TEX_PMALPHA_FLAGS flags) =>
        Wrap(Native.dxt_premultiply(S, -1, (uint)flags, out var hr), hr, "PremultiplyAlpha");
    // impl: GenerateMipMaps3D(TEX_FILTER_FLAGS,Int32)
    public override ScratchImage GenerateMipMaps3D(TEX_FILTER_FLAGS filter, int levels) =>
        Wrap(Native.dxt_mipmaps3d(S, (uint)(filter & ~TEX_FILTER_FLAGS.FORCE_WIC), levels, out var hr), hr, "GenerateMipMaps3D");
    // impl: SaveToDDSMemory(DDS_FLAGS)
    public override UnmanagedMemoryStream SaveToDDSMemory(DDS_FLAGS flags) =>
        Native.dxt_save_dds(S, -1, (uint)flags, out var d, out var n, out var hr) != 0 ? Native.Stream(d, n) : throw new COMException("SaveToDDSMemory failed", hr);
    // impl: SaveToDDSMemory(Int32,DDS_FLAGS)
    public override UnmanagedMemoryStream SaveToDDSMemory(int imageIndex, DDS_FLAGS flags) =>
        Native.dxt_save_dds(S, imageIndex, (uint)flags, out var d, out var n, out var hr) != 0 ? Native.Stream(d, n) : throw new COMException("SaveToDDSMemory failed", hr);
    // impl: SaveToDDSFile(DDS_FLAGS,String)
    public override void SaveToDDSFile(DDS_FLAGS flags, string szFile)
    {
        using var s = SaveToDDSMemory(flags);
        using var f = File.Create(szFile);
        s.CopyTo(f);
    }
    // impl: SaveToTGAMemory(Int32)
    public override UnmanagedMemoryStream SaveToTGAMemory(int imageIndex) =>
        Native.dxt_save_tga(S, imageIndex, out var d, out var n, out var hr) != 0 ? Native.Stream(d, n) : throw new COMException("SaveToTGAMemory failed", hr);
    // impl: SaveToTGAFile(Int32,String)
    public override void SaveToTGAFile(int imageIndex, string szFile)
    {
        using var s = SaveToTGAMemory(imageIndex);
        using var f = File.Create(szFile);
        s.CopyTo(f);
    }
}
