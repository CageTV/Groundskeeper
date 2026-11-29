# Groundskeeper

**Version 0.1.0.** See [CHANGELOG.md](CHANGELOG.md).

One app for the landscape problems in a big Skyrim Special Edition / Anniversary Edition load order.
Groundskeeper scans your load order, shows you **which mods overwrite which terrain and water**, and
writes **one** patch plugin that repairs only what *you* choose. It replaces running Landscape Seam
Fixer, Landscape Texture Fixer, Road Mask Merger, Floating Object Fixer and PatchForeman one after
another, and it is built to work **alongside Landscape Fixer by Cl3mus33** (see below).

> **Read this first.** Groundskeeper was tested by its author on one large Mod Organizer 2 load order (about 450 plugins):
> the output was loaded in game and the road pass was run on real road data. Vortex / plain-install mode has not been
> tried on a real Vortex setup. It writes a plugin, never touches your other files, and does nothing you did not tick, but
> review the log, test on a copy of your profile, and keep your saves backed up.

## Why this exists

Every landscape tool runs into the same question: when two mods edit the same cell, whose terrain
should win? The old tools answered it with a built-in trust list and then silently restored the
"trusted" terrain. Groundskeeper makes the answer visible and puts you in charge:

1. **Scan.** It lists every mod that overwrites terrain or water that a trusted plugin (the game,
   the DLCs, Creation Club, known patches) authored, with how many cells, how many height units,
   and what it would be reverted to.
2. **Decide.** Nothing is reverted unless you tick it. Nothing ticked means no terrain or water
   changes at all.
3. **Choose winners.** Put mods in an ordered list and the highest one wins wherever they conflict,
   instead of whichever loads last.
4. **Generate.** One plugin, `Groundskeeper.esp` by default, split automatically if a plugin
   would pass the 255-master limit and flagged ESL when it fits.

## What it does

| Pass | What it does |
|---|---|
| **Seams** | Restores terrain (height, normals, vertex colour) and water that a later mod overwrote, only for the mods you ticked. Skips cells that have their own water plane or where placed objects would move, and reports them. |
| **Texture layers** | Adds a small blend hint where neighbouring cells show a hard texture boundary. Optional; review these in game. |
| **Roads** | Reconciles a road mod's terrain with the rest. Runs only if you name a road source plugin **and** give it the road images from [ACMOS Road Generator](https://www.nexusmods.com/skyrimspecialedition/mods/79205) (not included; see below). |
| **Floating objects** | Re-grounds floating or sunken placed references, checking each against the real Havok collision of nearby meshes, read in-process (no Python needed). Off by default, and it flags many references, so read the log. |
| **Preferred road mod** | Pick one road mod that **edits the landscape** (reshapes terrain heights, like Northern Roads or Northern Vanaheimr Roads): its terrain wins wherever it conflicts, and its own patches rank above it. Road mods that only change textures do not count. |
| **Terrain winners** | You set the order of conflicting mods; the highest wins. A mod you add is placed where the load order has it (the one loaded last on top) and you can then move it with the arrows, or press Sort by load order to put them back. Written through the same safety checks as the seam pass. |
| **Water mods** | Protects the water mods you tick (CS Water Mod, Water for ENB, RealisticWaterTwo, Simplicity of Sea and anything else with "water" in its name). Wherever another plugin overwrote one, its water is restored. The list is in priority order: first wins. |
| **Water seam report** | Read-only (command line, `--water-report`). Lists neighbouring cells whose water height, type or presence disagrees where the shared edge is below the water, as a CSV with the winning plugin of each cell. Rivers and waterfalls legitimately step between cells, so these are candidates to check in game, not a fix. |
| **Seam guard** | Runs on every cell Groundskeeper writes, just before the plugin is saved. If a pass left a cell with a height gap against its neighbour that was **not there before** (for example a road merged into one cell while the next cell, from another mod, kept its old edge), the cell's edge is pulled to the neighbour and the change fades out over four vertices, the heights are re-encoded and the affected normals recomputed. It never touches a cell Groundskeeper does not write, so a seam that already exists in another mod stays that mod's. On the author's list it took the seams introduced by a run from 18 to 0. |
| **Problem map** | Read-only. A window (button **Problem map...**, or tick *Open the problem map after Generate*) that scans your load order, outputs included, and draws what may **still** be wrong on a terrain map: height seams, possible water seams, floating objects left alone, and (optional, noisy) texture seams. Click a mark for the details and a `cow <worldspace> <x> <y>` console command that moves you there in game. It credits each seam to the mods that cause it, looking through Landscape Fixer's output, and hides seams that both come from Bethesda's own plugins. Marks are candidates, not proof. On a height seam the panel offers **Match neighbour** in both directions: it queues that pull as a hand fix, which Generate applies before the seam guard, so it is encoded and guarded like any generated cell. **3D view** opens the real terrain around a mark (or the last cell you clicked) as a 3D model you can rotate, pan and zoom, with the marks on it: a height seam shows as a red wall where the ground steps, and a floating object appears where it hangs. *Save picture...* exports the view as a PNG. Also on the command line: `--problem-map`. |
| **Merge** | Folds every pass into the single output plugin using the PatchForeman merge, including a guard that stops "Two records with the same FormKey" write errors. |

Official content (the game masters, Creation Club plugins) is always trusted and never offered for
revert.

## Roads: the road mask folder

The road pass needs to know where the roads are. It reads the road overlay images that ship with
**ACMOS Road Generator** by DoubleYouC (Nexus 79205). They are not bundled here (their licence is CC BY-NC-SA).
Download that mod, extract it, and set **Road mask folder** to the folder that holds `Roads` and `Paths Only`,
each with a folder per worldspace (for example `Roads\tamriel\tamriel.32.-4.-2.png`). The window checks the
folder as you type and says what is wrong. Also name the **Road source plugin** (the road mod, for example
`Northern Roads.esp`); with that box empty the road pass is skipped.

## Works with Landscape Fixer (Cl3mus33)

[Landscape Fixer](https://www.nexusmods.com/skyrimspecialedition/mods/198142) by Cl3mus33 replaces
Snow Fixer and AutoBlend. Groundskeeper does not include, copy or call any of its code. It is only
**compatible** with it:

- `LandscapeFixer.esp` is never read as a terrain source, so what Landscape Fixer generates never
  feeds into Groundskeeper's repairs, and the other way round.
- Run them in either order. Neither reads the other's output.
- Keep both plugins enabled. Groundskeeper's plugin goes after your landscape mods.

If you re-run Groundskeeper, its own earlier plugins are excluded from the scan automatically.

## Using it

Download the zip from the [releases page](https://github.com/CageTV/Groundskeeper/releases), unzip it anywhere and run
`Groundskeeper.exe`. It is a .NET 10 app: install the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0)
first. Or build from source (see below).

1. **Pick your mod manager.**
   - **Mod Organizer 2:** pick your instance folder and a profile. Either folder works: the one with
     `ModOrganizer.ini`, or your MO2 base folder (the one with `profiles` and `mods`). Groundskeeper reads
     `ModOrganizer.ini` (including a global instance's under `%LOCALAPPDATA%\ModOrganizer`) to find the profiles,
     mods and overwrite folders and the game folder, even when they are in different places or moved.
     Started from MO2's executables list it finds the instance by itself.
   - **Vortex or a plain install:** it reads the game's `Data` folder and plugin list. Leave the
     game folder empty to find it from the registry, or pick it.
2. **Output folder.** In Mod Organizer 2 you can leave it empty: Groundskeeper uses (and creates, when it
   generates) a "Groundskeeper Output" mod folder in your MO2 mods folder, like Landscape Fixer does with its own,
   and fills in the MO2 instance and profile itself when started from MO2. Refresh MO2 to see the new mod. With
   Vortex or a plain install, leave it empty to write the plugin straight into the game's `Data` folder (enable it in your plugin list), or pick another folder. Only this tool's own plugin names in it are ever replaced;
   nothing else is deleted.
3. Press **Scan for terrain conflicts**. Tick the mods whose terrain or water should be reverted,
   use **Make winner** on mods that should win, and tick the water mods to protect.
4. Press **Preview** first (the orange button). It runs everything, seam guard included, and writes nothing;
   when it finishes it opens the problem map so you can flag fixes (step 6). Then press **Generate**.
5. Enable `Groundskeeper.esp` (and any `_2`, `_3` files, adjacent in load order) after your
   landscape mods.
6. The **Problem map** opens by itself after a Preview (button **Problem map...** otherwise). On a **height
   seam**, *Match neighbour* queues a fix for one of the two cells; **Generate** (in the map or the main
   window) writes it, guarded like any other cell. Everything else - water, texture and floating marks -
   is still a manual fix in the Creation Kit or a patch of your own; the map gives you the cell and the
   console command. Apart from the queued fixes, the map writes nothing.

### If Windows Defender flags the download

The release is an unsigned build, and Defender's machine-learning heuristic sometimes names a freshly
uploaded, unsigned archive `Trojan:Script/Wacatac.B!ml` (threat ID 2147735503) the moment it is
downloaded from GitHub. The archive is what gets flagged: `Groundskeeper.exe` inside it scans clean on
its own - the 0.2.0 asset was repacked with 7-Zip for exactly that reason, contents unchanged. Check what
you downloaded against the SHA-256 on the release page (0.2.0:
`a88234fb2515df3312be9f7904b127b72c59ba0ca42c0bf2b9e10912654104af`), or fetch it without a browser:

    gh release download v0.2.0 -R CageTV/Groundskeeper

If Defender still quarantines it, allow it from **Windows Security > Virus & threat protection >
Protection history**, or report the false positive at <https://www.microsoft.com/en-us/wdsi/filesubmission>
so it is fixed for everyone. A code-signing certificate is the long-term fix; there is none yet.

### Command line

```
GroundskeeperCli --mo2 <instance> <profile> --output=<folder> [options]
GroundskeeperCli --direct [--game=<install or Data folder>] --output=<folder> [options]

  --plan                     list the mods that overwrite trusted terrain or water, then exit
  --water-report=<file.csv>  read-only: list neighbouring cells whose water disagrees (candidate water seams), then exit
  --problem-map=<file.csv>   read-only: scan the load order for what may STILL be wrong (height / texture / water seams, floating objects), write a CSV, then exit
  --with=<plugin path>       (with --problem-map, repeatable) preview that plugin at the end of the load order, e.g. a fresh output you have not enabled yet
  --without=<plugin name>    (with --problem-map, repeatable) leave that plugin out: what would remain if it were off
  --revert=<plugin>          revert that plugin's terrain and water (repeatable)
  --winner=<plugin>          terrain winner, first = highest priority (repeatable)
  --water-mod=<plugin>       protect that water mod, first = highest priority (repeatable)
  --no-seams  --no-textures  --floating  --floating-threshold=96  --floating-worldspace=Tamriel
  --road-plugin=<esp>  --road-masks=<folder>   (ACMOS Road Generator's road images; see "Roads")
  --trust-northern-roads  --trust-vanaheimr-roads  --match-neighbors
  --preferred-road=<plugin>  a road mod that edits the landscape: its terrain wins conflicts
  --name=Groundskeeper.esp
  --write                    write the plugin (the default is a dry run)
```

## Safety

- Preview and the command line default to a **dry run**; only Generate / `--write` writes.
- It never edits an existing plugin. It writes a new one.
- Generate refuses an output folder that is, or looks like, the game's `Data` folder or install.
- It never changes your load order or your mod manager's files.
- Your own settings are kept in `%APPDATA%\Groundskeeper` (one file per MO2 instance when started from MO2, otherwise
  `settings.json`). Set the `GROUNDSKEEPER_CONFIG` environment variable to a file path to use a different settings
  file, for example for tests.

## Known limits

- **Tested on one load order.** The author checked the output in game on a large MO2 list; other lists are not verified.
  Preview results are plans, not proof the cells look right.
- **The problem map lists candidates.** A river or waterfall can legitimately step between cells, and a mark can be a
  harmless texture boundary. It does not fix anything; on the author's list most remaining height seams were the
  Northern Vanaheimr Roads patches, not this tool.
- **Speed.** On the author's 445-plugin list a full run (seams, textures, floating, merge) takes about 35 seconds. The first
  scan is the slowest part; a repeat Scan or a Generate right after it reuses its results.
- **Vortex / plain-install ("direct") mode is untested on a real Vortex setup.** It was only run on a vanilla game folder
  with Creation Club. In this mode the plugin is written straight into the game's `Data` folder. Launching from MO2's
  executables list was tested and works.
- **Floating objects** is off by default. It reads each mesh's real collision in-process (compressed
  meshes, boxes, convex shapes, lists and transforms; capsules and spheres are skipped on purpose), but it
  only moves references that are clearly floating and leaves deeply sunk ones alone as likely deliberate.
  On the author's list it flagged 986 references and would correct 114: review before trusting it.
- **Cells with their own water plane**, and cells where placed objects would move, are skipped for
  terrain reverts by design. They are listed in the log for a manual look.
- **Water protection can touch many cells.** On the author's list, protecting one water mod restored
  its water in 657 cells; check the log before generating.
- Skyrim SE / AE only. No Legendary Edition, no VR testing.

## A bug fixed on the way

While building Groundskeeper's tests it turned out that the shared trust logic in the earlier tools
counted **every plugin that lists `Skyrim.esm` as a master** as a trusted "patch of Skyrim.esm". Since
nearly every plugin does, the seam and texture tools found no untrusted overwriter and restored
nothing on landscape. Groundskeeper fixes this (the game masters can no longer make a plugin
trusted) and covers it with `tests/TerrainEditCheck`. The earlier standalone releases still have it.

## Building

```
dotnet build src/LandscapeHybrid.UI        # Groundskeeper.exe
dotnet build src/LandscapeHybrid.Cli       # GroundskeeperCli.exe
dotnet run --project tests/TerrainEditCheck
dotnet run --project tests/TerrainPriorityCheck
dotnet run --project tests/PlacedChildDeduperCheck
dotnet run --project tests/EdgeGuardCheck
dotnet run --project tests/CollisionCheck -- <reference.json>   # optional: compares against reference collision output; needs game meshes
```

Needs the .NET 10 SDK. Libraries: Mutagen 0.54.4, System.Drawing.Common.

## Credits and licence

See [CREDITS.md](CREDITS.md) and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Groundskeeper is
licensed CC BY-NC-SA 4.0 ([LICENSE](LICENSE)), like the other Landscape tools: free to use, share and adapt
with credit, not for sale or any commercial use. The libraries it uses keep their own licences.
