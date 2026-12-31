// SPDX-License-Identifier: GPL-3.0-only
//
// The surface of the terrain kind (REDbridge #34, step 2). Everything here is read from game 2.51's own terrain cell
// meshes and their nodes (base\worlds\03_night_city\sectors\_global\terrain\): positions-only meshes on the game's
// terrain layout, a local instance of multilayered_terrain.mt with the shared terrain layer setup, colour, normal and
// mask textures, and UVs worked out from the position.
//
// REDbridge is free software: you can redistribute it and/or modify it under the terms of the GNU
// General Public License, version 3 only, as published by the Free Software Foundation. It is
// distributed WITHOUT ANY WARRANTY; see the LICENSE file.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace REDbridge;

public sealed partial class BridgeApi
{
    /// <summary>A game terrain cell mesh, read for its layout, material and settings; the surface's meshes start from a copy.</summary>
    private const string TerrainCellTemplate = @"base\worlds\03_night_city\sectors\_global\terrain\terrain_aaayaai_cell_16358_16363.mesh";
    private const string TerrainSetup = @"base\worlds\03_night_city\multilayer_terrain.mlsetup";
    private const int TerrainSetupLayers = 16;
    private const int MaxTerrainTexture = 4096;

    /// <summary>The 16 layers of the game's terrain setup, in its order: a layer is named by its index or by these words.</summary>
    private static readonly string[] TerrainLayerNames =
    [
        "soil_sandy_01", "asphalt_old_01", "sand_loose_01", "mud_01", "sand_dry_cracked_01", "sand_compressed_01", "grass_green_01", "grass_dry_01",
        "asphalt_old_fractured_01", "gravel_01", "grass_scrub_01", "cliff_rock_01", "cliff_rock_02", "soil_rocky_01", "rock_debris_01", "trash_01",
    ];

    /// <summary>What a terrain's surface asks for, checked while the scene is read.</summary>
    private sealed record TerrainSurfacePlan(string Id, HeightGrid Grid, List<(int Cx, int Cy)> Cells, string? Color, List<(int Layer, string Png)> Layers, string? Setup, float? Streaming);

    /// <summary>Reads props.surface (true, or an object); null when there is none or it is wrong (with an error).</summary>
    private static TerrainSurfacePlan? PlanTerrainSurface(SceneObject o, HeightGrid grid, List<(int, int)> cells, string projectDir, List<string> errors, string label)
    {
        var p = o.Props ?? [];
        if (!p.TryGetValue("surface", out var s) || s.ValueKind is JsonValueKind.False or JsonValueKind.Null)
        {
            return null;
        }
        if (s.ValueKind is not (JsonValueKind.True or JsonValueKind.Object))
        {
            errors.Add($"{label}: surface is true or an object {{ layers, color, mlsetup }}");
            return null;
        }
        string? File_(string? f) => string.IsNullOrEmpty(f) ? null : Path.IsPathRooted(f) ? f : Path.Combine(projectDir, f);
        string? color = null, setup = null;
        var layers = new List<(int, string)>();
        if (s.ValueKind == JsonValueKind.Object)
        {
            if (s.TryGetProperty("color", out var c) && c.ValueKind == JsonValueKind.String)
            {
                color = File_(c.GetString());
                if (!File.Exists(color))
                {
                    errors.Add($"{label}: surface.color '{color}' is not there");
                }
            }
            if (s.TryGetProperty("mlsetup", out var m) && m.ValueKind == JsonValueKind.String)
            {
                setup = m.GetString()!.Replace('/', '\\');
            }
            if (s.TryGetProperty("layers", out var ls) && ls.ValueKind == JsonValueKind.Array)
            {
                foreach (var l in ls.EnumerateArray())
                {
                    var which = l.TryGetProperty("layer", out var w) ? w : default;
                    var index = which.ValueKind == JsonValueKind.Number ? which.GetInt32()
                        : which.ValueKind == JsonValueKind.String ? Array.FindIndex(TerrainLayerNames, n => n == which.GetString() || "terrain_" + n == which.GetString()) : -1;
                    var png = l.TryGetProperty("weights", out var wp) && wp.ValueKind == JsonValueKind.String ? File_(wp.GetString()) : null;
                    if (index is < 0 or >= TerrainSetupLayers)
                    {
                        errors.Add($"{label}: a surface layer names '{which}', not one of the terrain setup's 16 ({string.Join(", ", TerrainLayerNames)}) or an index 0 to 15");
                    }
                    else if (index == 0)
                    {
                        errors.Add($"{label}: layer 0 ({TerrainLayerNames[0]}) is the base under every other layer and shows wherever they do not; it takes no weights");
                    }
                    else if (png is null || !File.Exists(png))
                    {
                        errors.Add($"{label}: surface layer {index} needs weights, a greyscale PNG that is there");
                    }
                    else
                    {
                        layers.Add((index, png));
                    }
                }
            }
        }
        return new TerrainSurfacePlan(o.Id, grid, cells, color, layers, setup, o.Streaming?.Primary);
    }

    /// <summary>One surface cell made: its node, entry and world box.</summary>
    private sealed record TerrainSurfaceCell(worldTerrainMeshNode Node, float[] Middle, Bounds Box, float Streaming);

    /// <summary>
    /// Writes a surface's textures (through WolvenKit's importers, as project.import makes them) and one mesh per cell
    /// into the project, and gives back the cells' nodes for the sector.
    /// </summary>
    private List<TerrainSurfaceCell> BakeTerrainSurface(TerrainSurfacePlan plan, string projectDir, string relFolder, List<string> warnings)
    {
        var archiveDir = Path.Combine(projectDir, "source", "archive");
        var rawDir = Path.Combine(projectDir, "source", "raw");
        var id = SafeId(plan.Id);
        var rel = Path.Combine(relFolder, "terrain", id);
        Directory.CreateDirectory(Path.Combine(rawDir, rel));
        var grid = plan.Grid;
        float x0 = grid.OriginX, y0 = grid.OriginY, w = (grid.Width - 1) * grid.Spacing, h = (grid.Height - 1) * grid.Spacing;

        // The textures cover the whole grid; each cell's material maps its part of them.
        // A multiple of 4 on each side, as block compression needs (the game's own are 132 and 260); sampled from the grid.
        static int Four(int v) => (Math.Min(v, MaxTerrainTexture) + 3) / 4 * 4;
        var (tw, th) = (Four(grid.Width), Four(grid.Height));
        if (tw < grid.Width || th < grid.Height)
        {
            warnings.Add($"terrain {plan.Id}: the textures are {tw} x {th}, smaller than the {grid.Width} x {grid.Height} grid");
        }
        var normalPng = Path.Combine(rawDir, rel, id + "_normal.png");
        WritePng(normalPng, tw, th, 3, NormalPixels(grid, tw, th));
        var colorPng = Path.Combine(rawDir, rel, id + "_color.png");
        if (plan.Color is { } c)
        {
            File.Copy(c, colorPng, true);
        }
        else
        {
            var grey = new byte[4 * 4 * 3];
            Array.Fill(grey, (byte)128);
            WritePng(colorPng, 4, 4, 3, grey);
        }
        var masklist = Path.Combine(rawDir, rel, id + "_mask.masklist");
        var lines = new List<string>();
        // WolvenKit's mask import puts a whole layer of its own first, the setup's layer 0, the base under the rest; the
        // list names layers 1 to 15 (checked: 15 listed images make the 16 layers the game's own terrain masks have).
        for (var i = 1; i < TerrainSetupLayers; i++)
        {
            var name = $"{id}_mask_{i:D2}.png";
            var given = plan.Layers.LastOrDefault(l => l.Layer == i).Png;
            if (given is not null)
            {
                File.Copy(given, Path.Combine(rawDir, rel, name), true);
            }
            else
            {
                WritePng(Path.Combine(rawDir, rel, name), tw, th, 1, new byte[tw * th]);
            }
            lines.Add(name);
        }
        File.WriteAllText(masklist, string.Join("\n", lines) + "\n");

        JsonElement Preset(string name) => JsonDocument.Parse($"\"{name}\"").RootElement;
        void ImportOrThrow(string file, JsonElement? texture)
        {
            var r = Import(file, rawDir, archiveDir, keep: false, texture: texture).GetAwaiter().GetResult();
            if (!r.Ok)
            {
                throw new InvalidOperationException($"terrain {plan.Id}: WolvenKit's import of {Path.GetFileName(file)} failed (a colour or weights PNG must be a multiple of 4 pixels on each side; WolvenKit's log says why)");
            }
        }
        ImportOrThrow(normalPng, Preset("normal"));
        ImportOrThrow(colorPng, Preset("color"));
        ImportOrThrow(masklist, null);
        var normalXbm = Path.ChangeExtension(Path.Combine(rel, id + "_normal.png"), ".xbm");
        var colorXbm = Path.ChangeExtension(Path.Combine(rel, id + "_color.png"), ".xbm");
        var mlmask = Path.ChangeExtension(Path.Combine(rel, id + "_mask.masklist"), ".mlmask");

        var template = ReadGameMesh(TerrainCellTemplate);
        var made = new List<TerrainSurfaceCell>();
        foreach (var (cx, cy) in plan.Cells)
        {
            float midX = cx * TerrainCell + TerrainCell / 2, midY = cy * TerrainCell + TerrainCell / 2;
            var mesh = (CMesh)template.DeepCopy();
            var built = TerrainCellMesh(grid, midX, midY, mesh);
            if (built is not { } z)
            {
                continue;
            }
            SetTerrainMaterial(mesh, colorXbm, normalXbm, mlmask, plan.Setup,
                new Vector4 { X = 1 / w, Y = -1 / h, Z = (midX - x0) / w, W = (y0 + h - midY) / h });
            var meshPath = Path.Combine(rel, $"{id}_{cx}_{cy}.mesh").ToLowerInvariant();
            WriteCr2w(Path.Combine(archiveDir, meshPath), mesh);
            var node = new worldTerrainMeshNode
            {
                DebugName = $"REDbridge_terrain_{id}_{cx}_{cy}",
                MeshRef = new CResourceAsyncReference<CMesh>(meshPath, InternalEnums.EImportFlags.Soft),
                IsVisibleInGame = true,
            };
            made.Add(new TerrainSurfaceCell(node, [midX, midY, (z.Low + z.High) / 2],
                new Bounds([midX - 64, midY - 64, z.Low], [midX + 64, midY + 64, z.High]), plan.Streaming ?? TerrainSurfaceStreaming));
        }
        return made;
    }

    /// <summary>The node-data entry of a surface cell, as 2.51's own terrain meshes have it: at the cell's middle.</summary>
    private static worldCompiledNodeInstanceSetupInfo TerrainSurfaceEntry(TerrainSurfaceCell cell, int nodeIndex)
    {
        var m = cell.Middle;
        return new worldCompiledNodeInstanceSetupInfo
        {
            Transform = new Transform
            {
                Position = new Vector4 { X = m[0], Y = m[1], Z = 0, W = 0 },
                Orientation = new Quaternion { I = 0, J = 0, K = 0, R = 1 },
            },
            Scale = new Vector3 { X = 1, Y = 1, Z = 1 },
            SecondaryRefPointPosition = new Vector3 { X = m[0], Y = m[1], Z = cell.Box.Max[2] },
            StreamingRefPoint = new Vector3 { X = m[0], Y = m[1], Z = m[2] },
            PreboostStreamingRefPoint = new Vector3 { X = m[0], Y = m[1], Z = m[2] },
            PatchedNode = 0,
            GlobalNodeId = new worldGlobalNodeID { Hash = 0 },
            ProxyMeshId = new worldGlobalNodeID { Hash = 0 },
            ExternalInplaceResourceHash = new CResourceReference<worldCookedPrefabData>(0UL),
            NodeIdx = (ulong)nodeIndex,
            NodeFlags = Enums.ENodeFlags.FLAG_AllowForceStreamIn | Enums.ENodeFlags.FLAG_Building | Enums.ENodeFlags.FLAG_Terrain
                | Enums.ENodeFlags.FLAG_Culling_IsCullable | Enums.ENodeFlags.FLAG_AllowDistanceBoosting,
            StreamingPriority = 1,
            TodvisMask = 0,
            SecondaryRefPointDistance = cell.Streaming,
            StreamingDistance = cell.Streaming,
            InstanceIndex = uint.MaxValue,
            DataGroup = Enums.worldStreamingDataGroup.Base,
        };
    }

    /// <summary>The streaming distance 2.51 gives its terrain cell meshes (about 364 to 378 m).</summary>
    private const float TerrainSurfaceStreaming = 371.6f;

    private static string SafeId(string id) => new string(id.Select(ch => char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : '_').ToArray());

    /// <summary>A game mesh from the archives, parsed.</summary>
    private CMesh ReadGameMesh(string path)
    {
        using var ms = new MemoryStream();
        Find(path).Extract(ms);
        ms.Position = 0;
        return _host.Parser.ReadRed4File(ms)?.RootChunk as CMesh ?? throw new InvalidDataException($"{path} is not a mesh");
    }

    /// <summary>
    /// Fills a copy of the game's terrain cell mesh with one cell of the grid: a regular grid at the grid's own
    /// spacing (0.5 m at the finest), positions only, cut into tiles of at most 129 x 129 vertices (one chunk each,
    /// 16-bit indices); null when the grid misses the cell. Gives back the lowest and highest heights.
    /// </summary>
    private static (float Low, float High)? TerrainCellMesh(HeightGrid grid, float midX, float midY, CMesh mesh)
    {
        var steps = Math.Max(1, (int)MathF.Round(TerrainCell / Math.Max(grid.Spacing, 0.5f)));
        var step = TerrainCell / steps;
        var n = steps + 1;
        var heights = new float?[n * n];
        float low = float.MaxValue, high = float.MinValue;
        for (var j = 0; j < n; j++)
        {
            for (var i = 0; i < n; i++)
            {
                var v = grid.At(midX - 64 + i * step, midY - 64 + j * step);
                heights[j * n + i] = v;
                if (v is { } hv)
                {
                    low = Math.Min(low, hv);
                    high = Math.Max(high, hv);
                }
            }
        }
        if (low > high)
        {
            return null;
        }
        var zOff = (low + high) / 2;
        var zScale = Math.Max((high - low) / 2, 0.01f);

        var blob = (rendRenderMeshBlob)mesh.RenderResourceBlob.Chunk!;
        var hdr = blob.Header;
        var chunkTemplate = hdr.RenderChunkInfos[0];
        var vertices = new MemoryStream();
        var indices = new MemoryStream();
        var chunks = new List<rendChunk>();
        var tiles = (steps + 127) / 128;
        double ax = 0, ay = 0, az = 0;
        for (var tj = 0; tj < tiles; tj++)
        {
            for (var ti = 0; ti < tiles; ti++)
            {
                int i0 = ti * steps / tiles, i1 = (ti + 1) * steps / tiles, j0 = tj * steps / tiles, j1 = (tj + 1) * steps / tiles;
                int cw = i1 - i0 + 1, ch = j1 - j0 + 1;
                var tri = new List<ushort>();
                for (var j = j0; j < j1; j++)
                {
                    for (var i = i0; i < i1; i++)
                    {
                        var a = heights[j * n + i]; var b = heights[j * n + i + 1]; var c = heights[(j + 1) * n + i]; var d = heights[(j + 1) * n + i + 1];
                        if (a is null || b is null || c is null || d is null)
                        {
                            continue; // a hole where the grid ends
                        }
                        ushort va = (ushort)((j - j0) * cw + (i - i0)), vb = (ushort)(va + 1), vc = (ushort)(va + cw), vd = (ushort)(vc + 1);
                        tri.AddRange([va, vb, vc, vc, vb, vd]);
                        foreach (var (p, q, r) in new[] { (a.Value, b.Value, c.Value), (c.Value, b.Value, d.Value) })
                        {
                            // Projected areas: the triangles' cross products over two (step by step, heights apart).
                            ax += Math.Abs(0.5 * step * (p - q)); ay += Math.Abs(0.5 * step * (p - r)); az += 0.5 * step * step;
                        }
                    }
                }
                if (tri.Count == 0)
                {
                    continue;
                }
                while (vertices.Length % 16 != 0)
                {
                    vertices.WriteByte(0);
                }
                var vertexOffset = (uint)vertices.Length;
                Span<byte> v8 = stackalloc byte[8];
                for (var j = j0; j <= j1; j++)
                {
                    for (var i = i0; i <= i1; i++)
                    {
                        var hv = heights[j * n + i] ?? zOff;
                        BinaryPrimitives.WriteInt16LittleEndian(v8, Norm((i * step - 64) / 64f));
                        BinaryPrimitives.WriteInt16LittleEndian(v8[2..], Norm((j * step - 64) / 64f));
                        BinaryPrimitives.WriteInt16LittleEndian(v8[4..], Norm((hv - zOff) / zScale));
                        BinaryPrimitives.WriteInt16LittleEndian(v8[6..], short.MaxValue);
                        vertices.Write(v8);
                    }
                }
                while (indices.Length % 4 != 0)
                {
                    indices.WriteByte(0);
                }
                var indexOffset = (uint)indices.Length;
                foreach (var ix in tri)
                {
                    indices.WriteByte((byte)ix);
                    indices.WriteByte((byte)(ix >> 8));
                }
                var chunk = (rendChunk)chunkTemplate.DeepCopy();
                chunk.NumVertices = (ushort)(cw * ch);
                chunk.NumIndices = (uint)tri.Count;
                chunk.ChunkIndices.TeOffset = indexOffset;
                chunk.ChunkVertices.ByteOffsets.Clear();
                foreach (var off in new uint[] { vertexOffset, 0, 0, 0, 0 })
                {
                    chunk.ChunkVertices.ByteOffsets.Add(off);
                }
                chunks.Add(chunk);
            }
        }
        if (chunks.Count == 0)
        {
            return null;
        }
        var vertexSize = (int)vertices.Length;
        var indexStart = (vertexSize + 1023) / 1024 * 1024;
        var all = new byte[indexStart + indices.Length];
        vertices.ToArray().CopyTo(all, 0);
        indices.ToArray().CopyTo(all, indexStart);
        blob.RenderBuffer.Buffer.SetBytes(all);
        hdr.VertexBufferSize = (uint)vertexSize;
        hdr.IndexBufferOffset = (uint)indexStart;
        hdr.IndexBufferSize = (uint)indices.Length;
        hdr.QuantizationScale = new Vector4 { X = 64, Y = 64, Z = zScale, W = 0 };
        hdr.QuantizationOffset = new Vector4 { X = 0, Y = 0, Z = zOff, W = 1 };
        hdr.RenderChunkInfos.Clear();
        foreach (var chunk in chunks)
        {
            hdr.RenderChunkInfos.Add(chunk);
        }
        mesh.BoundingBox = new Box { Min = new Vector4 { X = -64, Y = -64, Z = low, W = 1 }, Max = new Vector4 { X = 64, Y = 64, Z = high, W = 1 } };
        mesh.SurfaceAreaPerAxis = new Vector3 { X = (float)ax, Y = (float)ay, Z = (float)az };
        mesh.InplaceResources.Clear();
        foreach (var handle in mesh.Appearances)
        {
            if (handle.Chunk is meshMeshAppearance app)
            {
                var name = app.ChunkMaterials.Count > 0 ? app.ChunkMaterials[0] : (CName)"Terrain_material";
                app.ChunkMaterials.Clear();
                foreach (var _ in chunks)
                {
                    app.ChunkMaterials.Add(name);
                }
            }
        }
        return (low, high);

        static short Norm(float v) => (short)Math.Clamp(MathF.Round(v * 32767f), -32767, 32767);
    }

    /// <summary>Points the mesh's terrain material at the surface's textures and its part of them.</summary>
    private static void SetTerrainMaterial(CMesh mesh, string color, string normal, string mask, string? setup, Vector4 uv)
    {
        foreach (var handle in mesh.PreloadLocalMaterialInstances)
        {
            if (handle.Chunk is not CMaterialInstance mi)
            {
                continue;
            }
            foreach (var kv in mi.Values)
            {
                switch (kv.Key.GetResolvedText())
                {
                    case "BaseColor": kv.Value = new CResourceReference<ITexture>(color); break;
                    case "GlobalNormal": kv.Value = new CResourceReference<ITexture>(normal); break;
                    case "MultilayerMask": kv.Value = new CResourceReference<Multilayer_Mask>(mask); break;
                    case "MultilayerSetup" when setup is not null: kv.Value = new CResourceReference<Multilayer_Setup>(setup); break;
                    case "UVGenScaleOffset": kv.Value = uv; break;
                }
            }
        }
    }

    /// <summary>
    /// A normal texture worked out from the heights, row 0 at the grid's north edge: each pixel the surface's normal,
    /// x east and y north, as 0 to 255 (unverified: the game's own terrain normals may use another convention).
    /// </summary>
    private static byte[] NormalPixels(HeightGrid grid, int tw, int th)
    {
        var px = new byte[tw * th * 3];
        float w = (grid.Width - 1) * grid.Spacing, h = (grid.Height - 1) * grid.Spacing;
        float dx = w / Math.Max(tw - 1, 1), dy = h / Math.Max(th - 1, 1);
        for (var row = 0; row < th; row++)
        {
            for (var col = 0; col < tw; col++)
            {
                float x = grid.OriginX + col * dx, y = grid.OriginY + h - row * dy;
                float H(float ox, float oy) => grid.At(Math.Clamp(x + ox, grid.OriginX, grid.OriginX + w), Math.Clamp(y + oy, grid.OriginY, grid.OriginY + h)) ?? 0;
                var gx = (H(dx, 0) - H(-dx, 0)) / (2 * dx);
                var gy = (H(0, dy) - H(0, -dy)) / (2 * dy);
                var len = MathF.Sqrt(gx * gx + gy * gy + 1);
                var o = (row * tw + col) * 3;
                px[o] = (byte)Math.Clamp(MathF.Round((-gx / len * 0.5f + 0.5f) * 255), 0, 255);
                px[o + 1] = (byte)Math.Clamp(MathF.Round((-gy / len * 0.5f + 0.5f) * 255), 0, 255);
                px[o + 2] = (byte)Math.Clamp(MathF.Round((1 / len * 0.5f + 0.5f) * 255), 0, 255);
            }
        }
        return px;
    }

    /// <summary>Writes an 8-bit PNG, greyscale (1 channel) or RGB (3).</summary>
    private static void WritePng(string path, int width, int height, int channels, byte[] pixels)
    {
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Fastest, true))
        {
            for (var row = 0; row < height; row++)
            {
                z.WriteByte(0);
                z.Write(pixels, row * width * channels, width * channels);
            }
        }
        using var f = File.Create(path);
        f.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8;
        ihdr[9] = (byte)(channels == 3 ? 2 : 0);
        PngChunk(f, "IHDR", ihdr);
        PngChunk(f, "IDAT", raw.ToArray());
        PngChunk(f, "IEND", []);
    }

    private static void PngChunk(Stream f, string type, byte[] data)
    {
        Span<byte> four = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(four, data.Length);
        f.Write(four);
        var typed = new byte[4 + data.Length];
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(typed, 0);
        data.CopyTo(typed, 4);
        f.Write(typed);
        BinaryPrimitives.WriteUInt32BigEndian(four, Crc32(typed));
        f.Write(four);
    }

    private static uint[]? _crcTable;

    private static uint Crc32(byte[] data)
    {
        var t = _crcTable ??= Enumerable.Range(0, 256).Select(n =>
        {
            var c = (uint)n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }
            return c;
        }).ToArray();
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc = t[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        return crc ^ 0xFFFFFFFFu;
    }
}
