using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Types;

namespace REDbridge;

/// <summary>
/// Edits of the game's own sectors in place, through ArchiveXL's <c>streaming: sectors:</c>: parts of
/// a node removed (copies of an instanced mesh, actors of a collision node) and nodes changed (moved,
/// turned, scaled, given another resource, appearance or record, their copies and actors moved).
/// The format is ArchiveXL's (its WorldStreaming extension, read from its MIT source at 1.29.1):
/// each edit names a node-data entry and its node's class, under the sector's entry count, and a part
/// under its node's part count, so ArchiveXL applies nothing to a sector or node that has changed.
///
/// Places are world places, as sector.nodes gives them. Checked on game 2.51's own sectors
/// (2026-12-14): every instanced mesh entry stands at the origin, so its copies' places in the buffer
/// are world places (they are still written relative to the entry, as sector.nodes reads them);
/// collision actors are kept at world places; a destructible's copies are kept relative to their
/// entry, and ArchiveXL turns the world place it is given into that.
/// </summary>
public sealed partial class BridgeApi
{
    /// <summary>A new place for one copy or actor: any of position, orientation (a quaternion) and scale, in the world.</summary>
    public sealed class PartPlace
    {
        public int? Index { get; set; }
        public float[]? Position { get; set; }
        public float[]? Orientation { get; set; }
        public float[]? Scale { get; set; }
    }

    /// <summary>
    /// A node-data entry of the game's own sectors to change in place. <see cref="Sector"/>,
    /// <see cref="Index"/>, <see cref="Kind"/> and <see cref="Hash"/> name it as a removal does. Any of:
    /// <see cref="Position"/>, <see cref="Orientation"/>, <see cref="Scale"/> (the entry's new world
    /// place; scale 0 hides it), <see cref="Resource"/> (another mesh, entity template, material or
    /// effect), <see cref="Appearance"/>, <see cref="Record"/> (a population spawner's TweakDB record),
    /// <see cref="Instances"/> (new places for copies of an instanced mesh or instanced destructible
    /// mesh) and <see cref="Actors"/> (new places for a collision node's actors; no scale). A moved
    /// entity's proxy meshes move with it unless <see cref="Proxies"/> is false.
    /// </summary>
    public sealed class SectorChange
    {
        public string Sector { get; set; } = "";
        public int? Index { get; set; }
        public string Kind { get; set; } = "";
        public JsonElement? Hash { get; set; }
        public float[]? Position { get; set; }
        public float[]? Orientation { get; set; }
        public float[]? Scale { get; set; }
        public string? Resource { get; set; }
        public string? Appearance { get; set; }
        public string? Record { get; set; }
        public List<PartPlace>? Instances { get; set; }
        public List<PartPlace>? Actors { get; set; }
        public bool? Proxies { get; set; }
    }

    /// <summary>
    /// A changed entry: its sector, index, node, class and global id, what changed (<c>position</c>,
    /// <c>orientation</c>, <c>scale</c>, <c>resource</c>, <c>appearance</c>, <c>record</c>,
    /// <c>instances</c>, <c>actors</c>), the copies or actors moved, and for a proxy mesh moved with
    /// its entity, <see cref="ProxyOf"/>.
    /// </summary>
    public sealed record ChangedNode(
        string Sector,
        int Index,
        int Node,
        string Kind,
        string? Id,
        IReadOnlyList<string> What,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<int>? Instances = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<int>? Actors = null,
        ProxyOwner? ProxyOf = null);

    /// <summary>One node-data entry's deletion: the whole entry, or some of its parts.</summary>
    private sealed class EntryDeletion
    {
        public required string Type;
        public string? Part; // "instance" or "actor"; null for the whole entry
        public int Expected;
        public SortedSet<int> Parts = [];
    }

    /// <summary>One node-data entry's mutation.</summary>
    private sealed class EntryMutation
    {
        public required string Type;
        public float[]? Position, Orientation, Scale;
        public string? Resource, Appearance, Record;
        public string? Part;
        public int Expected;
        public SortedDictionary<int, (float[]? Position, float[]? Orientation, float[]? Scale)> Parts = [];
    }

    /// <summary>A game sector's edits: its entry count and the deletions and mutations per entry.</summary>
    private sealed class SectorEdits(string path, int expectedNodes)
    {
        public string Path { get; } = path;
        public int ExpectedNodes { get; } = expectedNodes;
        public SortedDictionary<int, EntryDeletion> Deletions { get; } = [];
        public SortedDictionary<int, EntryMutation> Mutations { get; } = [];
    }

    // The classes ArchiveXL gives a new resource, appearance or record (its WorldStreaming extension).
    private static bool TakesResource(worldNode n) => n is worldMeshNode or worldInstancedMeshNode or worldCookedStaticMeshNode
        or worldCookedStaticDecalNode or worldCookedGenericProxyMeshNode or worldCookedAcousticSectorNode or worldEntityNode
        or worldEffectNode or worldStaticDecalNode or worldPhysicalDestructionNode or worldStaticOccluderMeshNode
        or worldInstancedOccluderNode or worldFoliageNode or worldTerrainMeshNode;

    private static bool TakesAppearance(worldNode n) => n is worldMeshNode or worldInstancedMeshNode or worldCookedStaticMeshNode
        or worldCookedGenericProxyMeshNode or worldEntityNode or worldPopulationSpawnerNode or worldPhysicalDestructionNode or worldFoliageNode;

    /// <summary>
    /// The parts an entry's node keeps for ArchiveXL's part edits, and how many the entry has, as
    /// ArchiveXL counts them: an instanced mesh's copies in the entry's transform range, an instanced
    /// destructible mesh's copies, a collision node's actors (a cooked one's in the entry's inner node).
    /// Null when the node has no such parts.
    /// </summary>
    private static (string Part, int Count)? PartsOf(worldNode node, worldCompiledNodeInstanceSetupInfo e)
    {
        var inner = e.InstanceIndex == uint.MaxValue ? -1 : (int)(uint)e.InstanceIndex;
        switch (node)
        {
            case worldInstancedMeshNode im when im.Buffer.Data is worldInstancedMeshNodeBuffer buffer:
                return inner >= 0 && inner < buffer.TransformRanges.Count ? ("instance", (int)buffer.TransformRanges[inner].TransformCount) : ("instance", 0);
            case worldInstancedDestructibleMeshNode idm:
                return ("instance", idm.InstanceTransforms.Count);
            case worldCookedCollisionNode cc when cc.Buffer.Data is worldCookedCollisionInfoBuffer infos:
                return inner >= 0 && inner < infos.CollisionNodeInfos.Count ? ("actor", (int)infos.CollisionNodeInfos[inner].NumActors) : ("actor", 0);
            case worldCollisionNode c:
                return ("actor", (int)c.NumActors);
            default:
                return null;
        }
    }

    /// <summary>The world places of a collision entry's actors, for sector.nodes.</summary>
    private static List<Placement>? ActorPlaces(worldNode node, worldCompiledNodeInstanceSetupInfo e)
    {
        var inner = e.InstanceIndex == uint.MaxValue ? -1 : (int)(uint)e.InstanceIndex;
        if (node is worldCookedCollisionNode cc && cc.CompiledData.Data is worldCookedCollisionNodeBuffer cooked && inner >= 0 && inner < cooked.CollisionNodes.Count)
        {
            return cooked.CollisionNodes[inner].Actors.Select(a => new Placement(
                [(float)a.Transform.Position.X, (float)a.Transform.Position.Y, (float)a.Transform.Position.Z],
                [a.Transform.Orientation.I, a.Transform.Orientation.J, a.Transform.Orientation.K, a.Transform.Orientation.R],
                [1, 1, 1])).ToList();
        }
        if (node is worldCollisionNode c && c.CompiledData.Data is CollisionBuffer plain)
        {
            return plain.Actors.Select(a => new Placement(
                [(float)a.Position.X, (float)a.Position.Y, (float)a.Position.Z],
                [a.Orientation.I, a.Orientation.J, a.Orientation.K, a.Orientation.R],
                [a.Scale.X, a.Scale.Y, a.Scale.Z])).ToList();
        }
        return null;
    }

    private static SectorEdits EditsFor(Dictionary<string, SectorEdits> edits, RemovalSector s)
    {
        if (!edits.TryGetValue(s.Path, out var e))
        {
            edits[s.Path] = e = new SectorEdits(s.Path, s.Entries!.Count);
        }
        return e;
    }

    private static string? CheckVector(float[]? v, int length, string name)
    {
        if (v is null)
        {
            return null;
        }
        if (v.Length != length || v.Any(x => !float.IsFinite(x)))
        {
            return $"{name} needs {length} finite numbers";
        }
        return null;
    }

    private static float[]? Normalized(float[]? q)
    {
        if (q is null)
        {
            return null;
        }
        var n = MathF.Sqrt(q[0] * q[0] + q[1] * q[1] + q[2] * q[2] + q[3] * q[3]);
        return n < 1e-6f ? null : [q[0] / n, q[1] / n, q[2] / n, q[3] / n];
    }

    private static float[] Conjugate(float[] q) => [-q[0], -q[1], -q[2], q[3]];

    /// <summary>A world place made relative to a parent: the inverse of Compose.</summary>
    private static Placement Relative(Placement parent, Placement world)
    {
        var inv = Conjugate(parent.Rotation);
        var (x, y, z) = Rotate(world.Position[0] - parent.Position[0], world.Position[1] - parent.Position[1], world.Position[2] - parent.Position[2], inv);
        static float Div(float a, float b) => b == 0 ? 0 : a / b;
        return new Placement(
            [Div(x, parent.Scale[0]), Div(y, parent.Scale[1]), Div(z, parent.Scale[2])],
            Multiply(inv, world.Rotation),
            [Div(world.Scale[0], parent.Scale[0]), Div(world.Scale[1], parent.Scale[1]), Div(world.Scale[2], parent.Scale[2])]);
    }

    /// <summary>
    /// Checks each change against its sector (as removals are checked) and adds the mutations to
    /// <paramref name="edits"/>. An entry the same bake removes whole is not changed. A moved entity's
    /// proxy meshes are moved by the same turn and shift.
    /// </summary>
    private (List<ChangedNode> Changed, List<RefusedRemoval> Refused) CheckChanges(List<SectorChange> asked, ModFiles mods, Dictionary<string, RemovalSector> seen, Dictionary<string, SectorEdits> edits, List<string> warnings)
    {
        var changed = new List<ChangedNode>();
        var refused = new List<RefusedRemoval>();
        var owners = new List<(string Sector, int Index, ulong Id, Placement Old, Placement New, bool Quest)>();
        var gameLoaded = _host.GameDir is not null;

        foreach (var c in asked)
        {
            if (string.IsNullOrWhiteSpace(c.Sector))
            {
                refused.Add(new RefusedRemoval(c.Sector ?? "", c.Index, "needs the sector's path"));
                continue;
            }
            var s = ReadForRemoval(c.Sector, mods, seen);
            if (s.Why is not null)
            {
                refused.Add(new RefusedRemoval(s.Path, c.Index, s.Why));
                continue;
            }
            if (c.Index is not int index)
            {
                refused.Add(new RefusedRemoval(s.Path, null, "needs the node-data entry's index (sector.nodes' index)"));
                continue;
            }
            var count = s.Entries!.Count;
            if (index < 0 || index >= count)
            {
                refused.Add(new RefusedRemoval(s.Path, index, $"the sector has {count} node-data entries, so there is no entry {index}"));
                continue;
            }
            if (string.IsNullOrWhiteSpace(c.Kind))
            {
                refused.Add(new RefusedRemoval(s.Path, index, "needs the kind, the class of the node the entry places"));
                continue;
            }
            var e = s.Entries[index];
            var nodeIndex = (int)(ulong)e.NodeIdx;
            var kind = NodeKind(s, nodeIndex);
            var want = c.Kind.StartsWith("world", StringComparison.Ordinal) ? c.Kind : "world" + char.ToUpperInvariant(c.Kind[0]) + c.Kind[1..];
            if (!string.Equals(kind, want, StringComparison.OrdinalIgnoreCase))
            {
                refused.Add(new RefusedRemoval(s.Path, index, $"entry {index} places node {nodeIndex}, a {kind}, not a {want}"));
                continue;
            }
            var id = (ulong)e.GlobalNodeId.Hash;
            if (c.Hash is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } hashJson)
            {
                if (!TryNodeHash(hashJson, out var hash))
                {
                    refused.Add(new RefusedRemoval(s.Path, index, $"hash {hashJson.GetRawText()} is not a number (decimal, or hex with 0x)"));
                    continue;
                }
                if (hash != 0 && hash != id)
                {
                    var have = id == 0 ? "it has no id" : $"its id is {id.ToString(CultureInfo.InvariantCulture)}";
                    refused.Add(new RefusedRemoval(s.Path, index, $"entry {index} does not have the id {hash}: {have}"));
                    continue;
                }
            }
            var node = (worldNode)s.Sector!.Nodes[nodeIndex].GetValue()!;
            var why = CheckVector(c.Position, 3, "position") ?? CheckVector(c.Orientation, 4, "orientation") ?? CheckVector(c.Scale, 3, "scale");
            if (why is null && c.Orientation is not null && Normalized(c.Orientation) is null)
            {
                why = "orientation is not a rotation (all zero)";
            }
            if (why is null && c.Resource is not null && !TakesResource(node))
            {
                why = $"a {kind}'s resource cannot be changed (ArchiveXL changes it on meshes, entities, decals, effects, occluders, foliage and terrain)";
            }
            if (why is null && c.Resource is not null && string.IsNullOrWhiteSpace(c.Resource))
            {
                why = "resource is empty";
            }
            if (why is null && c.Appearance is not null && !TakesAppearance(node))
            {
                why = $"a {kind}'s appearance cannot be changed (ArchiveXL changes it on meshes, entities, spawners, destruction nodes and foliage)";
            }
            if (why is null && c.Record is not null && node is not worldPopulationSpawnerNode)
            {
                why = $"only a population spawner (worldPopulationSpawnerNode) takes a record, not a {kind}";
            }
            if (why is null && c.Instances is { Count: > 0 } && c.Actors is { Count: > 0 })
            {
                why = "give instances or actors, not both";
            }
            var partList = c.Instances is { Count: > 0 } ? c.Instances : c.Actors is { Count: > 0 } ? c.Actors : null;
            var partWord = c.Instances is { Count: > 0 } ? "instance" : "actor";
            var parts = PartsOf(node, e);
            if (why is null && partList is not null)
            {
                if (parts is not { } p || p.Part != partWord)
                {
                    why = parts is null ? $"a {kind} has no {partWord}s to move" : $"a {kind} has {parts.Value.Part}s, not {partWord}s";
                }
                else
                {
                    foreach (var pp in partList)
                    {
                        if (pp.Index is not int pi)
                        {
                            why = $"each {partWord} needs its index";
                            break;
                        }
                        why = pi < 0 || pi >= p.Count ? $"entry {index} has {p.Count} {partWord}s, so there is no {partWord} {pi}"
                            : pp.Position is null && pp.Orientation is null && pp.Scale is null ? $"{partWord} {pi}: give a position, orientation or scale"
                            : CheckVector(pp.Position, 3, $"{partWord} {pi}'s position") ?? CheckVector(pp.Orientation, 4, $"{partWord} {pi}'s orientation") ?? CheckVector(pp.Scale, 3, $"{partWord} {pi}'s scale");
                        if (why is null && pp.Scale is not null && (partWord == "actor" || node is worldInstancedDestructibleMeshNode))
                        {
                            why = $"{partWord} {pi}: ArchiveXL does not scale {(partWord == "actor" ? "collision actors" : "a destructible mesh's copies")}";
                        }
                        if (why is null && pp.Orientation is not null && Normalized(pp.Orientation) is null)
                        {
                            why = $"{partWord} {pi}'s orientation is not a rotation (all zero)";
                        }
                        if (why is not null)
                        {
                            break;
                        }
                    }
                    if (why is null && partList.Select(x => x.Index).Distinct().Count() != partList.Count)
                    {
                        why = $"an {partWord} is listed twice";
                    }
                }
            }
            if (why is null && c.Position is null && c.Orientation is null && c.Scale is null && c.Resource is null && c.Appearance is null && c.Record is null && partList is null)
            {
                why = "nothing to change: give a position, orientation, scale, resource, appearance, record, instances or actors";
            }
            if (why is not null)
            {
                refused.Add(new RefusedRemoval(s.Path, index, why));
                continue;
            }
            var se = EditsFor(edits, s);
            if (se.Deletions.TryGetValue(index, out var del) && del.Part is null)
            {
                refused.Add(new RefusedRemoval(s.Path, index, $"entry {index} is removed in this bake"));
                continue;
            }
            if (se.Mutations.ContainsKey(index))
            {
                refused.Add(new RefusedRemoval(s.Path, index, $"entry {index} is in changes twice: give one change per entry"));
                continue;
            }

            var m = new EntryMutation { Type = kind, Position = c.Position, Orientation = Normalized(c.Orientation), Scale = c.Scale, Resource = c.Resource?.Trim().Replace('/', '\\'), Appearance = c.Appearance, Record = c.Record?.Trim() };
            var what = new List<string>();
            if (m.Position is not null) what.Add("position");
            if (m.Orientation is not null) what.Add("orientation");
            if (m.Scale is not null) what.Add("scale");
            if (m.Resource is not null) what.Add("resource");
            if (m.Appearance is not null) what.Add("appearance");
            if (m.Record is not null) what.Add("record");
            var entry = PlacementOf(e);
            if (partList is not null)
            {
                m.Part = partWord;
                m.Expected = parts!.Value.Count;
                what.Add(partWord + "s");
                List<Placement>? current = node is worldInstancedDestructibleMeshNode idm
                    ? idm.InstanceTransforms.Select(t => Compose(entry, new Placement([t.Position.X, t.Position.Y, t.Position.Z], [t.Orientation.I, t.Orientation.J, t.Orientation.K, t.Orientation.R], [1, 1, 1]))).ToList()
                    : null;
                foreach (var pp in partList)
                {
                    var pi = pp.Index!.Value;
                    var pos = pp.Position;
                    var ori = Normalized(pp.Orientation);
                    var scale = pp.Scale;
                    if (node is worldInstancedMeshNode)
                    {
                        // Kept relative to the entry, as sector.nodes reads them (the game's entries stand at the origin).
                        var placeNow = Relative(entry, new Placement(pos ?? [0, 0, 0], ori ?? [0, 0, 0, 1], scale ?? [1, 1, 1]));
                        pos = pos is null ? null : placeNow.Position;
                        ori = ori is null ? null : Normalized(placeNow.Rotation);
                        scale = scale is null ? null : placeNow.Scale;
                    }
                    else if (current is not null && pi < current.Count)
                    {
                        // ArchiveXL starts a destructible copy's new place from the entry's: give it both parts.
                        pos ??= current[pi].Position;
                        ori ??= current[pi].Rotation;
                    }
                    m.Parts[pi] = (pos, ori, scale);
                }
            }
            se.Mutations[index] = m;
            if (se.Deletions.TryGetValue(index, out var partDel))
            {
                foreach (var gone in partDel.Parts.Where(m.Parts.ContainsKey))
                {
                    warnings.Add($"{s.Path}: entry {index}'s {partDel.Part} {gone} is both moved and removed; it is removed");
                }
            }
            changed.Add(new ChangedNode(s.Path, index, nodeIndex, kind, id == 0 ? null : id.ToString(CultureInfo.InvariantCulture), what,
                m.Part == "instance" ? m.Parts.Keys.ToList() : null, m.Part == "actor" ? m.Parts.Keys.ToList() : null));
            if (gameLoaded && !mods.Has(m.Resource ?? "") && m.Resource is not null && !_host.Archives.Lookup(m.Resource).HasValue)
            {
                warnings.Add($"{s.Path}: entry {index}'s new resource '{m.Resource}' is not in the game's archives{(mods.IsEmpty ? "" : $" nor in {mods.Where}")}; the game needs the mod that has it");
            }
            if (node is worldEntityNode && id != 0 && c.Proxies != false)
            {
                if (m.Position is not null || m.Orientation is not null)
                {
                    var moved = new Placement(m.Position ?? entry.Position, m.Orientation ?? entry.Rotation, entry.Scale);
                    owners.Add((s.Path, index, id, entry, moved, s.Sector.Category == Enums.worldStreamingSectorCategory.Quest));
                }
                if (m.Resource is not null || m.Appearance is not null || m.Scale is not null)
                {
                    warnings.Add($"{s.Path}: entry {index}'s proxy meshes, which the game shows from far, keep the entity's old {(m.Scale is not null ? "size" : "look")}");
                }
            }
        }

        // A moved entity's proxy meshes move by the same turn and shift, about the entity.
        if (owners.Count > 0)
        {
            foreach (var (o, px) in EntityProxies(owners.Select(x => (x.Sector, x.Index, x.Id, x.Old.Position, x.Quest)).ToList(), mods, seen, warnings))
            {
                var owner = owners[o];
                var ps = ReadForRemoval(px.Sector, mods, seen);
                var se = EditsFor(edits, ps);
                if (se.Deletions.TryGetValue(px.Entry, out var gone) && gone.Part is null)
                {
                    continue;
                }
                if (se.Mutations.ContainsKey(px.Entry))
                {
                    warnings.Add($"{ps.Path}: entry {px.Entry}, a proxy of {owner.Sector} entry {owner.Index}, is changed already; not moved with its entity");
                    continue;
                }
                var place = PlacementOf(ps.Entries![px.Entry]);
                var turn = Multiply(owner.New.Rotation, Conjugate(owner.Old.Rotation));
                var (x, y, z) = Rotate(place.Position[0] - owner.Old.Position[0], place.Position[1] - owner.Old.Position[1], place.Position[2] - owner.Old.Position[2], turn);
                se.Mutations[px.Entry] = new EntryMutation
                {
                    Type = nameof(worldEntityProxyMeshNode),
                    Position = [x + owner.New.Position[0], y + owner.New.Position[1], z + owner.New.Position[2]],
                    Orientation = Normalized(Multiply(turn, place.Rotation)),
                };
                changed.Add(new ChangedNode(ps.Path, px.Entry, px.Node, nameof(worldEntityProxyMeshNode), px.Id == 0 ? null : px.Id.ToString(CultureInfo.InvariantCulture),
                    ["position", "orientation"], ProxyOf: new ProxyOwner(owner.Sector, owner.Index)));
            }
        }
        return (changed, refused);
    }

    private static string Num(float f) => f.ToString("R", CultureInfo.InvariantCulture);

    private static string Vec(float[] v, bool w = false) =>
        "[" + string.Join(", ", v.Select(Num)) + (w ? ", 0" : "") + "]";

    /// <summary>A YAML single-quoted text: backslashes as they are, a quote doubled.</summary>
    private static string Quoted(string s) => "'" + s.Replace("'", "''") + "'";

    /// <summary>
    /// The .xl: the scene's block under <c>streaming: blocks:</c>, and ArchiveXL's node mutations and
    /// deletions per game sector under <c>streaming: sectors:</c> (issue #18; parts and changes, step 3
    /// of the NCWE review). Positions are written with four parts, as older ArchiveXL needed for parts.
    /// </summary>
    private static string XlFor(string name, string? blockPath, IReadOnlyCollection<SectorEdits> sectors)
    {
        var sb = new StringBuilder();
        sb.Append(XlMark).Append($" for the EDGEbuilder scene \"{name}\".\n");
        if (blockPath is not null)
        {
            sb.Append("# ArchiveXL merges this streaming block into the world's, so the sector it names streams in.\n");
        }
        if (sectors.Count > 0)
        {
            sb.Append("# ArchiveXL changes and removes the listed node-data entries of the game's sectors, only while each sector has expectedNodes entries\n");
            sb.Append("# and each node is of the type given (and has the instances or actors expected).\n");
        }
        sb.Append("streaming:\n");
        if (blockPath is not null)
        {
            sb.Append("  blocks:\n");
            sb.Append($"    - {blockPath}\n");
        }
        if (sectors.Count > 0)
        {
            sb.Append("  sectors:\n");
            foreach (var s in sectors.OrderBy(x => x.Path, StringComparer.OrdinalIgnoreCase))
            {
                sb.Append($"    - path: {s.Path}\n");
                sb.Append($"      expectedNodes: {s.ExpectedNodes.ToString(CultureInfo.InvariantCulture)}\n");
                if (s.Mutations.Count > 0)
                {
                    sb.Append("      nodeMutations:\n");
                    foreach (var (index, m) in s.Mutations)
                    {
                        sb.Append($"        - index: {index.ToString(CultureInfo.InvariantCulture)}\n");
                        sb.Append($"          type: {m.Type}\n");
                        if (m.Position is not null) sb.Append($"          position: {Vec(m.Position, true)}\n");
                        if (m.Orientation is not null) sb.Append($"          orientation: {Vec(m.Orientation)}\n");
                        if (m.Scale is not null) sb.Append($"          scale: {Vec(m.Scale)}\n");
                        if (m.Resource is not null) sb.Append($"          resource: {Quoted(m.Resource)}\n");
                        if (m.Appearance is not null) sb.Append($"          appearance: {Quoted(m.Appearance)}\n");
                        if (m.Record is not null) sb.Append($"          recordID: {Quoted(m.Record)}\n");
                        if (m.Part is not null && m.Parts.Count > 0)
                        {
                            sb.Append($"          expected{(m.Part == "actor" ? "Actors" : "Instances")}: {m.Expected.ToString(CultureInfo.InvariantCulture)}\n");
                            sb.Append($"          {m.Part}Mutations:\n");
                            foreach (var (pi, (pos, ori, scale)) in m.Parts)
                            {
                                sb.Append($"            - index: {pi.ToString(CultureInfo.InvariantCulture)}\n");
                                if (pos is not null) sb.Append($"              position: {Vec(pos, true)}\n");
                                if (ori is not null) sb.Append($"              orientation: {Vec(ori)}\n");
                                if (scale is not null) sb.Append($"              scale: {Vec(scale)}\n");
                            }
                        }
                    }
                }
                if (s.Deletions.Count > 0)
                {
                    sb.Append("      nodeDeletions:\n");
                    foreach (var (index, d) in s.Deletions)
                    {
                        sb.Append($"        - index: {index.ToString(CultureInfo.InvariantCulture)}\n");
                        sb.Append($"          type: {d.Type}\n");
                        if (d.Part is not null)
                        {
                            sb.Append($"          expected{(d.Part == "actor" ? "Actors" : "Instances")}: {d.Expected.ToString(CultureInfo.InvariantCulture)}\n");
                            sb.Append($"          {d.Part}Deletions: [{string.Join(", ", d.Parts.Select(x => x.ToString(CultureInfo.InvariantCulture)))}]\n");
                        }
                    }
                }
            }
        }
        return sb.ToString();
    }
}
