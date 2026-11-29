// Hand-made seam repairs, queued from the problem map and written inside the merge - before EdgeGuard runs - so a hand
// fix is written and guarded exactly like a generated one.
//
// The repair is the same operation EdgeGuard performs automatically when a pass opens a gap: pull one cell's edge
// vertices onto the neighbouring cell's edge, fade the change out over the next few vertices so no cliff appears, then
// re-encode the heights and recompute the normals the move affects. The difference is only that a person chooses
// WHICH cell moves, from a mark that says how big the step is.
//
// Nothing here decides whether a seam should be fixed: that is the user's call, per mark. Anything it cannot do safely
// is skipped with a line in the log, and never half-written.

using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Skyrim;
using Noggog;

namespace SeamFinder.Core;

public static class ManualSeamFixer
{
    public sealed record Result(int Applied, int Skipped, IReadOnlyList<string> Messages);

    /// <summary>
    /// Applies <paramref name="fixes"/> to <paramref name="patchMod"/>, creating an override of each cell it touches in
    /// the plugin's own context (the same way the generated passes do). Returns what was applied and what was skipped.
    /// </summary>
    public static Result Apply(
        SkyrimMod patchMod,
        ILinkCache<ISkyrimMod, ISkyrimModGetter> linkCache,
        Dictionary<ModKey, int> priorityIndex,
        string outputPluginName,
        IEnumerable<ManualSeamFix> fixes,
        Action<string>? log = null)
    {
        var messages = new List<string>();
        var applied = 0;
        var skipped = 0;

        // Every exterior cell of the load order, by worldspace EditorID (that is how the problem map names them) and grid
        // square. Reading the winner here mirrors EdgeGuard and HeightmapDecoder: the load order decides, never this tool.
        var byGrid = new Dictionary<(string Ws, int X, int Y), (FormKey Cell, FormKey Worldspace)>();
        foreach (var ctx in linkCache.WinningContextOverrides<Cell, ICellGetter>(linkCache))
        {
            var cell = ctx.Record;
            if (cell.Grid is null) continue;
            if (!ctx.TryGetParentSimpleContext<IWorldspaceGetter>(out var ws)) continue;
            var name = ws.Record.EditorID ?? ws.Record.FormKey.ToString();
            byGrid[(name.ToLowerInvariant(), cell.Grid.Point.X, cell.Grid.Point.Y)] = (cell.FormKey, ws.Record.FormKey);
        }

        // Cells this plugin already holds (the merge writes them first, so a hand fix lands on top of that terrain
        // rather than on the terrain underneath it).
        var patchCells = new Dictionary<(FormKey Ws, int X, int Y), Cell>();
        void IndexPatchCells()
        {
            patchCells.Clear();
            foreach (var ws in patchMod.Worldspaces)
                foreach (var block in ws.SubCells)
                    foreach (var sub in block.Items)
                        foreach (var cell in sub.Items)
                            if (cell.Grid is { } g) patchCells[(ws.FormKey, g.Point.X, g.Point.Y)] = cell;
        }
        IndexPatchCells();

        foreach (var fix in fixes)
        {
            var dx = fix.ToX - fix.FromX;
            var dy = fix.ToY - fix.FromY;
            if (Math.Abs(dx) + Math.Abs(dy) != 1)
            {
                skipped++;
                messages.Add($"  skipped {fix}: those cells do not share an edge (they must be one grid square apart).");
                continue;
            }

            var wsKey = fix.Worldspace.ToLowerInvariant();
            if (!byGrid.TryGetValue((wsKey, fix.FromX, fix.FromY), out var from) ||
                !byGrid.TryGetValue((wsKey, fix.ToX, fix.ToY), out var to))
            {
                skipped++;
                messages.Add($"  skipped {fix}: one of the two cells has no terrain in this load order.");
                continue;
            }

            // The cell we move: resolved around this tool's own output so a stale output of ours is never read back.
            var fromCtx = linkCache.ResolveAllContexts<Cell, ICellGetter>(from.Cell, ResolveTarget.Winner)
                .FirstOrDefault(c => !c.ModKey.FileName.String.Equals(outputPluginName, StringComparison.OrdinalIgnoreCase));
            if (fromCtx is null)
            {
                skipped++;
                messages.Add($"  skipped {fix}: the moving cell exists only in this tool's own output.");
                continue;
            }

            // A cell this run already wrote keeps exactly what the merge put there (its own landscape, its children, its
            // water); only a cell new to the patch is created here.
            Cell writable;
            if (patchCells.TryGetValue((from.Worldspace, fix.FromX, fix.FromY), out var existing))
            {
                writable = existing;
            }
            else
            {
                writable = fromCtx.GetOrAddAsOverride(patchMod);

                // GetOrAddAsOverride deep-copies a Cell's plain fields only: the placed children, the Landscape sub-record
                // and the cell-level water/flags come back empty, and a patch that loads last would then win with empty child
                // lists and no water. Same preservation every other pass in this family needed - see TextureLayerFixer and
                // RoadTerrainMerger for the two that were bitten by it.
                foreach (var persistent in fromCtx.Record.Persistent)
                    writable.Persistent.Add((IPlaced)persistent.DeepCopy());
                foreach (var temporary in fromCtx.Record.Temporary)
                    writable.Temporary.Add((IPlaced)temporary.DeepCopy());

                // The Landscape can belong to a different plugin than the cell's own winner (a later plugin can win the cell by
                // placing something in it without re-declaring the terrain) - resolve it the same way every other pass does.
                var (winningLandscape, _) = HeightmapDecoder.ResolveWinningLandscape(from.Cell, linkCache, priorityIndex);
                if (winningLandscape is null)
                {
                    skipped++;
                    messages.Add($"  skipped {fix}: the moving cell has no landscape record in this load order.");
                    continue;
                }
                writable.Landscape = winningLandscape.DeepCopy();
                if (fromCtx.Record.Water.FormKeyNullable.HasValue)
                    writable.Water = fromCtx.Record.Water.AsSetter().AsNullable();
                writable.WaterHeight = fromCtx.Record.WaterHeight;
                writable.Flags = fromCtx.Record.Flags;
            }

            if (writable.Landscape is not { VertexHeightMap: { } heightMap })
            {
                skipped++;
                messages.Add($"  skipped {fix}: the moving cell has no landscape record.");
                continue;
            }

            var before = HeightmapDecoder.DecodeHeights(heightMap);

            // The neighbour's edge as the game will see it: our merged terrain if this run already wrote that cell,
            // otherwise the load order's winner.
            float[,] neighbour;
            if (patchCells.TryGetValue((to.Worldspace, fix.ToX, fix.ToY), out var patchedTo) &&
                patchedTo.Landscape?.VertexHeightMap is { } patchedMap)
            {
                neighbour = HeightmapDecoder.DecodeHeights(patchedMap);
            }
            else
            {
                var (winner, _) = HeightmapDecoder.ResolveWinningLandscape(to.Cell, linkCache, priorityIndex);
                if (winner?.VertexHeightMap is null)
                {
                    skipped++;
                    messages.Add($"  skipped {fix}: the neighbour's cell has no landscape record.");
                    continue;
                }
                neighbour = HeightmapDecoder.DecodeHeights(winner.VertexHeightMap);
            }

            var gap = EdgeGuard.EdgeGap(before, dx, dy, neighbour);
            if (gap <= EdgeGuard.Tolerance)
            {
                skipped++;
                messages.Add($"  skipped {fix}: the two edges already agree ({gap:F0} units, within the heightmap's own rounding).");
                continue;
            }

            var edited = (float[,])before.Clone();
            EdgeGuard.PullEdge(edited, dx, dy, neighbour);
            if (EdgeGuard.MaxAdjacentStep(edited) > 1000f)
            {
                skipped++;
                messages.Add($"  skipped {fix}: closing the {gap:F0}-unit gap would need a step too steep for the terrain format.");
                continue;
            }

            var (offset, deltas, decoded) = EdgeGuard.Encode(edited);
            var land = writable.Landscape!;
            land.VertexHeightMap = new LandscapeVertexHeightMap { Offset = offset, HeightMap = new Array2d<sbyte>(deltas) };
            EdgeGuard.RecomputeNormals(land, before, decoded);
            patchCells[(from.Worldspace, fix.FromX, fix.FromY)] = writable;
            applied++;

            var now = EdgeGuard.EdgeGap(decoded, dx, dy, neighbour);
            messages.Add($"  {fix}: edge gap {gap:F0} -> {now:F0} units (the change fades out over the next {EdgeGuard.BlendWidth} vertices)");

            // What the move disturbs. Neither of these stops the fix - the user asked for it on this seam - but both are
            // things the game will show and no tool in this family moves placed references or water on its own.
            if ((writable.WaterHeight is { } waterHeight && waterHeight < 1_000_000f) || writable.Water.FormKeyNullable.HasValue)
                messages.Add($"    this cell has its own water plane; check in game that the water still sits right on the moved ground.");

            var movedRefs = 0;
            var worstRef = 0f;
            foreach (var reference in writable.Persistent.Concat(writable.Temporary))
            {
                if (reference.Placement is null) continue;
                var localX = reference.Placement.Position.X - fix.FromX * 4096f;
                var localY = reference.Placement.Position.Y - fix.FromY * 4096f;
                if (localX is < 0f or > 4096f || localY is < 0f or > 4096f) continue;
                var vx = Math.Clamp((int)Math.Round(localX / 128f), 0, 32);
                var vy = Math.Clamp((int)Math.Round(localY / 128f), 0, 32);
                var moved = Math.Abs(decoded[vx, vy] - before[vx, vy]);
                if (moved <= 1f) continue;
                movedRefs++;
                if (moved > worstRef) worstRef = moved;
            }
            if (movedRefs > 0)
                messages.Add($"    {movedRefs} placed reference(s) stand on ground that moved (up to {worstRef:F0} units); they are not moved.");
        }

        log?.Invoke($"Manual seam fixes: {applied} applied, {skipped} skipped.");
        return new Result(applied, skipped, messages);
    }
}
