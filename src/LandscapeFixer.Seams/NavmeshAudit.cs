using System.Globalization;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Environments;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Skyrim;
using Noggog;

namespace SeamFinder.Core;

public sealed record NavFinding(string Kind, string Worldspace, int X, int Y, double Count, string Record, string Plugin, string Detail, float WorldX, float WorldY, float WorldZ, bool BaseGame = false);

/// <summary>Read-only audit of exterior navmesh and occlusion planes against the winning load order. Writes nothing to any plugin.</summary>
public static class NavmeshAudit
{
    const float Cell = 4096f;
    static readonly HashSet<string> Official = new(StringComparer.OrdinalIgnoreCase)
        { "Skyrim.esm", "Update.esm", "Dawnguard.esm", "HearthFires.esm", "Dragonborn.esm" };

    sealed record Mesh(FormKey Key, FormKey World, int X, int Y, INavigationMeshGetter Nav, string Winner, INavigationMeshGetter Origin, int Versions);
    sealed record Placed(IPlacedObjectGetter Ref, FormKey World, string Winner);
    sealed record Box(Placed P, float Cx, float Cy, float MinZ, float MaxZ, float Hx, float Hy, float Cos, float Sin, string Name)
    {
        public bool Contains(float x, float y, float shrink)
        {
            float dx = x - Cx, dy = y - Cy;
            float lx = dx * Cos - dy * Sin, ly = dx * Sin + dy * Cos;
            return Math.Abs(lx) <= Hx * shrink && Math.Abs(ly) <= Hy * shrink;
        }
    }

    public static List<NavFinding> Run(List<Mo2Resolver.ResolvedPlugin> loadOrder, Action<string> log)
    {
        var merged = Path.Combine(Path.GetTempPath(), "NavmeshAudit-" + Guid.NewGuid().ToString("N"));
        Mo2Resolver.MaterializeMergedFolder(loadOrder, merged);
        try
        {
            var keys = loadOrder.Select(p => ModKey.FromFileName(p.FileName)).ToArray();
            using var env = GameEnvironmentBuilder<ISkyrimMod, ISkyrimModGetter>.Create(GameRelease.SkyrimSE)
                .WithLoadOrder(keys).WithTargetDataFolder(merged).Build();
            var priority = keys.Select((k, i) => (k, i)).ToDictionary(x => x.k, x => x.i);

            // One pass over every plugin in load order: the last writer wins.
            var meshes = new Dictionary<FormKey, Mesh>();
            var refs = new Dictionary<FormKey, Placed>();
            var cells = new Dictionary<(FormKey, int, int), FormKey>();
            var worldNames = new Dictionary<FormKey, string>();
            foreach (var listing in env.LoadOrder.ListedOrder)
            {
                if (listing.Mod is not { } mod) continue;
                var plugin = mod.ModKey.FileName.String;
                try
                {
                    foreach (var ws in mod.Worldspaces)
                    {
                        if (ws.EditorID is { } id) worldNames[ws.FormKey] = id;
                        void Refs(ICellGetter c)
                        {
                            foreach (var p in c.Persistent.Concat(c.Temporary))
                                if (p is IPlacedObjectGetter po) refs[po.FormKey] = new Placed(po, ws.FormKey, plugin);
                        }
                        if (ws.TopCell is { } top) Refs(top);
                        foreach (var block in ws.SubCells)
                            foreach (var sub in block.Items)
                                foreach (var cell in sub.Items)
                                {
                                    Refs(cell);
                                    if (cell.Grid is { } g) cells[(ws.FormKey, g.Point.X, g.Point.Y)] = cell.FormKey;
                                    foreach (var nav in cell.NavigationMeshes)
                                    {
                                        var had = meshes.TryGetValue(nav.FormKey, out var old);
                                        var gx = cell.Grid?.Point.X ?? 0; var gy = cell.Grid?.Point.Y ?? 0;
                                        if (nav.Data?.Parent is IWorldspaceNavmeshParentGetter wp) { gx = wp.Coordinates.Y; gy = wp.Coordinates.X; }
                                        meshes[nav.FormKey] = new Mesh(nav.FormKey, ws.FormKey, gx, gy, nav, plugin, had ? old!.Origin : nav, had ? old!.Versions + 1 : 1);
                                    }
                                }
                    }
                }
                catch (Exception ex) { log($"{plugin}: could not be read for the navmesh audit ({ex.GetType().Name}: {ex.Message})"); }
            }
            log($"Navmesh audit: {meshes.Count} exterior navmeshes, {refs.Count} exterior placed objects.");

            var found = new List<NavFinding>();
            string World(FormKey k) => worldNames.TryGetValue(k, out var n) ? n : k.ToString();
            void Add(string kind, Mesh m, double count, string detail, P3Float at) =>
                found.Add(new NavFinding(kind, World(m.World), (int)Math.Floor(at.X / Cell), (int)Math.Floor(at.Y / Cell), count, m.Key.ToString(), m.Winner, detail, at.X, at.Y, at.Z));
            static P3Float Mid(IReadOnlyList<P3Float> v, INavmeshTriangleGetter t)
            {
                var a = v[t.Vertices.X]; var b = v[t.Vertices.Y]; var c = v[t.Vertices.Z];
                return new P3Float((a.X + b.X + c.X) / 3, (a.Y + b.Y + c.Y) / 3, (a.Z + b.Z + c.Z) / 3);
            }

            // Winning and original terrain per cell.
            var lands = new Dictionary<(FormKey, int, int), (float[,]? Now, float[,]? Was)>();
            (float[,]? Now, float[,]? Was) Land(FormKey w, int x, int y)
            {
                if (lands.TryGetValue((w, x, y), out var hit)) return hit;
                (float[,]?, float[,]?) r = (null, null);
                if (cells.TryGetValue((w, x, y), out var ck))
                {
                    var (now, _) = HeightmapDecoder.ResolveWinningLandscape(ck, env.LinkCache, priority);
                    var first = env.LinkCache.ResolveAllContexts<Cell, ICellGetter>(ck).Reverse()
                        .Select(c => c.Record.Landscape).FirstOrDefault(l => l?.VertexHeightMap is not null);
                    r = (now?.VertexHeightMap is { } n ? HeightmapDecoder.DecodeHeights(n) : null,
                         first?.VertexHeightMap is { } f ? HeightmapDecoder.DecodeHeights(f) : null);
                }
                return lands[(w, x, y)] = r;
            }

            var tris = new Dictionary<(FormKey, int, int), List<(P3Float A, P3Float B, P3Float C, Mesh M)>>();
            var borders = new List<(Mesh M, int Tri, P3Float Mid)>();

            foreach (var m in meshes.Values)
            {
                if (m.Nav.IsDeleted || (m.Nav.MajorRecordFlagsRaw & 0x20) != 0)
                {
                    var was = m.Origin.Data?.Vertices is { Count: > 0 } ov ? ov[0] : new P3Float(m.X * Cell, m.Y * Cell, 0);
                    Add("DeletedNavmesh", m, 1, "Winning record deletes this navmesh.", was);
                    continue;
                }
                if (m.Nav.Data is not { } d || d.Vertices.Count == 0) continue;
                var v = d.Vertices;
                // Pushed far under the map: the usual way to switch a navmesh off without deleting it. Listed, not checked.
                if (v.Count(q => q.Z < -20000) * 2 > v.Count)
                {
                    Add("BuriedNavmesh", m, 1, "Moved far below the map (switched off on purpose).", v[0]);
                    continue;
                }

                // Terrain fit.
                int under = 0, over = 0, stale = 0; P3Float underAt = default, overAt = default, staleAt = default; float worstUnder = 0, worstOver = 0, worstStale = 0;
                foreach (var p in v)
                {
                    var cx = (int)Math.Floor(p.X / Cell); var cy = (int)Math.Floor(p.Y / Cell);
                    var (now, was) = Land(m.World, cx, cy);
                    if (now is null) continue;
                    float lx = p.X - cx * Cell, ly = p.Y - cy * Cell;
                    var h = HeightmapDecoder.GetInterpolatedHeight(now, lx, ly);
                    var diff = p.Z - h;
                    if (diff < -64) { under++; if (-diff > worstUnder) { worstUnder = -diff; underAt = p; } }
                    if (was is null) continue;
                    var h0 = HeightmapDecoder.GetInterpolatedHeight(was, lx, ly);
                    if (Math.Abs(p.Z - h0) < 24 && Math.Abs(h - h0) > 48)
                    {
                        stale++; if (Math.Abs(h - h0) > worstStale) { worstStale = Math.Abs(h - h0); staleAt = p; }
                    }
                    else if (diff > 128 && Math.Abs(h - h0) > 48) { over++; if (diff > worstOver) { worstOver = diff; overAt = p; } }
                }
                if (under >= 3) Add("UnderGround", m, under, $"{under} vertices below the final terrain, worst {worstUnder:F0} units.", underAt);
                if (stale >= 3) Add("StaleHeight", m, stale, $"{stale} vertices still follow the original ground; terrain there moved up to {worstStale:F0} units.", staleAt);
                if (over >= 3) Add("AboveChangedGround", m, over, $"{over} vertices over 128 units above terrain that was changed, worst {worstOver:F0} (bridges and floors can be legitimate).", overAt);

                // Edge links.
                int broken = 0; var why = ""; P3Float brokenAt = default;
                for (var i = 0; i < d.Triangles.Count; i++)
                {
                    var t = d.Triangles[i];
                    if ((t.Flags & NavmeshTriangle.Flag.Deleted) != 0) continue;
                    if (t.Vertices.X < 0 || t.Vertices.X >= v.Count || t.Vertices.Y < 0 || t.Vertices.Y >= v.Count || t.Vertices.Z < 0 || t.Vertices.Z >= v.Count) continue;
                    var key = (m.World, (int)Math.Floor(Mid(v, t).X / Cell), (int)Math.Floor(Mid(v, t).Y / Cell));
                    if (!tris.TryGetValue(key, out var list)) tris[key] = list = new();
                    list.Add((v[t.Vertices.X], v[t.Vertices.Y], v[t.Vertices.Z], m));

                    foreach (var (link, flag, a, b) in new[] {
                        (t.EdgeLink_0_1, NavmeshTriangle.Flag.EdgeLink_0_1, t.Vertices.X, t.Vertices.Y),
                        (t.EdgeLink_1_2, NavmeshTriangle.Flag.EdgeLink_1_2, t.Vertices.Y, t.Vertices.Z),
                        (t.EdgeLink_2_0, NavmeshTriangle.Flag.EdgeLink_2_0, t.Vertices.Z, t.Vertices.X) })
                    {
                        var mid = new P3Float((v[a].X + v[b].X) / 2, (v[a].Y + v[b].Y) / 2, (v[a].Z + v[b].Z) / 2);
                        if ((t.Flags & flag) == 0)
                        {
                            var onBorder = (Math.Abs(v[a].X - v[b].X) < 2 && Math.Abs(v[a].X - Cell * MathF.Round(v[a].X / Cell)) < 2)
                                        || (Math.Abs(v[a].Y - v[b].Y) < 2 && Math.Abs(v[a].Y - Cell * MathF.Round(v[a].Y / Cell)) < 2);
                            if (link < 0 && onBorder) borders.Add((m, i, mid));
                            continue;
                        }
                        string? bad = null;
                        if (link < 0 || link >= d.EdgeLinks.Count) bad = "link index out of range";
                        else
                        {
                            var el = d.EdgeLinks[link];
                            if (!meshes.TryGetValue(el.Mesh.FormKey, out var other)) bad = $"neighbour {el.Mesh.FormKey} does not exist";
                            else if (other.Nav.IsDeleted || other.Nav.Data is not { } od) bad = $"neighbour {el.Mesh.FormKey} is deleted";
                            else if (el.TriangleIndex < 0 || el.TriangleIndex >= od.Triangles.Count) bad = $"neighbour {el.Mesh.FormKey} ({other.Winner}) has no triangle {el.TriangleIndex}";
                            else if (!od.EdgeLinks.Any(x => x.Mesh.FormKey.Equals(m.Key))) bad = $"neighbour {el.Mesh.FormKey} ({other.Winner}) does not link back";
                        }
                        if (bad is not null) { broken++; why = bad; brokenAt = mid; }
                    }
                }
                // Patches nothing can walk onto: a connected group of triangles with no link to another navmesh and no door.
                var seenTri = new bool[d.Triangles.Count];
                var doorTris = d.DoorTriangles.Select(x => (int)x.TriangleBeforeDoor).ToHashSet();
                int islands = 0, islandTris = 0; P3Float islandAt = default; var parts = 0;
                for (var i = 0; i < d.Triangles.Count; i++)
                {
                    if (seenTri[i] || (d.Triangles[i].Flags & NavmeshTriangle.Flag.Deleted) != 0) continue;
                    var stack = new Stack<int>(); stack.Push(i); seenTri[i] = true; int size = 0; var open = false;
                    while (stack.Count > 0)
                    {
                        var j = stack.Pop(); var t = d.Triangles[j]; size++;
                        if (doorTris.Contains(j)) open = true;
                        foreach (var (link, flag) in new[] { (t.EdgeLink_0_1, NavmeshTriangle.Flag.EdgeLink_0_1), (t.EdgeLink_1_2, NavmeshTriangle.Flag.EdgeLink_1_2), (t.EdgeLink_2_0, NavmeshTriangle.Flag.EdgeLink_2_0) })
                        {
                            if ((t.Flags & flag) != 0) open = true;
                            else if (link >= 0 && link < d.Triangles.Count && !seenTri[link]) { seenTri[link] = true; stack.Push(link); }
                        }
                    }
                    parts++;
                    var tv = d.Triangles[i].Vertices;
                    if (!open && tv.X < v.Count && tv.Y < v.Count && tv.Z < v.Count) { islands++; islandTris += size; islandAt = Mid(v, d.Triangles[i]); }
                }
                if (islands > 0) Add("IsolatedPatch", m, islands, $"{islands} patch(es) ({islandTris} triangles) connect to no other navmesh and no door; this navmesh is in {parts} piece(s).", islandAt);

                if (broken > 0) Add("BrokenLink", m, broken, $"{broken} broken link(s); e.g. {why}.", brokenAt);
            }

            // Two different navmeshes covering the same floor.
            var doubled = new Dictionary<(FormKey, FormKey), (Mesh M, Mesh Other, int N, P3Float At)>();
            foreach (var list in tris.Values)
            {
                var bins = new Dictionary<(int, int), List<int>>();
                for (var i = 0; i < list.Count; i++)
                {
                    var t = list[i];
                    for (var bx = (int)Math.Floor(Math.Min(t.A.X, Math.Min(t.B.X, t.C.X)) / 256); bx <= (int)Math.Floor(Math.Max(t.A.X, Math.Max(t.B.X, t.C.X)) / 256); bx++)
                        for (var by = (int)Math.Floor(Math.Min(t.A.Y, Math.Min(t.B.Y, t.C.Y)) / 256); by <= (int)Math.Floor(Math.Max(t.A.Y, Math.Max(t.B.Y, t.C.Y)) / 256); by++)
                        {
                            if (!bins.TryGetValue((bx, by), out var l)) bins[(bx, by)] = l = new();
                            l.Add(i);
                        }
                }
                foreach (var t in list)
                {
                    float x = (t.A.X + t.B.X + t.C.X) / 3, y = (t.A.Y + t.B.Y + t.C.Y) / 3, z = (t.A.Z + t.B.Z + t.C.Z) / 3;
                    if (!bins.TryGetValue(((int)Math.Floor(x / 256), (int)Math.Floor(y / 256)), out var near)) continue;
                    foreach (var i in near)
                    {
                        var o = list[i];
                        if (o.M.Key.Equals(t.M.Key) || o.M.World != t.M.World) continue;
                        var den = (o.B.Y - o.C.Y) * (o.A.X - o.C.X) + (o.C.X - o.B.X) * (o.A.Y - o.C.Y);
                        if (Math.Abs(den) < 1) continue;
                        var u = ((o.B.Y - o.C.Y) * (x - o.C.X) + (o.C.X - o.B.X) * (y - o.C.Y)) / den;
                        var w = ((o.C.Y - o.A.Y) * (x - o.C.X) + (o.A.X - o.C.X) * (y - o.C.Y)) / den;
                        if (u < 0 || w < 0 || u + w > 1 || Math.Abs(u * o.A.Z + w * o.B.Z + (1 - u - w) * o.C.Z - z) > 64) continue;
                        var k = (t.M.Key, o.M.Key);
                        doubled[k] = doubled.TryGetValue(k, out var h) ? (h.M, h.Other, h.N + 1, h.At) : (t.M, o.M, 1, new P3Float(x, y, z));
                        break;
                    }
                }
            }
            foreach (var h in doubled.Values.Where(h => h.N >= 3))
                Add("Overlap", h.M, h.N, $"{h.N} of {h.M.Nav.Data!.Triangles.Count} triangles lie on top of {h.Other.Key} ({h.Other.Winner}, {h.Other.Nav.Data!.Triangles.Count} triangles).", h.At);

            // Two navmeshes meeting on a cell border with neither side linked.
            var byPoint = borders.GroupBy(b => ((int)MathF.Round(b.Mid.X / 8), (int)MathF.Round(b.Mid.Y / 8)));
            var unlinked = new Dictionary<FormKey, (Mesh M, int N, P3Float At, string Other)>();
            foreach (var g in byPoint)
            {
                var list = g.ToList();
                if (list.Select(x => x.M.Key).Distinct().Count() < 2) continue;
                var a = list[0]; var b = list.First(x => !x.M.Key.Equals(a.M.Key));
                if (a.M.World != b.M.World || Math.Abs(a.Mid.Z - b.Mid.Z) > 64) continue;
                unlinked[a.M.Key] = unlinked.TryGetValue(a.M.Key, out var u) ? (u.M, u.N + 1, u.At, u.Other) : (a.M, 1, a.Mid, $"{b.M.Key} ({b.M.Winner})");
            }
            foreach (var u in unlinked.Values) Add("UnlinkedBorder", u.M, u.N, $"{u.N} border edge(s) meet {u.Other} but are not linked.", u.At);

            // Ground the original version covered that no winning navmesh covers now.
            static bool In(float x, float y, P3Float a, P3Float b, P3Float c)
            {
                float d1 = (x - b.X) * (a.Y - b.Y) - (a.X - b.X) * (y - b.Y);
                float d2 = (x - c.X) * (b.Y - c.Y) - (b.X - c.X) * (y - c.Y);
                float d3 = (x - a.X) * (c.Y - a.Y) - (c.X - a.X) * (y - a.Y);
                return !((d1 < 0 || d2 < 0 || d3 < 0) && (d1 > 0 || d2 > 0 || d3 > 0));
            }
            foreach (var m in meshes.Values.Where(x => x.Versions > 1 && !x.Nav.IsDeleted))
            {
                if (m.Origin.Data is not { } o) continue;
                var seen = new HashSet<(int, int)>(); var lost = 0; P3Float at = default;
                foreach (var t in o.Triangles)
                {
                    if (t.Vertices.X >= o.Vertices.Count || t.Vertices.Y >= o.Vertices.Count || t.Vertices.Z >= o.Vertices.Count) continue;
                    var c = Mid(o.Vertices, t);
                    if (!seen.Add(((int)(c.X / 128), (int)(c.Y / 128)))) continue;
                    var key = (m.World, (int)Math.Floor(c.X / Cell), (int)Math.Floor(c.Y / Cell));
                    if (!tris.TryGetValue(key, out var list) || !list.Any(t2 => In(c.X, c.Y, t2.A, t2.B, t2.C))) { lost++; at = c; }
                }
                if (lost >= 3) Add("LostCoverage", m, lost, $"{lost} spot(s) walkable in {m.Key.ModKey} have no navmesh now (can be intentional under new buildings).", at);
            }

            // Buildings and occlusion planes.
            var buildings = new Dictionary<(FormKey, int, int), List<Box>>();
            var planes = new List<Box>();
            foreach (var p in refs.Values)
            {
                var r = p.Ref;
                if (r.IsDeleted || (r.MajorRecordFlagsRaw & 0x820) != 0 || r.Placement is not { } pl || pl.Position.Z < -20000) continue;
                float cos = MathF.Cos(pl.Rotation.Z), sin = MathF.Sin(pl.Rotation.Z), s = r.Scale ?? 1f;
                if (r.Base.FormKey.ModKey.FileName == "Skyrim.esm" && r.Base.FormKey.ID == 0x17)
                {
                    if (r.Primitive is { } prim)
                        planes.Add(new Box(p, pl.Position.X, pl.Position.Y, pl.Position.Z - prim.Bounds.Z / 2, pl.Position.Z + prim.Bounds.Z / 2, prim.Bounds.X / 2, prim.Bounds.Y / 2, cos, sin, "plane"));
                    continue;
                }
                if (Official.Contains(p.Winner) || !env.LinkCache.TryResolve<IStaticGetter>(r.Base.FormKey, out var st)) continue;
                var file = st.Model?.File.ToString() ?? "";
                if (!file.Contains("architecture", StringComparison.OrdinalIgnoreCase)) continue;
                var bb = st.ObjectBounds;
                float hx = (bb.Second.X - bb.First.X) * s / 2, hy = (bb.Second.Y - bb.First.Y) * s / 2, hz = (bb.Second.Z - bb.First.Z) * s;
                if (hx < 100 || hy < 100 || hz < 150) continue;
                float ox = (bb.Second.X + bb.First.X) * s / 2, oy = (bb.Second.Y + bb.First.Y) * s / 2;
                var box = new Box(p, pl.Position.X + ox * cos + oy * sin, pl.Position.Y - ox * sin + oy * cos,
                    pl.Position.Z + bb.First.Z * s, pl.Position.Z + bb.Second.Z * s, hx, hy, cos, sin, st.EditorID ?? file);
                var key = (p.World, (int)Math.Floor(box.Cx / Cell), (int)Math.Floor(box.Cy / Cell));
                if (!buildings.TryGetValue(key, out var list)) buildings[key] = list = new();
                list.Add(box);
            }
            IEnumerable<Box> Near(FormKey w, float x, float y)
            {
                int cx = (int)Math.Floor(x / Cell), cy = (int)Math.Floor(y / Cell);
                for (var i = cx - 1; i <= cx + 1; i++)
                    for (var j = cy - 1; j <= cy + 1; j++)
                        if (buildings.TryGetValue((w, i, j), out var l))
                            foreach (var b in l) yield return b;
            }
            var through = new Dictionary<(FormKey, FormKey), (Mesh M, Box B, int N, P3Float At)>();
            foreach (var kv in tris)
                foreach (var t in kv.Value)
                {
                    var c = new P3Float((t.A.X + t.B.X + t.C.X) / 3, (t.A.Y + t.B.Y + t.C.Y) / 3, (t.A.Z + t.B.Z + t.C.Z) / 3);
                    foreach (var b in Near(t.M.World, c.X, c.Y))
                        if (c.Z > b.MinZ - 16 && c.Z < b.MinZ + (b.MaxZ - b.MinZ) * 0.4f && b.Contains(c.X, c.Y, 0.6f))
                        {
                            var k = (t.M.Key, b.P.Ref.FormKey);
                            through[k] = through.TryGetValue(k, out var h) ? (h.M, h.B, h.N + 1, h.At) : (t.M, b, 1, c);
                        }
                }
            foreach (var h in through.Values.Where(h => h.N >= 3))
                Add("ThroughBuilding", h.M, h.N, $"{h.N} triangles inside {h.B.Name} ({h.B.P.Ref.FormKey}, {h.B.P.Winner}). Likely; check in game.", h.At);

            foreach (var pl in planes)
            {
                var hit = Near(pl.P.World, pl.Cx, pl.Cy).FirstOrDefault(b => !b.P.Winner.Equals(pl.P.Winner, StringComparison.OrdinalIgnoreCase)
                    && b.MaxZ > pl.MinZ && b.MinZ < pl.MaxZ
                    && (b.Contains(pl.Cx, pl.Cy, 0.9f) || pl.Contains(b.Cx, b.Cy, 0.9f)));
                if (hit is null) continue;
                found.Add(new NavFinding("OcclusionInBuilding", World(pl.P.World), (int)Math.Floor(pl.Cx / Cell), (int)Math.Floor(pl.Cy / Cell), 1,
                    pl.P.Ref.FormKey.ToString(), pl.P.Winner, $"Occlusion plane overlaps {hit.Name} ({hit.P.Ref.FormKey}, {hit.P.Winner}). Possible.", pl.Cx, pl.Cy, pl.MinZ));
            }
            return found;
        }
        finally { try { Directory.Delete(merged, true); } catch { /* scratch in %TEMP% */ } }
    }

    public static void WriteCsv(List<NavFinding> found, string path)
    {
        static string Q(string v) => "\"" + v.Replace("\"", "\"\"") + "\"";
        static string F(float v) => v.ToString("F0", CultureInfo.InvariantCulture);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var w = new StreamWriter(path, false, new System.Text.UTF8Encoding(true));
        w.WriteLine("base_game,kind,worldspace,cell_x,cell_y,count,record,winning_plugin,console,x,y,z,detail");
        foreach (var f in found.OrderBy(f => f.BaseGame).ThenBy(f => f.Kind).ThenByDescending(f => f.Count))
            w.WriteLine(string.Join(",", f.BaseGame, f.Kind, Q(f.Worldspace), f.X, f.Y, f.Count, f.Record, Q(f.Plugin), Q($"cow {f.Worldspace} {f.X} {f.Y}"), F(f.WorldX), F(f.WorldY), F(f.WorldZ), Q(f.Detail)));
    }
}
