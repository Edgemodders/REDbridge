using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using StreamJsonRpc;

namespace REDbridge;

/// <summary>
/// The game's Wwise sound banks read for a sound browser (REDbridge issue #33, for EDGEwave's A4): which sounds an
/// event plays, through which containers, and which switch, state or game parameter picks among them. Read only,
/// from the game's archives when asked; nothing is stored. Names stay Wwise ids, but events are named where
/// <c>sound.events</c> knows them. The reader is <see cref="WwiseBank"/>, REDbridge's own.
/// </summary>
public sealed partial class BridgeApi
{
    private const JsonIgnoreCondition Skip = JsonIgnoreCondition.WhenWritingNull;

    public sealed record BankInfo(string Path, string Archive, long Bytes, uint Id, uint Version, IReadOnlyList<string> Chunks,
        int Objects, IReadOnlyDictionary<string, int> Types, int Media);

    public sealed record BanksResult(int Count, int Objects, IReadOnlyList<BankInfo> Banks);

    /// <summary>A sound's media: <see cref="Media"/> is the id of its <c>.wem</c> or opuspak entry; <see cref="Stream"/>
    /// is <c>bank</c> (in a bank's data), <c>prefetch</c> or <c>streamed</c>.</summary>
    public sealed record SoundMedia(uint Media, string Stream, string Plugin, uint Size);

    /// <summary>An action. <see cref="Name"/> is given for the kinds checked against the game's banks (play, stop,
    /// set state, set switch); <see cref="Kind"/> is the raw action type. A set state or set switch action names
    /// its <see cref="Group"/> and <see cref="Value"/>.</summary>
    public sealed record ActionInfo(uint Id, int Kind, [property: JsonIgnore(Condition = Skip)] string? Name, uint Target, bool TargetIsBus,
        [property: JsonIgnore(Condition = Skip)] uint? Group = null, [property: JsonIgnore(Condition = Skip)] uint? Value = null);

    public sealed record SwitchCase(uint Value, IReadOnlyList<uint> Children);

    /// <summary>What a switch container follows: a <c>switch</c> or <c>state</c> group, its default value, and the
    /// children each value plays.</summary>
    public sealed record SwitchInfo(string Follows, uint Group, uint Default, IReadOnlyList<SwitchCase> Cases);

    public sealed record CurvePoint(float X, float Y, uint Shape);
    public sealed record BlendChild(uint Child, IReadOnlyList<CurvePoint> Curve);

    /// <summary>A blend container's layer: the game parameter (RTPC) it follows and each child's volume curve over it.</summary>
    public sealed record BlendLayer(uint Layer, uint Parameter, int ParameterType, IReadOnlyList<BlendChild> Children);

    public sealed record BankObject(uint Id, int Type, [property: JsonIgnore(Condition = Skip)] string? Kind, int Size,
        [property: JsonIgnore(Condition = Skip)] uint? Parent = null,
        [property: JsonIgnore(Condition = Skip)] uint? Bus = null,
        [property: JsonIgnore(Condition = Skip)] IReadOnlyList<uint>? Children = null,
        [property: JsonIgnore(Condition = Skip)] IReadOnlyList<uint>? Actions = null,
        [property: JsonIgnore(Condition = Skip)] ActionInfo? Action = null,
        [property: JsonIgnore(Condition = Skip)] SoundMedia? Sound = null,
        [property: JsonIgnore(Condition = Skip)] IReadOnlyList<SoundMedia>? Sources = null,
        [property: JsonIgnore(Condition = Skip)] SwitchInfo? Switch = null,
        [property: JsonIgnore(Condition = Skip)] IReadOnlyList<BlendLayer>? Layers = null,
        [property: JsonIgnore(Condition = Skip)] string? Note = null);

    public sealed record BankObjectsResult(string Bank, int Count,
        [property: JsonIgnore(Condition = Skip)] string? File, [property: JsonIgnore(Condition = Skip)] IReadOnlyList<BankObject>? Objects);

    /// <summary>A node under an event, merged across the banks that define it.</summary>
    public sealed record GraphNode(uint Id, int Type, [property: JsonIgnore(Condition = Skip)] string? Kind, IReadOnlyList<string> Banks,
        [property: JsonIgnore(Condition = Skip)] uint? Parent = null,
        [property: JsonIgnore(Condition = Skip)] IReadOnlyList<uint>? Children = null,
        [property: JsonIgnore(Condition = Skip)] SoundMedia? Sound = null,
        [property: JsonIgnore(Condition = Skip)] IReadOnlyList<SoundMedia>? Sources = null,
        [property: JsonIgnore(Condition = Skip)] SwitchInfo? Switch = null,
        [property: JsonIgnore(Condition = Skip)] IReadOnlyList<BlendLayer>? Layers = null,
        [property: JsonIgnore(Condition = Skip)] string? Note = null);

    /// <summary>An event: its actions, and every media id its play actions can reach (whatever the switches say).
    /// <see cref="Missing"/> lists ids it names that no bank defines.</summary>
    public sealed record GraphEvent(uint Id, [property: JsonIgnore(Condition = Skip)] string? Name, IReadOnlyList<string> Banks,
        IReadOnlyList<ActionInfo> Actions, IReadOnlyList<uint> Media,
        [property: JsonIgnore(Condition = Skip)] IReadOnlyList<uint>? Missing = null);

    public sealed record GraphResult(int EventCount, int NodeCount,
        [property: JsonIgnore(Condition = Skip)] string? File,
        [property: JsonIgnore(Condition = Skip)] IReadOnlyList<GraphEvent>? Events,
        [property: JsonIgnore(Condition = Skip)] IReadOnlyDictionary<uint, GraphNode>? Nodes,
        [property: JsonIgnore(Condition = Skip)] IReadOnlyList<string>? Unknown);

    private const int InlineEvents = 200;
    private const int InlineObjects = 2000;

    private static readonly JsonSerializerOptions BankJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private sealed class BankIndex
    {
        public required List<(WwiseBank Bank, string Archive, long Bytes)> Banks { get; init; }
        public required Dictionary<uint, List<(int Bank, WwiseBank.Obj Obj)>> Defs { get; init; }

        public int? TypeOf(uint id) => Defs.TryGetValue(id, out var l) ? l[0].Obj.Type : null;
    }

    private BankIndex? _banks;
    private readonly object _banksLock = new();

    private BankIndex Banks()
    {
        RequireGame();
        lock (_banksLock)
        {
            if (_banks is not null)
            {
                return _banks;
            }
            var watch = Stopwatch.StartNew();
            var files = _host.Archives.GetGameArchives()
                .SelectMany(a => a.Files.Values.Select(f => (file: f, archive: a.Name)))
                .Where(x => x.file.Name.EndsWith(".bnk", StringComparison.OrdinalIgnoreCase))
                .GroupBy(x => x.file.Key).Select(g => g.First())
                .OrderBy(x => x.file.Name, StringComparer.Ordinal).ToList();
            var banks = new List<(WwiseBank, string, long)>();
            var defs = new Dictionary<uint, List<(int, WwiseBank.Obj)>>();
            foreach (var (file, archive) in files)
            {
                using var ms = new MemoryStream();
                file.Extract(ms);
                var bank = WwiseBank.Read(file.Name, ms.GetBuffer().AsSpan(0, (int)ms.Length));
                var index = banks.Count;
                banks.Add((bank, archive, ms.Length));
                foreach (var o in bank.Objects)
                {
                    if (!defs.TryGetValue(o.Id, out var list))
                    {
                        defs[o.Id] = list = [];
                    }
                    list.Add((index, o));
                }
            }
            _host.Log.Info($"Sound banks: {banks.Count} banks, {defs.Count:N0} objects in {watch.Elapsed.TotalSeconds:F1} s");
            return _banks = new BankIndex { Banks = banks, Defs = defs };
        }
    }

    /// <summary>Every sound bank in the game's archives with its id, version, chunks and object counts by kind.</summary>
    [JsonRpcMethod("sound.banks")]
    public BanksResult SoundBankList()
    {
        var index = Banks();
        var list = index.Banks.Select(b => new BankInfo(b.Bank.Path, b.Archive, b.Bytes, b.Bank.Id, b.Bank.Version,
            b.Bank.Chunks.Select(c => c.Tag).ToList(), b.Bank.Objects.Count,
            b.Bank.Objects.GroupBy(o => WwiseBank.KindOf(o.Type) ?? $"type {o.Type}").OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count()),
            b.Bank.Media)).ToList();
        return new BanksResult(list.Count, list.Sum(b => b.Objects), list);
    }

    /// <summary>
    /// One bank's objects as plain records, the raw way in. <paramref name="bank"/> is the bank's path, its file
    /// name, or its name without <c>.bnk</c>. <paramref name="types"/> keeps only those object types. More than
    /// 2,000 objects go only into <paramref name="outFile"/>.
    /// </summary>
    [JsonRpcMethod("sound.bankObjects")]
    public BankObjectsResult SoundBankObjects(string bank, string? outFile = null, IReadOnlyList<int>? types = null)
    {
        var index = Banks();
        var wanted = bank.Replace('/', '\\');
        var found = index.Banks.FirstOrDefault(b => string.Equals(b.Bank.Path, wanted, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(b.Bank.Path), wanted, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileNameWithoutExtension(b.Bank.Path), wanted, StringComparison.OrdinalIgnoreCase));
        if (found.Bank is null)
        {
            throw new FileNotFoundException($"No sound bank named '{bank}'. sound.banks lists them.");
        }
        var objects = found.Bank.Objects.Where(o => types is null || types.Contains(o.Type)).Select(o => Decode(o, index)).ToList();
        if (outFile is not null)
        {
            WriteJson(outFile, objects);
            return new BankObjectsResult(found.Bank.Path, objects.Count, Path.GetFullPath(outFile), null);
        }
        if (objects.Count > InlineObjects)
        {
            throw new InvalidOperationException($"{found.Bank.Path} has {objects.Count:N0} objects: pass outFile, or types to keep fewer than {InlineObjects:N0}.");
        }
        return new BankObjectsResult(found.Bank.Path, objects.Count, null, objects);
    }

    /// <summary>
    /// Events resolved across banks: each one's actions, every media id its play actions reach, and the nodes
    /// between them (containers with what picks among their children, sounds with their media). Each entry of
    /// <paramref name="events"/> is an id (a number, or a decimal or 0x text) or an event name. With no events,
    /// every event in the game; with more than 200, only into <paramref name="outFile"/>.
    /// </summary>
    [JsonRpcMethod("sound.graph")]
    public GraphResult SoundGraph(IReadOnlyList<JsonElement>? events = null, string? outFile = null)
    {
        var index = Banks();
        var unknown = new List<string>();
        var ids = new List<uint>();
        if (events is null)
        {
            ids.AddRange(index.Defs.Where(kv => kv.Value[0].Obj.Type == 4).Select(kv => kv.Key).Order());
        }
        else
        {
            foreach (var e in events)
            {
                var text = e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : e.GetRawText();
                uint id = e.ValueKind == JsonValueKind.Number && e.TryGetUInt32(out var n) ? n
                    : TryParseHash(text, out var h) && h <= uint.MaxValue ? (uint)h
                    : WwiseHash(text);
                if (index.TypeOf(id) == 4)
                {
                    ids.Add(id);
                }
                else
                {
                    unknown.Add(text);
                }
            }
        }
        if (outFile is null && ids.Count > InlineEvents)
        {
            throw new InvalidOperationException($"{ids.Count:N0} events: pass outFile, or name at most {InlineEvents} events.");
        }

        var names = EventNames();
        var nodes = new Dictionary<uint, GraphNode>();
        var list = new List<GraphEvent>();
        foreach (var id in ids)
        {
            var copies = index.Defs[id];
            var missing = new List<uint>();
            var actionIds = copies.SelectMany(c => ActionIds(c.Obj.Body)).Distinct().ToList();
            var actions = new List<ActionInfo>();
            var media = new SortedSet<uint>();
            foreach (var a in actionIds)
            {
                if (index.TypeOf(a) != 3)
                {
                    missing.Add(a);
                    continue;
                }
                var action = Decode(index.Defs[a][0].Obj, index).Action!;
                actions.Add(action);
                if (action.Name == "play" && !action.TargetIsBus)
                {
                    Walk(action.Target, index, nodes, media, missing);
                }
            }
            list.Add(new GraphEvent(id, names.GetValueOrDefault(id), BankNames(copies, index), actions, media.ToList(),
                missing.Count > 0 ? missing.Distinct().ToList() : null));
        }

        if (outFile is not null)
        {
            WriteJson(outFile, new { events = list, nodes, unknown = unknown.Count > 0 ? unknown : null });
            return new GraphResult(list.Count, nodes.Count, Path.GetFullPath(outFile), null, null, unknown.Count > 0 ? unknown : null);
        }
        return new GraphResult(list.Count, nodes.Count, null, list, nodes, unknown.Count > 0 ? unknown : null);
    }

    private Dictionary<uint, string> EventNames()
    {
        try
        {
            return SoundEventList().Events.GroupBy(e => e.Hash).ToDictionary(g => g.Key, g => g.First().Name);
        }
        catch (FileNotFoundException)
        {
            return [];
        }
    }

    private static List<string> BankNames(List<(int Bank, WwiseBank.Obj Obj)> copies, BankIndex index)
        => copies.Select(c => index.Banks[c.Bank].Bank.Path).Distinct().ToList();

    private static IEnumerable<uint> ActionIds(byte[] b)
    {
        if (b.Length == 0)
        {
            yield break;
        }
        int count = b[0];
        for (var i = 0; i < count && 1 + 4 * i + 4 <= b.Length; i++)
        {
            yield return WwiseBank.U32(b, 1 + 4 * i);
        }
    }

    /// <summary>Adds a node and everything under it, merging the copies different banks hold.</summary>
    private static void Walk(uint id, BankIndex index, Dictionary<uint, GraphNode> nodes, SortedSet<uint> media, List<uint> missing)
    {
        var stack = new Stack<uint>();
        var visited = new HashSet<uint>();
        stack.Push(id);
        while (stack.Count > 0)
        {
            var at = stack.Pop();
            if (!visited.Add(at))
            {
                continue;
            }
            if (!nodes.TryGetValue(at, out var node))
            {
                if (!index.Defs.TryGetValue(at, out var copies))
                {
                    missing.Add(at);
                    continue;
                }
                var decoded = copies.Select(c => Decode(c.Obj, index)).ToList();
                var first = decoded[0];
                var merged = decoded.SelectMany(d => d.Children ?? []).Distinct().Order().ToList();
                node = new GraphNode(at, first.Type, first.Kind, BankNames(copies, index), first.Parent,
                    merged.Count > 0 ? merged : null, first.Sound, first.Sources,
                    MergeSwitch(decoded.Select(d => d.Switch)), MergeLayers(decoded.Select(d => d.Layers)), first.Note);
                nodes[at] = node;
            }
            AddMedia(node, media);
            foreach (var c in node.Children ?? [])
            {
                stack.Push(c);
            }
        }
    }

    private static void AddMedia(GraphNode node, SortedSet<uint> media)
    {
        if (node.Sound is not null)
        {
            media.Add(node.Sound.Media);
        }
        foreach (var s in node.Sources ?? [])
        {
            media.Add(s.Media);
        }
    }

    private static SwitchInfo? MergeSwitch(IEnumerable<SwitchInfo?> copies)
    {
        var all = copies.Where(s => s is not null).Select(s => s!).ToList();
        if (all.Count <= 1)
        {
            return all.FirstOrDefault();
        }
        var cases = all.SelectMany(s => s.Cases).GroupBy(c => c.Value)
            .Select(g => new SwitchCase(g.Key, g.SelectMany(c => c.Children).Distinct().Order().ToList())).ToList();
        return all[0] with { Cases = cases };
    }

    private static IReadOnlyList<BlendLayer>? MergeLayers(IEnumerable<IReadOnlyList<BlendLayer>?> copies)
    {
        var all = copies.Where(l => l is not null).SelectMany(l => l!).ToList();
        if (all.Count == 0)
        {
            return null;
        }
        return all.GroupBy(l => l.Layer).Select(g => g.First() with
        {
            Children = g.SelectMany(l => l.Children).GroupBy(c => c.Child).Select(c => c.First()).ToList(),
        }).ToList();
    }

    private static void WriteJson<T>(string outFile, T value)
    {
        var full = Path.GetFullPath(outFile);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        using var fs = File.Create(full);
        JsonSerializer.Serialize(fs, value, BankJson);
    }

    private static string StreamName(byte s) => s switch { 0 => "bank", 1 => "prefetch", 2 => "streamed", _ => $"type {s}" };

    private static SoundMedia MediaAt(byte[] b, int at)
        => new(WwiseBank.U32(b, at + 5), StreamName(b[at + 4]), $"0x{WwiseBank.U32(b, at):x}", WwiseBank.U32(b, at + 9));

    private static string? ActionName(int kind) => (kind >> 8) switch
    {
        0x01 => "stop",
        0x04 => "play",
        0x12 => "set state",
        0x19 => "set switch",
        _ => null,
    };

    /// <summary>One object read into a plain record; a layout that does not fit is reported in its note.</summary>
    private static BankObject Decode(WwiseBank.Obj o, BankIndex index)
    {
        var b = o.Body;
        var kind = WwiseBank.KindOf(o.Type);
        var obj = new BankObject(o.Id, o.Type, kind, b.Length + 4);
        try
        {
            switch (o.Type)
            {
                case 3:
                {
                    int type = WwiseBank.U16(b, 0);
                    var name = ActionName(type);
                    var sets = name is "set state" or "set switch";
                    return obj with
                    {
                        Action = new ActionInfo(o.Id, type, name, WwiseBank.U32(b, 2), b[6] != 0,
                            sets ? WwiseBank.U32(b, b.Length - 8) : null, sets ? WwiseBank.U32(b, b.Length - 4) : null),
                    };
                }
                case 4:
                    return obj with { Actions = ActionIds(b).ToList() };
                case 2:
                {
                    var end = WwiseBank.ReadParent(b, WwiseBank.BaseStart(2, b), out var bus, out var parent);
                    _ = end;
                    return obj with { Sound = MediaAt(b, 0), Parent = parent, Bus = bus != 0 ? bus : null };
                }
                case 11:
                {
                    var count = (int)WwiseBank.U32(b, 1);
                    var sources = Enumerable.Range(0, count).Select(i => MediaAt(b, 5 + 14 * i)).ToList();
                    return obj with { Sources = sources, Note = "A music track's parent is given by its music segment's children." };
                }
                case 5 or 6 or 7 or 9 or 10 or 12 or 13:
                {
                    var end = WwiseBank.ReadParent(b, WwiseBank.BaseStart(o.Type, b), out var bus, out var parent);
                    var at = WwiseBank.FindChildren(o.Type, b, end, index.TypeOf, out var children);
                    obj = obj with { Parent = parent, Bus = bus != 0 ? bus : null, Children = at >= 0 ? children : null };
                    if (at < 0)
                    {
                        return obj;
                    }
                    var after = at + 4 + 4 * children.Length;
                    return o.Type switch
                    {
                        6 => obj with { Switch = ReadSwitch(b, at, after) },
                        9 => obj with { Layers = ReadLayers(b, after) },
                        12 => obj with { Note = "A music switch's decision tree is not read yet: its children are listed." },
                        _ => obj,
                    };
                }
                default:
                    return obj;
            }
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or ArgumentException)
        {
            return obj with { Note = $"Could not read this object's layout ({b.Length + 4} bytes)." };
        }
    }

    /// <summary>A switch container: the group it follows sits in the 10 bytes before the children list; after
    /// the list come the values, each with the children it plays.</summary>
    private static SwitchInfo ReadSwitch(byte[] b, int at, int after)
    {
        var follows = b[at - 10] switch { 0 => "switch", 1 => "state", var t => $"type {t}" };
        var group = WwiseBank.U32(b, at - 9);
        var fallback = WwiseBank.U32(b, at - 5);
        var count = (int)WwiseBank.U32(b, after);
        var p = after + 4;
        var cases = new List<SwitchCase>();
        for (var i = 0; i < count; i++)
        {
            var value = WwiseBank.U32(b, p);
            var n = (int)WwiseBank.U32(b, p + 4);
            cases.Add(new SwitchCase(value, Enumerable.Range(0, n).Select(k => WwiseBank.U32(b, p + 8 + 4 * k)).ToList()));
            p += 8 + 4 * n;
        }
        return new SwitchInfo(follows, group, fallback, cases);
    }

    /// <summary>A blend container's layers, after its children: each layer's own parameter curves are skipped,
    /// then the game parameter it follows and each child's curve over it.</summary>
    private static List<BlendLayer> ReadLayers(byte[] b, int at)
    {
        var count = (int)WwiseBank.U32(b, at);
        var p = at + 4;
        var layers = new List<BlendLayer>();
        for (var i = 0; i < count; i++)
        {
            var layer = WwiseBank.U32(b, p);
            int own = WwiseBank.U16(b, p + 4);
            p += 6;
            for (var r = 0; r < own; r++)
            {
                p += 6;
                while ((b[p] & 0x80) != 0)
                {
                    p++;
                }
                p += 6;
                p += 2 + 12 * WwiseBank.U16(b, p);
            }
            var parameter = WwiseBank.U32(b, p);
            int parameterType = b[p + 4];
            var n = (int)WwiseBank.U32(b, p + 5);
            p += 9;
            var children = new List<BlendChild>();
            for (var c = 0; c < n; c++)
            {
                var child = WwiseBank.U32(b, p);
                var points = (int)WwiseBank.U32(b, p + 4);
                var curve = Enumerable.Range(0, points)
                    .Select(k => new CurvePoint(WwiseBank.F32(b, p + 8 + 12 * k), WwiseBank.F32(b, p + 12 + 12 * k), WwiseBank.U32(b, p + 16 + 12 * k)))
                    .ToList();
                children.Add(new BlendChild(child, curve));
                p += 8 + 12 * points;
            }
            layers.Add(new BlendLayer(layer, parameter, parameterType, children));
        }
        return layers;
    }
}
