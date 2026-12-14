// What WIC does for DirectXTex on Windows: reading PNG (8 and 16 bits), JPEG, BMP and TIFF, and writing
// PNG, JPEG, BMP and TIFF, with DirectXTex's colour-space rules (DirectXTexWIC.cpp). StbImageSharp and
// StbImageWriteSharp (Unlicense or MIT) for 8-bit PNG, JPEG and BMP; Codecs.cs for 16-bit PNG, TIFF and
// the EXIF colour space. GIF, WMP, ICO and HEIF refuse.
using System.Runtime.InteropServices;
using StbImageSharp;
using StbImageWriteSharp;

namespace DirectXTexNet;

internal static class Wic
{
    private static COMException NotAnImage() => new("Not an image WIC can read on Linux (PNG, JPEG, BMP, TIFF)", unchecked((int)0x88982F50));

    /// <summary>
    /// The image as DirectXTex's WIC loader gives it: 8-bit as R8_UNORM (grey) or R8G8B8A8, 16-bit
    /// as R16_UNORM or R16G16B16A16_UNORM; the sRGB variant for 8-bit colour when the file or the flags say so.
    /// </summary>
    private static Pixels Decode(byte[] bytes, WIC_FLAGS flags)
    {
        Pixels px;
        if (Codecs.IsTiff(bytes)) px = Codecs.DecodeTiff(bytes);
        else if (Codecs.PngDepth(bytes) == 16) px = Codecs.DecodePng16(bytes);
        else
        {
            var info = ImageInfo.FromStream(new MemoryStream(bytes)) ?? throw NotAnImage();
            var grey = info.ColorComponents == StbImageSharp.ColorComponents.Grey;
            var img = ImageResult.FromMemory(bytes, grey ? StbImageSharp.ColorComponents.Grey : StbImageSharp.ColorComponents.RedGreenBlueAlpha);
            px = new Pixels(img.Width, img.Height, grey ? DXGI_FORMAT.R8_UNORM : DXGI_FORMAT.R8G8B8A8_UNORM, img.Data);
        }
        return (flags & WIC_FLAGS.FORCE_RGB) != 0 ? px.ToRgba() : px;
    }

    private static DXGI_FORMAT FormatOf(Pixels px, byte[] bytes, WIC_FLAGS flags) =>
        // DXGI has sRGB only for the 8-bit colour format.
        px.Format == DXGI_FORMAT.R8G8B8A8_UNORM && IsSrgb(bytes, flags) ? DXGI_FORMAT.R8G8B8A8_UNORM_SRGB : px.Format;

    public static ScratchImage Load(byte[] bytes, WIC_FLAGS flags, out TexMetadata metadata)
    {
        var px = Decode(bytes, flags);
        var s = TexHelper.Instance.Initialize2D(FormatOf(px, bytes, flags), px.Width, px.Height, 1, 1, CP_FLAGS.NONE);
        var dst = s.GetImage(0);
        var row = px.Width * px.BytesPerPixel;
        for (var y = 0; y < px.Height; y++)
        {
            Marshal.Copy(px.Data, y * row, dst.Pixels + (nint)(y * dst.RowPitch), row);
        }
        metadata = s.GetMetadata();
        return s;
    }

    public static TexMetadata Metadata(byte[] bytes, WIC_FLAGS flags)
    {
        if (Codecs.IsTiff(bytes) || Codecs.PngDepth(bytes) == 16)
        {
            var px = Decode(bytes, flags);
            return new TexMetadata(px.Width, px.Height, 1, 1, 1, 0, 0, FormatOf(px, bytes, flags), TEX_DIMENSION.TEXTURE2D);
        }
        var info = ImageInfo.FromStream(new MemoryStream(bytes)) ?? throw NotAnImage();
        var grey = info.ColorComponents == StbImageSharp.ColorComponents.Grey && (flags & WIC_FLAGS.FORCE_RGB) == 0;
        var format = grey ? DXGI_FORMAT.R8_UNORM : IsSrgb(bytes, flags) ? DXGI_FORMAT.R8G8B8A8_UNORM_SRGB : DXGI_FORMAT.R8G8B8A8_UNORM;
        return new TexMetadata(info.Width, info.Height, 1, 1, 1, 0, 0, format, TEX_DIMENSION.TEXTURE2D);
    }

    /// <summary>
    /// DirectXTex's rule: a PNG's sRGB chunk, or gAMA of 45455 (1/2.2), means sRGB; a JPEG's or a
    /// TIFF's EXIF ColorSpace (tag 40961) of 1 means sRGB and any other value not; without the
    /// chunk or tag, DEFAULT_SRGB decides. The FORCE and IGNORE flags win.
    /// </summary>
    private static bool IsSrgb(byte[] bytes, WIC_FLAGS flags)
    {
        if ((flags & WIC_FLAGS.FORCE_LINEAR) != 0) return false;
        if ((flags & WIC_FLAGS.FORCE_SRGB) != 0) return true;
        if ((flags & WIC_FLAGS.IGNORE_SRGB) != 0) return false;
        var fallback = (flags & WIC_FLAGS.DEFAULT_SRGB) != 0;
        if (Codecs.IsJpeg(bytes)) return Codecs.JpegColorSpace(bytes) is { } cs ? cs == 1 : fallback;
        if (Codecs.IsTiff(bytes)) return Codecs.TiffColorSpace(bytes) is { } ts ? ts == 1 : fallback;
        if (!Codecs.IsPng(bytes)) return fallback;
        var p = 8;
        while (p + 8 <= bytes.Length)
        {
            var n = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(p));
            var type = System.Text.Encoding.ASCII.GetString(bytes, p + 4, 4);
            if (type == "sRGB") return true;
            if (type == "gAMA" && n == 4) return System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(p + 8)) == 45455;
            if (type is "IDAT" or "IEND") break;
            p += 12 + n;
        }
        return fallback;
    }

    /// <summary>
    /// One image's pixels for an encoder. PNG and TIFF keep grey and 16 bits, as WIC's encoders take
    /// R8, R16 and R16G16B16A16 as they are; everything else, and JPEG and BMP always, as 8-bit RGBA.
    /// </summary>
    private static (Pixels Px, bool Srgb) PixelsOf(ScratchImage s, int index, bool keepDepth)
    {
        var img = s.GetImage(index);
        var srgb = TexHelper.Instance.IsSRGB(img.Format);
        var keep = keepDepth && img.Format is DXGI_FORMAT.R8_UNORM or DXGI_FORMAT.R16_UNORM or DXGI_FORMAT.R16G16B16A16_UNORM;
        ScratchImage conv = null;
        if (!keep && img.Format is not (DXGI_FORMAT.R8G8B8A8_UNORM or DXGI_FORMAT.R8G8B8A8_UNORM_SRGB))
        {
            var target = srgb ? DXGI_FORMAT.R8G8B8A8_UNORM_SRGB : DXGI_FORMAT.R8G8B8A8_UNORM;
            conv = TexHelper.Instance.IsCompressed(img.Format) ? s.Decompress(index, target) : s.Convert(index, target, TEX_FILTER_FLAGS.DEFAULT, 0.5f);
            img = conv.GetImage(0);
        }
        var format = img.Format == DXGI_FORMAT.R8G8B8A8_UNORM_SRGB ? DXGI_FORMAT.R8G8B8A8_UNORM : img.Format;
        var px = new Pixels(img.Width, img.Height, format, []);
        var row = img.Width * px.BytesPerPixel;
        var data = new byte[row * img.Height];
        for (var y = 0; y < img.Height; y++)
        {
            Marshal.Copy(img.Pixels + (nint)(y * img.RowPitch), data, y * row, row);
        }
        conv?.Dispose();
        return (px with { Data = data }, srgb);
    }

    public static byte[] Save(ScratchImage s, int index, WIC_FLAGS flags, Guid codec)
    {
        var keepDepth = codec == Png.Png_ || codec == Png.Tiff;
        if (!keepDepth && codec != Png.Jpeg && codec != Png.Bmp)
        {
            throw new NotSupportedException($"DirectXTexNet on Linux: saving as WIC container {codec} (PNG, JPEG, BMP and TIFF only)");
        }
        var (px, srgb) = PixelsOf(s, index, keepDepth);
        if ((flags & WIC_FLAGS.FORCE_LINEAR) != 0) srgb = false;
        else if ((flags & WIC_FLAGS.FORCE_SRGB) != 0) srgb = true;
        if (codec == Png.Png_) return Codecs.EncodePng(px, srgb);
        if (codec == Png.Tiff) return Codecs.EncodeTiff(px, srgb);
        using var ms = new MemoryStream();
        var writer = new ImageWriter();
        if (codec == Png.Bmp)
        {
            writer.WriteBmp(px.Data, px.Width, px.Height, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, ms);
            return ms.ToArray();
        }
        writer.WriteJpg(px.Data, px.Width, px.Height, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, ms, 90);
        // WIC's encoder writes EXIF ColorSpace = 1 for an sRGB image (DirectXTex's EncodeImage).
        return srgb ? Codecs.JpegWithSrgb(ms.ToArray()) : ms.ToArray();
    }
}

public sealed partial class TexHelperImpl
{
    private static byte[] Bytes(IntPtr p, long size)
    {
        var b = new byte[size];
        Marshal.Copy(p, b, 0, (int)size);
        return b;
    }

    // impl: LoadFromWICMemory(IntPtr,Int64,WIC_FLAGS)
    public override ScratchImage LoadFromWICMemory(IntPtr pSource, long size, WIC_FLAGS flags) => Wic.Load(Bytes(pSource, size), flags, out _);
    // impl: LoadFromWICFile(String,WIC_FLAGS)
    public override ScratchImage LoadFromWICFile(string szFile, WIC_FLAGS flags) => Wic.Load(File.ReadAllBytes(szFile), flags, out _);
    // impl: GetMetadataFromWICMemory(IntPtr,Int64,WIC_FLAGS)
    public override TexMetadata GetMetadataFromWICMemory(IntPtr pSource, long size, WIC_FLAGS flags) => Wic.Metadata(Bytes(pSource, size), flags);
    // impl: GetMetadataFromWICFile(String,WIC_FLAGS)
    public override TexMetadata GetMetadataFromWICFile(string szFile, WIC_FLAGS flags) => Wic.Metadata(File.ReadAllBytes(szFile), flags);
}

public sealed partial class ScratchImageImpl
{
    // impl: SaveToWICMemory(Int32,WIC_FLAGS,Guid)
    public override UnmanagedMemoryStream SaveToWICMemory(int imageIndex, WIC_FLAGS flags, Guid guidContainerFormat) => Native.FromBytes(Wic.Save(this, imageIndex, flags, guidContainerFormat));
    // impl: SaveToWICFile(Int32,WIC_FLAGS,Guid,String)
    public override void SaveToWICFile(int imageIndex, WIC_FLAGS flags, Guid guidContainerFormat, string szFile) => File.WriteAllBytes(szFile, Wic.Save(this, imageIndex, flags, guidContainerFormat));
    // impl: SaveToJPGMemory(Int32,Single)
    public override UnmanagedMemoryStream SaveToJPGMemory(int imageIndex, float quality) => Native.FromBytes(Wic.Save(this, imageIndex, WIC_FLAGS.NONE, Png.Jpeg));
    // impl: SaveToJPGFile(Int32,Single,String)
    public override void SaveToJPGFile(int imageIndex, float quality, string szFile) => File.WriteAllBytes(szFile, Wic.Save(this, imageIndex, WIC_FLAGS.NONE, Png.Jpeg));
}
