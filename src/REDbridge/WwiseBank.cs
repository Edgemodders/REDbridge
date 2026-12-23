using System.Buffers.Binary;

namespace REDbridge;

/// <summary>
/// A Wwise sound bank (<c>.bnk</c>) as the game ships it (bank version 150 on game 2.5 and 2.51): its chunks, and the
/// objects of its HIRC chunk, each kept as its type, id and body. REDbridge's own reader, written from the layout
/// the game's own banks show (REDbridge issue #33); no other bank reader's code went into it.
/// </summary>
public sealed class WwiseBank
{
    public sealed record Chunk(string Tag, int Offset, int Size);

    /// <summary>One HIRC object. <see cref="Body"/> starts after the id.</summary>
    public sealed record Obj(byte Type, uint Id, byte[] Body);

    public required string Path { get; init; }
    public uint Version { get; init; }
    public uint Id { get; init; }
    public required IReadOnlyList<Chunk> Chunks { get; init; }
    public required IReadOnlyList<Obj> Objects { get; init; }
    /// <summary>Media kept inside the bank (DIDX entries).</summary>
    public int Media { get; init; }

    public static WwiseBank Read(string path, ReadOnlySpan<byte> data)
    {
        var chunks = new List<Chunk>();
        var objects = new List<Obj>();
        uint version = 0, id = 0;
        var media = 0;
        var at = 0;
        while (at + 8 <= data.Length)
        {
            var tag = System.Text.Encoding.ASCII.GetString(data.Slice(at, 4));
            var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[(at + 4)..]);
            if (size < 0 || at + 8 + size > data.Length)
            {
                throw new InvalidDataException($"{path}: chunk {tag} at {at} runs past the end of the file");
            }
            var body = data.Slice(at + 8, size);
            chunks.Add(new Chunk(tag, at, size));
            switch (tag)
            {
                case "BKHD" when size >= 8:
                    version = BinaryPrimitives.ReadUInt32LittleEndian(body);
                    id = BinaryPrimitives.ReadUInt32LittleEndian(body[4..]);
                    break;
                case "DIDX":
                    media = size / 12;
                    break;
                case "HIRC":
                    ReadHirc(path, body, objects);
                    break;
            }
            at += 8 + size;
        }
        return new WwiseBank { Path = path, Version = version, Id = id, Chunks = chunks, Objects = objects, Media = media };
    }

    private static void ReadHirc(string path, ReadOnlySpan<byte> hirc, List<Obj> into)
    {
        var count = BinaryPrimitives.ReadUInt32LittleEndian(hirc);
        var at = 4;
        for (var i = 0u; i < count; i++)
        {
            if (at + 5 > hirc.Length)
            {
                throw new InvalidDataException($"{path}: HIRC object {i} of {count} starts past the chunk's end");
            }
            var type = hirc[at];
            var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(hirc[(at + 1)..]);
            if (size < 4 || at + 5 + size > hirc.Length)
            {
                throw new InvalidDataException($"{path}: HIRC object {i} of {count} runs past the chunk's end");
            }
            var body = hirc.Slice(at + 5, size);
            into.Add(new Obj(type, BinaryPrimitives.ReadUInt32LittleEndian(body), body[4..].ToArray()));
            at += 5 + size;
        }
    }

    // ---- Reading one object. Every layout below was checked against all of the game's banks on 2.51. ----

    /// <summary>The kinds of object whose layout REDbridge reads. Other types are listed with their number only.</summary>
    public static string? KindOf(int type) => type switch
    {
        2 => "sound",
        3 => "action",
        4 => "event",
        5 => "random or sequence container",
        6 => "switch container",
        7 => "actor-mixer",
        8 => "bus",
        9 => "blend container",
        10 => "music segment",
        11 => "music track",
        12 => "music switch",
        13 => "music playlist",
        _ => null,
    };

    /// <summary>Which types a container's children list may hold.</summary>
    private static bool ChildOk(int parent, int child) => parent switch
    {
        5 or 6 or 7 or 9 => child is 2 or 5 or 6 or 7 or 9,
        10 => child == 11,
        12 or 13 => child is 10 or 12 or 13,
        _ => false,
    };

    /// <summary>Where a node's base parameters start: after a sound's media header (and a source plugin's own
    /// parameters), after a music node's flags byte, or at once.</summary>
    public static int BaseStart(int type, byte[] b)
    {
        if (type == 2)
        {
            var plugin = U32(b, 0);
            return (plugin & 0xF) == 2 ? 18 + (int)U32(b, 14) : 14;
        }
        return type is 10 or 12 or 13 ? 1 : 0;
    }

    /// <summary>The node's base parameters to its parent: effects (6 bytes each, after a bypass byte when there
    /// are any), metadata (6 bytes each), the output bus, then the parent. Answers the offset after the parent.</summary>
    public static int ReadParent(byte[] b, int at, out uint bus, out uint parent)
    {
        var fx = b[at + 1];
        var p = at + 2 + (fx > 0 ? 1 + fx * 6 : 0);
        var meta = b[p + 1];
        p += 2 + meta * 6;
        bus = U32(b, p);
        parent = U32(b, p + 4);
        return p + 8;
    }

    /// <summary>A container's children list: the first count after <paramref name="from"/> followed by that many
    /// ascending ids, each an object of a type the container may hold.</summary>
    public static int FindChildren(int type, byte[] b, int from, Func<uint, int?> typeOf, out uint[] children)
    {
        for (var p = from; p + 4 <= b.Length; p++)
        {
            var n = U32(b, p);
            if (n == 0 || n > 5000 || p + 4 + 4L * n > b.Length)
            {
                continue;
            }
            var ids = new uint[n];
            var ok = true;
            for (var i = 0; i < n && ok; i++)
            {
                ids[i] = U32(b, p + 4 + 4 * i);
                ok = (i == 0 || ids[i] > ids[i - 1]) && typeOf(ids[i]) is int t && ChildOk(type, t);
            }
            if (ok)
            {
                children = ids;
                return p;
            }
        }
        children = [];
        return -1;
    }

    public static uint U32(byte[] b, int at) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at, 4));
    public static ushort U16(byte[] b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at, 2));
    public static float F32(byte[] b, int at) => BinaryPrimitives.ReadSingleLittleEndian(b.AsSpan(at, 4));
}
