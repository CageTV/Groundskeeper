// Flat world maps: Vanilla.esm has a vanilla map camera offset, FlatMap.esp lifts it (FWMF style), Revert.esp (loaded later) puts the
// vanilla value back. The patch's worldspace record must end up with the flat values; with no flat map mod, or with only a LOD output
// carrying one (the map mod was removed), it must be left alone.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Skyrim;
using Noggog;
using SeamFinder.Core;

var ok = true;
var key = new FormKey(ModKey.FromNameAndExtension("Vanilla.esm"), 0x900);

SkyrimMod Mod(string name, float z, float scale)
{
    var m = new SkyrimMod(ModKey.FromNameAndExtension(name), SkyrimRelease.SkyrimSE);
    m.Worldspaces.Add(new Worldspace(key, SkyrimRelease.SkyrimSE)
    {
        EditorID = "Tamriel",
        WorldMapCellOffset = new P3Float(0, 0, z),
        WorldMapOffsetScale = scale,
    });
    return m;
}

void Check(string label, SkyrimMod[] order, float patchZ, float wantZ, int wantCount)
{
    var cache = order.ToImmutableLinkCache<ISkyrimMod, ISkyrimModGetter>();
    var patch = Mod("Patch.esp", patchZ, 1f);
    var count = FlatWorldMaps.Apply(patch, cache, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Patch.esp" }, _ => { });
    var z = patch.Worldspaces.First().WorldMapCellOffset.Z;
    var pass = count == wantCount && Math.Abs(z - wantZ) < 0.5f;
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")}: {label}: offset z {z} (expected {wantZ}), {count} worldspace(s)");
    ok &= pass;
}

var vanilla = Mod("Vanilla.esm", 4000f, 1f);
var flat = Mod("FlatMap.esp", 190000f, 1f);
var revert = Mod("Revert.esp", 4000f, 1f);
var lod = Mod("AnvilLOD.esp", 190000f, 1f);

Check("flat map reverted by a later plugin", new[] { vanilla, flat, revert }, 4000f, 190000f, 1);
Check("flat map is the winner", new[] { vanilla, flat }, 4000f, 190000f, 1);
Check("no flat map mod", new[] { vanilla, revert }, 4000f, 4000f, 0);
Check("only an old LOD output has it", new[] { vanilla, lod }, 4000f, 4000f, 0);
Console.WriteLine(ok ? "ALL PASS" : "FAILED");
return ok ? 0 : 1;
