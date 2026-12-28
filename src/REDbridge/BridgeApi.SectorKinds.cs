// SPDX-License-Identifier: GPL-3.0-only
//
// Portions of this file are adapted from NCWE-CE (Night City World Editor), by the Open//77 team,
// https://github.com/Open2077/NCWE-CE at commit fc1c9a5f4f0d28c6af12d5a29169087966b39efb,
// src/NCWE.Formats/ElementNodes.cs, licensed GPL-3.0-only. Changed for REDbridge: written for
// WolvenKit 10 and game 2.51, with defaults read from 2.51's own sectors, and reading EDGEbuilder's
// scene props.
//
// REDbridge is free software: you can redistribute it and/or modify it under the terms of the GNU
// General Public License, version 3 only, as published by the Free Software Foundation. It is
// distributed WITHOUT ANY WARRANTY; see the LICENSE file.

using System.Text.Json;
using WolvenKit.RED4.Types;

namespace REDbridge;

/// <summary>
/// The node kinds sector.build writes beyond meshes, entities and lights: particle systems, effects,
/// projected decals and occluders, and the parts of a light that 2.51's own lights set.
///
/// Defaults are what base-game 2.51 exterior sectors hold for each kind (read on 2026-12-14 from
/// 60 to 100 sectors with REDbridge): node flags and streaming priority, streaming distances
/// (particles about 22 m, effects 30 m, at the median), a light hiding at about 9 times its radius
/// and streaming in about 4 m beyond that, and occluders sized by their node scale over one of the
/// game's editor shape meshes (116 of 137 occluders sampled).
/// </summary>
public sealed partial class BridgeApi
{
    /// <summary>The editor box mesh most of the game's occluders use, scaled by their node.</summary>
    private const string BoxOccluder = @"engine\meshes\editor\box_occluder.w2mesh";

    /// <summary>Kinds that take no resource.</summary>
    private static bool NeedsNoResource(string kind) => kind is "light" or "occluder" or "collision" or "terrain";

    /// <summary>Kinds placed at a point: their bounds are the position, not a mesh's box.</summary>
    private static bool IsPointKind(string kind) => kind is "light" or "particle" or "effect";

    /// <summary>
    /// The default streaming distance (metres) for a kind with nothing in the scene's
    /// <c>streaming</c>, or null to use the size rule meshes and entities use.
    /// </summary>
    private static float? DefaultStreaming(SceneObject o) => o.Kind switch
    {
        "light" => LightAutoHide(o.Props ?? []) + 5f,
        "particle" => 25f,
        "effect" => 30f,
        "decal" => Prop(o.Props ?? [], "autoHide", 25f) + 5f,
        _ => null,
    };

    /// <summary>Where a light hides: the scene's <c>autoHide</c>, else 9 times its radius, 15 to 400 m.</summary>
    private static float LightAutoHide(Dictionary<string, JsonElement> p) =>
        p.TryGetValue("autoHide", out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetSingle()
            : Math.Clamp(Prop(p, "radius", 5f) * 9f, 15f, 400f);

    /// <summary>The parts of a light beyond its type, colour and strength that 2.51's own lights set.</summary>
    private static void LightExtras(worldStaticLightNode light, Dictionary<string, JsonElement> p)
    {
        light.AutoHideDistance = LightAutoHide(p);
        light.ClampAttenuation = Prop(p, "clampAttenuation", true);
        light.EnableLocalShadows = Prop(p, "shadows", false);
        // Every channel and the world, the most common set on game 2.51's point lights that light the
        // world (WolvenKit's default, no channel, is what the light of the first in-game test had, and
        // it was not seen; that this is why is unverified until the retest).
        Enums.rendLightChannel channels = 0;
        foreach (var name in new[] { "LC_Channel1", "LC_Channel2", "LC_Channel3", "LC_Channel4", "LC_Channel5", "LC_Channel6", "LC_Channel7", "LC_Channel8", "LC_ChannelWorld" })
        {
            channels |= Enum.Parse<Enums.rendLightChannel>(name);
        }
        light.LightChannel = channels;
    }

    /// <summary>A particle system, an effect, a projected decal or an occluder; null for any other kind.</summary>
    private static worldNode? ExtraKindNode(SceneObject o)
    {
        var p = o.Props ?? [];
        switch (o.Kind)
        {
            case "particle":
            {
                var autoHide = Prop(p, "autoHide", -1f);
                return new worldStaticParticleNode
                {
                    ParticleSystem = new CResourceAsyncReference<CParticleSystem>(Depot(o.Resource!), InternalEnums.EImportFlags.Soft),
                    EmissionRate = Prop(p, "emissionRate", 0f),
                    ForcedAutoHideDistance = autoHide,
                    ForcedAutoHideRange = autoHide < 0 ? -1f : Prop(p, "autoHideRange", 2f),
                };
            }
            case "effect":
                return new worldEffectNode
                {
                    Effect = new CResourceAsyncReference<worldEffect>(Depot(o.Resource!), InternalEnums.EImportFlags.Soft),
                    StreamingDistanceOverride = Prop(p, "streamingOverride", 0f),
                };
            case "decal":
            {
                // The decal projects through its node's box: the scale is its size in metres.
                var autoHide = Prop(p, "autoHide", 25f);
                var color = Prop(p, "color", new float[] { 1, 1, 1 });
                return new worldStaticDecalNode
                {
                    Material = new CResourceAsyncReference<IMaterial>(Depot(o.Resource!), InternalEnums.EImportFlags.Soft),
                    Alpha = Math.Clamp(Prop(p, "alpha", 1f), 0f, 1f),
                    DiffuseColorScale = new HDRColor { Red = color[0], Green = color[1], Blue = color[2], Alpha = 1 },
                    AutoHideDistance = autoHide,
                    ForcedAutoHideDistance = autoHide,
                    HorizontalFlip = Prop(p, "flipX", false),
                    VerticalFlip = Prop(p, "flipY", false),
                    IsStretchingEnabled = Prop(p, "stretch", false),
                    RoughnessScale = Prop(p, "roughnessScale", 1f),
                    NormalThreshold = Prop(p, "normalThreshold", 1f),
                    NormalsBlendingMode = Enums.RenderDecalNormalsBlendingMode.AlphaBlending,
                    DecalRenderMode = Enums.EDecalRenderMode.DRM_AllStatic,
                };
            }
            case "occluder":
                return new worldStaticOccluderMeshNode
                {
                    Mesh = new CResourceAsyncReference<CMesh>(Depot(string.IsNullOrEmpty(o.Resource) ? BoxOccluder : o.Resource), InternalEnums.EImportFlags.Soft),
                    OccluderType = OccluderTypeOf(Prop(p, "type", "Default")),
                    AutohideDistanceScale = (byte)Math.Clamp(Prop(p, "autoHideScale", 255f), 0f, 255f),
                    IsVisibleInGame = true,
                };
            default:
                return null;
        }
    }

    /// <summary>An occluder type by its name (Default, None, Detail, MinorInterior, MajorInterior, Exterior).</summary>
    private static Enums.visWorldOccluderType OccluderTypeOf(string name) =>
        Enum.TryParse<Enums.visWorldOccluderType>(name, true, out var t)
            ? t
            : throw new InvalidDataException($"occluder type '{name}' is not Default, None, Detail, MinorInterior, MajorInterior or Exterior");

    private static string Depot(string path) => path.Replace('/', '\\');

    private static bool Prop(Dictionary<string, JsonElement> p, string key, bool fallback) =>
        p.TryGetValue(key, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : fallback;
}
