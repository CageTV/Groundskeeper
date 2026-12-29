# Changelog

## 1.0.7 (2026-12-28)

- Flat world maps (Flat World Map Framework and its map mods): a worldspace that any map mod gives a flat map now keeps its camera and map offset in the output, even if a later plugin had reverted them.
- Command line: new read-only `--navmesh-audit=<report.csv>` check of exterior navmesh and occlusion planes, marking what the base game already has. It changes no plugin.

## 1.0.6 (2026-12-01)

- Seams: a shared edge that is off by a single height step (8 units) is now repaired. The seam guard used to ignore gaps up to 8 units, which left a hairline crack at one vertex between two cells (for example Katla's Farm, cells -19,23 and -18,23). It now repairs gaps over 4 units.
- Seams: the guard no longer undoes a repair on a cell that was already steep before the repair, which had opened a large seam in one cell while testing the lower tolerance.

## 1.0.5 (2026-11-30)

- Floating objects: a road piece or bridge whose origin sits in a hollow or river bed, but whose ends rest on ground at its own height, is no longer lowered into the hollow (it was buried). A reference above the terrain at its origin is left alone when the ground around it - on a ring, or on both opposite sides at the object's own reach - is within the threshold of its original height. On a full load order (about 1,700 flagged objects), every correction of 200 units or more was unchanged; the ones no longer made were all between 96 and 172 units.

## 1.0.4 (2026-11-29)

- Problem map: the side you queue is shown on the button itself - the chosen **Match neighbour** button turns orange with dark text, and the other stays grey, so the direction you picked is visible without reading the queue line. Choosing the opposite side replaces the queued direction (a seam is fixed one way), and a seam that is already queued shows its side again when you select it.

## 1.0.3 (2026-11-29)

- The version is on screen: under the tagline in the header and in the title bar, read from the build itself.
- Problem map: clicking a height seam shows **both sides** of the edge - the cell and the plugin on each side, whether that plugin is the base game, and which mod each hand fix would lean toward. The 3D view shows the same panel, so a seam picked there reads exactly as it does in the map.

## 0.2.0 (2026-11-29)

- Problem map: a height seam you click now offers **Match neighbour** in both directions - pull this cell's edge onto the neighbour's, or the neighbour's onto this one's. The chosen side is moved, the change fades out over four vertices, the heights are re-encoded and the affected normals recomputed; the cell keeps its references, water and flags. The fix is queued per MO2 instance ("Tamriel (5,-2) -> (5,-1)") and applied by the next Generate **before** the seam guard, so a hand fix is encoded and guarded exactly like a generated cell: if it opens a seam the guard cannot settle, the guard reverts it. A repeated or non-adjacent fix is refused, and the log says which.
- The order is now Preview -> problem map -> Generate. **Preview** is the primary (orange) button; when it finishes it opens the problem map (whether or not *Open the problem map after Generate* is ticked), and the map has a **Generate** button that closes it and runs the full generation with the fixes you queued. One map window at a time, and a preview still writes nothing.
- Fix: the **Merge** chip in the pass strip pulsed orange forever after a successful run. The finish signal was sent ahead of the queued log lines, so the last `== Merge ==` heading re-activated the chip just after it had been marked done.

## 0.1.2 (2026-11-11)

- Fix: Mod Organizer 2 setups where `ModOrganizer.ini` is not in the same folder as `profiles` and `mods` (a global instance, or a custom base directory) no longer fail with "Pick your MO2 instance folder" or an empty profile list. Either folder can be entered; Groundskeeper reads the ini's `base_directory`, `mod_directory`, `profiles_directory` and `overwrite_directory` (so an overwrite folder or mods folder moved elsewhere is used too). With no ini found at all, a base folder with a `profiles` folder works if the game folder is filled in. The window shows which profiles folder it found.

## 0.1.1 (2026-11-10)

- Fix: when one of the passes (seams, texture layers, roads, floating objects) needed more than 255 masters and was written as several staging plugins, only the first file reached the merge, so the cells in the others were lost. Every file a pass writes now goes into the merge, and the log says when a pass split.

## 0.1.0 (2026-11-08)

First build of Groundskeeper: one app that replaces running Landscape Seam Fixer, Landscape Texture Fixer,
Road Mask Merger, Floating Object Fixer and PatchForeman separately.

- Problem map: **3D view** button opens the full-resolution terrain of a block of cells (3x3 to 7x7) around a mark as a 3D model (drag to rotate, right-drag to pan, wheel to zoom), with water, cell borders and the seam, water, texture and floating marks drawn on it, and buttons to step to the next cell. Floating objects left alone are drawn where they really are (a block for the object, a post down to the ground); **Save picture...** writes the view to a PNG. Click a floating object or a seam in the 3D view to select it: the details and a console command appear in the side panel: for a floating object `player.moveto <ID>` (the ID is worked out from the scanned load order), for a seam `cow <worldspace> <x> <y>`.
- One shared library (`Groundskeeper.Seams`) instead of five diverging copies of `SeamFinder.Core`.
- Mod Organizer 2, and Vortex / plain install (the game's `Data` folder).
- Scan lists every mod that overwrites trusted terrain or water; nothing is reverted unless ticked.
- Ordered terrain winners and an ordered list of water mods to protect.
- Seam, texture-layer, road and floating-object passes merged into one plugin, split on the 255-master
  limit and ESL-flagged when it fits.
- A guard against "Two records with the same FormKey" write errors.
- Landscape Fixer's `LandscapeFixer.esp` is never read as a terrain source.
- Fix: the game masters (Skyrim.esm, the DLCs) no longer make every plugin a trusted "patch", which had
  stopped the earlier tools from restoring any landscape. Official and Creation Club plugins are always
  trusted.
- Floating-object pass no longer needs Python, PyNifly or SciPy: collision is read in-process with the pure-C# Nifly
  library (no native DLLs, no Visual C++ runtime), checked against the old PyNifly output on real meshes and, end to end,
  against the previous reader (byte-identical plugin on a 453-plugin list).
- `--water-report`: read-only CSV of neighbouring cells whose water disagrees (candidate "random water squares"); no automatic fix yet.
- Road inputs explained in the window (hint, Browse button, live check of the road mask folder); a wrong folder skips the
  road pass with a clear message instead of failing. ACMOS Road Generator credited; its images are not bundled.
- The merged plugin is now `Groundskeeper.esp` (earlier test builds wrote `LandscapeTerrain.esp`; that name is still recognised as
  this tool's own output and replaced).
- MO2: the instance and profile are detected when started from MO2, the output defaults to a "Groundskeeper Output" mod folder in the MO2 mods folder (created
  on Generate), and settings are kept per instance.
- Passes: trust Northern Vanaheimr Roads (main plugin and patches) as a terrain source; new Preferred road mod (for road mods that edit the landscape).
- **Problem map** window (button, or *Open the problem map after Generate*) and `--problem-map` / `--with` / `--without` on the command line: a
  read-only scan of the load order, outputs included, drawn on a terrain map (height, water and texture seams, floating objects left
  alone), with filters, a ranked list, details and a copyable `cow` console command. Seams are credited to the mods that cause them (it can
  look through Landscape Fixer's output) and seams where both sides are Bethesda's own plugins are hidden by default.
- **Faster.** The floating-object pass is about three times faster (it was re-reading the same cells and base records, and scanning whole
  archive file lists for every mesh lookup), and a Scan's plan is reused by the Generate that follows. Output is byte-identical to before on
  the author's list. The log now prints how long each phase took.
- Window: in the conflict list the Make winner button now comes before the tick, rows have the name in bold with the numbers on a second line and
  alternating shading, and the arrow buttons of the winners and water lists are at the left.
- `GROUNDSKEEPER_CONFIG` selects a different settings file.
- New look, first part: the Groundskeeper mark as the app icon (a dark tile with the mountain in orange; strokes thickened for the small sizes) and as a
  glowing header logo, a gradient title, and a strip of passes (Seams, Textures, Roads, Floating, Merge) that lights up while a run goes.
- Seam guard: before saving, every written cell is checked against its neighbours; a gap the plugin itself introduced is repaired (edge pulled to
  the neighbour, blended inward, heights re-encoded, normals recomputed), or the cell keeps its previous terrain if the repair would be too steep.
- Terrain winners: a mod you add is placed in its load-order position and can then be moved; Sort by load order resets the list.
- Tests: `TerrainEditCheck`, `TerrainPriorityCheck`, `PlacedChildDeduperCheck`, `CollisionCheck`, `EdgeGuardCheck`.
