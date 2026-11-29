using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using OniExtract2024;
using OniExtract2024.utils;
using System.Linq;

public class ExportBuilding : BaseExport
{
    public override string ExportFileName { get; set; } = "building";
    public List<BBuildingEntity> bBuildingDefList = new List<BBuildingEntity>();
    public List<BuildMenuCategory> buildMenuCategories = new List<BuildMenuCategory>();
    public Dictionary<string, List<KeyValuePair<string, string>>> buildingAndSubcategoryDataPairs = new Dictionary<string, List<KeyValuePair<string, string>>>();
    public List<Tag> roomConstraintTags= new List<Tag>();
    public Dictionary<string, string> requiredSkillPerkMap = new Dictionary<string, string>();
    // Roster of enabled mods that contributed buildings to this export; each entry's `id`
    // matches the per-building `mod` field. Empty for a vanilla-only export.
    public List<OutModInfo> mods = new List<OutModInfo>();
    // Spaced Out rocket modules in the order the game's rocket-platform module screen lists
    // them (SelectModuleSideScreen.moduleButtonSortOrder), restricted to modules present in
    // this export, then any other RocketModuleCluster buildings (modded) in name order. These
    // buildings have showInBuildMenu=false and appear in no buildingAndSubcategoryDataPairs
    // category, so this is the only menu source for them. Filled by ExportRocketModuleMenu().
    public List<string> rocketModuleMenu = new List<string>();
    // ObjectLayer enum names indexed by value, to decode the per-building layer ints
    // (objectLayer, tileLayer, replacementLayer, replacementCandidateLayers) without tracking
    // the game's numbering. The enum is contiguous from 0; its last name is NumLayers.
    public string[] objectLayerNames = Enum.GetNames(typeof(ObjectLayer));
    // File names (without .png) of the port-indicator sprites in ui_image/ that utilities[]
    // entries are drawn with: the ones ExportPortIcons found and wrote this run, so the website
    // can read the set instead of asserting it. See the sprite-name map on OutUtilityPort.
    public List<string> utilityIndicators = new List<string>();
    // PrefabIDs of the RocketModuleCluster buildings seen by AddNewBuildingEntity; input to
    // ExportRocketModuleMenu. Not serialized.
    [Newtonsoft.Json.JsonIgnore]
    public List<string> clusterModuleIds = new List<string>();

    public ExportBuilding()
    {
    }

    public void AddNewBuildingDef(BuildingDef buildingDef)
    {
        this.roomConstraintTags = RoomConstraints.ConstraintTags.AllTags;
    }

    public void AddNewBuildingEntity(BuildingDef buildingDef)
    {
        GameObject go = buildingDef.BuildingComplete;
        KPrefabID prefabID = go.GetComponent<KPrefabID>();
        BBuildingEntity bBuild = new BBuildingEntity(buildingDef.Tag.Name, prefabID);
        // Carry the measured ui_image placement (if any) from the durable sidecar so it
        // survives this rewrite of building.json. Keyed by Tag.Name == json `name`.
        if (OniExtract2024.building.UiImageRectStore.TryGet(buildingDef.Tag.Name, out var uiRect))
            bBuild.uiImageRect = uiRect;
        bBuild.widthInCells = buildingDef.WidthInCells;
        bBuild.heightInCells = buildingDef.HeightInCells;
        bBuild.materialCategory = buildingDef.MaterialCategory;
        bBuild.materialMass = buildingDef.Mass;
        bBuild.isFoundation = buildingDef.IsFoundation;
        bBuild.isKAnimTile = buildingDef.isKAnimTile;
        bBuild.isUtility = buildingDef.isUtility;
        bBuild.dragBuild = buildingDef.DragBuild;
        bBuild.deprecated = buildingDef.Deprecated;
        bBuild.debugOnly = buildingDef.DebugOnly;
        bBuild.showInBuildMenu = buildingDef.ShowInBuildMenu;
        bBuild.buildLocationRule = (int)buildingDef.BuildLocationRule;
        bBuild.permittedRotations = (int)buildingDef.PermittedRotations;
        bBuild.sceneLayer = (int)buildingDef.SceneLayer;
        bBuild.objectLayer = (int)buildingDef.ObjectLayer;
        ApplyReplacement(bBuild, buildingDef, prefabID);
        bBuild.viewMode = ViewModeToString(buildingDef.ViewMode);
        bBuild.defaultAnimState = buildingDef.DefaultAnimState;
        bBuild.uiSpriteName = buildingDef.UISprite != null ? buildingDef.UISprite.name : null;
        EnergyGenerator energyGenerator = go.GetComponent<EnergyGenerator>();
        bBuild.energyGenerator = energyGenerator != null ? new OutEnergyGenerator(energyGenerator) : null;
        // powerOutputOffset duplicates the utilities[] PowerOutput entry: emit it for every power
        // producer — generators (incl. solar/Staterpillar via RequiresPowerOutput) and batteries —
        // so it stays consistent with utilities[], not just for EnergyGenerator-component buildings.
        if (buildingDef.RequiresPowerOutput || energyGenerator != null || go.GetComponent<Battery>() != null)
        {
            bBuild.powerOutputOffset = buildingDef.PowerOutputOffset;
        }
        EnergyConsumer energyConsumer = go.GetComponent<EnergyConsumer>();
        if (energyConsumer != null)
        {
            var ec = new OutEnergyConsumer(energyConsumer);
            // BaseWattageRating is a runtime field set by the building's state machine;
            // on the prefab it is always 0. Read the static value from BuildingDef.
            ec.baseWattageRating = buildingDef.EnergyConsumptionWhenActive;
            bBuild.energyConsumer = ec;
        }
        if (buildingDef.RequiresPowerInput)
        {
            bBuild.powerInputOffset = buildingDef.PowerInputOffset;
        }
        ConduitConsumer conduitConsumer = go.GetComponent<ConduitConsumer>();
        if (conduitConsumer != null)
        {
            bBuild.conduitConsumer = new OutConduitConsumer(conduitConsumer);
        }
        else
        {
            bBuild.conduitConsumer = null;
        }
        ConduitDispenser conduitDispenser = go.GetComponent<ConduitDispenser>();
        if (conduitDispenser != null)
        {
            bBuild.conduitDispenser = new OutConduitDispenser(conduitDispenser);
        }
        else
        {
            bBuild.conduitDispenser = null;
        }
        ElementConverter[] elementConverters = go.GetComponents<ElementConverter>();
        if (elementConverters != null && elementConverters.Length > 0)
        {
            foreach (var elementConverter in elementConverters)
            {
                bBuild.elementConverters.Add(new OutElementConverter(elementConverter));
            }
        }
        PlantablePlot plantablePlot = go.GetComponent<PlantablePlot>();
        if (plantablePlot != null)
        {
            bBuild.plantablePlot = new OutPlantablePlot(plantablePlot);
        }
        else
        {
            bBuild.plantablePlot = null;
        }
        ElementConsumer[] elementConsumers = go.GetComponents<ElementConsumer>();
        if (elementConsumers != null && elementConsumers.Length > 0)
        {
            foreach (var elementConsumer in elementConsumers)
            {
                bBuild.elementConsumers.Add(new OutElementConsumer(elementConsumer));
            }
        }
        PassiveElementConsumer[] passiveElementConsumers = go.GetComponents<PassiveElementConsumer>();
        if (passiveElementConsumers != null && passiveElementConsumers.Length > 0)
        {
            foreach (var passiveElementConsumer in passiveElementConsumers)
            {
                bBuild.passiveElementConsumers.Add(new OutPassiveElementConsumer(passiveElementConsumer));
            }
        }
        Storage storage = go.GetComponent<Storage>();
        if (storage != null)
        {
            bBuild.storage = new OutStorage(storage);
        }
        RocketEngineCluster rocketEngineCluster = go.GetComponent<RocketEngineCluster>();
        if (rocketEngineCluster != null)
        {
            bBuild.rocketEngineCluster = new OutRocketEngineCluster(rocketEngineCluster);
        }
        RocketEngine rocketEngine = go.GetComponent<RocketEngine>();
        if (rocketEngine != null)
        {
            bBuild.rocketEngine = new OutRocketEngine(rocketEngine);
        }
        CargoBay cargoBay = go.GetComponent<CargoBay>();
        if (cargoBay != null)
        {
            bBuild.cargoBay = new OutCargoBay(cargoBay);
        }
        CargoBayCluster cargoBayCluster = go.GetComponent<CargoBayCluster>();
        if (cargoBayCluster != null)
        {
            bBuild.cargoBayCluster = new OutCargoBayCluster(cargoBayCluster);
        }
        TreeFilterable treeFilterable = go.GetComponent<TreeFilterable>();
        if (treeFilterable != null)
        {
            bBuild.treeFilterable = new OutTreeFilterable(treeFilterable);
        }
        Workable[] workableComponents = go.GetComponents<Workable>();
        var derivedWorkables = workableComponents.Where(component => component.GetType() != typeof(Workable) && component.GetType().IsSubclassOf(typeof(Workable)));
        foreach (var workable in derivedWorkables)
        {
            if (workable != null && workable.requiredSkillPerk != null && workable.requiredSkillPerk != "")
            {
                this.requiredSkillPerkMap.Add(buildingDef.Tag.Name, workable.requiredSkillPerk);
            }
        }
        Battery battery = go.GetComponent<Battery>();
        if (battery != null)
        {
            bBuild.battery = new OutBattery(battery);
        }
        RocketUsageRestriction.Def rocketUsage = go.GetDef<RocketUsageRestriction.Def>();
        if (rocketUsage != null)
        {
            bBuild.rocketUsageRestrictionDef = rocketUsage;
        }

        bBuild.utilities = BuildUtilityPorts(buildingDef, go);

        List<OutAreaOfEffect> areasOfEffect = AreaOfEffectBuilder.Build(go);
        bBuild.areasOfEffect = areasOfEffect.Count > 0 ? areasOfEffect : null;

        // Source-mod attribution (omitted for base-game buildings) + root roster upkeep.
        if (OniExtract2024.building.ModSourceTracker.TryGetMod(buildingDef.PrefabID,
                out string sourceModId, out string sourceModTitle))
        {
            bBuild.mod = sourceModId;
            bBuild.modTitle = sourceModTitle;
            OutModInfo rosterEntry = this.mods.Find(m => m.id == sourceModId);
            if (rosterEntry == null)
            {
                rosterEntry = new OutModInfo { id = sourceModId, title = sourceModTitle };
                this.mods.Add(rosterEntry);
            }
            rosterEntry.buildings.Add(buildingDef.Tag.Name);
        }
        // Rocket-module stacking data and blueprint-setting ranges (both omit-when-absent).
        if (RocketModuleBuilder.Apply(bBuild, buildingDef, go))
            this.clusterModuleIds.Add(buildingDef.PrefabID);
        BuildingSettingsBuilder.Apply(bBuild, go);

        this.bBuildingDefList.Add(bBuild);
    }

    // Exports the 8 generic port indicator icons (same for every building) to ui_image/ and
    // lists them in utilityIndicators. Sprite names match what Assets.GetSprite() returns
    // in-game; the website looks the PNGs up by these exact names, so they never change.
    public void ExportPortIcons()
    {
        string dir = Path.Combine(Util.RootFolder(), "export", "ui_image");
        Directory.CreateDirectory(dir);
        string[] names =
        {
            "input", "output",
            "electrical_disconnected",
            "logicInput", "logicOutput", "logicResetUpdate",
            "logic_ribbon_all_in", "logic_ribbon_all_out",
        };
        this.utilityIndicators.Clear();
        foreach (string name in names)
        {
            Sprite sprite = Assets.GetSprite(name);
            if (sprite != null)
            {
                AnimTool.WriteUISpriteToFile(sprite, dir, name);
                ExportUISprite.NoteCurrentIcon(name);
                this.utilityIndicators.Add(name);
            }
            else
                Debug.LogWarning("OniExtract: port icon sprite not found: " + name);
        }
    }

    // Maps a building's overlay HashedString (BuildingDef.ViewMode) to the game-native
    // overlay name string. Keyed on the canonical OverlayModes.*.ID fields; HashedString
    // equality is by (case-insensitive) hash, so this matches regardless of the original
    // string casing the building config used. Returns null for buildings with no special
    // overlay (e.g. ViewMode == HashedString.Invalid / 0x0).
    private static readonly Dictionary<HashedString, string> ViewModeNames =
        new Dictionary<HashedString, string>
        {
            { OverlayModes.Power.ID,          "Power" },
            { OverlayModes.GasConduits.ID,    "GasConduit" },
            { OverlayModes.LiquidConduits.ID, "LiquidConduit" },
            { OverlayModes.SolidConveyor.ID,  "SolidConveyor" },
            { OverlayModes.Logic.ID,          "Logic" },
            { OverlayModes.Oxygen.ID,         "Oxygen" },
            { OverlayModes.Decor.ID,          "Decor" },
            { OverlayModes.Light.ID,          "Light" },
            { OverlayModes.Temperature.ID,    "Temperature" },
            { OverlayModes.Rooms.ID,          "Rooms" },
            { OverlayModes.Radiation.ID,      "Radiation" },
            { OverlayModes.Disease.ID,        "Disease" },
            { OverlayModes.Crop.ID,           "Crop" },
        };

    private static string ViewModeToString(HashedString viewMode)
    {
        return ViewModeNames.TryGetValue(viewMode, out string name) ? name : null;
    }

    // Copies the BuildingDef fields behind building-over-building replacement. See the field
    // comments on BBuildingEntity and "Building replacement" in docs/GAME_INTERNALS.md.
    private static void ApplyReplacement(BBuildingEntity b, BuildingDef def, KPrefabID prefabID)
    {
        b.replaceable = def.Replaceable;
        b.tileLayer = LayerOrNull(def.TileLayer);
        b.replacementLayer = LayerOrNull(def.ReplacementLayer);
        if (def.ReplacementCandidateLayers != null)
            b.replacementCandidateLayers = def.ReplacementCandidateLayers.Select(l => (int)l).ToList();
        if (def.ReplacementTags != null)
            b.replacementTags = def.ReplacementTags.Select(t => t.Name).ToList();

        // Ladder.OnPrefabInit tags its building GameTags.Ladders. That runs on placed
        // buildings only, so the prefab's tags never show it, yet it is the tag ladders and
        // tiles list in ReplacementTags. A mod that tags its prefab directly needs no entry.
        if (prefabID.GetComponent<Ladder>() != null && !prefabID.Tags.Contains(GameTags.Ladders))
            b.runtimeTags = new List<string> { GameTags.Ladders.Name };
    }

    private static int? LayerOrNull(ObjectLayer layer)
    {
        return layer == ObjectLayer.NumLayers ? (int?)null : (int)layer;
    }

    // Returns one OutUtilityPort per connection port on this building.
    private static List<OutUtilityPort> BuildUtilityPorts(BuildingDef def, GameObject go)
    {
        var ports = new List<OutUtilityPort>();

        // ── Conduit ports (gas / liquid) ──────────────────────────────────────
        //
        // Primary consumer/dispenser use BuildingDef.UtilityInputOffset / UtilityOutputOffset.
        // Secondary ones (useSecondaryInput/Output = true) call TryGetSecondaryOffset which
        // scans components via reflection for GetSecondaryConduitOffset(ConduitType) —
        // falls back to (0,0) if not found; isSecondary is still set correctly.
        foreach (ConduitConsumer c in go.GetComponents<ConduitConsumer>())
        {
            CellOffset off = c.useSecondaryInput
                ? TryGetSecondaryOffset(go, c.conduitType)
                : def.UtilityInputOffset;
            ports.Add(new OutUtilityPort(off, ConduitTypeToInput(c.conduitType), c.useSecondaryInput));
        }
        foreach (ConduitDispenser d in go.GetComponents<ConduitDispenser>())
        {
            CellOffset off = d.useSecondaryOutput
                ? TryGetSecondaryOffset(go, d.conduitType)
                : def.UtilityOutputOffset;
            ports.Add(new OutUtilityPort(off, ConduitTypeToOutput(d.conduitType), d.useSecondaryOutput));
        }

        // ── Conduit ports (solid / conveyor belt) ─────────────────────────────
        // Solid conduit uses SolidConduitConsumer/SolidConduitDispenser, which are
        // separate component types from ConduitConsumer/ConduitDispenser.
        foreach (SolidConduitConsumer c in go.GetComponents<SolidConduitConsumer>())
        {
            CellOffset off = c.useSecondaryInput
                ? TryGetSecondaryOffset(go, ConduitType.Solid)
                : def.UtilityInputOffset;
            ports.Add(new OutUtilityPort(off, ConnectionType.SolidInput, c.useSecondaryInput));
        }
        foreach (SolidConduitDispenser d in go.GetComponents<SolidConduitDispenser>())
        {
            CellOffset off = d.useSecondaryOutput
                ? TryGetSecondaryOffset(go, ConduitType.Solid)
                : def.UtilityOutputOffset;
            ports.Add(new OutUtilityPort(off, ConnectionType.SolidOutput, d.useSecondaryOutput));
        }

        // ── Conduit primary ports: BuildingDef fallback ───────────────────────────────────
        // Buildings like GasFilter/LiquidFilter/SolidFilter manage conduit flow via ElementFilter
        // rather than ConduitConsumer/ConduitDispenser, so the component loops above capture no
        // conduit ports for them.  If BuildingDef declares a conduit type but no matching port
        // was added above, fall back to the BuildingDef input/output offsets.
        if (def.InputConduitType == ConduitType.Gas    && !ports.Any(p => p.type == ConnectionType.GasInput))
            ports.Add(new OutUtilityPort(def.UtilityInputOffset, ConnectionType.GasInput, false));
        if (def.InputConduitType == ConduitType.Liquid && !ports.Any(p => p.type == ConnectionType.LiquidInput))
            ports.Add(new OutUtilityPort(def.UtilityInputOffset, ConnectionType.LiquidInput, false));
        if (def.InputConduitType == ConduitType.Solid  && !ports.Any(p => p.type == ConnectionType.SolidInput))
            ports.Add(new OutUtilityPort(def.UtilityInputOffset, ConnectionType.SolidInput, false));
        if (def.OutputConduitType == ConduitType.Gas    && !ports.Any(p => p.type == ConnectionType.GasOutput))
            ports.Add(new OutUtilityPort(def.UtilityOutputOffset, ConnectionType.GasOutput, false));
        if (def.OutputConduitType == ConduitType.Liquid && !ports.Any(p => p.type == ConnectionType.LiquidOutput))
            ports.Add(new OutUtilityPort(def.UtilityOutputOffset, ConnectionType.LiquidOutput, false));
        if (def.OutputConduitType == ConduitType.Solid  && !ports.Any(p => p.type == ConnectionType.SolidOutput))
            ports.Add(new OutUtilityPort(def.UtilityOutputOffset, ConnectionType.SolidOutput, false));

        // ── Secondary conduit outputs via ISecondaryOutput ──────────────────────────────
        // ElementFilter (GasFilter / LiquidFilter / SolidFilter) implements ISecondaryOutput and
        // registers a filtered-element port at portInfo.offset (distinct from UtilityOutputOffset).
        // Detected via reflection to avoid a hard reference to the interface.
        foreach (Component comp in go.GetComponents<Component>())
        {
            if (comp == null) continue;
            var hasMeth = comp.GetType().GetMethod(
                "HasSecondaryConduitType",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance,
                null, new[] { typeof(ConduitType) }, null);
            var getMeth = comp.GetType().GetMethod(
                "GetSecondaryConduitOffset",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance,
                null, new[] { typeof(ConduitType) }, null);
            if (hasMeth == null || getMeth == null) continue;
            foreach (ConduitType ct in new[] { ConduitType.Gas, ConduitType.Liquid, ConduitType.Solid })
            {
                bool has = false;
                try { has = (bool)hasMeth.Invoke(comp, new object[] { ct }); } catch { continue; }
                if (!has) continue;
                ConnectionType outType = ct == ConduitType.Gas    ? ConnectionType.GasOutput :
                                         ct == ConduitType.Liquid ? ConnectionType.LiquidOutput :
                                                                    ConnectionType.SolidOutput;
                // Skip if the ConduitDispenser loop already added a secondary port of this type.
                if (ports.Any(p => p.type == outType && p.isSecondary)) continue;
                CellOffset off = new CellOffset(0, 0);
                try { off = (CellOffset)getMeth.Invoke(comp, new object[] { ct }); } catch { continue; }
                ports.Add(new OutUtilityPort(off, outType, true));
            }
        }

        // ── Power ports ────────────────────────────────────────────────────────
        // RequiresPowerInput/RequiresPowerOutput are the game's authoritative BuildingDef flags
        // for whether a building plugs into the power grid as a consumer / producer — the same
        // flags it uses to place wire-connection cells. Gate on these rather than on the
        // EnergyConsumer/EnergyGenerator components: solar panels, the Staterpillar and the rocket
        // power plug produce power without an EnergyGenerator, and a consumer can RequirePowerInput
        // with zero active draw (e.g. PowerTransformer). Batteries are the one producer that sets
        // neither flag (they connect via the Battery component), so keep an explicit Battery check.
        if (def.RequiresPowerInput)
            ports.Add(new OutUtilityPort(def.PowerInputOffset, ConnectionType.PowerInput, false));
        if (def.RequiresPowerOutput || go.GetComponent<EnergyGenerator>() != null || go.GetComponent<Battery>() != null)
            ports.Add(new OutUtilityPort(def.PowerOutputOffset, ConnectionType.PowerOutput, false));

        // ── Power pass-through links (wire bridges & switches) ─────────────────
        // Bridges and switches carry power straight through and set no RequiresPower flag, so the
        // block above adds nothing for them. Their connection cells live on dedicated components.
        // Wire bridges (WireBridge / *HighWattage / WireRefined* / WireRubber*) expose two cells as
        // WireUtilityNetworkLink.link1/link2 ([SerializeField], set in AddNetworkLink during
        // ConfigureBuildingTemplate/DoPostConfigureComplete — readable on the prefab; the building's
        // UtilityInput/OutputOffset are unrelated). Power switches (CircuitSwitch: Switch /
        // PressureSwitchGas|Liquid / TemperatureControlledSwitch) are 1x1 and interrupt the wire in
        // their single cell (0,0). Emit an input-end + output-end pair for each, mirroring the
        // conduit-bridge convention; for a 1x1 switch the two ends coincide at (0,0). These offsets
        // do NOT mirror the power-only powerInputOffset/powerOutputOffset fields (omitted for
        // pass-through buildings) — utilities[] is the authoritative port list.
        WireUtilityNetworkLink wireLink = go.GetComponent<WireUtilityNetworkLink>();
        if (wireLink != null)
        {
            ports.Add(new OutUtilityPort(wireLink.link1, ConnectionType.PowerInput, false));
            ports.Add(new OutUtilityPort(wireLink.link2, ConnectionType.PowerOutput, false));
        }
        else if (go.GetComponent<CircuitSwitch>() != null)
        {
            ports.Add(new OutUtilityPort(new CellOffset(0, 0), ConnectionType.PowerInput, false));
            ports.Add(new OutUtilityPort(new CellOffset(0, 0), ConnectionType.PowerOutput, false));
        }

        // ── Logic ports (sensors and standard buildings) ───────────────────────
        // BuildingDef.LogicInputPorts/LogicOutputPorts are set during CreateBuildingDef()
        // for sensors and most buildings that connect to the logic network.
        if (def.LogicInputPorts != null)
            foreach (var p in def.LogicInputPorts)
                ports.Add(new OutUtilityPort(p.cellOffset, LogicSpriteToType(p.spriteType, true), false));
        if (def.LogicOutputPorts != null)
            foreach (var p in def.LogicOutputPorts)
                ports.Add(new OutUtilityPort(p.cellOffset, LogicSpriteToType(p.spriteType, false), false));

        // ── Logic ports (PLib-style mods, e.g. Airlock Door) ───────────────────
        // PLib's PBuilding writes ports straight into LogicPorts.inputPortInfo /
        // outputPortInfo at prefab-config time instead of BuildingDef.LogicInputPorts.
        // Vanilla buildings only populate these arrays in LogicPorts.OnSpawn(), so they
        // are null on vanilla prefabs and nothing is double-counted; dedupe anyway in
        // case a mod fills both the def lists and the component arrays.
        LogicPorts logicPorts = go.GetComponent<LogicPorts>();
        if (logicPorts != null)
        {
            if (logicPorts.inputPortInfo != null)
                foreach (var p in logicPorts.inputPortInfo)
                {
                    ConnectionType t = LogicSpriteToType(p.spriteType, true);
                    if (!ports.Any(x => x.type == t && x.offset.x == p.cellOffset.x && x.offset.y == p.cellOffset.y))
                        ports.Add(new OutUtilityPort(p.cellOffset, t, false));
                }
            if (logicPorts.outputPortInfo != null)
                foreach (var p in logicPorts.outputPortInfo)
                {
                    ConnectionType t = LogicSpriteToType(p.spriteType, false);
                    if (!ports.Any(x => x.type == t && x.offset.x == p.cellOffset.x && x.offset.y == p.cellOffset.y))
                        ports.Add(new OutUtilityPort(p.cellOffset, t, false));
                }
        }

        // ── Logic ports (gates: AND/OR/XOR/NOT/BUFFER/FILTER/MUX/DEMUX) ────────
        // Logic gates do NOT set BuildingDef.LogicInputPorts/LogicOutputPorts.
        // Instead they add a LogicGateBase component in DoPostConfigureComplete and
        // store port offsets directly in its inputPortOffsets/outputPortOffsets/
        // controlPortOffsets arrays — these are set at prefab config time, not spawn time.
        LogicGateBase logicGate = go.GetComponent<LogicGateBase>();
        if (logicGate != null)
        {
            if (logicGate.inputPortOffsets != null)
                foreach (var off in logicGate.inputPortOffsets)
                    ports.Add(new OutUtilityPort(off, ConnectionType.LogicInput, false));
            if (logicGate.outputPortOffsets != null)
                foreach (var off in logicGate.outputPortOffsets)
                    ports.Add(new OutUtilityPort(off, ConnectionType.LogicOutput, false));
            // control ports (MUX/DEMUX selector bits) act as logic inputs
            if (logicGate.controlPortOffsets != null)
                foreach (var off in logicGate.controlPortOffsets)
                    ports.Add(new OutUtilityPort(off, ConnectionType.LogicInput, false));
        }

        return ports;
    }

    private static ConnectionType ConduitTypeToInput(ConduitType ct)
    {
        return ct == ConduitType.Liquid ? ConnectionType.LiquidInput : ConnectionType.GasInput;
    }

    private static ConnectionType ConduitTypeToOutput(ConduitType ct)
    {
        return ct == ConduitType.Liquid ? ConnectionType.LiquidOutput : ConnectionType.GasOutput;
    }

    // Maps LogicPortSpriteType (matched by .ToString() so it is resilient to int value
    // changes across ONI updates) to ConnectionType.  Defaults to the port direction.
    private static ConnectionType LogicSpriteToType(LogicPortSpriteType spriteType, bool isInput)
    {
        string s = spriteType.ToString();
        if (s.IndexOf("ribbon", StringComparison.OrdinalIgnoreCase) >= 0)
            return s.IndexOf("out", StringComparison.OrdinalIgnoreCase) >= 0
                ? ConnectionType.LogicRibbonOutput
                : ConnectionType.LogicRibbonInput;
        if (s.IndexOf("reset", StringComparison.OrdinalIgnoreCase) >= 0 ||
            s.IndexOf("update", StringComparison.OrdinalIgnoreCase) >= 0)
            return ConnectionType.LogicReset;
        return isInput ? ConnectionType.LogicInput : ConnectionType.LogicOutput;
    }

    // Scans every component on the GameObject for a public GetSecondaryConduitOffset(ConduitType)
    // method (avoids a hard reference to ISecondaryInput/ISecondaryOutput, which may not be
    // public interfaces in all ONI builds).  Falls back to (0,0) — isSecondary is still set.
    private static CellOffset TryGetSecondaryOffset(GameObject go, ConduitType conduitType)
    {
        foreach (Component comp in go.GetComponents<Component>())
        {
            if (comp == null) continue;
            var m = comp.GetType().GetMethod(
                "GetSecondaryConduitOffset",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance,
                null,
                new[] { typeof(ConduitType) },
                null);
            if (m == null) continue;
            try { return (CellOffset)m.Invoke(comp, new object[] { conduitType }); }
            catch { }
        }
        return new CellOffset(0, 0);
    }

    // Builds rocketModuleMenu. Mirrors SelectModuleSideScreen.SpawnButtons, which walks the
    // static moduleButtonSortOrder and looks each id up among the RocketModuleCluster prefabs.
    // Call after every AddNewBuildingEntity so clusterModuleIds is complete (incl. modded modules).
    public void ExportRocketModuleMenu()
    {
        this.rocketModuleMenu = RocketModuleBuilder.OrderModuleMenu(
            SelectModuleSideScreen.moduleButtonSortOrder, this.clusterModuleIds);
    }

    public void ExportBuildMenu()
    {
        foreach (var planOrder in TUNING.BUILDINGS.PLANORDER)
        {
            string icon_name = PlanScreen.IconNameMap[planOrder.category];
            string categoryName = HashCache.Get().Get(planOrder.category);
            this.buildMenuCategories.Add(new BuildMenuCategory()
            {
                category = planOrder.category.HashValue,
                categoryName = categoryName,
                categoryIcon = icon_name
            });
            this.buildingAndSubcategoryDataPairs[categoryName] = planOrder.buildingAndSubcategoryData;
        }
    }

    // Writes export/category_icons/<categoryIcon>.png for each build-menu category, the sprite
    // the game's build-menu tab shows: PlanScreen hands KIconToggleMenu the IconNameMap name and
    // it draws Assets.GetSprite(name). Kept out of ui_image/, which the website reads as
    // building and element icons. The folder is cleared first, so it holds only this run's
    // categories. Call after ExportBuildMenu. One icon that cannot be read or written is logged
    // and skipped, so the rest are still written; afterwards it throws if any icon is missing,
    // so the run reports the gap rather than a clean export.
    public void ExportCategoryIcons()
    {
        string dir = Path.Combine(Util.RootFolder(), "export", "category_icons");
        if (Directory.Exists(dir))
            foreach (string stale in Directory.GetFiles(dir, "*.png"))
                File.Delete(stale);
        var missing = new List<string>();
        int written = 0;
        foreach (BuildMenuCategory category in this.buildMenuCategories)
        {
            string name = category.categoryIcon;
            Sprite sprite = string.IsNullOrEmpty(name) ? null : Assets.GetSprite(name);
            if (sprite == null || sprite == Assets.GetSprite("unknown"))
            {
                missing.Add(category.categoryName + " (" + name + ")");
                continue;
            }
            try
            {
                AnimTool.WriteSpriteUntrimmedToFile(sprite, dir, name);
            }
            catch (Exception e)
            {
                // Sprite.textureRect throws for a tight-packed sprite, for one.
                Debug.LogError("OniExtract: could not write category icon " + name + " for " + category.categoryName + ": " + e.Message);
                missing.Add(category.categoryName + " (" + name + ": " + e.Message + ")");
                continue;
            }
            written++;
            Debug.Log("OniExtract: category icon " + name + " " + sprite.rect.width + "x" + sprite.rect.height);
        }
        Debug.Log("OniExtract: wrote " + written + " category icons");
        if (missing.Count > 0)
            throw new IOException("category icons not written: " + string.Join(", ", missing.ToArray()));
    }
}
