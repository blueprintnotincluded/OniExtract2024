# Building image export — design notes

Read before changing the render path, the pose selection, or how `uiImageRect` reaches
`building.json`. Root guide: [CLAUDE.md](../../CLAUDE.md).

## What this directory does

Re-renders every buildable building, a fixed list of terrain features (geysers, vents,
volcanoes, the oil reservoir; `TerrainFeaturePrefabNames`) and every `Plant`-tagged prefab,
as a hi-res icon from its **live kanim**, at 200 px/cell, and overwrites the low-res atlas
sprites the game-data export wrote to `ui_image/`. Terrain features and plants have no
`Building`, so their footprint comes from `KBoxCollider2D` (terrain) or `OccupyArea`
(plants, `PlantFootprint`) and their rect reaches the website only through
`ui_image_rects.json`. It runs as its own in-game tool (Esc → *Export Building Images*),
separate from *Export Game Data*.

| File | Role |
|---|---|
| `ExportBuildingImages.cs` | The sweep coroutine; spawns each building, drives the snapshotter, patches rects into `building.json`, writes the report. `ExportSingle` does one building for the inspector's touch-up. |
| `BuildingImageSnapshotter.cs` | Per-building: poses the kanim, sizes the canvas from the anim, snapshots at 200 px/cell, trims to the opaque bbox, writes `ui_image/{prefabId}.png`. |
| `BuildingKanimRenderer.cs` | The shared camera + RenderTexture pipeline, used by both the sweep and the inspector. |
| `BuildingImageReport.cs` | Writes `export/building_image_report.json`: how each image was made. See below. |
| `OniExtract2024.Core/RenderCanvas.cs`, `ActivePose.cs`, `PlantPose.cs`, `CellBox.cs` | The pure halves, unit-tested in CI: canvas layout, edge contact and rect mapping; the building pose rule; the plant pose rule; a footprint as a box of cells about the object's cell. |
| `PlantFootprint.cs`, `PlantCanopy.cs` | A plant's occupied box, and the branch stand-ins that make a tree's image whole. See "Plants" below. |
| `BuildingSpawnFilter.cs` | **Single source of truth** for "can this building be spawned and rendered outside its normal context?" (`IsRenderable`) and "does it have art to render at all?" (`HasArt`). Used by the sweep *and* the inspector's chooser. |
| `BuildingPoseOverrides.cs` | `Overrides` dictionary of hand-picked anim+frame per building, plus percent↔frame helpers. |
| `BuildingPoseInspectorScreen.cs` | In-game pose-picker UI for populating that dictionary. |
| `UiImageRectStore.cs` | Durable sidecar for measured rects. See below — this is the non-obvious one. |
| `ImageCrop.cs`, `BiomeTintNeutralizer.cs` | Opaque-bbox trimming; suppressing biome tint on the render. |

## Never play the `"ui"` animation before a snapshot

It renders at atlas/icon scale (~100 px/cell) rather than live-kanim scale, and silently
shrinks every output — no error, just small images. The snapshotter deliberately poses each
building in an *active* state instead, seeked to `PoseFramePercent = 0.5`, mid-loop, so the
building is fully deployed rather than caught at the start of its timeline. `"ui"` is in
`ActivePose.InactiveMarkers` for this reason; do not remove it.

## Which active state: the one closest to the footprint

Effects are drawn outside the body and only in some states: steam (SteamTurbine2), wind
(VerticalWindTunnel), sparks, bubbles, light cones, a stray swoosh frame (FairGasWallPump). Posed
in `working_loop`, they inflated the crop and set the rect. The game has no "effect" flag on
symbols, but every anim's frames say how far its art reaches, and the states without effects
reach only as far as the body.

`ActivePose.Choose` takes every anim the name scorer accepts, drops anims with no measurable
extent, prefers steady states to `_pre`/`_pst` transitions, and keeps the anims within 0.25
cells of the one whose extent is closest to the footprint's. The most active of those wins,
ties going to name order, never to the controller's dictionary order (which moves when Klei
adds an anim). A building without effects has the same extent in every state and keeps its
most active one. `pose_overrides.json` is read first, as before.

Small overlay anims (`light_on`, `meter`) are far *smaller* than the footprint, so the
two-sided distance keeps them out; an excess-only measure picked them in an offline
simulation. Introducing this rule changed about 70 icons once (2026-10-18), nearly all from
`working_loop` to `on`; the export's handoff, docs/WEBSITE_SIZE_CONSISTENCY.md, lists them.

## How far an anim reaches: measured from its frames

`BuildingImageSnapshotter.TryGetAnimBox` walks every frame of an anim and puts each drawn
element's symbol-frame box (`SymbolFrameInstance.bboxMin/bboxMax`) through the element's
transform, then the controller's scale and flips: the box the GPU will draw into, over the
whole anim. The chooser compares the root's half-extents about the anim origin; the canvas and
the report use the box of every controller the render draws (`TryGetDrawnBox`: the root plus
meters, foreground layers, arms), since all of them land in the image. Two traps on the way:

- **Hidden on the root is not the same as not drawn.** A building with a `ForegroundLayer`
  gets a layer controller (`KAnimLayering`) that draws the symbols flagged FG or SH, and the
  root hides them with `SetSymbolVisiblity`. The Wall Pumps mod puts its whole body there, so a
  box of what the root shows had no body and the swoosh pose won. Layered symbols count.
- **Resolve symbols through the controller's own build** (`curBuild`, then its other anim
  files), not the batch group's lookup, which returns the first build carrying the name.
  This one did not change the 2026-10-18 export, but it is the build the controller draws.

The game also stores an authored extent, `KAnim.Anim.unScaledSize`, and the first version of
this code used it. The first in-game run showed why not: it is a half-extent, symmetric about
the origin, so it reaches as deep below a floor building as the building is tall; and kanims
carry garbage there. wind_tunnel's working anims say 536870 cells, MicrobeMusher's working_loop
37003, MiniFridge's `working` NaN, and every anim of the Wall Pumps mod NaN, so FairGasWallPump
kept its swoosh. Offline, the frame box matched the authored extent of the base game's
building anims to within about 0.1 cell wherever the latter was sane. It remains the fallback
when no element resolves; anything over 20 cells or not finite is rejected
(`RenderCanvas.IsUsableHalfExtent` / `IsUsableBox`).

## The canvas is sized from the anim

The canvas used to have a fixed two-cell margin, and art past it was cut off with the crop
edge on the canvas edge. `RenderCanvas.ForBox` now sizes each side from the posed anim's box,
placed at `PositionIncludingOffset`. Points that matter:

- Margins never shrink below two cells, and never grow past 16. Every margin is whole pixels,
  so the footprint stays on pixel boundaries and a bigger canvas changes no pixel of the art.
  The crop works on `Color32`, a quarter of the memory of `Color`.
- If the crop still touches an edge (art the box cannot see), the snapshotter widens that side
  by 4 cells and draws again, up to three times. Art at the edge after that is logged and
  reported `clipped`, and Test-Export fails on it.

## The spawn point is part of the picture

A spawned building draws some parts from its surroundings, and the sweep spawns every building
at one cell, 12 down and 12 left of the camera's centre:

- **Depth below.** The pitcher pump (`LiquidPumpingStation`) shows `pipe1..4` and the brackene
  fountain (`BuildingPointStraw`) `straw1..N` for each open cell under them. The first run of
  this code spawned them over a shaft and their icons gained a 4-cell hose.
- **Neighbours.** Glass and drywall panels (`AnimTileable`) join the backwalls next to them.
- **Batches.** `RenderBatch` draws whole 32×32-cell batches, so a colony building of the same
  render group inside the canvas is drawn into the image.

So the sweep picks its own spot (`SpawnArea.Find`, the search itself in Core as `SpawnSite`):
the cell nearest the old spot (12 down and 12 left of the camera's centre) that stands on 3
cells of **solid floor** (the cells the pump and the fountain look down from), has 7×6 cells of
**gas or vacuum** above (the largest footprint; nothing spawns into rock or liquid, where
buildings that set cells solid would change the world), and has **no building, geyser or
plant drawn by kanim** and **nothing unrevealed** in a 17×15-cell box around it. Debris and
critters do not count: they never share a render batch with a building or plant. Plants
count since the sweep renders plants: a wild Bluff Briar in the chunk would be drawn into the
Bluff Briar's image. Natural cave floors qualify; the player prepares nothing. Player.log says
where it spawned and how many cells passed each test; when the world has no such spot, the
old one is used and the closing message says so. The connection-sprite tool uses the same
spot. The first version also counted debris and asked for 9×8 cells of air, and found nothing
in a lived-in colony.

Status icons (no power, unreachable, ...) are not this problem: the game draws them as UI, and
the renderer only draws kanim batches.

## Plants

The website draws wild plants on the blueprint canvas as it draws geysers, so every
`Plant`-tagged prefab goes through the terrain-feature path: `Util.KInstantiate` +
`SetActive`, posed, rendered, measured, destroyed. Four things differ from a geyser.

- **The footprint is the plant's own occupied box, not the collider.** `PlantFootprint` boxes
  the `OccupyArea` offsets. A standing plant's box is the standard one (its cell in the bottom
  row, `CellBox.Standard`); a ceiling plant's (`EntityTemplates.MakeHangingOffsets`) starts
  `height-1` cells *below* its cell. The rect is measured against that box
  (`BuildingKanimRenderer.FootprintBottomLeft(pos, CellBox)`), and the game-data export writes
  the same box onto the plant's `entities.json` entry as `width`, `height` and
  `footprintOffset`, so the website places the image where the game puts the plant.
- **The pose is the grown plant** (`PlantPose`, not `ActivePose`): `pose_overrides.json` first;
  then the anim the plant's own `StandardCropPlant.anims.idle_full` names, which is what the
  game loops once the crop has grown (Wormwood's is `basic_idle_full`); otherwise
  `idle_full` > `grown` > `idle` > the highest-numbered other idle state > the last frame of
  `grow`. Nothing marked seed, empty, half, wilt, dead, harvest, sleep, hidden or a transition
  is ever posed, nor `ui` (see above) or `place`. The report lists what was ranked, with the
  rank as `score`, and `Test-Export` lists any plant left in the anim it spawned with.
  Offline, against every plant kanim of U59-744825, this picks `idle_full` for every crop,
  `idle` for the decor plants (Bluff Briar family), `idle_open` for the Saturn Critter Trap,
  `idle_loop` for the Flue Coral and `grown` for the Bonbon Tree's trunk.
- **A plant must not uproot itself.** `UprootedMonitor` checks the cells it monitors on spawn
  (the floor for most plants, the ceiling for a hanging one, the backwall for the Prehistoric
  Planet corals and urchins) and a plant with no suitable cell there marks itself uprooted; a
  crop then dies, spawns a `PlantDeathFx` that lingers on screen while the game is paused, and
  destroys itself, and the sweep reports it spawned-but-not-rendered. The spawn site has a
  floor but no ceiling or backwall, so the sweep gives the clone no monitored cells, a
  configuration the game itself uses for vine branches. That has to happen *after*
  `SetActive`: a config's `OnPrefabInit` runs inside it and `ExtendPlantEntityToRequireBackwall`
  sets the cells there, while the monitor only reads them in `OnSpawn`, a frame later.
  Temperature, pressure and wilt only wilt a plant, and the pose step runs after.
- **An inactive prefab's controller has no anim table.** `KAnimControllerBase.HasAnimation`
  reads a dictionary filled when the controller awakes, so on a prefab it is false for every
  anim. Ask the kanim files instead (`KAnimFile.GetData().GetAnim(name)`), as `PlantCanopy`
  does for the branch anims.
- **Trees with branches are drawn whole.** The Arbor Tree and Bonbon Tree spawn their branches
  as separate `PlantBranch`-tagged prefabs at offsets fixed in the trunk's
  `PlantBranchGrower.Def`, and a branch without a trunk state machine destroys itself. So the
  branch prefabs are never rendered, and `PlantCanopy` adds one art stand-in per branch
  offset to the spawned trunk (`CreateArtStandIn`, the same entity as art-only buildings,
  parented so the snapshotter draws and destroys them with it), placed and offset as the
  branch config places a live branch and posed by `PosedStandIn` in that branch's grown anim:
  the Arbor Tree's `branch_a..g_idle_full`, the Bonbon Tree's `grow_fill_branch_b..f` at
  frame 0 with its leaves-meter placeholders hidden. All offsets are drawn, where a live tree
  carries at most `MAX_BRANCH_COUNT` of them at random (five of the Arbor Tree's seven), so
  the icon is the full canopy and the footprint is the whole tree (3×3). The Ovagro Node and
  Tower Kelp grow branches along whatever terrain is there, with no fixed offsets, and are
  drawn as their trunk alone. Stand-ins are placed relative to the trunk's transform, not the
  grid cell: the sweep spawns half a cell off the grid.

## `building_image_report.json`

Written by the sweep beside `ui_image_rects.json`, one entry per rendered prefab: the anim and
frame rendered, where the pose came from (`auto`, `override`, `default`), `spawned` or
`artOnly`, the canvas size, the box its controllers' frames cover in `uiImageRect` space,
clipping, the edges the canvas grew at, and for an auto pose the candidate states with their
measured sizes. Field reference: [docs/EXPORT_SCHEMA.md](../../docs/EXPORT_SCHEMA.md). The
website does not read it. It exists so that the diff between two exports explains itself:
"its pose went from `working_loop` to `on`" instead of a pixel diff that renders' jitter can
fool. Read it first when an image changed.

## Skins and artworks

After the buildings, terrain features and plants, the sweep draws every building skin
(`Db.GetBuildingFacades`) and every artwork (`Db.GetArtableStages`) to
`export/facade_image/{permit id}.png` (`RenderPermits`). A building the sweep spawns is spawned
again and dressed the way the game dresses it, `BuildingFacade.ApplyBuildingFacade` or
`Artable.SetStage`; both components re-apply what they hold in `OnSpawn`, so the order does not
matter. A building drawn art-only is drawn art-only with the skin's or artwork's kanim. An
artwork is posed in its own `anim` (`pose` = `given`); a skin is posed as its building is, since
its kanim carries the building's anim names. The snapshotter's `outputName` names the PNG and
keys the rect and report entry by permit id instead of prefab.

The rects follow the same decoupling as `uiImageRect` below: `FacadeImageRectStore` writes
`facade_image_rects.json`, the game-data export reads it into `building_facades.json` and
`artable_stages.json` (`image` + `imageRect`) and prunes renders of permits no longer loaded,
and the sweep also patches those two files directly. `facade_image_report.json` is the report
for these renders.

## Buildings that cannot be spawned are rendered art-only

Some buildings crash or corrupt state when spawned outside their normal context: rocket modules
(`RocketModuleCluster`) and rocket interiors, `LaunchPad`, `RocketControlStation`, deprecated
content, and anything else `IsRenderable` rejects. The spawn path never sees them. Rocket modules
are also `showInBuildMenu: false`, so `IsRenderable` drops them before any rocket check.

None of those get a low-res fallback. The sweep renders each building that has kanim art
(`HasArt`) through `ExportBuildingImages.CreateArtOnly`. That method builds the game's
`EffectTemplate`, an entity with a `KBatchedAnimController` and nothing else, gives it the
building's anim files, prefab tag and controller settings, and places it the way
`BuildingDef.Create` would. The snapshotter then handles it like any other render, pose
overrides included. A building with no kanim on `BuildingComplete` (plain tiles, drawn by
`BlockTileRenderer`) is the only case left on the atlas icon.

A real spawn that draws nothing falls back to art-only too, with a warning in Player.log
(FishFeeder since U60). Buildings that write world cells when they spawn, such as Natural
Construction's tiles, are never spawned at all (`BuildingSpawnFilter.WorldWritingComponents`):
spawning one put a Neutronium tile into the player's colony.

The cost: art-only cannot show anything a building adds at spawn time, such as meters, child
controllers or symbols toggled in `OnSpawn`. If one of these renders wrong, fix the pose or the
symbols there. Do not loosen `IsRenderable`. Two such fixes are in place:

- **The visualizer offset.** A spawned building's controller gets `def.GetVisualizerOffset()`
  (half a cell right for an even width) in `BuildingComplete.OnPrefabInit`, or the same value
  from `Rotatable.OnSpawn`. The prefab's controller does not carry it, so `CreateArtOnly` sets
  it. Copying it from the prefab left every even-width art-only render half a cell left of its
  footprint, rect included, until 2026-10-18.
- **`meter_target`.** `MeterController` hides that placeholder symbol on the building whenever it
  builds a meter in `OnSpawn`, which art-only never runs, so WallToilet showed a bar reading
  "meter target". `BuildingImageSnapshotter.PrepareForSnapshot` hides it on art-only renders
  only. A real spawn keeps what its own `OnSpawn` chose: Polymerizer shows `meter_target` again
  after building its meter, because there the symbol is real art. On LiquidCooledFan (art-only)
  the placeholder is the water jug a meter would draw, so its icon has no jug. Placeholders a
  building names itself (`logicmeter_target` and so on) are not hidden.

Spawning deprecated content corrupts state and
crashes the sweep. The culprit was never isolated, so the spawn exclusion stays blunt.
`SteamTurbine` is allowlisted for a real spawn. Vet any other addition by spawning it in
isolation first: a crash here loses the whole sweep, not one building.

Rocket modules also need a `CraftModuleInterface` ancestor if spawned for real, so the sweep
attaches the cluster components to the world object. That predates art-only and is harmless.

## `uiImageRect` must come from the sidecar, not the render

The subtlest failure in this subsystem, and one that has already shipped once.

A rect can only be *measured* from a live render, but `building.json` is authored from scratch
by the game-data export **every time it runs**. Patch the rect straight into `building.json`
and it survives exactly until the next data export, while the hi-res PNG on disk persists
indefinitely.
The result is a tight-cropped tall image with no rect, which the website stretches to the
footprint — the "steam turbine squished to 5×3" bug.

So the flow is deliberately decoupled, mirroring `pose_overrides.json`:

1. The image sweep measures rects and calls `UiImageRectStore.ReplaceAll` →
   `export/ui_image_rects.json`: the sweep measured everything it can render, so its rects
   *are* the file. Merging kept rects of prefabs no longer loaded (a disabled mod), which
   reached the website as current buildings. The inspector's single touch-up merges with
   `SaveAll`. The sweep *also* patches `building.json` directly, for same-session immediacy only.
2. The game-data export reads `UiImageRectStore` by `buildingDef.Tag.Name` and emits
   `uiImageRect` on `BBuildingEntity`, then calls `UiImageRectStore.PruneTo` with the loaded
   prefabs and deletes `ui_image/` PNGs no step of the run accounted for.

Anything that makes the rect travel only through `building.json` reintroduces the bug. The
field is **omitted when absent, never emitted as null**.

The PNG has the same problem the other way round: the game-data export also writes
`ui_image/{prefabId}.png` every time it runs, and an atlas icon written over a render leaves the
rect describing an image that is no longer on disk. So `ExportUISprite` skips the icon write
when `ExportBuildingImages.PngMatchesRect` says the file already there is the measured render.
It checks the file itself, not just whether a rect exists, because the icon filename follows
the `SaveUIFileName` option and only matches the rect's prefab-tag key in ID mode. Full diagnosis:
[docs/archive/UIIMAGERECT_DURABILITY.md](../../docs/archive/UIIMAGERECT_DURABILITY.md).

## Other things worth knowing

- **Pose a controller and you must flush it.** An off-screen controller is flagged
  `isVisible=false`, so `SetDirty()` alone skips the frame write and you capture the spawn
  default. The working sequence is `SetVisiblity(true)` + `forceRebuild = true` + `SetDirty()` +
  `UpdateFrame(0f)`.
- **Anim names are not the dict keys.** `KAnimControllerBase.anims` is keyed by hash; the
  readable name comes from resolving each entry's `animIndex` through `GetAnim(int).name`.
  Reading the keys directly yields hex strings.
- **Material tint is captured by the render.** Buildings that derive tint from their
  construction element (tiles, Tempshift Plate) render in the neutral debug element's colour,
  because the sweep builds every def from `Unobtanium`. Cosmetic, deferred.
- **Icons are named by prefab ID**, not player-facing name — the Auto-Sweeper is
  `SolidTransferArm`.
- **Run order:** *Export Game Data* first, then this sweep, so images and rects land together.
  The sidecar removes the hard requirement but not the good practice.
- Progress is logged to `Player.log` on lines prefixed `OniExtract:`.

## Licence note

`BuildingImageSnapshotter` adapts camera-snapshot code from the GPL-2.0 project
Sgt_Imalas-Oni-Mods (`AnimExportTool/AETE_KbacSnapShotter.cs`), itself courtesy of
[aki-art/ONI-Mods](https://github.com/aki-art/ONI-Mods). Keep the attribution header intact.
