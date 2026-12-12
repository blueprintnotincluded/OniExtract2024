# OniExtract2024 — Export Schema Reference

Field-level reference for the 15 JSON files written by the game-data export (16 with the
Shape Projector mod, whose `shape_projector.json` also brings `shape_projector/`), plus the
sidecars at the export root: `ui_image_rects.json`, `building_image_report.json`,
`facade_image_rects.json` and `facade_image_report.json` from the building-image tool,
`connection_sprite_cells.json` from the connection-sprite tool. For the
overall output layout and the connection-sprite tool, see [README.md](../README.md).

Documented against game version **U59-737790-SCA**, 4 active DLCs (includes `EXPANSION1_ID` —
Spaced Out). Counts below reflect that version and shift as the game updates.
Export path: `%USERPROFILE%\Documents\Klei\OxygenNotIncluded\export\database\`

The export is written in place, and each tool prunes its output to the prefabs loaded when it
ran: the game-data export removes every `ui_image/` PNG and every `ui_image_rects.json` entry
that no loaded prefab accounts for, and every `facade_image/` PNG and `facade_image_rects.json`
entry no loaded skin or artwork accounts for, rewrites `category_icons/` from scratch, writes
`shape_projector.json` and `shape_projector/` only when that mod is loaded and deletes them
otherwise, the building-image tool replaces `ui_image_rects.json`, `building_image_report.json`,
`facade_image/`, `facade_image_rects.json` and `facade_image_report.json` with what it measured,
and the connection-sprite tool clears
`connection_sprites/` and `connection_sprite_cells.json` before it writes. A building from a mod that has since been disabled leaves nothing behind, so the
output describes exactly the game that produced it.

Every file shares these root-level metadata fields:

| Field | Type | Example |
|---|---|---|
| `buildVersion` | string | `"U59-737790-SCA"` |
| `dlcs` | string[] | `["EXPANSION1_ID", ...]` |
| `ExportFileName` | string | matches filename stem |
| `DatabaseDirName` | string | `"database"` |

---

## artable_stages.json

Every artwork (`Db.GetArtableStages()`): the values a blueprint stores under the BlueprintsV2 key
`Artable`, Value `{ CurrentStage }`. `CurrentStage` is a stage `id`, or `"Default"` for a
sculpture or canvas not yet worked, which has no entry here. Mod artworks (Klei Paintings, for
one) register through the same call and come out the same way. Sorted by `id`.

```jsonc
{
  "stages": [
    {
      "id": "Canvas_Bad",                 // Artable.CurrentStage
      "prefabId": "Canvas",               // the sculpture or canvas building
      "name": "Doodle Dee Duplicant",
      "description": "...",
      "quality": "Bad",                   // Bad | Okay | Great; null while awaiting art
      "status": "LookingUgly",            // ArtableStatusType it was registered with
      "decor": 5,                         // decor the finished artwork gives
      "cheerOnComplete": false,
      "rarity": "Universal",              // PermitRarity
      "requiredDlcIds": ["..."],          // omitted when none
      "animFile": "painting_art_a_kanim",
      "anim": "art_a",
      "symbolName": "canvas",             // omitted when the stage names none
      "sprite": "ui_image_facade/ArtableStages/Canvas_Bad.png", // null when no icon was written
      "image": "facade_image/Canvas_Bad.png",                   // omitted until path 2 has run
      "imageRect": { "x": 0, "y": 0, "w": 2, "h": 2 }           // with image; uiImageRect convention
    }
  ]
}
```

`sprite` is relative to the export folder: the icon the game-data export writes to
`ui_image_facade/` (`PermitResource.GetPermitPresentationInfo().sprite`, the artwork's own
kanim). Its file name follows the `SaveUIFileName` option, so `sprite` is the way to find it.
`image` and `imageRect` are the artwork's hi-res render: see [facade_image_rects.json](#facade_image_rectsjson).

---

## attribute.json

Enumerations and germ/sickness definitions.

| Field | Type | Count | Notes |
|---|---|---|---|
| `ExposureType` | array | 6 | Germ exposure rules |
| `sicknessComponent` | dict | 6 keys | Keyed by sickness name |
| `SicknessType` | dict | 3 keys | Enum values |
| `Severity` | dict | 4 keys | Enum values |
| `InfectionVector` | dict | 4 keys | Enum values |
| `PermittedRotations` | dict | 5 keys | `Unrotatable=0 R90=1 R360=2 FlipH=3 FlipV=4` |
| `UnitClass` | dict | 15 keys | `SimpleFloat SimpleInteger Temperature Mass Calories Percent Distance Disease Radiation Energy Power Lux Time Seconds Cycles` |
| `TimeSlice` | dict | 4 keys | Enum values |

### ExposureType entry

```jsonc
{
  "germ_id": "FoodPoisoning",
  "sickness_id": "FoodSickness",
  "infection_effect": null,          // string | null
  "exposure_threshold": 100,         // int
  "infect_immediately": false,
  "required_traits": null,           // string[] | null
  "excluded_traits": ["IronGut"],    // string[]
  "excluded_effects": ["FoodSicknessRecovery"],
  "base_resistance": 2
}
```

### sicknessComponent entry (keyed by sickness name)

```jsonc
{
  "sickness": "FoodSickness",
  "modifiers": {
    "Modifers": [ /* AttributeModifier objects */ ],
    "symptoms": [ /* symptom descriptor objects */ ]
  },
  "commonSickEffect": {},
  "periodicEmote": {},
  "animated": {}
}
```

---

## building.json

All buildable structures, the build menu hierarchy, and room/skill mappings.

| Field | Type | Count | Notes |
|---|---|---|---|
| `bBuildingDefList` | array | 449 non-null | Building definitions (no leading nulls); + any enabled content mods' buildings |
| `buildMenuCategories` | array | 15 non-null | Top-level build menu tabs |
| `buildingAndSubcategoryDataPairs` | dict | 15 keys | Keyed by category name |
| `roomConstraintTags` | array | 33 non-null | Tag objects |
| `requiredSkillPerkMap` | dict | 28 keys | Keyed by skill perk Tag object |
| `mods` | array | 0+ | Source-mod roster: `{ id, title, buildings[] }` per enabled mod that contributed buildings; `id` = Steam workshop id (or local-mod folder name), matching each entry's `mod` field. Empty for a vanilla-only export. |
| `rocketModuleMenu` | string[] | 32 (Spaced Out) | Prefab ids of every Spaced Out rocket module (`RocketModuleCluster` buildings) in the order the game's rocket-platform module screen lists them (`SelectModuleSideScreen.moduleButtonSortOrder`), then any modded modules the game list does not know, in name order. These buildings have `showInBuildMenu: false` and appear in no `buildingAndSubcategoryDataPairs` category, so this is the only menu source for them. Empty without the DLC. See WEBSITE_ROCKET_MODULES.md. |
| `objectLayerNames` | string[] | 46 | The game's `ObjectLayer` enum names, indexed by value: `objectLayerNames[1]` is `Building`. Decodes every per-building layer int (`objectLayer`, `tileLayer`, `replacementLayer`, `replacementCandidateLayers`). The last entry is `NumLayers`, the game's "unset", which the per-building fields never emit. |
| `utilityIndicators` | string[] | 17 | File names (without `.png`) of the port-indicator sprites in `ui_image/` that `utilities[]` entries are drawn with: `input`, `output`, `electrical_disconnected`, `logicInput`, `logicOutput`, `logicResetUpdate`, `logic_ribbon_all_in`, `logic_ribbon_all_out`, then the nine radbolt sprites `legend_high_energy_particles_input` and `legend_high_energy_particles_{up,upleft,left,downleft,down,downright,right,upright}` (17 in all). Lists what the run found and wrote, so the website can read the set instead of asserting it. The names are fixed; which one goes with which port type is in the `utilities[]` notes. |

### bBuildingDefList entry

```jsonc
{
  // Identity
  "name": "ManualGenerator",             // prefab/code ID (was "prefabId" in 2023)
  "nameString": "<link=\"MANUALGENERATOR\">Manual Generator</link>",

  // Source-mod attribution — PRESENT ONLY on modded buildings (omitted for base game).
  // Tracked via a BuildingConfigManager.RegisterBuilding patch: the registering
  // IBuildingConfig's assembly is resolved to a KMod label. Website: filter/group modded
  // buildings, warn when a blueprint requires a mod. See also the root `mods` roster.
  "mod": "2094698134",                   // Steam workshop id (or local-mod folder name)
  "modTitle": "Airlock Door",

  // Where the building's ui_image PNG sits relative to its footprint, in cells. PRESENT ONLY
  // for buildings the in-game building-image tool has rendered; omitted otherwise (never
  // null), which the website reads as "the image is the footprint". Same values as this
  // building's entry in ui_image_rects.json — see that section for the coordinate space.
  "uiImageRect": { "x": -0.03, "y": -0.025, "w": 2.105, "h": 2.11 },
  "kPrefabID": {
    "name": "ManualGenerator",
    "nameString": "<link=\"...\">...</link>",
    "SaveLoadTag": { "Name": "ManualGenerator", "IsValid": true },
    "PrefabTag":   { "Name": "ManualGenerator", "IsValid": true },
    "defaultLayer": 0,
    "tags": " ",                          // space-separated tag names (or array in some entries)
    "requiredDlcIds": "EXPANSION1_ID",    // string | null
    "forbiddenDlcIds": null,
    "AdditionalRequirements": null,
    "AdditionalEffects": null
  },
  "tags": [ { "Name": "RoomProberBuilding", "IsValid": true }, ... ],

  // BuildingDef display fields
  "widthInCells": 2,
  "heightInCells": 2,
  "materialCategory": ["Metal"],         // string[] — material type per build slot
  "materialMass": [200.0],              // float[] — kg per build slot (parallel to materialCategory)
  "isFoundation": false,                 // true for tile/floor buildings
  "isKAnimTile": false,                  // true for animated tile buildings
  "isUtility": false,                    // true for pipe/wire utilities
  "dragBuild": false,
  "deprecated": false,                  // BuildingDef.Deprecated - legacy content the game never
                                        // offers in the build menu, in any mode. Independent of
                                        // plan order: several deprecated buildings still appear in
                                        // buildingAndSubcategoryDataPairs, so a consumer building a
                                        // menu from that list must filter on this flag.
  "debugOnly": false,                   // BuildingDef.DebugOnly - development-only content (the
                                        // "Dev *" buildings). Unlike deprecated, these ARE offered
                                        // in the build menu when the game runs in debug mode.
  "showInBuildMenu": true,              // BuildingDef.ShowInBuildMenu - false for buildings the game
                                        // offers through another UI: every Spaced Out rocket module
                                        // (rocket-platform module screen; see rocketModuleMenu) and a
                                        // few special parts. Always emitted, like the two flags above.
  "buildLocationRule": 1,               // BuildLocationRule enum as int
  "permittedRotations": 0,              // PermittedRotations enum as int (0=Unrotatable)
  "sceneLayer": 19,                     // Grid.SceneLayer enum as int
  "objectLayer": 1,                     // ObjectLayer enum as int (names: root objectLayerNames)

  // Replacement (building over an existing building) — see "Replacement fields" below. The
  // values shown are Tile's, not ManualGenerator's, which has only "replaceable": true.
  "replaceable": true,                  // BuildingDef.Replaceable: ANOTHER building may replace this one. Always emitted.
  "tileLayer": 9,                       // BuildingDef.TileLayer: second layer this building occupies. OMITTED when unset.
  "replacementLayer": 11,               // BuildingDef.ReplacementLayer: absent = this building never replaces another. OMITTED when unset.
  "replacementCandidateLayers": [9, 24, 2], // layers searched, in order, for the building to replace. OMITTED when null.
  "replacementTags": ["FloorTiles", "Ladders", "Backwall"], // tag NAMES the replaced building must carry one of. OMITTED when null.
  "runtimeTags": ["Ladders"],           // tags added only on placement, missing from `tags` (on Ladder, not Tile). OMITTED when none.
  "viewMode": "Power",                  // Overlay mode name (game-native string), or null when the building has no special overlay. Values: "Power", "GasConduit", "LiquidConduit", "SolidConveyor", "Logic", "Oxygen", "Decor", "Light", "Temperature", "Rooms", "Radiation", "Disease", "Crop". Mapped from BuildingDef.ViewMode via the OverlayModes.*.ID lookup so conduit/logic overlays resolve correctly (no longer null/hash).
  "defaultAnimState": "off",
  "uiSpriteName": "generatormanual_0",  // sprite name; cross-ref uiSpriteInfos[name].spriteName

  // Component fields — null when that component is absent on this building
  "energyGenerator": null,
  "energyConsumer": null,       // non-null for buildings that draw power (machines, lights, etc.)
  "powerInputOffset": null,     // CellOffset {x,y} — where a wire connects as INPUT; omitted when absent
  "powerOutputOffset": null,    // CellOffset {x,y} — where a wire connects as OUTPUT (generators); omitted when absent
  "utilities": [ /* OutUtilityPort[] — every connection port; see below */ ],
  "areasOfEffect": [ /* OutAreaOfEffect[] — light/intake/range/radiation/sky areas; see below. OMITTED (not null) when the building projects none */ ],
  "conduitConsumer": null,
  "conduitDispenser": null,
  "plantablePlot": null,
  "receptacle": {               // OutReceptacle — farm tiles, planters, pots, incubators, pedestals; OMITTED when absent. See "Receptacles" below
    "type": "PlantablePlot", "depositTags": ["CropSeed", "WaterSeed"], "direction": "Top", "rotatable": true,
    "acceptedEntities": ["BasicSingleHarvestPlantSeed", "..."]
  },
  "elementConverters": [],
  "elementConsumers": [],
  "passiveElementConsumers": [],
  "storage": { /* OutStorage shape — see below */ },
  "rocketEngineCluster": null,
  "rocketEngine": null,
  "cargoBay": null,
  "cargoBayCluster": null,
  "treeFilterable": null,
  "battery": null,
  "rocketUsageRestrictionDef": null,

  // Rocketry (Spaced Out module stacking) — ALL OMITTED when they do not apply (never null,
  // never false). Full semantics and website guidance: WEBSITE_ROCKET_MODULES.md.
  "isRocketModule": true,               // prefab has a RocketModule / RocketModuleCluster component
  "attachableTo": "Rocket",             // BuildingDef.AttachmentSlotTag: hardpoint type this sits on (see below)
  "attachablePosition": { "x": 0, "y": 0 }, // cell of THIS building that lands on the hardpoint
  "attachPoints": [ /* OutAttachPoint[] — hardpoints this building offers; see below */ ],
  "rocketModulePerformance": { "burden": 8.0, "enginePower": 96.0, "fuelKilogramPerDistance": 1.6 },
  "moduleBuildConditions": ["ResearchCompleted", "MaterialsAvailable", "PlaceSpaceAvailable",
                            "RocketHeightLimit", "LimitOneEngine", "EngineOnBottom"],

  // Settings ranges (blueprint buildingData) — ALL OMITTED when they do not apply.
  "prioritizable": true,                // completed building keeps a user-facing priority (see below)
  "userNameable": true,                 // has UserNameable: player can rename it
  "door": { "doorType": "Pressure", "hasComplexUserControls": true, "allowAutoControl": true },
  "valve": { "conduitType": "Liquid", "maxFlow": 10.0 },
  "limitValve": { "conduitType": "Liquid", "maxLimitKg": 500.0, "displayUnitsInsteadOfMass": false },
  "userControlledCapacity": { "minCapacity": 0.0, "maxCapacity": 20000.0, "wholeValues": false,
                              "units": "kg", "source": "StorageLocker" },

  // Blueprint settings (Blueprints Expanded buildingData keys) — ALL OMITTED when they do not
  // apply. See "Blueprint settings" below.
  "blueprintDataKeys": ["BuildingEnabledButton", "BuildingFacade", "IUserControlledCapacity",
                        "Repairable", "TreeFilterable"],   // ordinal order; StorageLocker
  "turboMode": { "source": "SpaceHeater", "defaultOn": false, "powerWatts": 960.0,
                 "turboPowerWatts": 4000.0, "heatKDTUPerSecond": 975.36,
                 "turboHeatKDTUPerSecond": 4064.0, "temperatureLimitKelvin": 358.15,
                 "turboAnims": ["working_loop_turbo"],
                 "sideScreenTitleKey": "STRINGS.UI.UISIDESCREENS.TURBOMODE_SIDE_SCREEN.TITLE",
                 "toggleLabelKey": "...", "toggleTooltipKey": "...", "statusItemNameKey": "..." },
  "suitLocker": { "outfitTags": ["Atmo_Suit"], "outfitNames": ["Atmo Suit"],
                  "defaultIsConfigured": false, "defaultIsWaitingForSuit": false,
                  "options": [ { "isWaitingForSuit": true,
                                 "labelKey": "STRINGS.UI.UISIDESCREENS.SUIT_SIDE_SCREEN.CONFIG_REQUEST_SUIT",
                                 "tooltipKey": "...CONFIG_REQUEST_SUIT_TOOLTIP" },
                               { "isWaitingForSuit": false,
                                 "labelKey": "STRINGS.UI.UISIDESCREENS.SUIT_SIDE_SCREEN.CONFIG_NO_SUIT",
                                 "tooltipKey": "...CONFIG_NO_SUIT_TOOLTIP" } ],
                  "sideScreenTitleKey": "STRINGS.UI.UISIDESCREENS.SUIT_SIDE_SCREEN.TITLE" },
  "thresholdSwitch": { "source": "LogicTemperatureSensor", "storedUnit": "kelvin",
                       "rangeMin": 0.0, "rangeMax": 9999.0, "defaultThreshold": 280.0,
                       "defaultActivateAboveThreshold": false, "layoutType": "SliderBar",
                       "incrementScale": 1, "titleKey": "STRINGS.UI.UISIDESCREENS.TEMPERATURESWITCHSIDESCREEN.TITLE",
                       "valueNameKey": "...", "aboveTooltipKey": "...", "belowTooltipKey": "..." },
  "filterable": { "elementState": "Gas", "defaultSelectedTag": "Void" },
  "spaceHeater": { "minPowerWatts": 120.0, "maxPowerWatts": 240.0, "defaultPowerWatts": 120.0,
                   "sliderShown": true, "minHeatKDTUPerSecond": 18.0, "maxHeatKDTUPerSecond": 36.0,
                   "targetTemperatureKelvin": 343.15,
                   "sliderTitleKey": "STRINGS.UI.UISIDESCREENS.SPACEHEATERSIDESCREEN.TITLE",
                   "sliderTooltipKey": "STRINGS.UI.UISIDESCREENS.SPACEHEATERSIDESCREEN.TOOLTIP" },
  "activationRange": { "source": "BatterySmart", "minValue": 0.0, "maxValue": 100.0,
                       "wholeNumbers": true, "defaultActivateValue": 100.0, "defaultDeactivateValue": 0.0,
                       "titleKey": "STRINGS.BUILDINGS.PREFABS.BATTERYSMART.SIDESCREEN_TITLE",
                       "activateLabelKey": "STRINGS.BUILDINGS.PREFABS.BATTERYSMART.SIDESCREEN_DEACTIVATE",
                       "deactivateLabelKey": "STRINGS.BUILDINGS.PREFABS.BATTERYSMART.SIDESCREEN_ACTIVATE",
                       "activateTooltipKey": "...", "deactivateTooltipKey": "..." }
}
```

The numbers in the examples above are illustrative; read the export for the real ones.

**OutAttachPoint shape** (entries of the optional `attachPoints` array):

```jsonc
{
  "offset": { "x": 0, "y": 5 },   // cell offset from the building's ORIGIN cell, pre-rotation —
                                  // same convention as utilities[].offset. The origin is the
                                  // bottom row at column floor((width-1)/2) from the left
                                  // (bottom-centre for odd widths), NOT the bottom-left corner.
  "tag": "Rocket"                 // attachable type accepted here (GameTags name)
}
```

A building B may sit on building A when `B.attachableTo == point.tag` and B's origin cell +
`B.attachablePosition` equals A's origin cell + `point.offset`. Rocket modules that can carry
another module have exactly one `Rocket` hardpoint at `(0, heightInCells)`; nosecones and other
`TopOnly` modules have none. The `LaunchPad` entry is `(0, 2)`: the pad has no
`BuildingAttachPoint` component, but `LaunchPad.AddBaseModule` places a rocket's bottom module
at pad-origin + `baseModulePosition`, which is the same relationship, so it is emitted in the
same shape.

`attachableTo` is not rocket-only. It is emitted for every building that sits on a hardpoint:
the rocket modules (`Rocket`), and buildings whose `buildLocationRule` is `12`
(`BuildingAttachPoint`: `OilWellCap` → `OilWell`, `MonumentMiddle`, `MonumentTop`,
`ReefGenerator`, `UnderwaterVentDrill`, the deprecated `CrewCapsule`) or `13`
(`OnFloorOrBuildingAttachPoint`: `LadderBed`, which may also stand on the floor). Always match
on the tag. Hardpoints for `OilWell`, `ReefGenerator` and `UnderwaterVentDrill` belong to
terrain features, which are not in `building.json`. Two defs carry an `AttachmentSlotTag` in
game without sitting on anything, and get **no** `attachableTo`: `LaunchPad` (tagged `Rocket`
as the root of its rocket's attach network) and `MonumentBottom` (a floor building). Likewise
`attachPoints` appears on non-rocket buildings: `LadderBed` (`LadderBed`), `MonumentBottom`
(`MonumentMiddle`), `MonumentMiddle` (`MonumentTop`).

**OutRocketModulePerformance shape** (`RocketModuleCluster.performanceStats`): `burden` is the
module's weight against the engine (`TUNING.ROCKETRY.BURDEN.*`), `enginePower` the lift an engine
provides (0 for non-engines), `fuelKilogramPerDistance` the engine's fuel cost per cluster hex (0
for non-engines). In game, `Clustercraft.Speed = Σ enginePower / Σ burden` over the stack.

**moduleBuildConditions** are the type names of the module's `ReorderableBuilding.buildConditions`
(`SelectModuleCondition` subclasses) — the checks the game's module screen runs before offering a
module at a position. Values seen: `ResearchCompleted`, `MaterialsAvailable`,
`PlaceSpaceAvailable`, `RocketHeightLimit` (every cluster module), `LimitOneEngine` +
`EngineOnBottom` (engines), `TopOnly` (the two nosecones and `HabitatModuleSmall` — nothing
may go above; these are also the only modules without `attachPoints`), `LimitOneCommandModule`
(habitats), `NoFreeRocketInterior` (passenger modules), `LimitOneRoboPilotModule`. The
`LaunchPad` has none. Verified against all 32 module configs in U59: every module with a
hardpoint has exactly one, at `(0, heightInCells)`.

**Settings shapes**: `prioritizable` means the completed building keeps a priority the player
can set (`Prioritizable.IsPrioritizable()` on the prefab: storage, fabricators, doors, ...).
It is not "has a `Prioritizable` component": every building has one, and a blueprint may carry
`buildingData.Prioritizable` for any building, where it acts as the build priority. Wires,
tiles and pipes do not get the key. `door.doorType` is a `Door.DoorType` name (`Pressure`,
`ManualPressure`, `Internal`, `Sealed`); `valve.conduitType` / `limitValve.conduitType` are
`ConduitType` names (`Gas`, `Liquid`, `Solid`). `valve` is present only on buildings with the
flow slider (`Valve` component: `GasValve`, `LiquidValve`), not on the shutoffs
(`GasLogicValve`, `LiquidLogicValve`). `valve.maxFlow` bounds `buildingData.Valve.DesiredFlow` (kg/s);
`limitValve.maxLimitKg` bounds `buildingData.LimitValve.Limit`; `userControlledCapacity`
bounds `buildingData.IUserControlledCapacity.UserMaxCapacity` (and `StorageTile` on Storage
Tiles). `userControlledCapacity.source` names the game component the range came from
(`StorageLocker`, `Refrigerator`, `FuelTank`, `CargoBayCluster`, ..., or `StorageTile.Def`).

**Blueprint settings**: a blueprint saved by Blueprints Expanded (BlueprintsV2) carries
per-building settings in `buildingData`, a list of `{ Key, Value }`. `blueprintDataKeys` lists the
keys a building can carry, so a viewer can offer exactly the settings the game would store.
For a game component the key is the component or interface name; another mod's key is
`<AssemblyName>_<TypeName>` (e.g. `ShapeProjector_ShapeProjectorLogic`) unless the mod overrides
it with a static `Blueprints_ID()`.

- *How a key is matched.* Each key's carrier test is copied from that key's `TryGetData` in
  BlueprintsV2 7.9.2 (decompiled 2026-12-11) into one table, `BlueprintDataKeys` in
  `OniExtract2024.Core`. Most handlers look for a component. The exceptions: `StorageTile` and
  `HEPBattery` are matched by their state-machine `Def`; `ITurboModeControl` by an implementing
  component or a state machine whose `Instance` implements it; `DecorPackA_MoodLamp` /
  `Backwalls_Backwall` by component name in Aki's mods. Handlers that skip a building on a
  config flag are matched with that flag: `EnergyGenerator` needs `ignoreBatteryRefillPercent`
  false (so the hydrogen, natural gas and petroleum generators lack it) or a `ManualGenerator`;
  `SpaceHeater` needs `produceHeat`; `TreeFilterable` needs `copySettingsEnabled` (so Storage
  Tile lacks it); `FlatTagFilterable` needs `currentlyUserAssignable`; `AccessControl` needs
  `controlEnabled`; `BuildingFacade` needs a facade in `Db.GetBuildingFacades()` made for this
  prefab (every building has the component). A handler that skips on *runtime* state still
  counts, because a built building can be in that state: `Prioritizable` at default priority,
  `AutoDisinfectable` with disinfecting on, `FoodStorage` without spiced-food-only, `Repairable`
  with repair allowed, and a `Door` of type `Sealed` that has not been unsealed all store
  nothing until the player changes them.
- *Components added at spawn.* A building that keeps a `FilteredStorage` gets a
  `TreeFilterable` when it spawns if its prefab has none. That is the case for the Storage
  Locker and Smart Storage Locker, the Automatic Dispenser, the Oxygen Mask Station and the solid
  oxidizer tanks, among others (the export lists them by `addedAtSpawn`). They carry
  `TreeFilterable`, and `treeFilterable` is emitted for them with `addedAtSpawn: true` and the
  class defaults.
- *Left out.* `Prioritizable` (every building has the component; `prioritizable` says whether
  the completed building keeps a priority) and `UserNameable` (`userNameable`).
- *Mod keys* are found the way BlueprintsV2 finds them, by reflecting over the loaded
  assemblies, and do not need BlueprintsV2 loaded. A key is listed on buildings whose prefab
  has a component of the registering type. A registering type that is not a component is
  logged (`OniExtract: blueprint key ... is not a component`) and listed nowhere.

The facts behind individual keys, each omitted when the key does not apply. String keys are the
game's full `STRINGS.*` keys; drop the leading `STRINGS.` to look one up in `po_string.json`
(the first segment is the namespace dictionary). A key is emitted only under a root `po_string.json`
exports, so another mod's own strings get no key.

- `turboMode` (`ITurboModeControl`, BlueprintsV2 7.8+, Value `{ IsTurboModeActive }`, always
  stored). Two implementers in U60, both needing no research or DLC beyond the building's own:
  - *Liquid Tepidizer* (`LiquidHeater`; `SpaceHeater.IsTurboModeAvailable` is `heatLiquid`, so
    the Space Heater has no turbo). Turbo **is** the power level: on sets it to `maxPower`, off
    to `minPower`, and `IsTurboModeActive` is "slider above minimum". On, it draws
    `turboPowerWatts` instead of `powerWatts`, makes `turboHeatKDTUPerSecond` instead of
    `heatKDTUPerSecond`, and ignores the 85 °C limit (`temperatureLimitKelvin`): it keeps heating
    and boils the liquid. It plays `working_loop_turbo` instead of `working_loop`. Because the
    `SpaceHeater` key stores the same power as `CurrentPowerConsumption`, a blueprint of a
    Tepidizer carries both keys, and they agree.
  - *Space Cadet Centrifuge* (`AstronautTrainingCenter`, Spaced Out; on its state machine).
    Power 1200 W → 2400 W. A ride grants `turboEffectId` (*Turbo Space Racer Ride*) instead of
    `effectId` when at least `turboEffectMinRideFraction` (0.5) of it ran in turbo; the two
    differ in their Morale (`QualityOfLife`) modifier, listed in `effectModifiers` /
    `turboEffectModifiers`. It plays `turbo_working_pre/loop/pst`.
  - A fresh building has turbo off (`defaultOn`). The side-screen toggle and the status item
    are labelled by `toggleLabelKey`, `sideScreenTitleKey`, `toggleTooltipKey` and
    `statusItemNameKey`. Not settled without running the game: nothing; the 1200/2400 W and
    85 °C values are literals in the game code, copied here.
- `suitLocker` (`SuitLocker`, 7.8+, Value `{ isConfigured, isWaitingForSuit }`, both always
  stored). `outfitTags` are the suit prefab ids the dock holds, `outfitNames` their names. A new
  dock is unconfigured and not waiting. Its side screen first offers two buttons, and either one
  configures the dock: **Deliver Suit** (`isWaitingForSuit: true`: a Duplicant fetches the
  nearest unequipped suit) and **Leave Empty** (`false`: the next suited Duplicant passing by
  docks theirs). `options[]` gives each with its label and tooltip keys. A configured dock
  then shows "Cancel Request" while waiting.
- `thresholdSwitch` (`IThresholdSwitch`): `rangeMin`/`rangeMax`, the defaults of a fresh
  sensor, and `storedUnit`, which is what `Threshold` is stored in: `kelvin` (temperature
  sensors), `kg` (pressure and weight plate; the gas pressure sensor *displays* grams), `germs`,
  `lux`, `rads` (per cycle), `radbolts`, `watts` or `count` (critter sensor). The side screen
  converts for display, so never show the stored number raw. Omitted `storedUnit` means another
  mod's sensor this export does not know. `layoutType` and `incrementScale` are the side
  screen's; `titleKey`/`valueNameKey` come from the interface's LocStrings, the tooltip keys
  are found by their text and omitted when ambiguous.
- `filterable` (`Filterable`): `elementState` is the phase the element picker offers (`Gas`,
  `Liquid`, `Solid`), as each config assigns it; for the dev pumps it is their `elementState`,
  which they copy across only when spawned. `defaultSelectedTag` is a new building's (`Void`).
- `treeFilterable` (`TreeFilterable`; emitted before this export too): now also
  `storageFilters`, the tag categories the picker offers (the filter storage's
  `storageFilters`), `onlyFetchMarkedItems` (a new building's "sweep only" setting) and
  `allowSettingOnlyFetchMarkedItems`; `addedAtSpawn` as above. A new building accepts nothing
  (`acceptedTagSet` empty).
- `spaceHeater` (`SpaceHeater`, Value `{ CurrentPowerConsumption }` in watts): the power range,
  a new heater's power (the minimum), the heat at each end and the target temperature it stops
  at. `sliderShown` is false on the Liquid Tepidizer, which is set through turbo mode.
- `activationRange` (`IActivationRangeTarget`): range, whole-number steps, defaults and label
  keys. The values are what the interface returns: Smart Battery and Smart Reservoir return
  their fields swapped (`ActivateValue` is the stored `deactivateValue`) and swap their labels
  to match, so pair each value with the label key emitted next to it.

Spot checks (run by `tools/Test-Export.ps1`, which also prints how many buildings carry each
key): `GasFilter` / `LiquidFilter` / `SolidFilter` carry `Filterable` with their phase;
`DevPumpGas` has phase `Gas`; `LogicTimerSensor` carries `LogicTimerSensor`;
`AstronautTrainingCenter` carries `ITurboModeControl` with 1200 → 2400 W and the turbo effect at
half the ride; `LiquidHeater` carries `ITurboModeControl` and `SpaceHeater` (960 → 4000 W, no
slider); `SpaceHeater` carries `SpaceHeater` with a slider and no `ITurboModeControl`;
`SuitLocker` holds `Atmo_Suit`; `StorageTile` carries `StorageTile` without `TreeFilterable` or
`IUserControlledCapacity`; `StorageLocker` carries `TreeFilterable` (added at spawn) and
`IUserControlledCapacity`; `Refrigerator` carries `TreeFilterable` and `FoodStorage`;
`GasValve` carries `Valve`, `GasLogicValve` does not; `LogicTemperatureSensor` stores kelvin;
`LogicCritterCountSensor` carries its own key and `IThresholdSwitch` (count); `BatterySmart` has
a 0–100 range with label keys; `Generator` and `ManualGenerator` carry `EnergyGenerator`,
`MethaneGenerator` does not; `Door` carries `Door` and `AccessControl`; with the Shape Projector
mod, `SP_PlanShapeProjector` carries `ShapeProjector_ShapeProjectorLogic`.
**Receptacles**: `receptacle` describes a building's `SingleEntityReceptacle`, the slot a
blueprint fills through `SingleEntityReceptacle.requestedEntityTag`: farm tiles, planter boxes,
hydroponic tiles, flower pots, the incubator, pedestals and shelves, and modded planters such as
Natural Construction's. All read from the `BuildingComplete` prefab.

- `type`: the receptacle class (`PlantablePlot`, `EggIncubator`, `OrnamentReceptacle`, ...).
- `depositTags`: `possibleDepositObjectTags`; an entity needs one to be offered at all.
- `direction`: the `ReceptacleDirection` on an unrotated building. `rotatable`: true when the
  building can be rotated or flipped, and then the game skips the direction test, because a farm
  tile's direction turns with it. The test (`SingleEntityReceptacle.IsValidEntity`) accepts an
  entity when the receptacle's direction is `Any`, or it is rotatable, or the entity has no
  direction (eggs), or the entity's `direction` (a seed's `plantableSeed.direction`) matches.
- `requiredTag`: a tag every accepted entity must carry, added by the receptacle only when it
  spawns, so copied rather than read (`OrnamentReceptacle`: `PedestalDisplayable`, direction
  `Any`; `ReceptacleRules` in Core).
- `plantedWild` (Natural Construction, omitted when false): a plant planted here is set free as a
  wild plant and the planter turns back into natural tile (`MakePlantedPlantWild`).
- `acceptedEntities`: every prefab id the receptacle's side screen offers, sorted. It is worked
  out the way `ReceptacleSideScreen` builds its list: each prefab with a deposit tag that
  implements `IHasSortOrder`, belongs to an installed DLC (not only the save's: Seakomb is listed
  for a colony without Prehistoric Planet), carries `requiredTag`, passes the direction
  test above, and passes every extra filter the building's config added (farm tiles refuse large
  and backwall seeds, the wide farm tile takes only large seeds). Those filters are code, and
  they are run as they are rather than described. Entities the save has not discovered are
  included: the side screen hides those per save.

Spot checks (Test-Export, "receptacles"): `FarmTile` takes crop and water seeds, is rotatable,
and accepts the Mealwood, Waterweed and Pincha Pepper seeds (`BasicSingleHarvestPlantSeed`,
`KelpPlantSeed`, `SpiceVineSeed`) but not the Plankton Coral or Dew Palm seeds; `PlanterBox`
accepts the Mealwood seed but not Waterweed (a water seed) or Pincha Pepper (it hangs);
`WideFarmTile` accepts `DewPalmSeed` only among those; `LargeBackwallFarm` accepts
`PlanktonCoralSeed` and `UrchinPlantSeed`; `EggIncubator` accepts `HatchEgg`; `ItemPedestal` is an
`OrnamentReceptacle` with direction `Any` and `requiredTag` `PedestalDisplayable`; the three
`NC_NaturalPlanter*` buildings have `plantedWild`; every seed in `items.json` has a
`plantableSeed.plantId` that is an `entities.json` plant; `SpiceVineSeed` is planted `Bottom`.

**Replacement fields**: the `BuildingDef` data behind the game queuing a *replacement* when a
building is placed on an occupied cell. They are copied as they are; the matching is the
consumer's. Layers are `ObjectLayer` ints in the `objectLayer` numbering, decoded by the root
`objectLayerNames`. The game's "unset" layer (`NumLayers`) and null lists are omitted, never
emitted as null. An export from before these fields existed has no `replaceable` key at all.

The game's rule is `BuildTool.TryBuild`, set out step by step in GAME_INTERNALS.md ("Building
replacement"). In terms of the export, with **C** the building being placed and **E** an
existing one, where E *is on layer L* when `L == E.objectLayer || L == E.tileLayer`:

- C is not (`isKAnimTile && isUtility`): C may replace E when C has a `replacementLayer`; E is
  the first building found at C's origin cell on `C.replacementCandidateLayers`, in order (or
  on `C.tileLayer` when C has no candidate list); `E.replaceable`; and `C.replacementTags`
  shares a name with `E.tags[].Name` ∪ `E.runtimeTags`.
- C is `isKAnimTile && isUtility` (wires, pipes, rails, logic wire, travel tubes): C may
  replace E when C has a `replacementLayer` and E is on `C.tileLayer`. The game reads neither
  `replacementTags` nor `replaceable` on this path.
- Either way C never replaces another instance of itself unless the material differs.
- The game only tries a replacement after ordinary placement was refused, and then re-checks
  the build-location rule. Neither is in the export.

`tags` is read from the prefab, so it misses tags a component adds when the building is
placed. `runtimeTags` carries the ones a rule here depends on, which today is `Ladders` on
buildings with a `Ladder` component. It is not a full list of runtime tags.

Spot checks (run by `tools/Test-Export.ps1`; layers by name through `objectLayerNames`):

- `Tile`: `replaceable`; `tileLayer` `FoundationTile`; `replacementLayer` `ReplacementTile`;
  candidates `FoundationTile`, `LadderTile`; `replacementTags` `FloorTiles`, `Ladders`;
  `tags` has `FloorTiles`; no `runtimeTags`. (Before U60 both lists also had `Backwall`:
  since U60 a backwall can sit behind a tile, so neither replaces the other.)
- `Ladder`: `tileLayer` `LadderTile`; `replacementLayer` `ReplacementLadder`; no
  `replacementCandidateLayers`; `replacementTags` `Ladders`; `runtimeTags` `Ladders`.
- `ExteriorWall`: `replacementLayer` `ReplacementBackwall`; candidates `Backwall`;
  `replacementTags` `Backwall`; no `tileLayer`. (Before U60 also `FoundationTile` /
  `FloorTiles`, and `buildLocationRule` was `NotInTiles`; it is now `Anywhere`.)
- `Wire`: `tileLayer` `WireTile`; `replacementLayer` `ReplacementWire`; no `replacementTags`.
- `PressureDoor`: `tileLayer` `FoundationTile`; no `replacementLayer`; `tags` has no
  `FloorTiles`.
- `PixelPack`: `replaceable` false.
- `ManualGenerator`: `replaceable` true and none of the other replacement keys.

**OutEnergyConsumer shape** (when present — buildings that draw from the power network):

```jsonc
{
  "baseWattageRating": 240.0,   // watts consumed when active — sourced from BuildingDef.EnergyConsumptionWhenActive (not the component's runtime field, which is 0 on the prefab)
  "powerSortOrder": 0           // overlay sort priority
}
```

**OutUtilityPort shape** (one entry per connection port in the `utilities` array):

```jsonc
{
  "offset": { "x": 0, "y": 0 },   // cell offset from the building's origin cell (pre-rotation; see GAME_INTERNALS.md "Offset conventions")
  "type": "GasInput",             // ConnectionType enum name (string)
  "isSecondary": false,           // true for a second port of the same type (e.g. ElementFilter's filtered output)
  "direction": "Up"               // HighEnergyParticleOutput only, omitted otherwise (see below)
}
```

`type` is one of: `PowerInput`, `PowerOutput`, `GasInput`, `GasOutput`, `LiquidInput`,
`LiquidOutput`, `SolidInput`, `SolidOutput`, `LogicInput`, `LogicOutput`,
`LogicRibbonInput`, `LogicRibbonOutput`, `LogicReset`, `HighEnergyParticleInput`,
`HighEnergyParticleOutput`.

The last two are radbolt ports: the cell a radbolt enters the building at and the cell it is
fired from. `direction` is on a `HighEnergyParticleOutput` whose building has a direction of
its own, and names the way it fires as built, unrotated: `Up`, `UpLeft`, `Left`, `DownLeft`,
`Down`, `DownRight`, `Right` or `UpRight`. The player can change it on the generators and the
reflector; the joint plate's turns with the building. It is omitted, never null, where the
building has none (the Radbolt Chamber), and the game draws `Up` there. The port's icon is
`legend_high_energy_particles_<direction, lower case>`; an input's is
`legend_high_energy_particles_input`. See "Radbolt ports" in GAME_INTERNALS.md.

`utilities` is the authoritative port list for placement and covers all connection types.
The top-level `powerInputOffset` / `powerOutputOffset` fields are kept for backward
compatibility and duplicate the `PowerInput` / `PowerOutput` entries here.

**OutAreaOfEffect shape** (entries of the optional `areasOfEffect` array — omitted
entirely when the building projects no area of effect; see AREA_OF_EFFECT.md for full
per-kind semantics and worked examples):

```jsonc
{
  "kind": "light",                 // "light" | "elementIntake" | "operationRange" | "radiation" | "skyScan"
  "source": "Light2D",             // game component the entry came from
  "shape": "cone",                 // "circle" | "cone" | "quad" | "diamond" | "rect" | "ellipse" | "ellipseArc" | "skyColumns"
  "origin": { "x": 0, "y": 0 },    // cell the effect emanates from — same offset convention as utilities[].offset
  "blockedBySolids": true,         // solid tiles occlude/shrink the area at runtime
  "cells": [[0,0],[-1,-1],[0,-1]], // nominal (unobstructed) affected cells, [x,y] pairs relative to the
                                   // BUILDING origin cell (origin already applied), pre-rotation.
                                   // OMITTED for "ellipse"/"ellipseArc"/"skyColumns" (derive from params)
                                   // and for lists over 1024 cells (safety cap).

  // kind "light" extras:
  "range": 8.0, "lux": 1800, "falloffRate": 0.5,
  "lightColor": { "r": 1, "g": 1, "b": 1, "a": 1 },
  "width": 3, "direction": "South",         // quad lights only

  // kind "elementIntake" extras (raw game consumptionRadius; cells span |dx|+|dy| <= radius-1):
  "radius": 3, "element": "ContaminatedOxygen", "consumptionRate": 0.13333334,

  // kind "operationRange" extras (inclusive rect relative to `origin`):
  "rectMin": { "x": -7, "y": -1 }, "rectMax": { "x": 8, "y": 7 },

  // kind "radiation" extras (ellipse (dx/radiusX)^2 + (dy/radiusY)^2 <= 1 around origin):
  "radiusX": 25, "radiusY": 25, "rads": 120.0, "emitType": "Constant",
  "arcAngle": 90.0, "arcDirection": 0.0,    // only when a partial arc (< 360°)
  "radiusScalesWithRads": true,             // only when radius is dynamic at runtime

  // kind "skyScan" extras (columns origin.x+scanMinX .. origin.x+scanMaxX, upward to the sky):
  "scanMinX": -15, "scanMaxX": 15, "verticalStep": 0
}
```

All extras are omitted (never `null`) when they don't apply to the entry's kind.

**OutStorage shape** (when present):

```jsonc
{
  "allowItemRemoval": false,
  "ignoreSourcePriority": false,
  "onlyTransferFromLowerPriority": false,
  "capacityKg": 20000.0,
  "showDescriptor": false,
  "doDiseaseTransfer": true,
  "storageFilters": null,
  "useGunForDelivery": true,
  "sendOnStoreOnSpawn": false,
  "showInUI": true,
  "allowClearable": false,
  "showCapacityStatusItem": false,
  "showCapacityAsMainStatus": false,
  "showUnreachableStatus": false,
  "showSideScreenTitleBar": false,
  "useWideOffsets": false,
  "fetchCategory": 0,
  "storageNetworkID": -1,
  "storageFullMargin": 0.0,
  "items": [],
  "dropOnLoad": false,
  "allowSettingOnlyFetchMarkedItems": true,
  "storageWorkTime": 1.5
}
```

### buildMenuCategories entry

```jsonc
{ "category": -2955855, "categoryName": "base", "categoryIcon": "icon_category_base" }
```

The game-data export also writes the sprite each `categoryIcon` names, the one the game draws
on that build-menu tab (`Assets.GetSprite(categoryIcon)`, as `PlanScreen` does), to
`export/category_icons/<categoryIcon>.png`: the sprite's full rect at native size, alpha
kept, padding not trimmed. One PNG per category and no others; the folder is cleared before
each write. It is kept out of `ui_image/`, which holds building and element icons only.

### buildingAndSubcategoryDataPairs entry

Keyed by category name (`"base"`, `"power"`, etc.). Value is an array of `{Key, Value}` pairs:

```jsonc
[
  { "Key": "Ladder", "Value": "ladders" },
  { "Key": "FirePole", "Value": "ladders" },
  ...
]
```

---

## building_facades.json

Every building skin (`Db.GetBuildingFacades()`): the values a blueprint stores under the
BlueprintsV2 key `BuildingFacade`, Value `{ CurrentFacade }`. `CurrentFacade` is a facade `id`,
or `"DEFAULT_FACADE"` for the building's own look, which has no entry here. Mod skins (Rocketry
Expanded's module skins, Aki's decor packs) register through the same call and come out the same
way. Sorted by `id`.

```jsonc
{
  "facades": [
    {
      "id": "Bed_canopy",                 // BuildingFacade.CurrentFacade
      "prefabId": "Bed",                  // the building it skins
      "name": "Camping Cot",
      "description": "...",
      "rarity": "...",                    // PermitRarity: Universal, Loyalty, Common, Decent, Nifty, Splendid, ...
      "requiredDlcIds": ["..."],          // omitted when none; forbiddenDlcIds likewise
      "animFile": "bed_canopy_kanim",     // the kanim the skin swaps in for the building's own
      "interactAnims": { "...": "..." },  // workable kanims it swaps too; omitted when none
      "data": { "...": "..." },           // BuildingFacadeResource.Data; omitted when none
      "sprite": "ui_image_facade/BuildingFacades/Bed_canopy.png", // null when no icon was written
      "image": "facade_image/Bed_canopy.png",                     // omitted until path 2 has run
      "imageRect": { "x": -0.1, "y": 0, "w": 2.2, "h": 2.05 }     // with image; uiImageRect convention
    }
  ]
}
```

`sprite` is the icon in `ui_image_facade/`, the folder the game-data export has always written
and the website has not read until now. These are the game's inventory icons, not renders at the
200 px/cell scale of `ui_image/`. `image` and `imageRect` are the hi-res render at that scale: see
[facade_image_rects.json](#facade_image_rectsjson).

Spot checks (Test-Export, "facades"): every entry of both files is for a building in
`building.json` and has its icon on disk; `Bed_canopy` skins `Bed`; `Canvas_Bad` is a `Bad`
`Canvas` artwork worth 5 decor, anim `art_a`; `CanvasTall_Good10` is `Great`.

---

## db.json

The largest file (~722 K lines). Contains Duplicant/game-database objects.

> **Warning:** This file contains case-conflicting keys (`id` and `Id`) within the same object,
> which causes case-insensitive JSON parsers (PowerShell's `ConvertFrom-Json`, some .NET parsers)
> to throw. Use a case-sensitive parser (Newtonsoft.Json default, browser `JSON.parse`, `jq`).

### Top-level arrays

| Field | Description |
|---|---|
| `diseases` | Germ types |
| `sicknesses` | Illness definitions |
| `urges` | Duplicant urge priority definitions |
| `assignableSlots` | Slot types (beds, suits, etc.) |
| `stateMachineCategories` | Internal state machine groupings |
| `personalities` | Duplicant personality templates |
| `faces` | Duplicant face accessories |
| `shirts` | Duplicant clothing options |
| `expressions` | Facial expression sets |
| `minionEmotes` | Duplicant emote animations |
| `critterEmotes` | Critter emote animations |
| `thoughts` | Thought bubble definitions |
| `dreams` | Sleep dream definitions |
| `buildingStatusItems` | Status items for buildings |
| `miscStatusItems` | Miscellaneous status items |
| `creatureStatusItems` | Critter status items |
| `robotStatusItems` | Robot status items |
| `statusItemCategories` | Status item category labels |
| `deaths` | Death cause definitions |
| `choreTypes` | Work chore type definitions |
| `techItems` | Research tree item links |
| `accessorySlots` | Equipment accessory slot definitions |
| `accessories` | Individual accessory items |
| `scheduleBlockTypes` | Schedule block type definitions |
| `scheduleGroups` | Schedule group groupings |
| `roomTypeCategories` | Room type category definitions |
| `roomTypes` | Room type definitions with constraints |
| `artifactDropRates` | Space artifact drop tables |
| `spaceDestinationTypes` | Starmap destination type definitions |
| `skillPerks` | Individual skill perk definitions |
| `permitResources` | Permit/cosmetic resource definitions |
| `artableStatuses` | Artable building status definitions |
| `stories` | Story trait definitions |
| `DuplicantStatusItems` | Additional Duplicant-specific status items |
| `ChoreGroups` | Chore group priority definitions |
| `modifierInfos` | Attribute modifier info entries |
| `traits` | Duplicant trait definitions |
| `effects` | Effect definitions |
| `traitGroups` | Trait group definitions |
| `FertilityModifiers` | Critter fertility modifiers |
| `Attributes` | Attribute definitions |
| `buildingAttributes` | Attribute overrides for buildings |
| `critterAttributes` | Attribute overrides for critters |
| `plantAttributes` | Attribute overrides for plants |
| `amounts` | Amount (tracked value) definitions |
| `attributeConverters` | Attribute converter definitions |

---

## elements.json

All game elements (solids, liquids, gases).

| Field | Type | Count |
|---|---|---|
| `elementTable` | dict | 212 keys |

### Key format

Dict key is the element's SimHash as a **signed decimal integer string** (matches `tag` field inside the entry). Example key: `"-2123557039"`.

### elementTable entry

```jsonc
{
  "name": "<link=\"CRUSHEDICE\">Crushed Ice</link>",  // rich-text, use id for lookup
  "id": "CrushedIce",                                  // plain prefab ID
  "tag": -2123557039,                                  // int — same as the dict key
  "oreTags": ["IceOre", "Unstable", "Solid", "Liquifiable"],
  "state": "Solid",                                    // "Solid" | "Liquid" | "Gas" | "Vacuum"
  "buildMenuSort": 5,                                  // int sort order within build menu
  "materialCategory": "Liquifiable",                   // material category tag name
  "molarMass": 18.01528,
  "specificHeatCapacity": 2.05,
  "thermalConductivity": 2.18,
  "hardness": 10.0,
  "lowTemp": 0.0,                                      // Kelvin — phase transition lower bound
  "highTemp": 272.5,                                   // Kelvin — phase transition upper bound
  "maxMass": 1100.0,                                   // kg — sim cell capacity; gases are always 1.8
  "defaultMass": 1000.0,                               // kg — gases are always 1.0
  "defaultTemperature": 232.15,                        // Kelvin
  "lowTempTransitionTarget": "0",                      // element ID or "0" for none
  "highTempTransitionTarget": "Water",                 // element ID or "0" for none
  "sublimateRate": 0.0,
  "color": 14154495,                                   // ARGB packed int
  "conduitColor": 14154495,
  "uiColor": 6413311
}
```

---

## entities.json

Critters, plants, and other game entities (not buildings).

| Field | Type | Count |
|---|---|---|
| `entities` | array | 429 non-null |

### entities entry (fields)

Most component fields are `null` when absent for that entity type.

```jsonc
{
  "name": "ClusterMapLongRangeMissile",
  "nameString": "<link=\"MISSILELONGRANGE\">Intracosmic Blastshot</link>",
  "kPrefabID": { /* BKprefabID — see building.json */ },
  "kBoxCollider2D": { "x": 0.8, "y": 0.8 },   // null if no collider
  "width": 1, "height": 2,                     // PRESENT ONLY on plants — see "Plant footprint"
  "footprintOffset": { "x": 0, "y": 0 },       // PRESENT ONLY on plants
  "blightVulnerable": null,
  "isStandardCropPlant": false,
  "plantBranchGrowerDef": null,
  "decorProvider": null,
  "decorToggler": null,
  "wiltConditions": null,
  "pressureVulnerable": null,
  "drowningMonitor": null,
  "temperatureVulnerable": null,
  "mutantPlant": null,
  "cropVal": null,
  "growing": null,
  "health": null,
  "critterTemperatureMonitorDef": null,
  "seedInfo": null,
  "storage": null,
  "elementConsumer": null,
  "manualDeliveryKG_Num": 0,
  "manualDeliveryKGs": [],
  "fertilizationDef": null,
  "irrigationDef": null,
  "primaryElement": {
    "Name": "Creature",
    "InternalTemperature": 293.0,
    "Mass": 2000.0,
    "Temperature": 293.0,
    "DiseaseCount": 0,
    "DiseaseIdx": 255,
    "Units": 1.0
  },
  "illuminationVulnerable": null,
  // ... many more monitor def fields (all nullable) ...
  "navigator": null,
  "isRanchable": false,
  "pickupable": null,
  "factionAlignment": null,
  "elementConverters": [],
  "passiveElementConsumers": [],
  "comet": null,
  "oxygenBreather": null
}
```

### Plant footprint

Every `Plant`-tagged entity carries `width`, `height` (integers, cells) and `footprintOffset`
(a cell offset): the box of the cells the game says the plant occupies
(`OccupyArea.OccupiedCellsOffsets`), which is the box its `ui_image_rects.json` entry is
measured against. The in-game building-image tool renders every plant the way it renders
geysers (a spawned prefab at 200 px/cell, tight-cropped) and measures a rect for each, so a
plant's `ui_image/<name>.png` is a render, not the build-menu icon, once that tool has run.

- `footprintOffset` is the box's bottom-left cell relative to the plant's own cell, the one
  its position is in. A plant standing on its cell has `(-floor((width-1)/2), 0)`, the same
  convention as a building's origin cell. A ceiling plant (Pincha Pepperplant, Dasha Saltvine,
  Lura Plant, Seakomb, Dew Dripper: those with the `Hanging` tag) has `(0, 1-height)`: its
  cell is the top of the box and the plant hangs below it.
- The Arbor Tree and Bonbon Tree are rendered whole, trunk plus the branches at the offsets
  the game fixes for them, so their box takes the branches in: 3×3 from `(-1, 0)` where the
  trunk alone is 1×2. The branch prefabs (`ForestTreeBranch`, `SpaceTreeBranch`, `SeaTreeBranch`,
  `VineBranch`; `PlantBranch`-tagged) are not rendered and carry their own 1×1 box.
- `width`/`height` equal `round(kBoxCollider2D)` for every plant except those two trees, so an
  importer that rounds the collider only has to read these fields to pick up the trees and
  `footprintOffset` to place ceiling plants. Omitted on anything that is not a plant, never
  null.

---

## food.json

Edible item definitions.

| Field | Type | Count | Notes |
|---|---|---|---|
| `foodInfoList` | array | 64 non-null |  |
| `requiredDlcIdsMap` | dict | 64 keys | Keyed by food Id |
| `forbiddenDlcIdsMap` | dict | 64 keys | Keyed by food Id |
| `qualityEffects` | dict | 8 keys | Quality level → effect name |

### foodInfoList entry

```jsonc
{
  "Id": "FieldRation",
  "Name": "<link=\"FIELDRATION\">Nutrient Bar</link>",
  "Description": "A nourishing nutrient paste...",
  "CaloriesPerUnit": 800000.0,
  "PreserveTemperature": 255.15,   // Kelvin — stays fresh below this
  "RotTemperature": 277.15,        // Kelvin — rots above this
  "StaleTime": 9600.0,             // seconds
  "SpoilTime": 19200.0,            // seconds
  "CanRot": false,
  "Quality": -1,                   // int food quality tier
  "Effects": [],                   // string[] — effect IDs applied on eating
  "ConsumableId": "FieldRation",
  "ConsumableName": "<link=\"FIELDRATION\">Nutrient Bar</link>",
  "MajorOrder": -1,
  "MinorOrder": 800000,
  "Display": true
}
```

---

## geyser.json

Geyser type definitions.

| Field | Type | Count | Notes |
|---|---|---|---|
| `geysers` | array | 27 non-null |  |
| `CategorySettings` | dict | 7 keys |  |
| `geotunerGeyserSettings` | dict | 27 keys | Keyed by geyser prefab ID |
| `geyserIdHashDictionary` | dict | 27 keys | Keyed by geyser prefab ID → hash |

### geysers entry

```jsonc
{
  "id": "GeyserGeneric_steam",
  "anim": "geyser_gas_steam_kanim",
  "width": 2,
  "height": 4,
  "nameStringKey": { "String": "STRINGS.CREATURES.SPECIES.GEYSER.STEAM.NAME", "Hash": 504382788 },
  "descStringKey": { "String": "STRINGS.CREATURES.SPECIES.GEYSER.STEAM.DESC", "Hash": -1068349238 },
  "geyserType": {
    "id": "steam",
    "idHash": { "IsValid": true, "HashValue": -899515856 },
    "element": -899515856,             // SimHash of the emitted element
    "shape": 0,
    "temperature": 383.15,
    "minRatePerCycle": 1000.0,
    "maxRatePerCycle": 2000.0,
    "maxPressure": 5.0,
    "diseaseInfo": { "idx": 255, "count": 0 },
    "minIterationLength": 60.0,
    "maxIterationLength": 1140.0,
    "minIterationPercent": 0.1,
    "maxIterationPercent": 0.9,
    "minYearLength": 15000.0,
    "maxYearLength": 135000.0,
    "minYearPercent": 0.4,
    "maxYearPercent": 0.8,
    "geyserTemperature": 372.15,
    "DlcID": null,
    "requiredDlcIds": null,
    "forbiddenDlcIds": null
  },
  "isGenericGeyser": true
}
```

---

## items.json

Pickupable items: eggs, plant seeds, and equipment suits.

| Field | Type | Count | Notes |
|---|---|---|---|
| `eggs` | array | 47 non-null | Critter eggs |
| `seeds` | array | 40 non-null | Plant seeds |
| `equipments` | array | 11 non-null | Wearable suits/equipment |

### eggs entry

```jsonc
{
  "name": "PuftEgg",
  "nameString": "<link=\"PUFT\">Puft Egg</link>",
  "kPrefabID": { /* BKprefabID with tags as proper array */ },
  "tags": [ { "Name": "Egg", "IsValid": true }, ... ],
  "kBoxCollider2D": { "x": 0.8, "y": 0.8 },
  "incubatorMonitorDef": {
    "baseIncubationRate": 0.01111,
    "spawnedCreature": { "Name": "PuftBaby", "IsValid": true }
  },
  "pickupable": { /* OutPickupable */ },
  "primaryElement": { "Name": "Creature", "InternalTemperature": 293.0, "Mass": 0.5, ... }
}
```

### seeds entry

Same shape as eggs but without `incubatorMonitorDef`; `kBoxCollider2D` may be null. Also:

```jsonc
"plantableSeed": {                 // PlantableSeed; omitted on a seed without one
  "plantId": "SpiceVine",          // the plant it grows into: an entities.json prefab id
  "previewId": "SpiceVine_preview",
  "direction": "Bottom",           // ReceptacleDirection: Top (grows up), Bottom (hangs), Side
  "replantGroundTag": null,        // omitted unless self-planting needs that element under it
  "requireBackWallPlantable": false
}
```

A blueprint's `SingleEntityReceptacle.requestedEntityTag` is a seed (or egg, or pedestal item)
prefab id; `plantId` turns a seed into the plant to draw. Before this field the seed's
`PlantableSeed` was dropped from the JSON altogether.

### equipments entry

```jsonc
{
  "name": "Atmo_Suit",
  "nameString": "<link=\"ATMOSUIT\">Atmo Suit</link>",
  "kPrefabID": { /* BKprefabID */ },
  "tags": [],
  "kBoxCollider2D": null,
  "suitTank": {
    "element": "Oxygen",
    "amount": 0.0,
    "elementTag": { "Name": "Breathable", "IsValid": true },
    "capacity": 75.0,
    "underwaterSupport": false,
    "ShouldEmitCO2": true,
    "ShouldStoreCO2": false
  },
  "storage": { /* OutStorage */ },
  "pickupable": { /* OutPickupable */ },
  "primaryElement": { "Name": "Dirt", "InternalTemperature": 293.0, "Mass": 200.0, ... }
}
```

---

## multiEntities.json

Space POIs, meteor showers, comets, and other cluster-map entities.

| Field | Type | Count | Notes |
|---|---|---|---|
| `multiEntities` | array | 132 non-null |  |
| `meteorShowerEventMap` | dict | 19 keys | Keyed by event ID |

### multiEntities entry

```jsonc
{
  "name": "ArtifactSpacePOI_GravitasSpaceStation1",
  "nameString": "ArtifactSpacePOI_GravitasSpaceStation1",
  "entityType": "ArtifactPOIConfig",
  "kPrefabID": { /* BKprefabID */ },
  "kBoxCollider2D": null,
  "occupyArea": null,
  "decorProvider": null,
  "pickupable": null,
  "primaryElement": null,
  "harvestablePOIType": null,
  "artifactPOIType": {
    "id": "GravitasSpaceStation1",
    "idHash": { "IsValid": true, "HashValue": 671325510 },
    "harvestableArtifactID": null,
    "destroyOnHarvest": false,
    "poiRechargeTimeMin": 30000.0,
    "poiRechargeTimeMax": 60000.0,
    "dlcID": null,
    "initialDatabankCount": 50,
    "requiredDlcIds": "EXPANSION1_ID",
    "forbiddenDlcIds": null,
    "orbitalObject": "gravitas"
  },
  "spaceArtifact": null,
  "light2D": null,
  "geyserType": null,
  "clusterMapMeteorShowerVisualizer": null,
  "clusterTraveler": null,
  "clusterMapMeteorShowerDef": null,
  "meteorShowerEvent": null
}
```

### meteorShowerEventMap entry (keyed by event ID)

```jsonc
{
  "id": "MeteorShowerGoldEvent",
  "bombardmentInfo": [
    { "prefab": "GoldComet", "weight": 2.0 },
    { "prefab": "RockComet", "weight": 0.5 },
    { "prefab": "DustComet", "weight": 5.0 }
  ],
  "secondsBombardmentOff": { "min": 800.0, "max": 1200.0 },
  "secondsBombardmentOn":  { "min": 50.0,  "max": 100.0 },
  "secondsPerMeteor": 0.4,
  "duration": 3000.0,
  "clusterMapMeteorShowerID": null,
  "affectedByDifficulty": true,
  "animFileName": { "IsValid": true, "HashValue": 1601411940 },
  "tags": [ { "Name": "SpaceDanger", "IsValid": true } ],
  "Name": "MeteorShowerGoldEvent",
  "IdHash": { "IsValid": true, "HashValue": 1601411940 },
  "numTimesAllowed": -1,
  "allowMultipleEventInstances": true
}
```

---

## po_string.json

All localizable strings, organized by game namespace. This is the U59 **English** string table.

| Namespace | Keys | Description |
|---|---|---|
| `BUILDING` | 891 | Building status item strings |
| `BUILDINGS` | 2914 | Building names, descriptions, effects |
| `CLUSTER_NAMES` | 68 | Cluster/world names |
| `CODEX` | 1811 | Codex entry text |
| `COLONY_ACHIEVEMENTS` | 331 | Achievement text |
| `CREATURES` | 1389 | Critter names and descriptions |
| `DUPLICANTS` | 2783 | Duplicant-related strings |
| `ELEMENTS` | 480 | Element names and descriptions |
| `EQUIPMENT` | 772 | Equipment strings |
| `GAMEPLAY_EVENTS` | 93 | Gameplay event strings |
| `INPUT` / `INPUT_BINDINGS` | 21 / 188 | Input binding labels |
| `ITEMS` | 444 | Item strings |
| `LORE` | 16 | Lore text |
| `MISC` | 628 | Miscellaneous strings |
| `NAMEGEN` | 556 | Procedural name generation |
| `RESEARCH` | 329 | Research tree strings |
| `ROBOTS` | 56 | Robot strings |
| `ROOMS` | 300 | Room type strings |
| `SETITEMS` | 0 | (empty) |
| `STICKERNAMES` | 20 | Sticker names |
| `SUBWORLDS` | 87 | Sub-world biome strings |
| `UI` | 5807 | UI label strings |
| `VIDEOS` | 7 | Video strings |
| `WORLD_TRAITS` | 50 | World trait strings |
| `WORLDS` | 167 | World/asteroid strings |

Each namespace is a **flat dict** keyed by the full dotted string path:

```jsonc
{
  "BUILDING.STATUSITEMS.LITTERBOXBEINGEMPTIED.NAME": "Being Scooped",
  "BUILDING.STATUSITEMS.LITTERBOXBEINGEMPTIED.TOOLTIP": "...",
  ...
}
```

---

## recipe.json

Fabricator recipes.

| Field | Type | Count |
|---|---|---|
| `recipes` | array | 173 non-null |

### recipes entry

```jsonc
{
  "id": "ChemicalRefinery_I_Water_Salt_O_SaltWater",
  "recipeCategoryID": "ChemicalRefinery_I_Water_Salt_O_SaltWater_Default_SaltWater",
  "ingredients": [
    {
      "material": { "Name": "Water", "IsValid": true },
      "possibleMaterials": [ { "Name": "Water", "IsValid": true } ],
      "possibleMaterialAmounts": null,
      "temperatureOperation": 0,
      "storeElement": false,
      "inheritElement": false,
      "facadeID": null,
      "doNotConsume": false,
      "amount": 93.0
    }
  ],
  "results": [
    {
      "material": { "Name": "SaltWater", "IsValid": true },
      "possibleMaterials": [ { "Name": "SaltWater", "IsValid": true } ],
      "possibleMaterialAmounts": null,
      "temperatureOperation": 0,
      "storeElement": true,
      "inheritElement": false,
      "facadeID": null,
      "doNotConsume": false,
      "amount": 100.0
    }
  ],
  "time": 40.0,                         // seconds
  "consumedHEP": 0,
  "producedHEP": 0,
  "nameDisplay": 1,                     // 0=None 1=Result 2=Custom
  "customName": null,
  "customSpritePrefabID": null,
  "description": "Salt Water is a <link=\"ELEMENTSLIQUID\">Liquid</link>...",
  "runTimeDescription": null,
  "fabricators": [ { "Name": "ChemicalRefinery", "IsValid": true } ],
  "sortOrder": 0,
  "requiredTech": null,
  "ProductHasFacade": false,
  "RequiresAllIngredientsDiscovered": false,
  "FirstResult": { "Name": "SaltWater", "IsValid": true }
}
```

---

## shape_projector.json

Written only when the **Shape Projector** mod (Sgt_Imalas, assembly `ShapeProjector`) is loaded.
The game-data export deletes it, and the `export/shape_projector/` folder, when the mod is not
loaded. Everything is read from the loaded mod by reflection (this repo takes no reference to
it), except `newShape` and the minimums, which sit in method bodies and are copied from the
mod's source (`ShapeProjectorLogic.AddNewShape`, `ProjectionShapeUIEntry`; checked 2026-12-11).

The mod adds one building, `SP_PlanShapeProjector` (1×1, exported in `building.json` like any
mod building). A blueprint stores its settings under the BlueprintsV2 key
`ShapeProjector_ShapeProjectorLogic`, Value
`{ "HighlightColor": "RRGGBBAA", "ActiveShapes": "<JSON string>" }`. `ActiveShapes` is a JSON
array, itself serialized to a string, of
`{ shapeId, originId, width, height, rotationState, isActive, linkedDimensions, isThicc }`.

```jsonc
{
  "prefabId": "SP_PlanShapeProjector",
  "modVersion": "1.0.0",                  // the mod's mod_info.yaml version, else its assembly version
  "defaultHighlightColor": "FFFFFFFF",    // RRGGBBAA, as the blueprint stores HighlightColor (white)
  "tintableSymbols": ["tintable_bloom", "tintable_fx", "tintable_off"],  // tinted with HighlightColor
  "newShape": {                           // what the side screen's "add another shape" creates
    "shapeId": "shapeproject_circle", "originId": "shape_origin_center",
    "width": 7, "height": 7, "rotationState": 0,
    "isActive": true, "isThicc": false, "linkedDimensions": true
  },
  "minWidth": 1, "minHeight": 1,          // the side screen turns anything lower into 1; no maximum
  "shapes": [                             // in the order the side screen's picker shows them
    { "id": "shapeproject_circle", "sprite": "shapeproject_circle.png", "rotationMatters": false }
  ],
  "origins": [                            // in the picker's order (ModAssets.OriginIconSort), centre first
    { "id": "shape_origin_center", "sprite": "shape_origin_center.png" }
  ],
  "fixturesFile": "cell_fixtures.json",
  "fixtureCount": 3680,
  "fixtureFailures": 0
}
```

- **`sprite`** is a file name in `export/shape_projector/`: the icon the side screen shows,
  written untrimmed at its authored size. Null when the sprite could not be written.
- **Names.** The mod has no display names for its shapes or origins: the side screen shows
  only the icons. Its Steam page calls the shapes Circle, Diamond, Hexagon, Octagon, Square and
  Triangle.
- **`rotationMatters`** is measured, not copied: true when some origin, size and thickness in
  the fixture matrix gives different cells at two rotation states. Expected true for the two
  hexagons and two triangles, false for the rest. Omitted when there are no fixtures.
  `rotationState` counts quarter turns, 0–3.
- **Linked dimensions.** With `linkedDimensions` on, the side screen sets `height` from `width`
  with the mod's `GetLinkedHeight`: width × √3/2 or × 2/√3 for the hexagons and the equilateral
  triangle depending on rotation, otherwise the width. It rounds with Unity's
  `Mathf.RoundToInt`, which rounds halves to even. `CalculateShape` itself never reads the flag.
- **The render.** Path 2 spawns the projector for real, so its own `OnSpawn` hides the
  `joint_left/right/top/bottom` arms (with their `_fg` and `_place` variants) and tints
  `tintableSymbols` white. Test-Export checks that its `building_image_report.json` entry says
  `spawned`. An art-only render would show the arms.

### shape_projector/cell_fixtures.json

The mod's own cell calculation (`ModAssets.CalculateShape`), called by reflection for a fixed
matrix, so that the website's port of it can be proved against the real mod. Each case is the
`ActiveShapes` entry it was computed for, with `cells`, the marked cells as `[dx, dy]` offsets
from the projector's own cell (y up, as the game's grid, sorted by dx then dy). The projector
cell is the middle of a world at least 64×64 cells (the active one, or else the first that is,
since a rocket interior is smaller), so no case reaches an edge. With no such world the file is
not written, rather than written with clipped cases.

- every shape × every origin × sizes 1×1, 2×3, 5×5, 7×7, 8×5, 12×12 × `rotationState` 0–3 ×
  `isThicc` false/true, `linkedDimensions` false: 3456 cases;
- then each shape × widths 1, 2, 5, 7, 8, 12, 25 × `rotationState` 0–3, centred, thin, with
  `linkedDimensions` true and `height` from the mod's `GetLinkedHeight`: 224 cases.

```jsonc
{
  "prefabId": "SP_PlanShapeProjector",
  "modVersion": "1.0.0",
  "cells": "[dx, dy] from the projector's cell, y up, sorted by dx then dy",
  "failures": 0,                          // calls that threw; each was logged and left out
  "count": 3680,
  "cases": [
    {"shapeId":"shapeproject_circle","originId":"shape_origin_center","width":1,"height":1,"rotationState":0,"isThicc":false,"linkedDimensions":false,"cells":[[0,0]]},
    ...
  ]
}
```

One case per line, so two exports diff by case. A failed call is logged
(`OniExtract: Shape Projector: cell fixture ... failed`) and left out; `failures` counts them.
Spot checks (Test-Export, worked out by hand from the mod's source): circle 1×1 centre is
`[[0,0]]`; rect 2×3 bottom-left is all six cells; circle 5×5 centre is 12 cells, 16 with thick
lines; rect 7×7 top-right is 24 cells; rect 12×12 is 44 whatever its rotation and thickness.

---

## tags.json

Tag and hash lookup tables.

| Field | Type | Count | Notes |
|---|---|---|---|
| `SimHashes` | dict | 212 keys | Element name → int hash (matches `elements.json` keys) |
| `RoomConstraintTags` | array | 33 | Tag objects `{Name, IsValid}` |
| `mGameTags` | dict | 4 keys | See below |
| `prefabIDs` | dict | 2382 keys | All prefab IDs: name → int hash |

### SimHashes

Flat dict: element name string → signed integer hash.
Example: `"CrushedIce": -2123557039`

These values are the same as the keys in `elements.json`'s `elementTable`.

### mGameTags structure

```jsonc
{
  "tags": { /* flat dict of all known Tag names → empty string */ },
  "tagLists": {
    "AllSuitTags": [...],
    "OxygenSuitTags": [...],
    "AllClothesTags": [...]
  },
  "tagSets": {
    "SolidElements": [...],
    "LiquidElements": [...],
    "GasElements": [...],
    "CalorieCategories": [...],
    "UnitCategories": [...],
    "IgnoredMaterialCategories": [...],
    "MaterialCategories": [...],
    "BionicCompatibleBatteries": [...],
    "BionicIncompatibleBatteries": [...],
    "MaterialBuildingElements": [...],
    "OtherEntityTags": [...],
    "AllCategories": [...],
    "DisplayAsCalories": [...],
    "DisplayAsUnits": [...],
    "DisplayAsInformation": [...],
    "HiddenElementTags": [...]
  },
  "tagNotOutput": "StartingMetalOres StartingRefinedMetals BasicWoods ..."
}
```

---

## uiSpriteInfo.json

Sprite metadata for UI icons.

| Field | Type | Count | Notes |
|---|---|---|---|
| `uiSpriteInfos` | dict | 1241 keys | Keyed by item prefab ID |
| `uiFacadeInfos` | dict | 988 keys | Keyed by facade ID |

### uiSpriteInfos entry (keyed by prefab ID e.g. `"FabricatedWood"`)

```jsonc
{
  "id": "<link=\"FABRICATEDWOOD\">Plywood</link>",  // rich-text display name
  "name": "Plywood",                                 // plain display name
  "spriteName": "compressed_wood_0:ui:False",
  "textureName": "compressed_wood_0",
  "color": { "r": 1.0, "g": 1.0, "b": 1.0, "a": 1.0 }
}
```

### uiFacadeInfos entry (keyed by facade ID e.g. `"ExteriorWall_basic_white"`)

```jsonc
{
  "id": "ExteriorWall_basic_white",
  "name": "Fresh White",
  "spriteName": "walls_basic_white_0:ui:False",
  "textureName": "walls_basic_white_0",
  "color": null   // may be null or { r, g, b, a }
}
```

---

## ui_image_rects.json

Not one of the 13 database files: it lives at the **export root**
(`export\ui_image_rects.json`), carries none of the shared root metadata, and is written by
the in-game building-image tool rather than the game-data export.

A flat map from prefab id to the rectangle its `ui_image/<prefabId>.png` occupies:

```jsonc
{
  "SteamTurbine2":             { "x": -0.09,  "y": -2.0,   "w": 5.165, "h": 6.1 },
  "GeyserGeneric_big_volcano": { "x": -0.135, "y": -0.575, "w": 3.465, "h": 3.625 }
}
```

- Units are cells, real numbers. The footprint runs from `(0,0)` at its bottom-left to
  `(widthInCells, heightInCells)`; `+x` is right, `+y` is up.
- `x`, `y` is the bottom-left corner of the whole PNG and `w`, `h` its size, so art that
  overhangs the footprint shows up as a negative `x`/`y` or a `w`/`h` larger than the footprint.
  `SteamTurbine2` above has a 5×3 footprint: its art hangs two cells below it.
- The PNG maps linearly onto the rect, so `w:h` equals the PNG's pixel aspect. The tool checks
  this at the end of every run and the website's importer fails on a mismatch.
- The file holds exactly what the last building-image run measured: one entry per rendered
  building, terrain feature and plant. That run replaces the file rather than merging into it, and
  the game-data export drops any entry whose prefab is not loaded, so nothing survives from an
  earlier mod set. Only the pose inspector's single-building touch-up merges.

It has two readers:

- **This mod.** `building.json` is rewritten from scratch on every game-data export, so that
  export reads this file to put `uiImageRect` back on each building. Without it the rects
  would last only until the next data export. See
  [OniExtract2024/building/CLAUDE.md](../OniExtract2024/building/CLAUDE.md).
- **The website.** Terrain features (geysers, vents, volcanoes, the oil reservoir) and plants
  are not buildings and have no `building.json` entry, so this file is the only place their
  rects exist. The importer reads it for those, and keeps reading buildings' rects from
  `building.json`. A plant's rect is relative to the box its `entities.json` entry declares
  (`width`, `height`, `footprintOffset`; see "Plant footprint"), a geyser's to its
  `geyser.json` `width` × `height` standing on its cell.

---

## connection_sprite_cells.json

At the export root, beside `connection_sprites/`, written by the in-game connection-sprite
tool. Where the building's cell sits on each connectable's 16 PNGs, so the website can scale
and anchor them from what the mod drew instead of measuring the art:

```jsonc
{
  "TravelTube": { "canvas": { "w": 240, "h": 240 }, "cell": { "x": 70.0, "y": 70.0, "w": 100.0, "h": 100.0 } },
  "Wire":       { "canvas": { "w": 106, "h": 106 }, "cell": { "x": 3.0,  "y": 3.0,  "w": 100.0, "h": 100.0 } },
  "Tile":       { "canvas": { "w": 192, "h": 192 }, "cell": { "x": 32.0, "y": 32.0, "w": 128.0, "h": 128.0 } }
}
```

- One entry per directory in `connection_sprites/`, keyed by the same prefab id; all 16 PNGs of
  a connectable share it.
- Pixels, measured like the PNG itself: origin at the **top-left**, `+y` down. `canvas` is the
  PNG size. `cell` is the building's footprint on it, which is one cell for every connectable
  the game has, so `cell.w` is the pixels per cell (100 for utilities; the atlas resolution
  for tiles, 128 for the base game's). `cell` values are real numbers: a tile atlas at a size
  not divisible by 4 puts the cell on a fractional pixel.
- Art outside `cell` is overhang into the neighbouring cells: a tile's disconnected borders,
  a pipe's outline, the transit tube's corner fillets (its all-connected state is 2.4 cells
  wide). Drawing a sprite at `canvas.w / cell.w` cells wide, with the cell's centre on the
  grid cell's centre, places it as the game does.
- Utilities: the cell is centred on a square canvas sized to the largest state's art. Tiles: a
  1.5-cell canvas with the cell 0.25 cells in from every side.
- Replaced on every run of the tool, after both passes, so it lists exactly the directories on
  disk. Test-Export checks that, that each canvas is the PNGs' size, and that the
  all-connected state (`15.png`) covers the declared cell.

---

## building_image_report.json

At the export root, written by the in-game building-image tool from the same renders as
`ui_image_rects.json`. **Diagnostic: the website does not read it.** It records how each image
was made, so a change between two exports can be explained from the JSON diff ("its pose went
from `working_loop` to `on`") rather than from the pixels, and so Test-Export can check
clipping and containment without decoding images.

```jsonc
{
  "SteamTurbine2": {
    "anim": "on", "frame": 2, "frameCount": 4,
    "pose": "auto", "render": "spawned",
    "canvasPx": { "w": 1800, "h": 1400 },
    "animBBoxCells": { "x": -0.2, "y": -1.35, "w": 5.31, "h": 4.44 },
    "clipped": false
  }
}
```

| Field | Meaning |
|---|---|
| `anim`, `frame`, `frameCount` | The root controller's anim, the 0-based frame rendered, and its frame count. `anim` is omitted when the controller had none. |
| `pose` | `auto` (chosen by `ActivePose.Choose` for a building, by the plant's own grown anim or `PlantPose.Choose` for a plant), `override` (from `pose_overrides.json` or `BuildingPoseOverrides`), or `default` (no anim scored, so the one it spawned with). In `facade_image_report.json`, also `given`: an artwork, posed in its own anim. |
| `render` | `spawned` (a real instance) or `artOnly` (its kanim on an effect entity; buildings that cannot be spawned safely). Every plant is `spawned`; a tree's branch stand-ins are drawn into the trunk's image and have no entry of their own. |
| `canvasPx` | The canvas the opaque crop was taken from, in pixels at 200 px/cell. |
| `animBBoxCells` | The box the drawn controllers' anims cover, over every frame, in `uiImageRect`'s space: cells, footprint-relative, bottom-left origin, `+y` up. Measured from the frames' geometry (each drawn element's symbol box through its transform) for the root controller and its children (meters, foreground layers, arms), falling back to the game's authored half-extent (`KAnim.Anim.unScaledSize`, symmetric about the anim origin) for a controller where no element resolves. Art past it comes from something the box cannot see, such as the surroundings. Omitted when nothing gives a usable box. |
| `clipped`, `clippedEdges` | Whether the art still reached the canvas edge after the canvas was widened, and which edges (`left`, `right`, `bottom`, `top`). A clipped image's rect describes the cut, not the building. |
| `canvasGrownEdges` | Edges the canvas was widened at, because the first render's art reached them. Omitted when the first render fitted. |
| `candidates` | For an `auto` pose only: every anim the name scorer accepted, as `name → {score, halfW, halfH}`, the half-extents (cells, about the anim origin) the chooser compared. `halfW`/`halfH` are omitted for an anim that could not be measured, which leaves it out of the choice. For a plant, `score` is `PlantPose.Rank` (400 `idle_full`, 300 `grown`, 200 `idle`, 100+ another idle state, 10 `grow`) or 500 for the anim its own `StandardCropPlant` anim set names as the grown state; plants have no extents. |

Replaced on every full run of the tool; the pose inspector's single-building touch-up merges
its one entry.

---

## facade_image_rects.json

At the export root, written by the in-game building-image tool (path 2) together with one PNG
per skin and artwork in `export/facade_image/{id}.png`, `id` being the entry's `id` in
`building_facades.json` or `artable_stages.json` (permit ids are unique across both). Each render
is the building drawn wearing that skin, or showing that artwork, on the same canvas rules and at
the same 200 px/cell as its default image in `ui_image/`, so the website can draw a skinned
building at the same scale. Shape and meaning as `ui_image_rects.json`: `id -> {x, y, w, h}`,
cells, relative to the building's footprint.

How each is made:

- A building the sweep spawns is spawned again, and the skin applied as the game applies it
  (`BuildingFacade.ApplyBuildingFacade`) or the artwork set (`Artable.SetStage`). A building the
  sweep draws art-only is drawn art-only with the skin's or artwork's kanim.
- An artwork is posed in its own `anim`. A skin is posed as its building is (`pose_overrides.json`,
  then `ActivePose`), since a skin's kanim carries the building's anim names.

The game-data export (path 1) copies each rect into `building_facades.json` /
`artable_stages.json` as `imageRect`, with `image` beside it, only when the PNG is there too, and
prunes the rects and PNGs of skins and artworks no longer loaded. A skin or artwork that could
not be rendered has neither field: fall back to `sprite`. Path 2 also patches both files directly,
as it patches `uiImageRect` into `building.json`, so no second path-1 run is needed. Path 2
deletes `facade_image_rects.json` before it replaces any PNG, so a sweep that stops part-way
leaves renders with no rects (linked from nothing) rather than new renders with old rects.
`sprite` is likewise set only when this run's permit has a real icon, not merely when an old
file is on disk.

`facade_image_report.json`, beside it, is `building_image_report.json` for these renders, keyed
the same way; `pose` is `given` for an artwork. Diagnostic: the website does not read it.

Spot checks (Test-Export, "facades"): every rect has its PNG at the same aspect and every PNG
its rect; no render is clipped; `image` and `imageRect` come together and match the sidecar;
`Bed_canopy` and `Canvas_Bad` have renders.

---

## Known Issues / Notes

### Rich-text link tags in name strings

All `nameString` fields and some description fields include Unity rich-text link tags:

```
<link="CRUSHEDICE">Crushed Ice</link>
```

Rendered as `&lt;link=...&gt;` in some contexts (JSON encodes `<` as `<`).
Strip with: `/<link="[^"]*">([^<]*)<\/link>/g` → capture group 1.

### db.json duplicate-key issue

The `diseases` array (and possibly others) in `db.json` contains objects with both `id` (object) and `Id` (possibly string) as sibling keys. Standard case-insensitive parsers will throw. Use `JSON.parse` (browser/Node), `jq`, or Newtonsoft.Json with default settings.

### spriteModifiers (2023 field — absent in 2024)

The 2023 `database.json` had a `spriteModifiers` list. It does not appear in any 2024 export file under any name. Either it was removed from the game or the website's use of it should be audited.

### Image files — use `ui_image/`, not `images/`

The 2024 mod exports 1,241 PNGs to `export/ui_image/` (named by proper display name).
The old `export/images/` folder (536 files, Oct 2025, OniExtract2020) is obsolete.

To resolve a PNG for any prefab:
```
ui_image/{uiSpriteInfos[prefabTagName].name}.png
```

Facade sprites are under `export/ui_image_facade/{facadeSetId}/`; `building_facades.json` and
`artable_stages.json` give each skin's and artwork's file as `sprite`.
