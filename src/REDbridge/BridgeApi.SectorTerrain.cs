// SPDX-License-Identifier: GPL-3.0-only
//
// The layout of a cooked PhysX height field below follows what NCWE-CE (Night City World Editor, by the Open//77
// team, https://github.com/Open2077/NCWE-CE at commit fc1c9a5f4f0d28c6af12d5a29169087966b39efb,
// src/NCWE.Core/Terrain/PhysxHeightField.cs, GPL-3.0-only) documents, checked against game 2.51's own terrain
// cells. The cell grid, the sample values, the material table and the node's values are read from 2.51's own
// terrain collision nodes (REDbridge #34).
//
// REDbridge is free software: you can redistribute it and/or modify it under the terms of the GNU
// General Public License, version 3 only, as published by the Free Software Foundation. It is
// distributed WITHOUT ANY WARRANTY; see the LICENSE file.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using WolvenKit.RED4.Types;

namespace REDbridge;

/// <summary>
/// The <c>terrain</c> kind of sector.build (REDbridge #34, for EDGEmap's T3 and EDGEworld's W4): a ground shaped
/// outside the game, given as a height grid, baked as the game keeps its own ground's collision on 2.51. This first
/// step makes the collision that V stands and walks on and cars drive on; the surface meshes and the far stand-in
/// come next.
///
/// What game 2.51 keeps (read on 2026-12-26 from its terrain collision nodes, in level 2 exterior sectors): one
/// <c>worldTerrainCollisionNode</c> per 128 m cell of the world's 128 m grid, its node at the cell's middle; a PhysX
/// height field of 264 x 264 samples 0.5 m apart, starting 66 m south and west of the middle (so neighbours overlap
/// by a few metres), rows along the world's y and columns along its x; samples 0 to 32767, the actor at the cell's
/// lowest point and the height scale its range over 32767; each sample's first byte a tessellation bit and a
/// material id (127, a hole), its second the other triangle's id; a table of 16 ids to the node's physics materials.
/// </summary>
public sealed partial class BridgeApi
{
    private const float TerrainCell = 128f;
    private const int TerrainSamples = 264;
    private const float TerrainSpacing = 0.5f;
    private const float TerrainMargin = 66f;
    private const float TerrainStreaming = 443.4f;
    private const byte HoleId = 127;

    /// <summary>A height grid read from a PNG: heights in metres, row 0 at the north edge.</summary>
    private sealed record HeightGrid(int Width, int Height, float[] Metres, float OriginX, float OriginY, float Spacing)
    {
        /// <summary>The height at a world place, bilinear between samples; null outside the grid.</summary>
        public float? At(float x, float y)
        {
            var gx = (x - OriginX) / Spacing;
            var gy = (y - OriginY) / Spacing; // from the south edge
            if (gx < 0 || gy < 0 || gx > Width - 1 || gy > Height - 1)
            {
                return null;
            }
            var c0 = Math.Min((int)gx, Width - 2);
            var s0 = Math.Min((int)gy, Height - 2);
            float fc = gx - c0, fs = gy - s0;
            float H(int c, int s) => Metres[(Height - 1 - s) * Width + c];
            return (H(c0, s0) * (1 - fc) + H(c0 + 1, s0) * fc) * (1 - fs) + (H(c0, s0 + 1) * (1 - fc) + H(c0 + 1, s0 + 1) * fc) * fs;
        }
    }

    /// <summary>One 128 m cell's collision: the node, its middle and its box (world).</summary>
    private sealed record TerrainCellNode(worldTerrainCollisionNode Node, float[] Middle, Bounds Box);

    /// <summary>Reads a terrain object's grid and makes its cells; null with errors when it cannot.</summary>
    private List<TerrainCellNode>? PlanTerrain(SceneObject o, string projectDir, List<string> errors, List<string> warnings, string label, out TerrainSurfacePlan? surface)
    {
        surface = null;
        var p = o.Props ?? [];
        var file = Prop(p, "heights", "");
        if (file.Length == 0)
        {
            errors.Add($"{label}: a terrain needs props.heights, a 16-bit greyscale PNG");
            return null;
        }
        var path = Path.IsPathRooted(file) ? file : Path.Combine(projectDir, file);
        if (!File.Exists(path))
        {
            errors.Add($"{label}: '{path}' is not there");
            return null;
        }
        float[]? origin = p.TryGetValue("origin", out var oe) && oe.ValueKind == JsonValueKind.Array ? oe.EnumerateArray().Select(v => v.GetSingle()).ToArray() : null;
        float[]? range = p.TryGetValue("range", out var re) && re.ValueKind == JsonValueKind.Array ? re.EnumerateArray().Select(v => v.GetSingle()).ToArray() : null;
        var spacing = Prop(p, "spacing", 0f);
        if (origin is not { Length: 2 } || range is not { Length: 2 } || !(spacing > 0) || !(range[1] > range[0]))
        {
            errors.Add($"{label}: a terrain needs origin [x, y] (its south-west corner), spacing (metres between samples) and range [low, high] (the heights that 0 and the PNG's top stand for)");
            return null;
        }
        if (p.ContainsKey("farStandIn"))
        {
            warnings.Add($"{label}: the far stand-in is not made yet");
        }
        HeightGrid grid;
        try
        {
            var (w, h, values, max) = ReadGreyPng(path);
            grid = new HeightGrid(w, h, values.Select(v => range[0] + (range[1] - range[0]) * v / max).ToArray(), origin[0], origin[1], spacing);
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            errors.Add($"{label}: {e.Message}");
            return null;
        }
        var material = Prop(p, "material", "dirt.physmat");
        CheckPhysicsNames(label, DefaultCollisionPreset, [new("box", [1, 1, 1], [0, 0, 0], [0, 0, 0, 1], material)], warnings);

        float maxX = grid.OriginX + (grid.Width - 1) * spacing, maxY = grid.OriginY + (grid.Height - 1) * spacing;
        int cx0 = (int)MathF.Floor(grid.OriginX / TerrainCell), cx1 = (int)MathF.Floor(maxX / TerrainCell);
        int cy0 = (int)MathF.Floor(grid.OriginY / TerrainCell), cy1 = (int)MathF.Floor(maxY / TerrainCell);
        var cellCount = (long)(cx1 - cx0 + 1) * (cy1 - cy0 + 1);
        if (cellCount > 400)
        {
            errors.Add($"{label}: the ground covers {cellCount:N0} cells of 128 m; at most 400 (about 2.5 km square) go into one scene");
            return null;
        }
        var withCollision = Prop(p, "collision", true);
        var cellCoords = new List<(int, int)>();
        for (var cy = cy0; cy <= cy1; cy++)
        {
            for (var cx = cx0; cx <= cx1; cx++)
            {
                cellCoords.Add((cx, cy));
            }
        }
        surface = PlanTerrainSurface(o, grid, cellCoords, projectDir, errors, label);
        if (!withCollision)
        {
            if (surface is null)
            {
                warnings.Add($"{label}: collision is false and there is no surface, so nothing is baked for it");
            }
            return [];
        }
        if (cellCount > 64)
        {
            warnings.Add($"{label}: {cellCount:N0} collision cells of about 280 KB each go into one sector");
        }
        var cells = new List<TerrainCellNode>();
        for (var cy = cy0; cy <= cy1; cy++)
        {
            for (var cx = cx0; cx <= cx1; cx++)
            {
                if (TerrainCellOf(grid, cx, cy, material, o.Id) is { } cell)
                {
                    cells.Add(cell);
                }
            }
        }
        if (cells.Count == 0)
        {
            errors.Add($"{label}: the grid covers no ground");
        }
        return cells;
    }

    /// <summary>One cell's height field from the grid; null when the grid misses it.</summary>
    private static TerrainCellNode? TerrainCellOf(HeightGrid grid, int cx, int cy, string material, string id)
    {
        float midX = cx * TerrainCell + TerrainCell / 2, midY = cy * TerrainCell + TerrainCell / 2;
        float x0 = midX - TerrainMargin, y0 = midY - TerrainMargin;
        var heights = new float?[TerrainSamples * TerrainSamples];
        float low = float.MaxValue, high = float.MinValue;
        for (var row = 0; row < TerrainSamples; row++)
        {
            for (var col = 0; col < TerrainSamples; col++)
            {
                var h = grid.At(x0 + col * TerrainSpacing, y0 + row * TerrainSpacing);
                heights[row * TerrainSamples + col] = h;
                if (h is { } v)
                {
                    low = Math.Min(low, v);
                    high = Math.Max(high, v);
                }
            }
        }
        if (low > high)
        {
            return null;
        }
        var span = Math.Max(high - low, 0.01f);
        var scale = span / 32767f;
        var bytes = HeightFieldBytes(heights, low, scale);

        var node = new worldTerrainCollisionNode
        {
            DebugName = $"REDbridge_terrain_{id}_{cx}_{cy}",
            ActorTransform = new WorldTransform
            {
                Position = new WorldPosition(),
                Orientation = new Quaternion { I = 0.5f, J = 0.5f, K = 0.5f, R = 0.5f },
            },
            RowScale = TerrainSpacing,
            ColumnScale = TerrainSpacing,
            HeightScale = scale,
            Extents = new Vector4 { X = 64, Y = 64, Z = Math.Max(64, span / 2 + 1), W = 0 },
            HeightfieldGeometry = new SerializationDeferredDataBuffer(bytes),
            Materials = [material],
            MaterialIndices = new CArray<CUInt8>(Enumerable.Repeat((CUInt8)0, 16).ToList()),
            StreamingDistance = 0,
            IncreaseStreamingDistance = false,
            IsVisibleInGame = true,
        };
        node.ActorTransform.Position.X = x0;
        node.ActorTransform.Position.Y = y0;
        node.ActorTransform.Position.Z = low;
        float x1 = x0 + (TerrainSamples - 1) * TerrainSpacing, y1 = y0 + (TerrainSamples - 1) * TerrainSpacing;
        return new TerrainCellNode(node, [midX, midY, low + span / 2], new Bounds([x0, y0, low], [x1, y1, high]));
    }

    /// <summary>A cooked PhysX height field (version 1, little-endian): an 86-byte header, then 4 bytes per sample.</summary>
    private static byte[] HeightFieldBytes(float?[] heights, float low, float scale)
    {
        const int header = 86;
        var count = heights.Length;
        var bytes = new byte[header + count * 4];
        var s = bytes.AsSpan();
        "NXS"u8.CopyTo(s);
        s[3] = 1;
        "HFHF"u8.CopyTo(s[4..]);
        BinaryPrimitives.WriteUInt32LittleEndian(s[8..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(s[12..], TerrainSamples);
        BinaryPrimitives.WriteUInt32LittleEndian(s[16..], TerrainSamples);
        BinaryPrimitives.WriteSingleLittleEndian(s[20..], TerrainSamples - 2);
        BinaryPrimitives.WriteSingleLittleEndian(s[24..], TerrainSamples - 2);
        BinaryPrimitives.WriteSingleLittleEndian(s[28..], TerrainSamples);
        BinaryPrimitives.WriteSingleLittleEndian(s[32..], -1f);
        BinaryPrimitives.WriteSingleLittleEndian(s[36..], 0f);
        BinaryPrimitives.WriteUInt16LittleEndian(s[40..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(s[42..], 1);
        short min = short.MaxValue, max = short.MinValue;
        for (var i = 0; i < count; i++)
        {
            var at = header + i * 4;
            if (heights[i] is { } h)
            {
                var q = (short)Math.Clamp(MathF.Round((h - low) / scale), 0, 32767);
                min = Math.Min(min, q);
                max = Math.Max(max, q);
                BinaryPrimitives.WriteInt16LittleEndian(s[at..], q);
                bytes[at + 2] = 0x80; // tessellation bit, material id 0
                bytes[at + 3] = 0;
            }
            else
            {
                bytes[at + 2] = 0x80 | HoleId;
                bytes[at + 3] = HoleId;
            }
        }
        BinaryPrimitives.WriteSingleLittleEndian(s[46..], 0);
        BinaryPrimitives.WriteSingleLittleEndian(s[50..], min);
        BinaryPrimitives.WriteSingleLittleEndian(s[54..], 0);
        BinaryPrimitives.WriteSingleLittleEndian(s[58..], TerrainSamples - 1);
        BinaryPrimitives.WriteSingleLittleEndian(s[62..], max);
        BinaryPrimitives.WriteSingleLittleEndian(s[66..], TerrainSamples - 1);
        BinaryPrimitives.WriteUInt32LittleEndian(s[70..], 4);
        BinaryPrimitives.WriteUInt32LittleEndian(s[74..], (uint)count);
        BinaryPrimitives.WriteSingleLittleEndian(s[78..], min);
        BinaryPrimitives.WriteSingleLittleEndian(s[82..], max);
        return bytes;
    }

    /// <summary>The node-data entry of a terrain cell, as 2.51's own terrain collision has it.</summary>
    private static worldCompiledNodeInstanceSetupInfo TerrainEntry(TerrainCellNode cell, int nodeIndex, float? streaming)
    {
        var m = cell.Middle;
        return new worldCompiledNodeInstanceSetupInfo
        {
            Transform = new Transform
            {
                Position = new Vector4 { X = m[0], Y = m[1], Z = m[2], W = 0 },
                Orientation = new Quaternion { I = 0, J = 0, K = 0, R = 1 },
            },
            Scale = new Vector3 { X = 1, Y = 1, Z = 1 },
            SecondaryRefPointPosition = new Vector3 { X = m[0], Y = m[1], Z = m[2] },
            StreamingRefPoint = new Vector3 { X = m[0], Y = m[1], Z = m[2] },
            PreboostStreamingRefPoint = new Vector3 { X = m[0], Y = m[1], Z = m[2] },
            PatchedNode = 0,
            GlobalNodeId = new worldGlobalNodeID { Hash = 0 },
            ProxyMeshId = new worldGlobalNodeID { Hash = 0 },
            ExternalInplaceResourceHash = new CResourceReference<worldCookedPrefabData>(0UL),
            NodeIdx = (ulong)nodeIndex,
            NodeFlags = Enums.ENodeFlags.FLAG_AllowForceStreamIn | Enums.ENodeFlags.FLAG_Building,
            StreamingPriority = 1,
            TodvisMask = 0,
            SecondaryRefPointDistance = float.MaxValue,
            StreamingDistance = streaming ?? TerrainStreaming,
            InstanceIndex = uint.MaxValue,
            DataGroup = Enums.worldStreamingDataGroup.Base,
        };
    }

    /// <summary>A greyscale PNG (8 or 16 bits, not interlaced): its size, samples and the largest value a sample can hold.</summary>
    private static (int Width, int Height, ushort[] Values, float Max) ReadGreyPng(string path)
    {
        var data = File.ReadAllBytes(path);
        ReadOnlySpan<byte> sig = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
        if (data.Length < 33 || !data.AsSpan(0, 8).SequenceEqual(sig))
        {
            throw new InvalidDataException($"'{path}' is not a PNG");
        }
        int width = 0, height = 0, depth = 0, color = 0, interlace = 0;
        using var idat = new MemoryStream();
        var at = 8;
        while (at + 8 <= data.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at));
            var type = System.Text.Encoding.ASCII.GetString(data, at + 4, 4);
            var body = data.AsSpan(at + 8, length);
            if (type == "IHDR")
            {
                width = (int)BinaryPrimitives.ReadUInt32BigEndian(body);
                height = (int)BinaryPrimitives.ReadUInt32BigEndian(body[4..]);
                depth = body[8];
                color = body[9];
                interlace = body[12];
            }
            else if (type == "IDAT")
            {
                idat.Write(body);
            }
            else if (type == "IEND")
            {
                break;
            }
            at += 12 + length;
        }
        if (color != 0 || depth is not (8 or 16) || interlace != 0)
        {
            throw new InvalidDataException($"'{path}' must be a greyscale PNG of 8 or 16 bits, not interlaced (it has colour type {color}, {depth} bits{(interlace != 0 ? ", interlaced" : "")})");
        }
        if (width < 2 || height < 2 || (long)width * height > 64_000_000)
        {
            throw new InvalidDataException($"'{path}' is {width} x {height}; a height grid is 2 x 2 to 64 million samples");
        }
        var bpp = depth / 8;
        var stride = width * bpp;
        var raw = new byte[(stride + 1) * height];
        idat.Position = 0;
        using (var z = new ZLibStream(idat, CompressionMode.Decompress))
        {
            var read = 0;
            while (read < raw.Length)
            {
                var n = z.Read(raw, read, raw.Length - read);
                if (n == 0)
                {
                    throw new InvalidDataException($"'{path}' has fewer rows than its size says");
                }
                read += n;
            }
        }
        var pixels = new byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            var filter = raw[y * (stride + 1)];
            var src = raw.AsSpan(y * (stride + 1) + 1, stride);
            var cur = pixels.AsSpan(y * stride, stride);
            var prev = y > 0 ? pixels.AsSpan((y - 1) * stride, stride) : Span<byte>.Empty;
            for (var i = 0; i < stride; i++)
            {
                int a = i >= bpp ? cur[i - bpp] : 0, b = y > 0 ? prev[i] : 0, c = i >= bpp && y > 0 ? prev[i - bpp] : 0;
                cur[i] = (byte)(src[i] + filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => throw new InvalidDataException($"'{path}' uses a row filter PNG does not have ({filter})"),
                });
            }
        }
        var values = new ushort[width * height];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = depth == 16 ? BinaryPrimitives.ReadUInt16BigEndian(pixels.AsSpan(i * 2)) : pixels[i];
        }
        return (width, height, values, depth == 16 ? 65535f : 255f);
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
