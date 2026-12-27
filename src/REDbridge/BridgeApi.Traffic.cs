// SPDX-License-Identifier: GPL-3.0-only
//
// Portions of this file are adapted from NCWE-CE (Night City World Editor), by the Open//77 team,
// https://github.com/Open2077/NCWE-CE at commit fc1c9a5f4f0d28c6af12d5a29169087966b39efb,
// src/NCWE.Formats/Traffic/TrafficExporter.cs (adding lanes to the game's traffic files),
// src/NCWE.Formats/Traffic/TrafficSpatialCodec.cs (the spatial file's appendix) and src/NCWE.Core/Traffic.cs
// (lane flags and geometry), licensed GPL-3.0-only. Changed for REDbridge: lanes link to the game's lanes
// by the game's own lane identity rather than an index, the game lanes they join get the link too, and the
// files are written into a REDcode project from the copy the game loads.
//
// REDbridge is free software: you can redistribute it and/or modify it under the terms of the GNU
// General Public License, version 3 only, as published by the Free Software Foundation. It is
// distributed WITHOUT ANY WARRANTY; see the LICENSE file.

using System.Numerics;
using System.Text.Json.Serialization;
using StreamJsonRpc;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;
using RedVector2 = WolvenKit.RED4.Types.Vector2;
using RedVector3 = WolvenKit.RED4.Types.Vector3;
using Vec2 = System.Numerics.Vector2;
using Vec3 = System.Numerics.Vector3;

namespace REDbridge;

/// <summary>
/// The game's traffic lanes (step 8 of the NCWE review, for EDGEmap and EDGEbuilder): the paths its cars and
/// pedestrians follow, kept for the whole world in four files under
/// <c>base\worlds\03_night_city\sectors\_generated\traffic\</c> (lanes, their outlines, their links and a spatial
/// index), one array index per lane in each. ArchiveXL cannot change them in part, so a mod that adds lanes
/// ships whole copies, and two such mods overwrite each other: <c>traffic.build</c> takes its lanes as a list
/// that a later merge at deploy can lay onto whatever copy the player has (Phantom Liberty's or the base
/// game's), linked to the game's lanes by their identity, never by index.
/// </summary>
public sealed partial class BridgeApi
{
    private const string TrafficFolder = @"base\worlds\03_night_city\sectors\_generated\traffic\";
    private const string TrafficPersistent = TrafficFolder + "all.traffic_persistent";
    private const string TrafficPolygons = TrafficFolder + "all.lane_polygons";
    private const string TrafficConnections = TrafficFolder + "all.lane_connections";
    private const string TrafficSpatial = TrafficFolder + "all.spatial_representation";

    [Flags]
    private enum LaneFlags : ushort
    {
        FromRoadSpline = 1, Bidirectional = 2, PatrolRoute = 4, Pavement = 8, Road = 16, Intersection = 32, NeverDeadEnd = 64,
        TrafficDisabled = 128, CrossWalk = 256, GPSOnly = 512, ShowDebug = 1024, Blockade = 2048, Yield = 4096, NoAIDriving = 8192,
        Highway = 16384, NoAutodrive = 32768,
    }

    /// <summary>A lane's identity in the game: the traffic spline node it came from (a 64-bit hash, as decimal
    /// text), its lane number and sequence, and its direction. It stays the same when lanes move in the arrays.</summary>
    public sealed record LaneIdentity(string Node, int Lane, int Sequence, bool Reversed);

    public sealed record LaneLink(int Lane, float Exit, float Entry, int Probability, bool Sharp);

    public sealed record TrafficLane(int Index, LaneIdentity Id, IReadOnlyList<float[]> Points, float Width, int MaxSpeed,
        IReadOnlyList<string> Flags, float Length, IReadOnlyList<LaneLink> Out, IReadOnlyList<int> In);

    public sealed record TrafficLanesResult(string Archive, int Total, int Count, IReadOnlyList<TrafficLane> Lanes);

    /// <summary>A lane to link to: another lane of the same call by its <see cref="Lane"/> id, or a game lane by
    /// its <see cref="Game"/> identity, as <c>traffic.lanes</c> gives it.</summary>
    public sealed class LaneRef
    {
        public string? Lane { get; set; }
        public LaneIdentity? Game { get; set; }
    }

    /// <summary>A new lane. <see cref="Points"/> are world places along its centre, in the way it runs.
    /// <see cref="Kind"/> is <c>road</c> or <c>pavement</c>. Width and speed default to those of the game lane it
    /// is modelled on (the first game lane it links to, of its kind).</summary>
    public sealed class NewLane
    {
        public string Id { get; set; } = "";
        public float[][] Points { get; set; } = [];
        public string Kind { get; set; } = "road";
        public float? Width { get; set; }
        public int? Speed { get; set; }
        public List<string>? Flags { get; set; }
        public List<LaneRef>? Next { get; set; }
        public List<LaneRef>? Prev { get; set; }
    }

    public sealed record TrafficBuildResult(string Archive, int GameLanes, int Added, IReadOnlyList<string> Written,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Warnings);

    private sealed record TrafficFiles(string Archive, CR2WFile Persistent, CR2WFile Polygons, CR2WFile Connections, CR2WFile Spatial);

    private TrafficFiles ReadTraffic()
    {
        RequireGame();
        CR2WFile Read(string path) => ReadCr2w(Find(path));
        var archive = _host.Archives.Lookup(TrafficPersistent) is { HasValue: true } f ? f.Value.GetArchive().Name : "";
        return new TrafficFiles(archive, Read(TrafficPersistent), Read(TrafficPolygons), Read(TrafficConnections), Read(TrafficSpatial));
    }

    private static string[] FlagNames(ushort flags) =>
        Enum.GetValues<LaneFlags>().Where(f => (flags & (ushort)f) != 0).Select(f => f.ToString()).ToArray();

    /// <summary>
    /// The game's traffic lanes, from the copy the game loads (Phantom Liberty's when it is installed). With
    /// <paramref name="box"/>, only lanes whose centre line enters it (x and y; z too when the box gives it).
    /// At most <paramref name="limit"/> lanes come back; <c>total</c> counts all the game has.
    /// </summary>
    [JsonRpcMethod("traffic.lanes")]
    public TrafficLanesResult TrafficLanes(Bounds? box = null, int limit = 500)
    {
        var files = ReadTraffic();
        var lanes = ((worldTrafficPersistentResource)files.Persistent.RootChunk).Data.Lanes;
        var outlines = OutlinesOf((worldTrafficPersistentLanePolygonResource)files.Polygons.RootChunk, lanes.Count);
        var links = LinksOf((worldTrafficPersistentLaneConnectionsResource)files.Connections.RootChunk, lanes.Count);
        var result = new List<TrafficLane>();
        var count = 0;
        for (var i = 0; i < lanes.Count; i++)
        {
            var points = outlines[i];
            if (box is not null && !points.Any(p => p.X >= box.Min[0] && p.X <= box.Max[0] && p.Y >= box.Min[1] && p.Y <= box.Max[1]
                && (box.Min.Length < 3 || (p.Z >= box.Min[2] && p.Z <= box.Max[2]))))
            {
                continue;
            }
            count++;
            if (result.Count >= Math.Clamp(limit, 1, 20000))
            {
                continue;
            }
            var lane = lanes[i];
            var c = links[i];
            result.Add(new TrafficLane(i, IdOf(lane), points.Select(p => new[] { p.X, p.Y, p.Z }).ToList(), lane.Width, (byte)lane.MaxSpeed,
                FlagNames(lane.Flags), lane.Length,
                c?.Outlanes.Select(l => new LaneLink(l.LaneIndex, l.ThisLaneExitPosition, l.NextLaneEntryPosition, (byte)l.ExitProbabilityCompressed, l.IsSharpAngle)).ToList() ?? [],
                c?.InLanes.Select(l => (int)(ushort)l.LaneIndex).ToList() ?? []));
        }
        return new TrafficLanesResult(files.Archive, lanes.Count, count, result);
    }

    /// <summary>
    /// Writes the game's traffic files into <paramref name="project"/> (its <c>source\archive</c>, at their own
    /// paths) with <paramref name="lanes"/> added, from the copy the game loads. Each new lane takes the game
    /// lane it links to first as its model (crowd and road material data the call does not set), joins that
    /// lane's network, and is linked both ways: a game lane in its <c>next</c> or <c>prev</c> gets the link too.
    /// The files replace the game's whole traffic, so only one mod's copy can be installed at a time.
    /// </summary>
    [JsonRpcMethod("traffic.build")]
    public TrafficBuildResult TrafficBuild(string project, IReadOnlyList<NewLane> lanes)
    {
        var projectDir = project.EndsWith(".cpmodproj", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(Path.GetFullPath(project))! : Path.GetFullPath(project);
        var files = ReadTraffic();
        var persistent = (worldTrafficPersistentResource)files.Persistent.RootChunk;
        var polygons = (worldTrafficPersistentLanePolygonResource)files.Polygons.RootChunk;
        var connections = (worldTrafficPersistentLaneConnectionsResource)files.Connections.RootChunk;
        var spatial = (worldTrafficPersistentSpatialResource)files.Spatial.RootChunk;
        var game = persistent.Data.Lanes;
        var baseCount = game.Count;
        if (polygons.Data.Count != baseCount || connections.Data.Count != baseCount)
        {
            throw new InvalidDataException("The game's traffic files do not hold the same lanes.");
        }
        for (var i = 0; i < baseCount; i++)
        {
            if ((ushort)polygons.Data[i].Index != i || (ushort)connections.Data[i].Index != i)
            {
                throw new InvalidDataException("The game's traffic files keep their lanes in an order REDbridge does not know.");
            }
        }

        // Checks: ids, points, kinds, links.
        var errors = new List<string>();
        var warnings = new List<string>();
        var byGameId = new Dictionary<LaneIdentity, int>();
        for (var i = 0; i < baseCount; i++)
        {
            byGameId.TryAdd(IdOf(game[i]), i);
        }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var l in lanes)
        {
            var label = $"lane '{l.Id}'";
            if (string.IsNullOrWhiteSpace(l.Id) || !ids.Add(l.Id))
            {
                errors.Add($"{label}: every lane needs an id, used once");
            }
            if (l.Points.Length < 2 || l.Points.Any(p => p.Length != 3 || p.Any(v => !float.IsFinite(v))))
            {
                errors.Add($"{label}: points needs at least two world places [x, y, z]");
            }
            else if (LengthOf(PointsOf(l)) < 0.05f)
            {
                errors.Add($"{label}: a lane must be at least 5 cm long");
            }
            if (l.Kind is not ("road" or "pavement"))
            {
                errors.Add($"{label}: kind is road or pavement");
            }
            if (l.Width is { } w && (w < 0.2f || w > 40))
            {
                errors.Add($"{label}: width is 0.2 to 40 metres");
            }
            if (l.Speed is { } s && (s < 1 || s > 255))
            {
                errors.Add($"{label}: speed is 1 to 255, in the game's own unit");
            }
            foreach (var f in l.Flags ?? [])
            {
                if (!Enum.TryParse<LaneFlags>(f, out _))
                {
                    errors.Add($"{label}: '{f}' is not a lane flag ({string.Join(", ", Enum.GetNames<LaneFlags>())})");
                }
            }
        }
        if (baseCount + lanes.Count > ushort.MaxValue)
        {
            errors.Add($"The game's lanes are counted in 16 bits: {baseCount:N0} and {lanes.Count:N0} more do not fit");
        }
        var newIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var k = 0; k < lanes.Count; k++)
        {
            newIndex.TryAdd(lanes[k].Id, baseCount + k);
        }
        int Resolve(LaneRef r, string label)
        {
            if (r.Lane is not null)
            {
                if (newIndex.TryGetValue(r.Lane, out var n))
                {
                    return n;
                }
                errors.Add($"{label}: no lane '{r.Lane}' in this call");
                return -1;
            }
            if (r.Game is not null)
            {
                if (byGameId.TryGetValue(r.Game, out var g))
                {
                    return g;
                }
                errors.Add($"{label}: the game has no lane {r.Game.Node}/{r.Game.Lane}/{r.Game.Sequence}{(r.Game.Reversed ? " reversed" : "")} in {files.Archive}");
                return -1;
            }
            errors.Add($"{label}: a link names a lane (an id of this call) or a game lane (its identity)");
            return -1;
        }
        var next = lanes.Select(l => (l.Next ?? []).Select(r => Resolve(r, $"lane '{l.Id}'")).ToList()).ToList();
        var prev = lanes.Select(l => (l.Prev ?? []).Select(r => Resolve(r, $"lane '{l.Id}'")).ToList()).ToList();
        if (errors.Count > 0)
        {
            throw new InvalidDataException($"The lanes did not validate:\n  {string.Join("\n  ", errors)}");
        }

        // Every link both ways: an out-link on one lane is an in-link on the other.
        var outs = new Dictionary<int, List<int>>();
        void Link(int from, int to)
        {
            if (from == to)
            {
                return;
            }
            if (!outs.TryGetValue(from, out var list))
            {
                outs[from] = list = [];
            }
            if (!list.Contains(to))
            {
                list.Add(to);
            }
        }
        for (var k = 0; k < lanes.Count; k++)
        {
            var me = baseCount + k;
            next[k].ForEach(n => Link(me, n));
            prev[k].ForEach(p => Link(p, me));
        }

        var spatialData = SpatialData.Parse((byte[])spatial.Buffer);
        if (spatialData.Identities.Count != baseCount)
        {
            throw new InvalidDataException("The game's traffic spatial data does not match its lanes.");
        }

        // The new lanes, each copied from a game lane it links to, of its kind.
        var points = new List<Vec3[]>();
        for (var k = 0; k < lanes.Count; k++)
        {
            var l = lanes[k];
            var line = PointsOf(l);
            points.Add(line);
            var kind = l.Kind == "road" ? LaneFlags.Road : LaneFlags.Pavement;
            var linked = next[k].Concat(prev[k]).Where(i => i < baseCount).ToList();
            var template = linked.Select(i => game[i]).FirstOrDefault(g => (g.Flags & (ushort)kind) != 0)
                ?? (linked.Count > 0 ? game[linked[0]] : null)
                ?? game.FirstOrDefault(g => (g.Flags & (ushort)kind) != 0 && (g.Flags & (ushort)LaneFlags.TrafficDisabled) == 0)
                ?? game[0];
            if (linked.Count == 0)
            {
                warnings.Add($"lane '{l.Id}' links to no game lane: it is modelled on a game lane far away, and joins no network the game's traffic uses");
            }
            var lane = (worldTrafficLanePersistent)template.DeepCopy();
            var keep = LaneFlags.Highway | LaneFlags.FromRoadSpline | LaneFlags.NoAIDriving | LaneFlags.NoAutodrive | LaneFlags.Yield;
            var flags = l.Flags is { Count: > 0 }
                ? l.Flags.Aggregate((LaneFlags)0, (a, f) => a | Enum.Parse<LaneFlags>(f))
                : (LaneFlags)(ushort)template.Flags & keep;
            flags = (flags & ~(LaneFlags.Road | LaneFlags.Pavement)) | kind;
            var length = LengthOf(line);
            var width = l.Width ?? (float)template.Width;
            lane.Flags = (ushort)flags;
            lane.MaxSpeed = (byte)(l.Speed ?? (byte)template.MaxSpeed);
            lane.Width = width;
            lane.Length = length;
            lane.Area = length * width;
            lane.AccumulatedLengths = new CArray<CFloat>(Accumulated(line).Select(a => (CFloat)a).ToList());
            lane.DeadEndStart = outs.ContainsKey(baseCount + k) ? float.PositiveInfinity : 0;
            var hash = Fnv64("redbridge:traffic:" + l.Id);
            lane.NodeRefHash = hash;
            lane.LaneNumber = 0;
            lane.SeqNumber = 0;
            lane.IsReversed = false;
            // The persistent record keeps outlines and links only where the game's own records do.
            lane.Outline = template.Outline.Count > 0 ? new CArray<RedVector3>(line.Select(p => new RedVector3 { X = p.X, Y = p.Y, Z = p.Z }).ToList()) : [];
            lane.Polygon = template.Polygon.Count > 0 ? new CArray<RedVector2>(Polygon(line, width).Select(p => new RedVector2 { X = p.X, Y = p.Y }).ToList()) : [];
            lane.OutLanes = [];
            lane.InLanes = [];
            var fragments = lane.CrowdCreationInfo.ConnectedFragments;
            if (fragments.Count > 1)
            {
                lane.CrowdCreationInfo.ConnectedFragments = fragments = new CArray<worldTrafficLaneCrowdFragment>([fragments[0]]);
            }
            foreach (var f in fragments)
            {
                f.LaneX1 = 0;
                f.LaneX2 = length;
            }
            if (lane.RoadMaterials.Count > 1)
            {
                lane.RoadMaterials = new CArray<worldRoadMaterialInfo>([lane.RoadMaterials[0]]);
            }
            foreach (var m in lane.RoadMaterials)
            {
                m.StartOffset = 0;
            }
            lane.NeighborGroupIndex = (ushort)spatial.NeighborGroups.Count;
            spatial.NeighborGroups.Add(new CArray<CUInt16>([(ushort)(baseCount + k)]));
            game.Add(lane);
            polygons.Data.Add(new worldTrafficPersistentLanePolygonResource_Data
            {
                Index = (ushort)(baseCount + k),
                Value = new worldTrafficLanePolygonRepresentation
                {
                    Outline = new CArray<RedVector3>(line.Select(p => new RedVector3 { X = p.X, Y = p.Y, Z = p.Z }).ToList()),
                    Polygon = new CArray<RedVector2>(Polygon(line, width).Select(p => new RedVector2 { X = p.X, Y = p.Y }).ToList()),
                },
            });
            connections.Data.Add(new worldTrafficPersistentLaneConnectionsResource_Data { Index = (ushort)(baseCount + k), Value = new worldTrafficPersistentLaneConnections() });
            spatialData.Identities.Add((hash, 0, 0, false, baseCount + k));
            spatialData.JoinGroupsOf(baseCount + k, linked);
        }

        // The links, written on both lanes: where it leaves one (the point nearest the other's start) and enters the other.
        Vec3[] LineOf(int i) => i >= baseCount ? points[i - baseCount] : OutlineOf(polygons.Data[i].Value);
        foreach (var (from, tos) in outs)
        {
            var fromLine = LineOf(from);
            var c = connections.Data[from].Value;
            foreach (var to in tos)
            {
                var toLine = LineOf(to);
                var exit = Math.Clamp(Station(fromLine, toLine[0]), 0, LengthOf(fromLine));
                var entry = Math.Max(0, Station(toLine, fromLine[^1]));
                if (from >= baseCount)
                {
                    exit = LengthOf(fromLine);
                }
                if (to >= baseCount)
                {
                    entry = 0;
                }
                if (!c.Outlanes.Any(o => (ushort)o.LaneIndex == to))
                {
                    c.Outlanes.Add(new worldTrafficConnectivityOutLane
                    {
                        LaneIndex = (ushort)to, ExitProbabilityCompressed = 255, IsSharpAngle = false,
                        ThisLaneExitPosition = exit, NextLaneEntryPosition = entry,
                    });
                }
                var into = connections.Data[to].Value;
                if (!into.InLanes.Any(i => (ushort)i.LaneIndex == from))
                {
                    into.InLanes.Add(new worldTrafficConnectivityInLane { LaneIndex = (ushort)from });
                }
                if (from < baseCount)
                {
                    game[from].DeadEndStart = float.PositiveInfinity;
                }
            }
        }
        spatial.Buffer = spatialData.Write();

        // Written, then read back.
        var archiveDir = Path.Combine(projectDir, "source", "archive");
        var written = new List<string>();
        foreach (var (path, file) in new[] { (TrafficPersistent, files.Persistent), (TrafficPolygons, files.Polygons), (TrafficConnections, files.Connections), (TrafficSpatial, files.Spatial) })
        {
            var target = Path.Combine(archiveDir, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using (var fs = File.Create(target))
            using (var writer = new CR2WWriter(fs) { LoggerService = _host.Log })
            {
                writer.WriteFile(file);
            }
            using var check = File.OpenRead(target);
            var back = _host.Parser.ReadRed4File(check) ?? throw new InvalidDataException($"{path} does not read back");
            var held = back.RootChunk switch
            {
                worldTrafficPersistentResource p => p.Data.Lanes.Count,
                worldTrafficPersistentLanePolygonResource p => p.Data.Count,
                worldTrafficPersistentLaneConnectionsResource c => c.Data.Count,
                worldTrafficPersistentSpatialResource s => BitConverter.ToInt32((byte[])s.Buffer, 0),
                _ => -1,
            };
            if (held != baseCount + lanes.Count)
            {
                throw new InvalidDataException($"{path} holds {held} lanes after writing, {baseCount + lanes.Count} expected");
            }
            written.Add(path);
        }
        if (lanes.Count > 0)
        {
            warnings.Add("the game's own traffic collision, null areas and lane spots files are left as they are; the new lanes are not in them");
        }
        return new TrafficBuildResult(files.Archive, baseCount, lanes.Count, written, warnings.Count > 0 ? warnings : null);
    }

    private static LaneIdentity IdOf(worldTrafficLanePersistent lane) =>
        new(((ulong)lane.NodeRefHash).ToString(System.Globalization.CultureInfo.InvariantCulture), (ushort)lane.LaneNumber, (ushort)lane.SeqNumber, lane.IsReversed);

    private static Vec3[][] OutlinesOf(worldTrafficPersistentLanePolygonResource polygons, int count)
    {
        var result = new Vec3[count][];
        foreach (var e in polygons.Data)
        {
            if ((ushort)e.Index < count)
            {
                result[(ushort)e.Index] = OutlineOf(e.Value);
            }
        }
        for (var i = 0; i < count; i++)
        {
            result[i] ??= [];
        }
        return result;
    }

    private static Vec3[] OutlineOf(worldTrafficLanePolygonRepresentation p) => p.Outline.Select(v => new Vec3(v.X, v.Y, v.Z)).ToArray();

    private static worldTrafficPersistentLaneConnections?[] LinksOf(worldTrafficPersistentLaneConnectionsResource connections, int count)
    {
        var result = new worldTrafficPersistentLaneConnections?[count];
        foreach (var e in connections.Data)
        {
            if ((ushort)e.Index < count)
            {
                result[(ushort)e.Index] = e.Value;
            }
        }
        return result;
    }

    private static Vec3[] PointsOf(NewLane l) => l.Points.Select(p => new Vec3(p[0], p[1], p[2])).ToArray();

    private static ulong Fnv64(string text)
    {
        var hash = 14695981039346656037UL;
        foreach (var c in text)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }
        return hash;
    }

    // ---- Lane geometry as the game stores it. ----

    private static float LengthOf(IReadOnlyList<Vec3> points)
    {
        var length = 0f;
        for (var i = 1; i < points.Count; i++)
        {
            length += Vec3.Distance(points[i - 1], points[i]);
        }
        return length;
    }

    /// <summary>The length at each point after the first (the game stores n-1 values; the last is the lane's length).</summary>
    private static float[] Accumulated(IReadOnlyList<Vec3> points)
    {
        var result = new float[Math.Max(0, points.Count - 1)];
        var length = 0f;
        for (var i = 1; i < points.Count; i++)
        {
            length += Vec3.Distance(points[i - 1], points[i]);
            result[i - 1] = length;
        }
        return result;
    }

    private static Vec2 FlatDirection(IReadOnlyList<Vec3> points, int i)
    {
        static Vec2 Flat(Vec3 v) => new(v.X, v.Y);
        var before = i > 0 ? Flat(points[i]) - Flat(points[i - 1]) : Vec2.Zero;
        var after = i < points.Count - 1 ? Flat(points[i + 1]) - Flat(points[i]) : Vec2.Zero;
        if (before.LengthSquared() > 1e-8f)
        {
            before = Vec2.Normalize(before);
        }
        if (after.LengthSquared() > 1e-8f)
        {
            after = Vec2.Normalize(after);
        }
        var sum = before + after;
        return sum.LengthSquared() > 1e-8f ? Vec2.Normalize(sum) : after.LengthSquared() > 0 ? after : before.LengthSquared() > 0 ? before : Vec2.UnitX;
    }

    /// <summary>The lane's flat outline: its left edge forwards, then its right edge back, half its width from the centre.</summary>
    private static Vec2[] Polygon(IReadOnlyList<Vec3> points, float width)
    {
        var n = points.Count;
        var polygon = new Vec2[2 * n];
        for (var i = 0; i < n; i++)
        {
            var d = FlatDirection(points, i);
            var offset = new Vec2(-d.Y, d.X) * (width / 2);
            var p = new Vec2(points[i].X, points[i].Y);
            polygon[i] = p + offset;
            polygon[2 * n - 1 - i] = p - offset;
        }
        return polygon;
    }

    /// <summary>How far along a lane the point of its centre line nearest <paramref name="target"/> lies.</summary>
    private static float Station(IReadOnlyList<Vec3> points, Vec3 target)
    {
        float best = float.MaxValue, station = 0, walked = 0;
        for (var i = 1; i < points.Count; i++)
        {
            var a = points[i - 1];
            var ab = points[i] - a;
            var length = ab.Length();
            var t = length < 1e-6f ? 0 : Math.Clamp(Vec3.Dot(target - a, ab) / (length * length), 0, 1);
            var d = Vec3.DistanceSquared(a + ab * t, target);
            if (d < best)
            {
                best = d;
                station = walked + t * length;
            }
            walked += length;
        }
        return station;
    }

    /// <summary>
    /// The appendix of <c>all.spatial_representation</c>: a lane count, a 15-byte identity record per lane (node
    /// hash u64, lane u16, sequence u16, reversed u8, lane index u16), then groups of lane indices (a VLQ count,
    /// each a VLQ length, the indices ascending and an i32), then a cell table kept as it is.
    /// </summary>
    private sealed class SpatialData
    {
        public List<(ulong Node, ushort Lane, ushort Sequence, bool Reversed, int Index)> Identities { get; } = [];
        public List<(List<ushort> Lanes, int Tail)> Groups { get; } = [];
        public byte[] Rest { get; private set; } = [];

        public static SpatialData Parse(byte[] data)
        {
            var result = new SpatialData();
            using var reader = new BinaryReader(new MemoryStream(data));
            var count = reader.ReadInt32();
            if (count < 0 || 4L + 15L * count > data.Length)
            {
                throw new InvalidDataException("The traffic spatial data is not as REDbridge knows it.");
            }
            for (var i = 0; i < count; i++)
            {
                result.Identities.Add((reader.ReadUInt64(), reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadByte() != 0, reader.ReadUInt16()));
            }
            var groups = ReadVlq(reader);
            if (groups is < 0 or > 1_000_000)
            {
                throw new InvalidDataException("The traffic spatial groups are not as REDbridge knows them.");
            }
            for (var g = 0; g < groups; g++)
            {
                var n = ReadVlq(reader);
                if (n is < 0 or > 65536)
                {
                    throw new InvalidDataException("A traffic spatial group is not as REDbridge knows it.");
                }
                var lanes = new List<ushort>(n);
                for (var k = 0; k < n; k++)
                {
                    lanes.Add(reader.ReadUInt16());
                }
                result.Groups.Add((lanes, reader.ReadInt32()));
            }
            result.Rest = reader.ReadBytes((int)(data.Length - reader.BaseStream.Position));
            return result;
        }

        public byte[] Write()
        {
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(Identities.Count);
                foreach (var (node, lane, sequence, reversed, index) in Identities)
                {
                    writer.Write(node);
                    writer.Write(lane);
                    writer.Write(sequence);
                    writer.Write((byte)(reversed ? 1 : 0));
                    writer.Write(checked((ushort)index));
                }
                WriteVlq(writer, Groups.Count);
                foreach (var (lanes, tail) in Groups)
                {
                    WriteVlq(writer, lanes.Count);
                    foreach (var lane in lanes)
                    {
                        writer.Write(lane);
                    }
                    writer.Write(tail);
                }
                writer.Write(Rest);
            }
            return stream.ToArray();
        }

        /// <summary>Adds a lane to every group that holds one of <paramref name="neighbours"/>, kept ascending.</summary>
        public void JoinGroupsOf(int lane, IReadOnlyCollection<int> neighbours)
        {
            if (neighbours.Count == 0)
            {
                return;
            }
            var wanted = neighbours.Select(n => (ushort)n).ToHashSet();
            var value = checked((ushort)lane);
            foreach (var (lanes, _) in Groups)
            {
                if (lanes.Any(wanted.Contains))
                {
                    var at = lanes.BinarySearch(value);
                    if (at < 0)
                    {
                        lanes.Insert(~at, value);
                    }
                }
            }
        }

        // WolvenKit's variable-length integers: the first byte holds the sign (0x80), more (0x40) and 6 bits;
        // the next ones more (0x80) and 7 bits.
        private static int ReadVlq(BinaryReader reader)
        {
            var b = reader.ReadByte();
            var negative = (b & 0x80) != 0;
            int value = b & 0x3F, shift = 6;
            var more = (b & 0x40) != 0;
            while (more)
            {
                b = reader.ReadByte();
                value |= (b & 0x7F) << shift;
                shift += 7;
                more = (b & 0x80) != 0;
            }
            return negative ? -value : value;
        }

        private static void WriteVlq(BinaryWriter writer, int value)
        {
            var v = (uint)Math.Abs((long)value);
            var first = (byte)(v & 0x3F);
            if (value < 0)
            {
                first |= 0x80;
            }
            v >>= 6;
            if (v != 0)
            {
                first |= 0x40;
            }
            writer.Write(first);
            while (v != 0)
            {
                var next = (byte)(v & 0x7F);
                v >>= 7;
                if (v != 0)
                {
                    next |= 0x80;
                }
                writer.Write(next);
            }
        }
    }
}
