using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Skyrim;

namespace SeamFinder.Core;

/// <summary>
/// Keeps flat paper world maps (Flat World Map Framework and its map mods) intact in the plugin this tool writes. That plugin carries the
/// worldspace record of every cell it touches, loads late, and so can put the vanilla map camera back: the map then draws as a blank purple
/// texture. Same rule as AnvilLOD.
/// </summary>
public static class FlatWorldMaps
{
    /// <summary>
    /// A flat paper map's worldspace: the map lifted far above the terrain (FWMF and its paper maps write 180,000 to 195,000; vanilla
    /// offsets stay under 20,000). The scale is no sign: the city paper maps set 6 on the walled cities.
    /// </summary>
    public static bool IsFlatMap(IWorldspaceGetter w) => w.WorldMapCellOffset.Z > 100_000f;

    /// <summary>LOD generator output only repeats what it copied, so a map mod removed since must not live on through it.</summary>
    private static bool IsLodOutput(ModKey key) =>
        key.Name.StartsWith("AnvilLOD", StringComparison.OrdinalIgnoreCase) || key.Name.StartsWith("Occlusion", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gives each worldspace in <paramref name="patchMod"/> the camera and map offset of the last plugin that sets a flat map for it,
    /// even when a later plugin has reverted it. Worldspaces without a flat map mod are left as they are; none are added.
    /// </summary>
    /// <returns>How many worldspaces got a flat map's values.</returns>
    public static int Apply(SkyrimMod patchMod, ILinkCache<ISkyrimMod, ISkyrimModGetter> linkCache, IReadOnlySet<string> toolOutputs, Action<string> log)
    {
        int maps = 0;
        foreach (var ws in patchMod.Worldspaces)
        {
            var flat = linkCache.ResolveAllContexts<Worldspace, IWorldspaceGetter>(ws.FormKey, ResolveTarget.Winner)   // winner first
                .FirstOrDefault(c => !toolOutputs.Contains(c.ModKey.FileName.String) && !IsLodOutput(c.ModKey) && IsFlatMap(c.Record));
            if (flat is null) continue;
            ws.MapData = flat.Record.MapData?.DeepCopy();
            ws.WorldMapCellOffset = flat.Record.WorldMapCellOffset;
            ws.WorldMapOffsetScale = flat.Record.WorldMapOffsetScale;
            maps++;
        }
        if (maps > 0) log($"Flat world maps: {maps} worldspace record(s) keep the map mod's camera and map offset.");
        return maps;
    }
}
