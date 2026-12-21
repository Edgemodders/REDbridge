using WolvenKit.Common.DDS;
using WolvenKit.RED4.CR2W;
using static WolvenKit.RED4.Types.Enums;

namespace REDbridge;

/// <summary>
/// An .mlmask keeps its layers at two sizes only: the largest layer's (high) and the smallest's
/// (low). WolvenKit's importer writes a layer at any third size wrong, with only a log line
/// (issue #29). Before WolvenKit sees a .masklist with three or more sizes, REDbridge scales every
/// layer that is neither the largest nor the smallest size up to the largest, and says so.
/// </summary>
public sealed partial class BridgeApi
{
    /// <summary>What a .masklist import did with its layers' sizes. Layer is the index in the .mlmask, counting the white layer 0 WolvenKit adds when the first file's name does not end in _0.</summary>
    public sealed record MaskImport(IReadOnlyList<string> Sizes, IReadOnlyList<MaskScaled> Scaled);

    /// <summary>One layer REDbridge scaled up before the import: its file as the .masklist lists it, its .mlmask layer, and its size before and after (WxH).</summary>
    public sealed record MaskScaled(string File, int Layer, string From, string To);

    private sealed record MaskPrepared(DirectoryInfo Raw, MaskImport Mask, string? TempDir);

    /// <summary>
    /// Reads a .masklist the way WolvenKit does (one layer file a line, relative to the list, blank
    /// lines and # comments skipped). With at most two sizes nothing changes. With more, the
    /// in-between layers are scaled up (bilinear) into a temporary folder, beside a copy of the list
    /// at the same relative path, and the import runs from there, so the .mlmask lands where it would
    /// have and the project's own files are untouched.
    /// </summary>
    private static MaskPrepared PrepareMasklist(FileInfo source, DirectoryInfo raw, string relative)
    {
        var baseDir = source.Directory!.FullName;
        var listed = File.ReadAllLines(source.FullName)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .ToList();
        if (listed.Count == 0)
        {
            return new MaskPrepared(raw, new MaskImport([], []), null);
        }

        var layers = new List<(string Listed, string Path, uint W, uint H, byte[] Pixels)>();
        foreach (var entry in listed)
        {
            var path = Path.Combine(baseDir, entry);
            if (!File.Exists(path))
            {
                // WolvenKit's importer reports a missing file itself.
                return new MaskPrepared(raw, new MaskImport([], []), null);
            }
            var (w, h, pixels) = ReadMaskLayer(path);
            layers.Add((entry, path, w, h, pixels));
        }

        static string Size(uint w, uint h) => $"{w}x{h}";
        var highW = layers.Max(l => l.W);
        var highH = layers.Max(l => l.H);
        var lowW = layers.Min(l => l.W);
        var lowH = layers.Min(l => l.H);
        var sizes = layers.Select(l => Size(l.W, l.H)).Distinct().ToList();
        if (sizes.Count <= 2)
        {
            return new MaskPrepared(raw, new MaskImport(sizes, []), null);
        }

        // WolvenKit adds a white layer 0 unless the first file is named <...>_0 or 0.
        var first = Path.GetFileNameWithoutExtension(layers[0].Path);
        var offset = first.EndsWith("_0") || first.Equals("0") ? 0 : 1;

        var temp = Path.Combine(Path.GetTempPath(), "REDbridge-masklist-" + Guid.NewGuid().ToString("N"));
        var tempRaw = new DirectoryInfo(temp);
        var tempList = Path.Combine(temp, relative);
        var layerDir = Path.Combine(temp, "layers");
        Directory.CreateDirectory(Path.GetDirectoryName(tempList)!);
        Directory.CreateDirectory(layerDir);

        var lines = new List<string>();
        var scaled = new List<MaskScaled>();
        for (var i = 0; i < layers.Count; i++)
        {
            var l = layers[i];
            var keep = (l.W == highW && l.H == highH) || (l.W == lowW && l.H == lowH);
            if (keep)
            {
                lines.Add(l.Path);
                continue;
            }
            // Same file name, so WolvenKit's layer 0 rule reads the first file as before; a folder per
            // layer keeps two layers with one name apart.
            var dir = Path.Combine(layerDir, i.ToString());
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, Path.GetFileNameWithoutExtension(l.Path) + ".dds");
            WriteMaskLayer(file, highW, highH, ScaleBilinear(l.Pixels, l.W, l.H, highW, highH));
            lines.Add(file);
            scaled.Add(new MaskScaled(l.Listed, i + offset, Size(l.W, l.H), Size(highW, highH)));
        }
        File.WriteAllLines(tempList, lines);
        return new MaskPrepared(tempRaw, new MaskImport(sizes, scaled), temp);
    }

    /// <summary>A layer as WolvenKit's importer reads it: any image RedImage loads, made one 8-bit channel.</summary>
    private static (uint W, uint H, byte[] Pixels) ReadMaskLayer(string path)
    {
        using var image = RedImage.LoadFromFile(LongPathForm(path)) ?? throw new InvalidDataException($"WolvenKit cannot read {Path.GetFileName(path)} as an image");
        if (image.Metadata.Format != WolvenKit.Common.DDS.DXGI_FORMAT.DXGI_FORMAT_R8_UNORM)
        {
            image.Convert(WolvenKit.Common.DDS.DXGI_FORMAT.DXGI_FORMAT_R8_UNORM);
        }
        var w = (uint)image.Metadata.Width;
        var h = (uint)image.Metadata.Height;
        var dds = image.SaveToDDSMemory();
        // A DDS with the DX10 header: 4 + 124 + 20 bytes before the pixels, as WolvenKit reads it.
        var pixels = new byte[w * h];
        Array.Copy(dds, 148, pixels, 0, pixels.Length);
        return (w, h, pixels);
    }

    private static void WriteMaskLayer(string path, uint w, uint h, byte[] pixels)
    {
        using var fs = File.Create(path);
        DDSUtils.GenerateAndWriteHeader(fs, new DDSUtils.DDSInfo
        {
            Compression = ETextureCompression.TCM_None,
            RawFormat = ETextureRawFormat.TRF_Grayscale,
            IsGamma = false,
            Width = w,
            Height = h,
            Depth = 1,
            MipCount = 1,
            SliceCount = 1,
            TextureType = GpuWrapApieTextureType.TEXTYPE_2D,
        });
        fs.Write(pixels);
    }

    /// <summary>Bilinear scaling of one 8-bit channel, sampling at pixel centres, edges clamped.</summary>
    internal static byte[] ScaleBilinear(byte[] src, uint sw, uint sh, uint dw, uint dh)
    {
        var dst = new byte[dw * dh];
        for (uint y = 0; y < dh; y++)
        {
            var fy = Math.Clamp((y + 0.5) * sh / dh - 0.5, 0, sh - 1);
            var y0 = (uint)fy;
            var y1 = Math.Min(y0 + 1, sh - 1);
            var ty = fy - y0;
            for (uint x = 0; x < dw; x++)
            {
                var fx = Math.Clamp((x + 0.5) * sw / dw - 0.5, 0, sw - 1);
                var x0 = (uint)fx;
                var x1 = Math.Min(x0 + 1, sw - 1);
                var tx = fx - x0;
                var top = src[y0 * sw + x0] * (1 - tx) + src[y0 * sw + x1] * tx;
                var bottom = src[y1 * sw + x0] * (1 - tx) + src[y1 * sw + x1] * tx;
                dst[y * dw + x] = (byte)Math.Clamp(Math.Round(top * (1 - ty) + bottom * ty), 0, 255);
            }
        }
        return dst;
    }
}
