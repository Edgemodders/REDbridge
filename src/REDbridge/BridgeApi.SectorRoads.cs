// SPDX-License-Identifier: GPL-3.0-only
//
// Portions of this file are adapted from NCWE-CE (Night City World Editor), by the Open//77 team,
// https://github.com/Open2077/NCWE-CE at commit fc1c9a5f4f0d28c6af12d5a29169087966b39efb,
// src/NCWE.Core/Roads.cs (the curve through a road's points and its split into pieces with their
// frames), src/NCWE.Formats/RoadRigs.cs (reading a bendable mesh's rig) and src/NCWE.Core/CableBending.cs
// (a cable's frames), licensed GPL-3.0-only. Changed for REDbridge: written as the game's own cooked
// nodes of 2.51 (one node holding every piece, with the values 2.51's own roads and cables hold), with
// a deformed box from the template's section, and collision boxes along a road from scene props.
//
// REDbridge is free software: you can redistribute it and/or modify it under the terms of the GNU
// General Public License, version 3 only, as published by the Free Software Foundation. It is
// distributed WITHOUT ANY WARRANTY; see the LICENSE file.

using Matrix4x4 = System.Numerics.Matrix4x4;
using System.Text.Json;
using WolvenKit.RED4.Types;
using Vec3 = System.Numerics.Vector3;

namespace REDbridge;

/// <summary>
/// Roads and cables for sector.build (step 7 of the NCWE review, for EDGEmap): a <c>road</c> or
/// <c>cable</c> object names a mesh the game bends (<c>resource</c>) and a curve (<c>props.points</c>,
/// world places), and the bake lays the mesh along the curve in pieces of its own length, each bent
/// by one frame per bone of its rig.
///
/// Written as game 2.51 keeps its own (read on 2026-12-22 from 17 sectors with roads and 25 with
/// cables): one <c>worldCookedBendedMeshNode</c> holding every road piece of the scene and one
/// <c>worldCookedCableMeshNode</c> holding every cable piece, each piece an inner node with its frames
/// and deformed box, and a node-data entry of its own pointing at it (<c>instanceIndex</c>). Inner
/// nodes cast shadows always, are not road-flagged (<c>isBendedRoad</c> 0 on every one read), and road
/// pieces are left out of the rain map; frames keep 0, 0, 0, 1 in their last column; entries have
/// streaming priority 70. A road streams in at 250 m (the game's own reach up to 250); a cable at
/// pi times its piece's box diagonal, at least 27 m, as the game's do. EDGEmap's road spike (R2,
/// 2026-12-02) saw one cooked road node from a mod's sector bend as laid out on game 2.5; several
/// cooked road nodes in one sector broke apart there, so every piece goes into one node.
///
/// The game cooks no collision for its roads. A road gets collision boxes along its curve unless
/// <c>props.collision</c> is false: one box per frame span, as wide as the mesh, its top at the
/// curve, <c>collisionThickness</c> deep (0.5 m), of <c>collisionMaterial</c> (asphalt.physmat).
/// </summary>
public sealed partial class BridgeApi
{
    private const float RoadStreaming = 250f;
    private const ulong BendPriority = 70;

    private sealed record BendRig(int Bones, float Spacing, bool Cable, float Thickness)
    {
        public float Length => Spacing * (Bones - 1);
    }

    /// <summary>One piece: the frames are in the entry's space (unturned, at <see cref="Origin"/>); the box is too.</summary>
    private sealed record BendPiece(SceneObject Of, int Index, Vec3 Origin, Matrix4x4[] Frames, Bounds Box, float Length);

    private sealed record BendPlan(BendRig Rig, Bounds Template, List<BendPiece> Pieces);

    private static bool IsBendKind(string kind) => kind is "road" or "cable";

    /// <summary>A bendable mesh's rig: road pieces have bones RoadBone0..N along +Y, cables joint1..N
    /// along -X with the section scaled by the rig; null for a mesh rigged neither way.</summary>
    private static BendRig? RigOf(CMesh mesh)
    {
        var count = mesh.BoneNames.Count;
        if (count < 2 || mesh.BoneRigMatrices.Count != count)
        {
            return null;
        }
        float spacing = -(float)mesh.BoneRigMatrices[1].W.Y;
        if (spacing > .1f)
        {
            var road = true;
            for (var i = 0; i < count && road; i++)
            {
                var w = mesh.BoneRigMatrices[i].W;
                road = mesh.BoneNames[i].ToString() == "RoadBone" + i
                    && Math.Abs(-(float)w.Y - spacing * i) <= .02f && Math.Abs((float)w.X) <= .02f && Math.Abs((float)w.Z) <= .02f;
            }
            if (road)
            {
                return new BendRig(count, spacing, false, 1);
            }
        }
        float along = (float)mesh.BoneRigMatrices[0].X.X;
        if (!(along < -.1f))
        {
            return null;
        }
        spacing = (float)mesh.BoneRigMatrices[1].W.X / along;
        if (!(spacing > .1f))
        {
            return null;
        }
        for (var i = 0; i < count; i++)
        {
            var m = mesh.BoneRigMatrices[i];
            if (mesh.BoneNames[i].ToString() != "joint" + (i + 1)
                || Math.Abs((float)m.X.X - along) > 1e-3f || Math.Abs((float)m.W.X / along - spacing * i) > .02f * spacing
                || Math.Abs((float)m.W.Y) > .02f || Math.Abs((float)m.W.Z) > .02f)
            {
                return null;
            }
        }
        return new BendRig(count, spacing, true, -along);
    }

    private static List<Vec3>? PointsOf(SceneObject o, List<string> errors, string label)
    {
        if (o.Props?.TryGetValue("points", out var p) != true || p.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{label}: a {o.Kind} needs props.points, a list of at least two world places [x, y, z]");
            return null;
        }
        var points = new List<Vec3>();
        foreach (var e in p.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() != 3 || e.EnumerateArray().Any(v => v.ValueKind != JsonValueKind.Number))
            {
                errors.Add($"{label}: each of props.points is [x, y, z]");
                return null;
            }
            var v = e.EnumerateArray().Select(x => x.GetSingle()).ToArray();
            if (v.Any(x => !float.IsFinite(x)))
            {
                errors.Add($"{label}: props.points must be finite");
                return null;
            }
            points.Add(new Vec3(v[0], v[1], v[2]));
        }
        if (points.Count < 2)
        {
            errors.Add($"{label}: a {o.Kind} needs at least two points");
            return null;
        }
        return points;
    }

    /// <summary>Checks a road or cable and splits it into pieces; null (with an error) when it cannot be laid.</summary>
    private BendPlan? PlanBend(SceneObject o, ModFiles mods, bool canRead, List<string> errors, string label)
    {
        var points = PointsOf(o, errors, label);
        if (points is null || string.IsNullOrEmpty(o.Resource))
        {
            return null;
        }
        if (!canRead)
        {
            errors.Add($"{label}: a {o.Kind} reads its mesh's rig, and no game is loaded");
            return null;
        }
        CMesh mesh;
        try
        {
            mesh = ReadResource(o.Resource, mods).File.RootChunk as CMesh
                ?? throw new InvalidDataException("not a mesh");
        }
        catch (Exception e)
        {
            errors.Add($"{label}: '{o.Resource}' was not read ({e.Message})");
            return null;
        }
        var rig = RigOf(mesh);
        if (rig is null || rig.Cable != (o.Kind == "cable"))
        {
            errors.Add(o.Kind == "road"
                ? $"{label}: '{o.Resource}' is not a road piece the game bends (a mesh rigged with RoadBone0..N, such as base\\worlds\\03_night_city\\sectors\\_external\\road_meshes\\bended\\br_*.mesh)"
                : $"{label}: '{o.Resource}' is not a cable the game hangs (a tube rigged with joint1..N, from ...\\cables\\bended_cables\\)");
            return null;
        }
        var template = BoundsOf(mesh.BoundingBox) ?? new Bounds([-1, -1, -1], [1, 1, 1]);
        var bank = o.Kind == "road" ? Prop(o.Props ?? [], "banking", 0f) * MathF.PI / 180 : 0;
        var pieces = Pieces(o, points, rig, template, bank);
        if (pieces.Count == 0)
        {
            errors.Add($"{label}: the curve is shorter than half a metre");
        }
        return new BendPlan(rig, template, pieces);
    }

    /// <summary>The curve split into whole lengths of the mesh (stretched evenly to fit), one frame per bone.</summary>
    private static List<BendPiece> Pieces(SceneObject o, List<Vec3> points, BendRig rig, Bounds template, float bank)
    {
        var line = Sample(points);
        var arc = new float[line.Length];
        for (var i = 1; i < line.Length; i++)
        {
            arc[i] = arc[i - 1] + Vec3.Distance(line[i - 1], line[i]);
        }
        var total = arc[^1];
        var pieces = new List<BendPiece>();
        if (total < .5f)
        {
            return pieces;
        }
        var count = Math.Max(1, (int)MathF.Round(total / rig.Length));
        var length = total / count;
        for (var k = 0; k < count; k++)
        {
            var from = k * length;
            var origin = At(line, arc, from);
            var frames = new Matrix4x4[rig.Bones];
            var at = new Vec3[rig.Bones];
            var along = new Vec3[rig.Bones];
            for (var j = 0; j < rig.Bones; j++)
            {
                var s = from + length * j / (rig.Bones - 1);
                at[j] = At(line, arc, s);
                along[j] = Tangent(line, arc, s);
            }
            // A cable hangs in one plane: its left row is that plane's normal, the same at every joint, as
            // the game's own cables have it; a straight cable's is level.
            var left = Vec3.Zero;
            if (rig.Cable)
            {
                var chord = at[^1] - at[0];
                var level = Vec3.Cross(Vec3.UnitZ, chord);
                left = Vec3.Cross(at[rig.Bones / 2] - at[0], chord);
                if (left.LengthSquared() < 1e-6f * chord.LengthSquared() * chord.LengthSquared())
                {
                    left = level;
                }
                left = left.LengthSquared() < 1e-12f ? Vec3.UnitY : Vec3.Normalize(left);
                if (Vec3.Dot(left, level) < 0)
                {
                    left = -left;
                }
            }
            for (var j = 0; j < rig.Bones; j++)
            {
                var tangent = along[j];
                var w = at[j] - origin;
                if (rig.Cable)
                {
                    // Rows: against the way, down (against the way crossed with left), left, the point.
                    var against = -tangent;
                    var down = Vec3.Cross(against, left);
                    down = down.LengthSquared() < 1e-12f ? -Vec3.UnitZ : Vec3.Normalize(down);
                    frames[j] = new Matrix4x4(against.X, against.Y, against.Z, 0, down.X, down.Y, down.Z, 0, left.X, left.Y, left.Z, 0, w.X, w.Y, w.Z, 1);
                }
                else
                {
                    // Rows as game 2.51's own roads: right (along crossed with up, not made unit, so a
                    // slope keeps its section upright), along, up (straight up unless banked), the point.
                    var up = bank != 0 ? Vec3.Normalize(Vec3.Transform(Vec3.UnitZ, System.Numerics.Quaternion.CreateFromAxisAngle(tangent, bank))) : Vec3.UnitZ;
                    var right = Vec3.Cross(tangent, up);
                    frames[j] = new Matrix4x4(right.X, right.Y, right.Z, 0, tangent.X, tangent.Y, tangent.Z, 0, up.X, up.Y, up.Z, 0, w.X, w.Y, w.Z, 1);
                }
            }
            pieces.Add(new BendPiece(o, k, origin, frames, PieceBox(frames, template, rig), length));
        }
        return pieces;
    }

    /// <summary>The box around a piece: the mesh's section swept over its frames. A road's section is
    /// its width (template X) by its height (template Z); a cable's is its tube (template Y and Z).</summary>
    private static Bounds PieceBox(Matrix4x4[] frames, Bounds t, BendRig rig)
    {
        float[] min = [float.MaxValue, float.MaxValue, float.MaxValue], max = [float.MinValue, float.MinValue, float.MinValue];
        foreach (var f in frames)
        {
            var a = new Vec3(f.M11, f.M12, f.M13);
            var b = new Vec3(f.M21, f.M22, f.M23);
            var c = new Vec3(f.M31, f.M32, f.M33);
            var p = new Vec3(f.M41, f.M42, f.M43);
            for (var corner = 0; corner < 4; corner++)
            {
                Vec3 q;
                if (rig.Cable)
                {
                    var y = ((corner & 1) == 0 ? t.Min[1] : t.Max[1]) * rig.Thickness;
                    var z = ((corner & 2) == 0 ? t.Min[2] : t.Max[2]) * rig.Thickness;
                    q = p + b * y + c * z;
                }
                else
                {
                    var x = (corner & 1) == 0 ? t.Min[0] : t.Max[0];
                    var z = (corner & 2) == 0 ? t.Min[2] : t.Max[2];
                    q = p + a * x + c * z;
                }
                float[] v = [q.X, q.Y, q.Z];
                for (var k = 0; k < 3; k++)
                {
                    min[k] = Math.Min(min[k], v[k]);
                    max[k] = Math.Max(max[k], v[k]);
                }
            }
        }
        return new Bounds(min, max);
    }

    /// <summary>A road piece's collision: a box per frame span, as wide as the mesh, its top at the curve.</summary>
    private static (SceneObject Object, List<CollisionShapeSpec> Shapes) RoadCollision(BendPiece piece, Bounds template)
    {
        var p = piece.Of.Props ?? [];
        var thickness = Prop(p, "collisionThickness", 0.5f);
        var material = Prop(p, "collisionMaterial", "asphalt.physmat");
        var width = template.Max[0] - template.Min[0];
        var middle = (template.Max[0] + template.Min[0]) / 2;
        var shapes = new List<CollisionShapeSpec>();
        for (var j = 1; j < piece.Frames.Length; j++)
        {
            var f0 = piece.Frames[j - 1];
            var f1 = piece.Frames[j];
            var a = new Vec3(f0.M41, f0.M42, f0.M43);
            var b = new Vec3(f1.M41, f1.M42, f1.M43);
            var along = b - a;
            var span = along.Length();
            if (span < 1e-3f)
            {
                continue;
            }
            along /= span;
            var up = Vec3.Normalize(new Vec3(f0.M31 + f1.M31, f0.M32 + f1.M32, f0.M33 + f1.M33));
            var right = Vec3.Normalize(Vec3.Cross(along, up));
            up = Vec3.Cross(right, along);
            var centre = (a + b) / 2 + right * middle - up * (thickness / 2);
            var turn = System.Numerics.Quaternion.CreateFromRotationMatrix(new Matrix4x4(
                right.X, right.Y, right.Z, 0, along.X, along.Y, along.Z, 0, up.X, up.Y, up.Z, 0, 0, 0, 0, 1));
            // A little longer than its span, so neighbours meet on a turn.
            shapes.Add(new CollisionShapeSpec("box", [width, span + 0.1f, thickness], [centre.X, centre.Y, centre.Z], [turn.X, turn.Y, turn.Z, turn.W], material));
        }
        var o = new SceneObject
        {
            Id = $"{piece.Of.Id}#collision{piece.Index}",
            Kind = "collision",
            Ref = $"{piece.Of.Ref}#collision{piece.Index}",
            Transform = new SceneTransform { Position = [piece.Origin.X, piece.Origin.Y, piece.Origin.Z] },
            Props = new() { ["preset"] = JsonSerializer.SerializeToElement(Prop(p, "collisionPreset", DefaultCollisionPreset)) },
        };
        return (o, shapes);
    }

    /// <summary>The cooked node holding every piece of one kind, and an entry for each piece.</summary>
    private static (worldNode Node, List<worldCompiledNodeInstanceSetupInfo> Entries) BendNode(List<BendPiece> pieces, bool cable, int nodeIndex)
    {
        var data = new worldCookedBendedMeshNodeBuffer();
        var entries = new List<worldCompiledNodeInstanceSetupInfo>();
        foreach (var piece in pieces)
        {
            var index = data.InnerNodes.Count;
            worldCookedBendedMeshInnerNode inner = cable ? new WorldCookedCableMeshInnerNode() : new worldCookedBendedMeshInnerNode();
            inner.Mesh = new CResourceAsyncReference<CMesh>(piece.Of.Resource!, InternalEnums.EImportFlags.Soft);
            inner.MeshAppearance = string.IsNullOrEmpty(piece.Of.Appearance) ? "default" : piece.Of.Appearance;
            inner.DeformationDataStartIndex = (uint)data.DeformationData.Count;
            inner.DeformationDataCount = (uint)piece.Frames.Length;
            inner.Index = (ushort)index;
            inner.CastShadows = Enums.shadowsShadowCastingMode.Always;
            inner.CastLocalShadows = Enums.shadowsShadowCastingMode.Always;
            inner.RemoveFromRainMap = !cable;
            inner.IsBendedRoad = false;
            data.InnerNodes.Add(inner);
            foreach (var f in piece.Frames)
            {
                data.DeformationData.Add(new CMatrix
                {
                    X = new Vector4 { X = f.M11, Y = f.M12, Z = f.M13, W = f.M14 },
                    Y = new Vector4 { X = f.M21, Y = f.M22, Z = f.M23, W = f.M24 },
                    Z = new Vector4 { X = f.M31, Y = f.M32, Z = f.M33, W = f.M34 },
                    W = new Vector4 { X = f.M41, Y = f.M42, Z = f.M43, W = f.M44 },
                });
            }
            var b = piece.Box;
            data.DeformedBoxes.Add(new Box
            {
                Min = new Vector4 { X = b.Min[0], Y = b.Min[1], Z = b.Min[2], W = 1 },
                Max = new Vector4 { X = b.Max[0], Y = b.Max[1], Z = b.Max[2], W = 1 },
            });

            var o = piece.Origin;
            var diagonal = MathF.Sqrt(Enumerable.Range(0, 3).Sum(k => (b.Max[k] - b.Min[k]) * (b.Max[k] - b.Min[k])));
            var reach = piece.Of.Streaming?.Primary ?? (cable ? Math.Max(27f, MathF.PI * diagonal) : RoadStreaming);
            // A road streams from the middle of its box, as meshes do; a cable from its place, as the game's do.
            var refPoint = cable ? o : o + new Vec3((b.Min[0] + b.Max[0]) / 2, (b.Min[1] + b.Max[1]) / 2, (b.Min[2] + b.Max[2]) / 2);
            entries.Add(new worldCompiledNodeInstanceSetupInfo
            {
                Transform = new Transform
                {
                    Position = new Vector4 { X = o.X, Y = o.Y, Z = o.Z, W = 0 },
                    Orientation = new WolvenKit.RED4.Types.Quaternion { I = 0, J = 0, K = 0, R = 1 },
                },
                Scale = new WolvenKit.RED4.Types.Vector3 { X = 1, Y = 1, Z = 1 },
                SecondaryRefPointPosition = new WolvenKit.RED4.Types.Vector3 { X = refPoint.X, Y = refPoint.Y, Z = refPoint.Z },
                StreamingRefPoint = new WolvenKit.RED4.Types.Vector3 { X = refPoint.X, Y = refPoint.Y, Z = refPoint.Z },
                PreboostStreamingRefPoint = new WolvenKit.RED4.Types.Vector3 { X = o.X, Y = o.Y, Z = o.Z },
                PatchedNode = 0,
                GlobalNodeId = new worldGlobalNodeID { Hash = 0 },
                ProxyMeshId = new worldGlobalNodeID { Hash = 0 },
                ExternalInplaceResourceHash = new CResourceReference<worldCookedPrefabData>(0UL),
                NodeIdx = (ulong)nodeIndex,
                NodeFlags = NodeSetup[cable ? "cable" : "road"].Flags,
                StreamingPriority = BendPriority,
                TodvisMask = 0,
                SecondaryRefPointDistance = piece.Of.Streaming?.Secondary ?? float.MaxValue,
                StreamingDistance = reach,
                InstanceIndex = (uint)index,
                DataGroup = Enums.worldStreamingDataGroup.Base,
            });
        }
        worldCookedBendedMeshNode node = cable ? new worldCookedCableMeshNode() : new worldCookedBendedMeshNode();
        node.IsVisibleInGame = true;
        node.Buffer = new DataBuffer { Buffer = RedBuffer.CreateBuffer(0, []) };
        node.Buffer.Buffer.Data = data;
        return (node, entries);
    }

    // ---- The curve: a Catmull-Rom spline through the points (ends extended by reflection), sampled every 25 cm. ----

    private static Vec3[] Sample(List<Vec3> points, float step = .25f)
    {
        var result = new List<Vec3> { points[0] };
        for (var i = 0; i + 1 < points.Count; i++)
        {
            Vec3 p1 = points[i], p2 = points[i + 1];
            var p0 = i > 0 ? points[i - 1] : 2 * p1 - p2;
            var p3 = i + 2 < points.Count ? points[i + 2] : 2 * p2 - p1;
            var count = Math.Clamp((int)MathF.Ceiling(Vec3.Distance(p1, p2) / step), 1, 4096);
            for (var k = 1; k <= count; k++)
            {
                result.Add(CatmullRom(p0, p1, p2, p3, k / (float)count));
            }
        }
        return [.. result];
    }

    private static Vec3 CatmullRom(Vec3 p0, Vec3 p1, Vec3 p2, Vec3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (3 * p1 - p0 - 3 * p2 + p3) * t3);
    }

    private static Vec3 At(Vec3[] line, float[] arc, float s)
    {
        if (s <= 0)
        {
            return line[0];
        }
        if (s >= arc[^1])
        {
            return line[^1];
        }
        var hi = Array.BinarySearch(arc, s);
        if (hi >= 0)
        {
            return line[hi];
        }
        hi = ~hi;
        var lo = hi - 1;
        var span = arc[hi] - arc[lo];
        return span <= 1e-6f ? line[lo] : Vec3.Lerp(line[lo], line[hi], (s - arc[lo]) / span);
    }

    private static Vec3 Tangent(Vec3[] line, float[] arc, float s)
    {
        const float h = .5f;
        var d = At(line, arc, Math.Min(arc[^1], s + h)) - At(line, arc, Math.Max(0, s - h));
        return d.LengthSquared() < 1e-10f ? Vec3.UnitY : Vec3.Normalize(d);
    }
}
