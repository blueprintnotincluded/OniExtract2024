# Front-end Integration Guide — Building Connection & Electrical Data

**Authoritative as of the export validated 2026-06-25** (build U56-674504, 449 buildings).

> ⚠️ This document **supersedes all earlier guidance**. Previous drafts described a broken
> interim state (`utilities[]` missing, `viewMode` as a hex hash or null, plural overlay names
> like `"GasConduits"`). Those were exporter bugs and are now fixed. Ignore any prior notes that
> say "broken", "pending rebuild", "don't use yet", or that list `viewMode` as a hex string.
> Everything below was verified against the actual exported `building.json`.

---

## 1. `building.json` — `utilities[]` (authoritative connection-port list)

Every building has a `utilities` array: **one entry per connection port**, each with the cell it
occupies. This is the source of truth for where wires/pipes/rails/automation connect. Plain
transport segments (e.g. `Wire`, `GasConduit`) have an **empty** array — but *bridges* are not
transport-only: they connect at two cells and **do** get ports (see the bridge note below).

```jsonc
"utilities": [
  { "offset": { "x": -1, "y": 0 }, "type": "GasInput",   "isSecondary": false },
  { "offset": { "x": 1,  "y": 0 }, "type": "GasOutput",  "isSecondary": false },
  { "offset": { "x": 0,  "y": 0 }, "type": "GasOutput",  "isSecondary": true  },
  { "offset": { "x": 0,  "y": 0 }, "type": "PowerInput", "isSecondary": false }
]
```

### Fields

| Field | Type | Meaning |
|---|---|---|
| `offset` | `{ x, y }` numbers | Cell offset from the building's **origin cell** (bottom row, column `floor((width-1)/2)` from the left — bottom-centre for odd widths, not the bottom-left corner; see GAME_INTERNALS.md "Offset conventions"), **pre-rotation**. Values are JSON numbers and may be negative or have a `.0` (treat as numeric, not int-only). |
| `type` | string enum | Which network + direction the port belongs to (table below). |
| `isSecondary` | bool | `true` for a building's *second* port of the same network type — e.g. a filter's filtered-element output. Each non-secondary port has a distinct role; use this to disambiguate two ports of the same `type`. |

### `type` values (15)

| Network | Input | Output |
|---|---|---|
| Power | `PowerInput` | `PowerOutput` |
| Gas pipe | `GasInput` | `GasOutput` |
| Liquid pipe | `LiquidInput` | `LiquidOutput` |
| Conveyor rail (solid) | `SolidInput` | `SolidOutput` |
| Automation (logic) | `LogicInput` | `LogicOutput` |
| Automation ribbon | `LogicRibbonInput` | `LogicRibbonOutput` |
| Automation reset/update | `LogicReset` | — |
| Radbolts | `HighEnergyParticleInput` | `HighEnergyParticleOutput` |

Notes:
- **Radbolt ports** are not a network: they mark the cell a radbolt enters at and the cell it
  is fired from. An output may carry a fourth field, `direction` (an `EightDirection` name such
  as `Left`), omitted on every other port; see EXPORT_SCHEMA.md.
- **Logic gate control ports** (Multiplexer/Demultiplexer selector bits) are emitted as
  `LogicInput`.
- **Secondary outputs** (`isSecondary: true`) appear on the Gas/Liquid/Solid Filters
  (`GasFilter`, `LiquidFilter`, `SolidFilter`) — the filtered stream exits a port distinct from
  the pass-through output.

### Validated examples

| Building | `utilities[]` |
|---|---|
| `GasFilter` | `GasInput(-1,0)`, `GasOutput(1,0)`, `GasOutput(0,0)` *secondary*, `PowerInput(0,0)` |
| `LiquidPump` | `LiquidOutput(1,1)`, `PowerInput(0,1)`, `LogicInput(0,1)` |
| `Generator` (coal) | `PowerOutput(0,0)`, `LogicInput(0,0)` |
| `BatterySmart` | `PowerOutput(0,0)`, `LogicOutput(0,0)` |
| `LogicGateAND` | `LogicInput(0,0)`, `LogicInput(0,1)`, `LogicOutput(1,0)` |
| `Wire` | *(empty — transport only)* |
| `WireBridge` | `PowerInput(-1,0)`, `PowerOutput(1,0)` |
| `GasConduitBridge` | `GasInput(-1,0)`, `GasOutput(1,0)` |

Coverage: **280 / 449** buildings have at least one port.

### Bridges

A *bridge* (gas/liquid/solid/power/logic) is a pass-through link with two connection cells, one at
each end. It is **not** transport-only. Each conduit bridge emits an input-end + output-end port
(`GasInput`/`GasOutput`, `LiquidInput`/`LiquidOutput`, `SolidInput`/`SolidOutput`); each wire
bridge emits `PowerInput` + `PowerOutput`; logic bridges emit two logic ports. The Input/Output
labels are a convention for the two ends — current flows both ways through a bridge.

> ⚠️ **Pending re-run:** the power-connection fixes below are in the current mod DLL but, like the
> connection sprites (§4), require a full game restart + re-export to appear on disk. Until then the
> affected buildings still read `utilities: []`.
>
> Fixed power ports now emitted (gated on the game's authoritative `BuildingDef.RequiresPowerInput`
> / `RequiresPowerOutput` flags rather than on `EnergyConsumer`/`EnergyGenerator` components):
> - **Wire bridges** — `WireBridge`, `WireBridgeHighWattage`, `WireRefinedBridge`,
>   `WireRefinedBridgeHighWattage`, `WireRubberBridge` → `PowerInput`/`PowerOutput` at link1/link2.
> - **Non-`EnergyGenerator` producers** — `SolarPanel`, `StaterpillarGenerator`, `DevGenerator`,
>   `RocketInteriorPowerPlug` produce power without an `EnergyGenerator` component → now get
>   `PowerOutput`.
> - **Power switches** — `Switch`, `PressureSwitchGas`, `PressureSwitchLiquid`,
>   `TemperatureControlledSwitch` (all `CircuitSwitch`, 1x1) → `PowerInput` + `PowerOutput`, both at
>   `(0,0)` (the wire passes through their single cell).
> - **Zero-draw consumers** — e.g. `PowerTransformer` now gets its `PowerInput` even though its
>   active draw is 0.
>
> Correctly still empty: `SushiBar` (`RequiresPowerInput=false` — decorative), and plain transport
> (`Wire`, `HighWattageWire`, `WireRefined`, `WireRefinedHighWattage`, `WireRubber`).

> **Networks with no port type (still empty `utilities[]`, by design):** `HEPBridgeTile`
> (radbolt / high-energy-particle network), `TravelTubeWallBridge` (transit tube), and
> `ModularLaunchpadPortBridge` (rocket launchpad). The `type` enum has no value for these
> networks, so they emit no ports. Adding them would require new `ConnectionType` values **and**
> matching `ui_image/` icons — file an issue if the front-end needs them.

---

## 2. `building.json` — `viewMode` (overlay assignment)

`viewMode` is the **game-native overlay name** the building belongs to, or `null` when it has no
special overlay. Mapped from `BuildingDef.ViewMode` via the game's `OverlayModes.*.ID` table, so
it is stable across the lookup (no more nulls for conduits, no hex hashes).

```jsonc
"viewMode": "GasConduit"   // or null
```

### Values seen in this export

| `viewMode` | Count | Overlay |
|---|---:|---|
| `null` | 175 | No special overlay |
| `"Power"` | 77 | Power |
| `"Logic"` | 49 | Automation |
| `"LiquidConduit"` | 46 | Liquid |
| `"GasConduit"` | 26 | Gas |
| `"Decor"` | 18 | Decor |
| `"SolidConveyor"` | 14 | Conveyor rail |
| `"Rooms"` | 11 | Rooms |
| `"Radiation"` | 10 | Radiation |
| `"Oxygen"` | 9 | Oxygen |
| `"Temperature"` | 7 | Temperature |
| `"Light"` | 7 | Light |

> **Names are singular** — `"GasConduit"`, `"LiquidConduit"` (not the plural forms used in earlier
> drafts). The exporter can also emit `"Disease"` and `"Crop"`; none appeared in this build but the
> mapping exists. An unmapped overlay would emit `null`.

---

## 3. `building.json` — power component fields

These remain available and are reliable. The cell-offset fields **duplicate** the corresponding
`utilities[]` entries; `utilities[]` is the authoritative list, these are a convenience for
power-only consumers.

### `energyConsumer` — power-consuming buildings (131)

```jsonc
"energyConsumer": {
  "baseWattageRating": 240.0,   // watts drawn when active (static, from BuildingDef)
  "powerSortOrder": 0
}
```
Sourced from `BuildingDef.EnergyConsumptionWhenActive` (the runtime component field is 0 at export
time). Wires have `energyConsumer: null`.

### `powerInputOffset` / `powerOutputOffset`

```jsonc
"powerInputOffset":  { "x": 0, "y": 1 }   // present on power-consuming buildings (RequiresPowerInput)
"powerOutputOffset": { "x": 0, "y": 0 }   // present on every power producer/store (RequiresPowerOutput, EnergyGenerator, or Battery)
```
The key is **omitted** (absent, not `null`) when the connection doesn't exist. Both are now gated
on the same `RequiresPowerInput` / `RequiresPowerOutput` flags as the matching `utilities[]`
entries, so they stay in sync — but they remain **producer/consumer only**: pass-through power
buildings (wire bridges, switches) appear **only** in `utilities[]`, with no `*Offset` field.
**Prefer `utilities[]`** as the authoritative port source.

### `battery` — storage (6)

```jsonc
"battery": { "capacity": 20000.0 }   // joules
```
`Battery` 10k · `BatterySmart` 20k · `BatteryMedium` 40k · `PowerTransformerSmall` 1k ·
`PowerTransformer` 4k · `BatteryModule` 100k.

### `energyGenerator` — fuel-burning generators (5)

Non-null only for `Generator`, `HydrogenGenerator`, `MethaneGenerator`, `PetroleumGenerator`,
`WoodGasGenerator`. (Output wattage is not currently in this object — file an issue if needed.)

---

## 4. `export/connection_sprites/` — segment sprites

16 PNGs per connectable building, one per 4-bit neighbour bitmask.

```
export/connection_sprites/{name}/{bitmask}.png      // name == building.json `name`
```

| Bit | Value | Side |
|---|---|---|
| 0 | 1 | Left |
| 1 | 2 | Right |
| 2 | 4 | Up |
| 3 | 8 | Down |

`5.png` = Left+Up (corner). `15.png` = all four sides. Pick the file matching which of the four
neighbours share the same network type.

> **Coverage:** the folder holds the buildings that redraw to match their neighbours — wires,
> gas/liquid/solid conduits, logic wire and ribbon, travel tubes and tiles (33 in the 2026-10-03
> export). **Bridges are not among them and never will be.** A bridge has one fixed sprite: in the
> game it carries no `KAnimGraphTileVisualizer` and does not change with its neighbours, so there
> are no 16 states to export. Draw a bridge from its `ui_image` icon. More generally, a building
> with no `connection_sprites/{name}/` folder has no connection sprites to draw from, so fall back
> to its `ui_image` icon; the missing folder says nothing more than that (it is also what an
> export looks like before the connection-sprite tool has been run). (An earlier version of this note
> promised 14 bridge folders from a "bridge pass" in the exporter; that pass could never match a
> building and has been removed.)

---

## 5. `export/ui_image/` — port indicator icons

Generic per-port-type indicator sprites (one set, shared by all buildings) are exported alongside
the per-building UI images:

| Icon file | Use for `type` |
|---|---|
| `input.png` / `output.png` | Gas / Liquid / Solid conduit ports |
| `electrical_disconnected.png` | `PowerInput` / `PowerOutput` |
| `logicInput.png` / `logicOutput.png` | `LogicInput` / `LogicOutput` |
| `logicResetUpdate.png` | `LogicReset` |
| `logic_ribbon_all_in.png` / `logic_ribbon_all_out.png` | `LogicRibbonInput` / `LogicRibbonOutput` |
| `legend_high_energy_particles_input.png` | `HighEnergyParticleInput` |
| `legend_high_energy_particles_<direction>.png` (eight, `up` … `upright`) | `HighEnergyParticleOutput`, by its `direction`; `up` when it has none |

---

## 6. Recommended front-end actions

1. **Port placement** — drive all connection-point rendering from `utilities[]` (`offset` +
   `type`), not the power-only `*Offset` fields. Use `isSecondary` to tell apart two ports of the
   same `type`.
2. **Overlay filtering** — group/filter buildings by `viewMode`; treat `null` as "no overlay".
3. **Labels** — `energyConsumer.baseWattageRating` (W) for draw; `battery.capacity` (J) for storage.
4. **Segment sprites** — load `connection_sprites/{name}/{bitmask}.png` for buildings that have
   a folder; bridges have none and use their `ui_image` icon.
5. **Port icons** — map `type` → icon via the table in §5.
6. **Areas of effect** — light cast, intake reach, machine operating ranges, radiation and
   sky scans ship per building in `areasOfEffect[]`; consumer guide in
   [AREA_OF_EFFECT.md](AREA_OF_EFFECT.md).
