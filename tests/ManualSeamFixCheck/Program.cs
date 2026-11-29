// ManualSeamFixer on synthetic terrain. Skyrim.esm: cells A (0,0) flat at 0 and B (0,1) flat at 96 (B is NORTH of A),
// both with upright normals. One queued fix "move A's edge onto B's" must leave A's north edge at B's height, keep the
// interior untouched, recompute the normals near the edge, and be skipped as already-agreeing on a second run.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Environments;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using Noggog;
using SeamFinder.Core;

var dir = Path.Combine(Path.GetTempPath(), "manualfix-check-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
var skyKey = ModKey.FromNameAndExtension("Skyrim.esm");

Landscape Land(uint id, float height)
{
    var l = new Landscape(new FormKey(skyKey, id), SkyrimRelease.SkyrimSE);
    var hm = new sbyte[33, 33];   // flat: every step 0, offset carries the height
    l.VertexHeightMap = new LandscapeVertexHeightMap { Offset = height / 8f, HeightMap = new Array2d<sbyte>(hm) };
    var nrm = new P3UInt8[33, 33];
    for (var x = 0; x <= 32; x++) for (var y = 0; y <= 32; y++) nrm[x, y] = new P3UInt8(0, 0, 127);
    l.VertexNormals = new Array2d<P3UInt8>(nrm);
    return l;
}
Cell MakeCell(uint cellId, uint landId, int x, int y, float height) => new(new FormKey(skyKey, cellId), SkyrimRelease.SkyrimSE)
{ Grid = new CellGrid { Point = new P2Int(x, y) }, Landscape = Land(landId, height) };
Worldspace Ws(params Cell[] cells)
{
    var ws = new Worldspace(new FormKey(skyKey, 0x900), SkyrimRelease.SkyrimSE) { EditorID = "Tamriel" };
    var sub = new WorldspaceSubBlock { BlockNumberX = 0, BlockNumberY = 0 };
    foreach (var c in cells) sub.Items.Add(c);
    var blk = new WorldspaceBlock { BlockNumberX = 0, BlockNumberY = 0 }; blk.Items.Add(sub); ws.SubCells.Add(blk);
    return ws;
}
var sky = new SkyrimMod(skyKey, SkyrimRelease.SkyrimSE);
sky.Worldspaces.Add(Ws(MakeCell(0x800, 0x801, 0, 0, 0f), MakeCell(0x810, 0x811, 0, 1, 96f)));
sky.BeginWrite.ToPath(Path.Combine(dir, "Skyrim.esm")).WithNoLoadOrder().Write();

using var env = GameEnvironmentBuilder<ISkyrimMod, ISkyrimModGetter>.Create(GameRelease.SkyrimSE)
    .WithLoadOrder(new[] { skyKey }).WithTargetDataFolder(dir).Build();
var prio = new Dictionary<ModKey, int> { [skyKey] = 0 };

var ok = true;
void Check(string what, bool pass, string detail = "") { Console.WriteLine($"{(pass ? "PASS" : "FAIL")}: {what}{(detail.Length > 0 ? " - " + detail : "")}"); ok &= pass; }

SkyrimMod NewPatch()
{
    var patch = new SkyrimMod(ModKey.FromNameAndExtension("Groundskeeper.esp"), SkyrimRelease.SkyrimSE);
    patch.ModHeader.MasterReferences.Add(new MasterReference { Master = skyKey });
    return patch;
}
float[,]? PatchHeights(SkyrimMod m)
{
    var cell = m.EnumerateMajorRecords<Cell>().FirstOrDefault(c => c.Grid?.Point.Y == 0);
    return cell?.Landscape?.VertexHeightMap is { } vh ? HeightmapDecoder.DecodeHeights(vh) : null;
}
float GapNorth(float[,] a) { float m = 0; for (var i = 0; i <= 32; i++) m = Math.Max(m, Math.Abs(a[i, 32] - 96f)); return m; }

// ---- one queued fix, A's edge onto B's ----
var patch = NewPatch();
var result = ManualSeamFixer.Apply(patch, env.LinkCache, prio, "Groundskeeper.esp",
    new[] { new ManualSeamFix("Tamriel", 0, 0, 0, 1) }, Console.WriteLine);
foreach (var m in result.Messages) Console.WriteLine("   " + m);
var after = PatchHeights(patch);
Check("the fix was applied", result.Applied == 1 && result.Skipped == 0, $"applied {result.Applied}, skipped {result.Skipped}");
Check("the cell was written into the patch plugin", after is not null);
if (after is not null)
{
    Check("the shared edge now matches the neighbour", GapNorth(after) <= 8f, $"gap now {GapNorth(after):F0} units (was 96)");
    Check("the change fades inward, and the interior far from the edge is untouched", Math.Abs(after[16, 10]) < 0.01f && after[16, 31] > 0.01f,
        $"y=10 {after[16, 10]:F0}, y=31 {after[16, 31]:F0}");
}
var normals = patch.EnumerateMajorRecords<Cell>().FirstOrDefault(c => c.Grid?.Point.Y == 0)?.Landscape?.VertexNormals;
if (normals is not null)
{
    var n = normals[16, 31];
    Check("the normals near the moved edge were recomputed", (sbyte)n.Y != 0, $"normal at (16,31) = ({(sbyte)n.X},{(sbyte)n.Y},{(sbyte)n.Z})");
}
else Check("the normals near the moved edge were recomputed", false, "no normals in the written cell");

// ---- the same fix again: nothing left to do ----
var second = ManualSeamFixer.Apply(patch, env.LinkCache, prio, "Groundskeeper.esp",
    new[] { new ManualSeamFix("Tamriel", 0, 0, 0, 1) }, Console.WriteLine);
Check("a repeat of the same fix is skipped, not applied twice", second.Applied == 0 && second.Skipped == 1,
    $"applied {second.Applied}, skipped {second.Skipped}");

// ---- a fix between cells that do not touch is refused ----
var diagonal = ManualSeamFixer.Apply(patch, env.LinkCache, prio, "Groundskeeper.esp",
    new[] { new ManualSeamFix("Tamriel", 0, 0, 1, 1) }, Console.WriteLine);
Check("cells that do not share an edge are refused", diagonal.Applied == 0 && diagonal.Skipped == 1);

Console.WriteLine(ok ? "ALL PASS" : "FAILED");
try { Directory.Delete(dir, true); } catch { }
return ok ? 0 : 1;
