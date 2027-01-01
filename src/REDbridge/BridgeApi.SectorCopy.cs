using System.Globalization;
using System.Reflection;
using WolvenKit.RED4.Types;

namespace REDbridge;

/// <summary>
/// Copies of the game's own nodes for sector.build (step 4 of the NCWE review): a scene object of
/// kind <c>copy</c> names a node-data entry of a game sector in <c>from</c>, and the bake places a
/// copy of what that entry places at the object's own transform, in the scene's new sector.
///
/// A plain node is copied whole (WolvenKit's deep copy), so it keeps every value the game gave it: an
/// entity's appearance and instance data, a light's colour and shape, a sound emitter's events.
/// Game 2.51 keeps most meshes and decals cooked, as inner nodes of one node that many entries share,
/// so a cooked mesh's inner node (and one copy of an instanced mesh) becomes a plain mesh node, and a
/// cooked decal's inner node a plain decal node, with the values the inner node keeps. Collision is
/// not copied: its cooked shapes point into the game's cooked collision data.
/// </summary>
public sealed partial class BridgeApi
{
    /// <summary>
    /// The game entry a <c>copy</c> object copies: named as a removal names one (<see cref="Sector"/>,
    /// <see cref="Index"/>, <see cref="Kind"/>, <see cref="Hash"/>), and for an instanced mesh or an
    /// instanced destructible mesh, which of its copies (<see cref="Instance"/>).
    /// </summary>
    public sealed class CopyFrom
    {
        public string Sector { get; set; } = "";
        public int? Index { get; set; }
        public string Kind { get; set; } = "";
        public System.Text.Json.JsonElement? Hash { get; set; }
        public int? Instance { get; set; }
    }

    /// <summary>
    /// A resolved copy: the new node, how its bounds are found (<c>mesh</c> or <c>entity</c> from
    /// <see cref="Resource"/>, <c>point</c>, <c>decal</c>), its node flags and streaming priority, and
    /// the streaming distances of the entry it copies.
    /// </summary>
    private sealed record CopySource(worldNode Node, string Bounds, string? Resource, Enums.ENodeFlags Flags, ulong Priority, float Streaming, float? Secondary, string SourceKind);

    private static bool IsPointNode(worldNode n) => n is worldStaticLightNode or worldStaticSoundEmitterNode or worldStaticParticleNode or worldEffectNode;

    /// <summary>
    /// Copies a cooked or instanced inner node's values onto a plain node: every property of the
    /// same name and type that holds a plain value (numbers, flags, names), and the inner node's
    /// <c>forcedAutoHideDistance</c> as a mesh node's <c>forceAutoHideDistance</c>.
    /// </summary>
    private static void CopyValues(object from, object to)
    {
        var target = to.GetType();
        foreach (var p in from.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!p.CanRead || p.GetIndexParameters().Length > 0)
            {
                continue;
            }
            var name = p.Name == "ForcedAutoHideDistance" && target.GetProperty("ForceAutoHideDistance") is not null && target.GetProperty("ForcedAutoHideDistance") is null
                ? "ForceAutoHideDistance" : p.Name;
            var q = target.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (q is null || !q.CanWrite || q.PropertyType != p.PropertyType || name is "Mesh" or "MeshAppearance" or "Material")
            {
                continue;
            }
            var t = p.PropertyType;
            var plain = t == typeof(CFloat) || t == typeof(CUInt8) || t == typeof(CUInt16) || t == typeof(CUInt32) || t == typeof(CBool) || t == typeof(CName)
                || (t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(CEnum<>) || t.GetGenericTypeDefinition() == typeof(CBitField<>)));
            if (plain && p.GetValue(from) is { } value)
            {
                q.SetValue(to, value);
            }
        }
    }

    private static string? PathOf(IRedRef r) => (ulong)r.DepotPath == 0 ? null : r.DepotPath.GetResolvedText() ?? ((ulong)r.DepotPath).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Reads the entry a copy object names and builds its node. Adds to <paramref name="errors"/> and
    /// answers null when the entry cannot be copied.
    /// </summary>
    private CopySource? ResolveCopy(SceneObject o, ModFiles mods, Dictionary<string, RemovalSector> seen, List<string> errors, List<string> warnings, string label)
    {
        var f = o.From;
        if (f is null || string.IsNullOrWhiteSpace(f.Sector) || f.Index is null || string.IsNullOrWhiteSpace(f.Kind))
        {
            errors.Add($"{label}: a copy needs from: {{ sector, index, kind }}, the game entry it copies (as sector.nodes gives it)");
            return null;
        }
        var s = ReadForRemoval(f.Sector, mods, seen);
        if (s.Why is not null)
        {
            errors.Add($"{label}: {s.Why}");
            return null;
        }
        var index = f.Index.Value;
        if (index < 0 || index >= s.Entries!.Count)
        {
            errors.Add($"{label}: {s.Path} has {s.Entries!.Count} node-data entries, so there is no entry {index}");
            return null;
        }
        var e = s.Entries[index];
        var nodeIndex = (int)(ulong)e.NodeIdx;
        var kind = NodeKind(s, nodeIndex);
        var want = f.Kind.StartsWith("world", StringComparison.Ordinal) ? f.Kind : "world" + char.ToUpperInvariant(f.Kind[0]) + f.Kind[1..];
        if (!string.Equals(kind, want, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"{label}: entry {index} of {s.Path} places a {kind}, not a {want}");
            return null;
        }
        if (f.Hash is { ValueKind: not System.Text.Json.JsonValueKind.Null and not System.Text.Json.JsonValueKind.Undefined } hashJson)
        {
            var id = (ulong)e.GlobalNodeId.Hash;
            if (!TryNodeHash(hashJson, out var hash))
            {
                errors.Add($"{label}: hash {hashJson.GetRawText()} is not a number (decimal, or hex with 0x)");
                return null;
            }
            if (hash != 0 && hash != id)
            {
                errors.Add($"{label}: entry {index} of {s.Path} does not have the id {hash}: {(id == 0 ? "it has no id" : $"its id is {id}")}");
                return null;
            }
        }
        var node = (worldNode)s.Sector!.Nodes[nodeIndex].GetValue()!;
        var inner = e.InstanceIndex == uint.MaxValue ? -1 : (int)(uint)e.InstanceIndex;
        // The entry's own streaming, for the copy unless the scene gives its own.
        var streaming = (float)e.StreamingDistance;
        float? secondary = e.SecondaryRefPointDistance < float.MaxValue ? e.SecondaryRefPointDistance : null;
        // A copy is never culled always, whatever its original's flags (some cooked entries carry that flag).
        var flags = (Enums.ENodeFlags)e.NodeFlags & ~Enums.ENodeFlags.FLAG_Culling_IsForceCulledAlways;
        var priority = (ulong)e.StreamingPriority;
        var mesh = NodeSetup["mesh"];

        switch (node)
        {
            case worldCookedCollisionNode or worldCollisionNode:
                errors.Add($"{label}: collision is not copied (its shapes point into the game's cooked collision data); give the copy props.collision \"box\", or add a collision object");
                return null;
            case worldCookedStaticMeshNode when InnerNodesOf((worldCookedNode)node) is { } list && inner >= 0 && inner < list.Count && list[inner] is worldCookedMeshInnerNode im:
            {
                var copy = new worldMeshNode
                {
                    Mesh = new CResourceAsyncReference<CMesh>(im.Mesh.DepotPath, InternalEnums.EImportFlags.Soft),
                    MeshAppearance = im.MeshAppearance,
                };
                CopyValues(im, copy);
                return new CopySource(copy, "mesh", PathOf(im.Mesh), mesh.Flags, mesh.Priority, streaming, secondary, kind);
            }
            case worldInstancedMeshNode inst when inst.Buffer.Data is worldInstancedMeshNodeBuffer buffer:
            {
                var k = Math.Max(0, inner);
                if (k >= buffer.InnerNodes.Count)
                {
                    errors.Add($"{label}: entry {index}'s instanced mesh could not be read");
                    return null;
                }
                var count = k < buffer.TransformRanges.Count ? (int)buffer.TransformRanges[k].TransformCount : 0;
                if (f.Instance is not int which || which < 0 || which >= count)
                {
                    errors.Add($"{label}: entry {index} places {count} copies of one mesh: give from.instance, 0 to {count - 1} (sector.nodes' instances), for the copy's look; its place is the object's transform");
                    return null;
                }
                var innerNode = buffer.InnerNodes[k];
                var copy = new worldMeshNode
                {
                    Mesh = new CResourceAsyncReference<CMesh>(innerNode.Mesh.DepotPath, InternalEnums.EImportFlags.Soft),
                    MeshAppearance = innerNode.MeshAppearance,
                };
                CopyValues(innerNode, copy);
                return new CopySource(copy, "mesh", PathOf(innerNode.Mesh), mesh.Flags, mesh.Priority, streaming, secondary, kind);
            }
            case worldCookedStaticDecalNode cd when cd.Buffer.Data is worldCookedStaticDecalNodeBuffer decals && inner >= 0 && inner < decals.InnerNodes.Count:
            {
                var d = decals.InnerNodes[inner];
                var copy = new worldStaticDecalNode
                {
                    Material = new CResourceAsyncReference<IMaterial>(d.Material.DepotPath, InternalEnums.EImportFlags.Soft),
                    IsStretchingEnabled = ((Enums.CookedStaticDecalNodeEntryData_EMiscFlags)d.Flags).HasFlag(Enums.CookedStaticDecalNodeEntryData_EMiscFlags.IsStretchingEnabled),
                    VerticalFlip = ((Enums.CookedStaticDecalNodeEntryData_EMiscFlags)d.Flags).HasFlag(Enums.CookedStaticDecalNodeEntryData_EMiscFlags.VerticalFlip),
                    HorizontalFlip = ((Enums.CookedStaticDecalNodeEntryData_EMiscFlags)d.Flags).HasFlag(Enums.CookedStaticDecalNodeEntryData_EMiscFlags.HorizontalFlip),
                    EnableNormalTreshold = ((Enums.CookedStaticDecalNodeEntryData_EMiscFlags)d.Flags).HasFlag(Enums.CookedStaticDecalNodeEntryData_EMiscFlags.EnableNormalTreshold),
                    ShouldCollectWithRayTracing = ((Enums.CookedStaticDecalNodeEntryData_EMiscFlags)d.Flags).HasFlag(Enums.CookedStaticDecalNodeEntryData_EMiscFlags.ShouldCollectWithRayTracing),
                };
                CopyValues(d, copy);
                var colour = d.DiffuseColorScaleIndex < decals.DiffuseColorScales.Count ? decals.DiffuseColorScales[d.DiffuseColorScaleIndex] : null;
                copy.DiffuseColorScale = colour is null ? new HDRColor { Red = 1, Green = 1, Blue = 1, Alpha = 1 } : new HDRColor { Red = colour.Red, Green = colour.Green, Blue = colour.Blue, Alpha = colour.Alpha };
                var decal = NodeSetup["decal"];
                return new CopySource(copy, "decal", PathOf(d.Material), decal.Flags, decal.Priority, streaming, secondary, kind);
            }
            case worldInstancedDestructibleMeshNode idm:
            {
                var count = idm.InstanceTransforms.Count;
                if (f.Instance is not int which || which < 0 || which >= count)
                {
                    errors.Add($"{label}: entry {index} places {count} copies of one mesh: give from.instance, 0 to {count - 1} (sector.nodes' instances); its place is the object's transform");
                    return null;
                }
                var copy = (worldInstancedDestructibleMeshNode)idm.DeepCopy();
                copy.InstanceTransforms = [new Transform { Position = new Vector4 { X = 0, Y = 0, Z = 0, W = 0 }, Orientation = new Quaternion { I = 0, J = 0, K = 0, R = 1 } }];
                return new CopySource(copy, "mesh", PathOf(idm.Mesh), flags, priority, streaming, secondary, kind);
            }
            case worldEntityNode ent:
            {
                var copy = (worldEntityNode)ent.DeepCopy();
                KeepPartNumbers(ent, copy);
                if (copy.InstanceData?.Chunk is not null)
                {
                    warnings.Add($"{label}: the entity keeps its original's instance data (a device's or door's own settings); whether a copied device works in the game is unverified");
                }
                return new CopySource(copy, "entity", PathOf(ent.EntityTemplate), flags, priority, streaming, secondary, kind);
            }
            case worldStaticLightNode or worldStaticSoundEmitterNode or worldStaticParticleNode or worldEffectNode:
                return new CopySource((worldNode)node.DeepCopy(), "point", null, flags, priority, streaming, secondary, kind);
            case worldStaticDecalNode sd:
                return new CopySource((worldNode)sd.DeepCopy(), "decal", PathOf(sd.Material), flags, priority, streaming, secondary, kind);
            case worldStaticOccluderMeshNode oc:
                return new CopySource((worldNode)oc.DeepCopy(), "mesh", PathOf(oc.Mesh), flags, priority, streaming, secondary, kind);
            case worldPhysicalDestructionNode pd:
                return new CopySource((worldNode)pd.DeepCopy(), "mesh", PathOf(pd.Mesh), flags, priority, streaming, secondary, kind);
            case worldMeshNode:
            {
                var copy = (worldNode)node.DeepCopy();
                var path = copy.GetType().GetProperty("Mesh")?.GetValue(copy) is IRedRef r ? PathOf(r) : null;
                return new CopySource(copy, "mesh", path, flags, priority, streaming, secondary, kind);
            }
            default:
                errors.Add($"{label}: a {kind} is not copied; copies are made of meshes (plain, cooked, instanced, destructible), entities, lights, sound emitters, particles, effects, decals and occluders");
                return null;
        }
    }

    /// <summary>
    /// Keeps the part numbers (CRUIDs) of a copied entity's instance data (#38). WolvenKit's package copy makes new
    /// chunks but leaves the table that gives each chunk its number behind, so the writer gave every chunk a new random
    /// one, and the game, which matches each chunk to a component of the template by that number, ignored them all.
    /// </summary>
    private static void KeepPartNumbers(worldEntityNode original, worldEntityNode copy)
    {
        if (original.InstanceData?.Chunk?.Buffer?.Data is not WolvenKit.RED4.Archive.Buffer.RedPackage from
            || copy.InstanceData?.Chunk?.Buffer?.Data is not WolvenKit.RED4.Archive.Buffer.RedPackage to
            || from.Chunks.Count != to.Chunks.Count)
        {
            return;
        }
        to.ChunkDictionary.Clear();
        for (var i = 0; i < from.Chunks.Count; i++)
        {
            if (from.ChunkDictionary.TryGetValue(from.Chunks[i], out var cruid))
            {
                to.ChunkDictionary[to.Chunks[i]] = cruid;
            }
        }
        to.CruidIndex = from.CruidIndex;
    }
}
