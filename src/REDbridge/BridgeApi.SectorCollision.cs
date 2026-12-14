// SPDX-License-Identifier: GPL-3.0-only
//
// Portions of this file are adapted from NCWE-CE (Night City World Editor), by the Open//77 team,
// https://github.com/Open2077/NCWE-CE at commit fc1c9a5f4f0d28c6af12d5a29169087966b39efb,
// src/NCWE.Formats/WorldResourceWriter.cs (CollisionNode) and src/NCWE.Core/Collision.cs, licensed
// GPL-3.0-only. Changed for REDbridge: written for WolvenKit 10 and game 2.51, with the values
// 2.51's own collision holds, and reading EDGEbuilder's scene props.
//
// REDbridge is free software: you can redistribute it and/or modify it under the terms of the GNU
// General Public License, version 3 only, as published by the Free Software Foundation. It is
// distributed WITHOUT ANY WARRANTY; see the LICENSE file.

using System.Text.Json;
using WolvenKit.Common.FNV1A;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Types;

namespace REDbridge;

/// <summary>
/// Collision objects for sector.build: a <c>collision</c> object of simple shapes (boxes, spheres,
/// capsules), and a box fitted to a mesh or entity that asks for one (<c>props.collision: "box"</c>).
///
/// Written as the game's plain collision node (<c>worldCollisionNode</c>): one actor at the object's
/// place, its shapes in the actor's space. Game 2.51 keeps its own collision only cooked
/// (<c>worldCookedCollisionNode</c>, many such nodes in one buffer), with the same records inside;
/// what 2.51's records hold, read on 2026-12-14 from 785 of its collision nodes (28,380 actors):
/// every shape's proxy type is CharacterObstacle; most presets are "World Static"; most materials
/// concrete.physmat and metal.physmat; sizes are PhysX's (a box's half extents, a sphere's radius,
/// a capsule's radius and the half length of its cylinder along the shape's X axis); the node's
/// setup is unrotated and unscaled at the actors' middle, flags FLAG_Building, no global id.
/// Whether 2.51 loads a plain collision node from a mod's sector is unverified.
/// </summary>
public sealed partial class BridgeApi
{
    private const string DefaultCollisionPreset = "World Static";
    private const string DefaultCollisionMaterial = "concrete.physmat";

    /// <summary>One shape of a collision object, in the object's own space, sizes in full metres.</summary>
    public sealed record CollisionShapeSpec(string Type, float[] Size, float[] Position, float[] Rotation, string Material);

    /// <summary>The shapes of a collision object, checked; errors name what is wrong.</summary>
    private static List<CollisionShapeSpec> ShapesOf(SceneObject o, List<string> errors, string label)
    {
        var p = o.Props ?? [];
        var material = Prop(p, "material", DefaultCollisionMaterial);
        var shapes = new List<CollisionShapeSpec>();
        if (!p.TryGetValue("shapes", out var list))
        {
            shapes.Add(new("box", [1, 1, 1], [0, 0, 0], [0, 0, 0, 1], material));
            return shapes;
        }
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
        {
            errors.Add($"{label}: props.shapes must be a list of shapes");
            return shapes;
        }
        var i = 0;
        foreach (var s in list.EnumerateArray())
        {
            var at = $"{label}: shape {i++}";
            if (s.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{at} is not an object");
                continue;
            }
            var sp = s.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.Clone());
            var type = Prop(sp, "type", "box");
            var position = Prop(sp, "position", new float[] { 0, 0, 0 });
            var rotation = Prop(sp, "rotation", new float[] { 0, 0, 0, 1 });
            float[] size;
            switch (type)
            {
                case "box":
                    size = Prop(sp, "size", new float[] { 1, 1, 1 });
                    break;
                case "sphere":
                {
                    var r = Prop(sp, "radius", 0.5f);
                    size = [2 * r, 2 * r, 2 * r];
                    break;
                }
                case "capsule":
                {
                    // Its straight part along the axis asked for: PhysX's capsule lies along X.
                    var r = Prop(sp, "radius", 0.5f);
                    var length = Prop(sp, "length", 1f);
                    size = [2 * r, length, 0];
                    rotation = Multiply(rotation, Prop(sp, "axis", "z") switch
                    {
                        "x" => [0, 0, 0, 1],
                        "y" => [0, 0, MathF.Sqrt(0.5f), MathF.Sqrt(0.5f)],
                        _ => new float[] { 0, -MathF.Sqrt(0.5f), 0, MathF.Sqrt(0.5f) },
                    });
                    break;
                }
                default:
                    errors.Add($"{at}: type '{type}' is not box, sphere or capsule");
                    continue;
            }
            if (size.Any(v => !float.IsFinite(v) || v < 0) || size[0] <= 0 || (type == "box" && (size[1] <= 0 || size[2] <= 0)) || size.Any(v => v > 4000))
            {
                errors.Add($"{at}: its size must be above 0 and at most 4 km");
                continue;
            }
            if (position.Any(v => !float.IsFinite(v)) || rotation.Any(v => !float.IsFinite(v)) || rotation.Sum(v => v * v) < 1e-10f)
            {
                errors.Add($"{at}: its position and rotation must be finite, and the rotation not zero");
                continue;
            }
            shapes.Add(new(type, size, position, rotation, Prop(sp, "material", material)));
        }
        return shapes;
    }

    /// <summary>A box shape fitted to local bounds, for a mesh or entity with <c>props.collision: "box"</c>.</summary>
    private static CollisionShapeSpec FittedBox(Bounds local, string material) => new(
        "box",
        [local.Max[0] - local.Min[0], local.Max[1] - local.Min[1], local.Max[2] - local.Min[2]],
        [(local.Min[0] + local.Max[0]) / 2, (local.Min[1] + local.Max[1]) / 2, (local.Min[2] + local.Max[2]) / 2],
        [0, 0, 0, 1],
        material);

    /// <summary>The box around a collision object's shapes, in its own space (each shape as a sphere around its box).</summary>
    private static Bounds ShapesBounds(IEnumerable<CollisionShapeSpec> shapes)
    {
        float[] min = [float.MaxValue, float.MaxValue, float.MaxValue], max = [float.MinValue, float.MinValue, float.MinValue];
        foreach (var s in shapes)
        {
            var reach = Reach(s);
            for (var k = 0; k < 3; k++)
            {
                min[k] = Math.Min(min[k], s.Position[k] - reach);
                max[k] = Math.Max(max[k], s.Position[k] + reach);
            }
        }
        return new Bounds(min, max);
    }

    /// <summary>How far a shape reaches from its centre: half its box's diagonal, or a capsule's half length plus its radius.</summary>
    private static float Reach(CollisionShapeSpec s) => s.Type switch
    {
        "sphere" => s.Size[0] / 2,
        "capsule" => s.Size[1] / 2 + s.Size[0] / 2,
        _ => MathF.Sqrt(s.Size[0] * s.Size[0] + s.Size[1] * s.Size[1] + s.Size[2] * s.Size[2]) / 2,
    };

    /// <summary>The game's plain collision node for one actor at the object's place.</summary>
    private static worldCollisionNode CollisionNode(SceneObject o, IReadOnlyList<CollisionShapeSpec> shapes, string preset)
    {
        var t = o.Transform;
        var actor = new CollisionActor
        {
            Position = new WorldPosition(),
            Orientation = new Quaternion { I = t.Rotation[0], J = t.Rotation[1], K = t.Rotation[2], R = t.Rotation[3] },
            Scale = new Vector3 { X = t.Scale[0], Y = t.Scale[1], Z = t.Scale[2] },
        };
        actor.Position.X = t.Position[0];
        actor.Position.Y = t.Position[1];
        actor.Position.Z = t.Position[2];
        float extent = 0;
        foreach (var s in shapes)
        {
            // PhysX sizes: a box's half extents, a sphere's radius, a capsule's radius and half length.
            var size = s.Type switch
            {
                "sphere" => new Vector3 { X = s.Size[0] / 2, Y = 0, Z = 0 },
                "capsule" => new Vector3 { X = s.Size[0] / 2, Y = s.Size[1] / 2, Z = 0 },
                _ => new Vector3 { X = s.Size[0] / 2, Y = s.Size[1] / 2, Z = s.Size[2] / 2 },
            };
            var shape = new CollisionShapeSimple
            {
                ShapeType = s.Type switch { "sphere" => Enums.physicsShapeType.Sphere, "capsule" => Enums.physicsShapeType.Capsule, _ => Enums.physicsShapeType.Box },
                Size = size,
                Position = new Vector3 { X = s.Position[0], Y = s.Position[1], Z = s.Position[2] },
                Rotation = new Quaternion { I = s.Rotation[0], J = s.Rotation[1], K = s.Rotation[2], R = s.Rotation[3] },
                Preset = preset,
                ProxyType = Enums.physicsProxyType.CharacterObstacle,
            };
            shape.Materials.Add(s.Material);
            actor.Shapes.Add(shape);
            var away = MathF.Sqrt(s.Position[0] * s.Position[0] + s.Position[1] * s.Position[1] + s.Position[2] * s.Position[2]) + Reach(s);
            extent = Math.Max(extent, away * t.Scale.Max(v => Math.Abs(v)));
        }
        var buffer = new CollisionBuffer();
        buffer.Actors.Add(actor);
        var node = new worldCollisionNode
        {
            CompiledData = new DataBuffer { Data = buffer },
            Lod = 1,
            ResourceVersion = 2,
            SectorHash = FNV1A64HashAlgorithm.HashString((o.Ref ?? o.Id) + "#collision"),
            Extents = new Vector4 { X = extent, Y = extent, Z = extent, W = 0 },
        };
        // WolvenKit's collision writer fills the node's counts through the buffer's parent.
        node.CompiledData.Buffer.Parent = node;
        return node;
    }

    private HashSet<string>? _collisionPresets, _physicsMaterials;

    /// <summary>The game's collision presets and physics materials by name, read once; empty sets without a game.</summary>
    private (HashSet<string> Presets, HashSet<string> Materials) PhysicsNames()
    {
        if (_collisionPresets is null || _physicsMaterials is null)
        {
            var presets = new HashSet<string>(StringComparer.Ordinal);
            var materials = new HashSet<string>(StringComparer.Ordinal);
            if (_host.GameDir is not null)
            {
                try
                {
                    if (ReadResource(@"engine\physics\collision_presets.json", null).File.RootChunk is JsonResource { Root.Chunk: physicsCollisionPresetsResource pr })
                    {
                        foreach (var d in pr.Presets)
                        {
                            presets.Add(d.Name.GetResolvedText() ?? "");
                        }
                    }
                    if (ReadResource(@"base\physics\physicsmaterials.physmatlib", null).File.RootChunk is physicsMaterialLibraryResource ml)
                    {
                        foreach (var n in ml.MaterialNames)
                        {
                            materials.Add(n.GetResolvedText() ?? "");
                        }
                    }
                }
                catch (Exception e)
                {
                    _host.Log.Warning($"The game's collision presets and physics materials were not read: {e.Message}");
                }
            }
            (_collisionPresets, _physicsMaterials) = (presets, materials);
        }
        return (_collisionPresets, _physicsMaterials);
    }

    /// <summary>A warning for each preset or material the game's lists do not have (none without a game, or when the lists were not read).</summary>
    private void CheckPhysicsNames(string label, string preset, IEnumerable<CollisionShapeSpec> shapes, List<string> warnings)
    {
        var (presets, materials) = PhysicsNames();
        if (presets.Count > 0 && !presets.Contains(preset))
        {
            warnings.Add($"{label}: the collision preset '{preset}' is not one of the game's (engine\\physics\\collision_presets.json); it is written as given");
        }
        foreach (var m in shapes.Select(s => s.Material).Distinct())
        {
            if (materials.Count > 0 && !materials.Contains(m))
            {
                warnings.Add($"{label}: the physics material '{m}' is not one of the game's (base\\physics\\physicsmaterials.physmatlib); it is written as given");
            }
        }
    }
}
