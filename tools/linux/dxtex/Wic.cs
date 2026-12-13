// What WIC does for DirectXTex on Windows: reading and writing PNG, JPEG and BMP (StbImageSharp and
// StbImageWriteSharp, Unlicense or MIT), with DirectXTex's colour-space rules (DirectXTexWIC.cpp).
// TIFF, GIF, WMP, ICO and HEIF refuse. 16-bit PNGs come in as 8 bits (Windows keeps 16).
using System.Runtime.InteropServices;
using StbImageSharp;
using StbImageWriteSharp;

namespace DirectXTexNet;

internal static class Wic
{
    /// <summary>A decoded image as DirectXTex's WIC loader would give it: R8_UNORM for grey, R8G8B8A8 otherwise.</summary>
    public static ScratchImage Load(byte[] bytes, WIC_FLAGS flags, out TexMetadata metadata)
    {
        var info = ImageInfo.FromStream(new MemoryStream(bytes)) ?? throw new COMException("Not an image WIC can read on Linux (PNG, JPEG, BMP)", unchecked((int)0x88982F50));
        var grey = info.ColorComponents == StbImageSharp.ColorComponents.Grey && (flags & WIC_FLAGS.FORCE_RGB) == 0;
        var img = ImageResult.FromMemory(bytes, grey ? StbImageSharp.ColorComponents.Grey : StbImageSharp.ColorComponents.RedGreenBlueAlpha);
        var format = grey ? DXGI_FORMAT.R8_UNORM : DXGI_FORMAT.R8G8B8A8_UNORM;
        if (IsSrgb(bytes, flags))
        {
            format = grey ? DXGI_FORMAT.R8_UNORM : DXGI_FORMAT.R8G8B8A8_UNORM_SRGB; // DXGI has no sRGB R8
        }
        var s = TexHelper.Instance.Initialize2D(format, img.Width, img.Height, 1, 1, CP_FLAGS.NONE);
        var dst = s.GetImage(0);
        var row = img.Width * (grey ? 1 : 4);
        for (var y = 0; y < img.Height; y++)
        {
            Marshal.Copy(img.Data, y * row, dst.Pixels + (nint)(y * dst.RowPitch), row);
        }
        metadata = s.GetMetadata();
        return s;
    }

    public static TexMetadata Metadata(byte[] bytes, WIC_FLAGS flags)
    {
        var info = ImageInfo.FromStream(new MemoryStream(bytes)) ?? throw new COMException("Not an image WIC can read on Linux (PNG, JPEG, BMP)", unchecked((int)0x88982F50));
        var grey = info.ColorComponents == StbImageSharp.ColorComponents.Grey && (flags & WIC_FLAGS.FORCE_RGB) == 0;
        var format = grey ? DXGI_FORMAT.R8_UNORM : IsSrgb(bytes, flags) ? DXGI_FORMAT.R8G8B8A8_UNORM_SRGB : DXGI_FORMAT.R8G8B8A8_UNORM;
        return new TexMetadata(info.Width, info.Height, 1, 1, 1, 0, 0, format, TEX_DIMENSION.TEXTURE2D);
    }

    /// <summary>
    /// DirectXTex's rule: for a PNG, an sRGB chunk, or gAMA of 45455 (1/2.2), means sRGB, else
    /// DEFAULT_SRGB decides. Other formats: DEFAULT_SRGB (Windows also reads a JPEG's EXIF colour
    /// space; not done here).
    /// </summary>
    private static bool IsSrgb(byte[] bytes, WIC_FLAGS flags)
    {
        if ((flags & WIC_FLAGS.FORCE_LINEAR) != 0) return false;
        if ((flags & WIC_FLAGS.FORCE_SRGB) != 0) return true;
        if ((flags & WIC_FLAGS.IGNORE_SRGB) != 0) return false;
        var fallback = (flags & WIC_FLAGS.DEFAULT_SRGB) != 0;
        if (bytes.Length < 8 || bytes[0] != 0x89 || bytes[1] != (byte)'P') return fallback;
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

    /// <summary>One image as 8-bit RGBA bytes, converted when needed.</summary>
    private static (byte[] Data, int Width, int Height, bool Srgb) Rgba(ScratchImage s, int index)
    {
        var img = s.GetImage(index);
        var srgb = TexHelper.Instance.IsSRGB(img.Format);
        ScratchImage conv = null;
        if (img.Format is not (DXGI_FORMAT.R8G8B8A8_UNORM or DXGI_FORMAT.R8G8B8A8_UNORM_SRGB))
        {
            if (TexHelper.Instance.IsCompressed(img.Format))
            {
                conv = s.Decompress(index, srgb ? DXGI_FORMAT.R8G8B8A8_UNORM_SRGB : DXGI_FORMAT.R8G8B8A8_UNORM);
            }
            else
            {
                conv = s.Convert(index, srgb ? DXGI_FORMAT.R8G8B8A8_UNORM_SRGB : DXGI_FORMAT.R8G8B8A8_UNORM, TEX_FILTER_FLAGS.DEFAULT, 0.5f);
            }
            img = conv.GetImage(0);
        }
        var data = new byte[img.Width * img.Height * 4];
        for (var y = 0; y < img.Height; y++)
        {
            Marshal.Copy(img.Pixels + (nint)(y * img.RowPitch), data, y * img.Width * 4, img.Width * 4);
        }
        conv?.Dispose();
        return (data, img.Width, img.Height, srgb);
    }

    public static byte[] Save(ScratchImage s, int index, WIC_FLAGS flags, Guid codec)
    {
        var (data, w, h, srgb) = Rgba(s, index);
        if ((flags & WIC_FLAGS.FORCE_LINEAR) != 0) srgb = false;
        else if ((flags & WIC_FLAGS.FORCE_SRGB) != 0) srgb = true;
        if (codec == Png.Png_) return Png.Encode(data, w, h, srgb);
        using var ms = new MemoryStream();
        var writer = new ImageWriter();
        if (codec == Png.Jpeg) writer.WriteJpg(data, w, h, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, ms, 90);
        else if (codec == Png.Bmp) writer.WriteBmp(data, w, h, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, ms);
        else throw new NotSupportedException($"DirectXTexNet on Linux: saving as WIC container {codec} (PNG, JPEG and BMP only)");
        return ms.ToArray();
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
