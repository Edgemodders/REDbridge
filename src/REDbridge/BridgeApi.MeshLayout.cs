using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace REDbridge;

/// <summary>
/// <c>project.import</c>'s <c>layout: "template"</c> (REDbridge #36, for EDGEfx's 3D effects): a mesh imported from a
/// GLB over a template keeps the template's vertex layout. WolvenKit's importer writes only the streams a GLB brings
/// (position, texture coordinates, normal, tangent, colour), so a mesh imported over one of the game's particle meshes
/// lacks their stream 4 (destruction indices and multilayer paint), their layout hash and their render masks, and a
/// particle emitter (<c>CParticleDrawerMesh</c>) draws nothing with it (EDGEweb's run in game 2.51, 2026-12-30).
/// Here the render buffer is laid out again with every per-vertex stream of the template, a stream the import lacks
/// filled with zeros (as the game's own fx_curved_plane.mesh holds in stream 4), and the template's layout, hash and
/// render masks are copied onto each chunk. Off by default, so props keep what the importer writes.
/// </summary>
public sealed partial class BridgeApi
{
    private sealed record TemplateLayout(GpuWrapApiVertexLayoutDesc Layout, ushort BaseMask, ushort MergedMask);

    /// <summary>What <c>layout: "template"</c> did: the streams it added (filled with zeros) and what it copied.</summary>
    public sealed record LayoutResult(IReadOnlyList<int> StreamsAdded, uint Hash, uint SlotMask, int BaseRenderMask, int MergedRenderMask, int Chunks);

    private CR2WFile ReadMeshFile(string meshFile, out CMesh mesh, out rendRenderMeshBlob blob)
    {
        CR2WFile? cr2w;
        using (var fs = File.OpenRead(meshFile))
        {
            cr2w = _host.Parser.ReadRed4File(fs);
        }
        if (cr2w?.RootChunk is not CMesh m || m.RenderResourceBlob?.Chunk is not rendRenderMeshBlob b || b.Header.RenderChunkInfos.Count == 0)
        {
            throw new InvalidDataException($"{meshFile} is not a mesh with render chunks");
        }
        mesh = m;
        blob = b;
        return cr2w;
    }

    /// <summary>The template's vertex layout and render masks, from its first chunk, read before the import writes over it.</summary>
    private TemplateLayout ReadTemplateLayout(string meshFile)
    {
        ReadMeshFile(meshFile, out _, out var blob);
        var c = blob.Header.RenderChunkInfos[0];
        return new TemplateLayout((GpuWrapApiVertexLayoutDesc)c.ChunkVertices.VertexLayout.DeepCopy(), c.BaseRenderMask, c.MergedRenderMask);
    }

    private static string ElementKey(GpuWrapApiVertexPackingPackingElement e) =>
        $"{(byte)e.StreamIndex}|{e.StreamType}|{e.Type}|{e.Usage}|{(byte)e.UsageIndex}";

    private static bool IsReal(GpuWrapApiVertexPackingPackingElement e) => e.Usage.ToString() != "PS_Invalid";

    /// <summary>Lays the imported mesh's render buffer out again with the template's streams, layout, hash and masks.</summary>
    private LayoutResult ApplyTemplateLayout(string meshFile, TemplateLayout t)
    {
        var cr2w = ReadMeshFile(meshFile, out _, out var blob);
        var h = blob.Header;
        var tElements = t.Layout.Elements.Where(IsReal).ToList();
        var tKeys = tElements.Select(ElementKey).ToHashSet();
        var tStreams = tElements.Where(e => e.StreamType.ToString() == "ST_PerVertex").Select(e => (int)(byte)e.StreamIndex).Distinct().Order().ToList();
        var old = blob.RenderBuffer.Buffer.GetBytes();
        var added = new SortedSet<int>();

        // Check every chunk first: each element the import wrote must be one the template has, with the same stride.
        foreach (var c in h.RenderChunkInfos)
        {
            var l = c.ChunkVertices.VertexLayout;
            var extra = l.Elements.Where(IsReal).Select(ElementKey).Where(k => !tKeys.Contains(k)).ToList();
            if (extra.Count > 0)
            {
                throw new InvalidDataException($"layout \"template\": the import wrote vertex elements the template does not have ({string.Join(", ", extra)}), so its layout cannot be kept");
            }
            foreach (var s in tStreams)
            {
                byte mine = s < l.SlotStrides.Count ? l.SlotStrides[s] : (byte)0, theirs = t.Layout.SlotStrides[s];
                if (mine != 0 && mine != theirs)
                {
                    throw new InvalidDataException($"layout \"template\": stream {s} is {mine} bytes a vertex in the import and {theirs} in the template");
                }
            }
        }

        // Lay the vertex data out again, stream after stream, chunk after chunk, each stream on a 16-byte boundary.
        static int Align(int v, int a) => (v + a - 1) / a * a;
        var buffer = new MemoryStream();
        var cursor = 0;
        foreach (var c in h.RenderChunkInfos)
        {
            var l = c.ChunkVertices.VertexLayout;
            var n = (int)(ushort)c.NumVertices;
            var mineStreams = l.Elements.Where(IsReal).Where(e => e.StreamType.ToString() == "ST_PerVertex").Select(e => (int)(byte)e.StreamIndex).Distinct().ToHashSet();
            var offsets = new List<uint>();
            foreach (var s in tStreams)
            {
                cursor = Align(cursor, 16);
                buffer.SetLength(cursor);
                buffer.Position = cursor;
                var size = t.Layout.SlotStrides[s] * n;
                offsets.Add((uint)cursor);
                if (mineStreams.Contains(s) && s < c.ChunkVertices.ByteOffsets.Count)
                {
                    var from = (int)(uint)c.ChunkVertices.ByteOffsets[s];
                    if (from + size > old.Length)
                    {
                        throw new InvalidDataException($"layout \"template\": stream {s} of a chunk runs past the render buffer");
                    }
                    buffer.Write(old, from, size);
                }
                else
                {
                    buffer.Write(new byte[size]);
                    added.Add(s);
                }
                cursor += size;
            }
            c.ChunkVertices.ByteOffsets.Clear();
            foreach (var o in offsets)
            {
                c.ChunkVertices.ByteOffsets.Add(o);
            }
            c.ChunkVertices.VertexLayout = (GpuWrapApiVertexLayoutDesc)t.Layout.DeepCopy();
            c.BaseRenderMask = t.BaseMask;
            c.MergedRenderMask = t.MergedMask;
        }
        var vertexSize = cursor;

        // The index data after it, at a 1024-byte boundary as the game's own particle mesh has it; chunk index offsets
        // count from the start of the index data, so they stay.
        var indexOffset = Align(vertexSize, 1024);
        var indexSize = (int)(uint)h.IndexBufferSize;
        var oldIndex = (int)(uint)h.IndexBufferOffset;
        if (oldIndex + indexSize > old.Length)
        {
            throw new InvalidDataException("layout \"template\": the index data runs past the render buffer");
        }
        buffer.SetLength(indexOffset);
        buffer.Position = indexOffset;
        buffer.Write(old, oldIndex, indexSize);
        // Whatever followed the index data in the old buffer (nothing, in the meshes read so far) is kept after it.
        var tail = old.Length - (oldIndex + indexSize);
        if (tail > 0)
        {
            buffer.Write(old, oldIndex + indexSize, tail);
        }
        h.VertexBufferSize = (uint)vertexSize;
        h.IndexBufferOffset = (uint)indexOffset;
        blob.RenderBuffer.Buffer.SetBytes(buffer.ToArray());

        using (var outFs = File.Create(meshFile))
        using (var writer = new CR2WWriter(outFs) { LoggerService = _host.Log })
        {
            writer.WriteFile(cr2w);
        }
        return new LayoutResult(added.ToList(), t.Layout.Hash, t.Layout.SlotMask, t.BaseMask, t.MergedMask, h.RenderChunkInfos.Count);
    }
}
