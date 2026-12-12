using System;
using System.Collections.Generic;
using System.Linq;

namespace OniExtract2024
{
    // How a Blueprints Expanded handler finds its data on a building.
    public enum CarrierKind
    {
        // A component on the building, or a component implementing the named interface
        // (GameObject.GetComponent / TryGetComponent with that type). Subclasses match.
        Component,
        // A state-machine Def on the building (GameObject.GetDef<T>()), for handlers that read
        // a state-machine instance which exists only on a live building.
        Def,
        // A state-machine Def whose state machine's Instance type implements the named
        // interface (GameObject.GetSMI<I>() on a live building). TypeName is the interface.
        DefWithInstanceImplementing,
        // A component from any loaded assembly, found by its simple type name: the first loaded
        // type with that Name that derives from Component. How the mod finds other mods'
        // components (UtilLibs ReflectionHelper.TryGetComponentMod).
        ModComponentByName,
    }

    // Static checks a handler makes beyond presence. Every one reads a field the building's
    // config sets on the prefab, so the export can evaluate it. Handlers also skip buildings
    // on runtime state (an unchanged priority, a sealed door not yet opened); those buildings
    // still carry the key, so runtime state is never a condition here.
    public enum CarrierCondition
    {
        None,
        // ITurboModeControl.IsTurboModeAvailable (SpaceHeater: only the Liquid Tepidizer).
        TurboModeAvailable,
        // EnergyGenerator.ignoreBatteryRefillPercent is false (the combustion generators set it).
        NotIgnoreBatteryRefillPercent,
        // SpaceHeater.produceHeat.
        ProduceHeat,
        // TreeFilterable.copySettingsEnabled (Storage Tile turns it off).
        CopySettingsEnabled,
        // FlatTagFilterable.currentlyUserAssignable.
        CurrentlyUserAssignable,
        // AccessControl.controlEnabled (the buildable doors turn it on; POI doors off).
        ControlEnabled,
        // Db.GetBuildingFacades() has a facade whose PrefabID is this building. Every building
        // has a BuildingFacade component; the handler stores only a facade made for the
        // building's own prefab.
        HasFacade,
    }

    // One way a Blueprints Expanded key can find data on a building. A key may have several
    // rows; a building carries the key when any row matches.
    public sealed class BlueprintDataCarrier
    {
        public string Key { get; }
        // The game type, as a CLR name in Assembly-CSharp ("Filterable", "StorageTile+Def"),
        // or a simple type name for ModComponentByName.
        public string TypeName { get; }
        public CarrierKind Kind { get; }
        public CarrierCondition Condition { get; }

        public BlueprintDataCarrier(string key, string typeName, CarrierKind kind = CarrierKind.Component,
            CarrierCondition condition = CarrierCondition.None)
        {
            Key = key;
            TypeName = typeName;
            Kind = kind;
            Condition = condition;
        }
    }

    // A component the game adds to a building only when it is spawned, so the prefab the export
    // reads does not have it, though every live building does. A handler that looks for the
    // added component finds it; the export has to infer it from the host.
    public sealed class RuntimeAddedComponent
    {
        // The component on the prefab whose OnPrefabInit adds the other one. Subclasses match.
        public string HostTypeName { get; }
        public string AddedTypeName { get; }
        // A bool field on the host that must be true for it to add the component; null when it
        // always does.
        public string RequiredHostBoolField { get; }

        public RuntimeAddedComponent(string hostTypeName, string addedTypeName, string requiredHostBoolField = null)
        {
            HostTypeName = hostTypeName;
            AddedTypeName = addedTypeName;
            RequiredHostBoolField = requiredHostBoolField;
        }
    }

    // Which Blueprints Expanded (BlueprintsV2) settings keys a building can carry in a
    // blueprint's buildingData. Each row copies the carrier test of that key's TryGetData in
    // BlueprintsV2 7.9.2 (DataTransferHelpers.DataTransfer_* and SkinHelper), decompiled
    // 2026-12-11. A key the next BlueprintsV2 adds is one new row here.
    public static class BlueprintDataKeys
    {
        // Every key BlueprintsV2 7.9.2 registers for game components, in its registration order
        // (API_Methods.RegisterVanillaBuildings), then the two it registers for Aki's mods
        // (IntegrateAki). Mods add more at runtime: see ModKey.
        public static readonly IReadOnlyList<string> RegisteredKeys = new[]
        {
            "Artable", "BuildingFacade", "Prioritizable", "BuildingEnabledButton", "SingleEntityReceptacle",
            "StorageTile", "Filterable", "FoodStorage", "TreeFilterable", "FlatTagFilterable", "Valve",
            "LimitValve", "AccessControl", "EnergyGenerator", "AutoDisinfectable", "DirectionControl",
            "Repairable", "Door", "Clinic", "SpaceHeater", "ITurboModeControl", "SuitLocker", "Switch",
            "LogicAlarm", "LogicCritterCountSensor", "LogicTimeOfDaySensor", "LogicTimerSensor",
            "LogicClusterLocationSensor", "LogicCounter", "Automatable", "IUserControlledCapacity",
            "IActivationRangeTarget", "IThresholdSwitch", "LogicGateBuffer", "LogicGateFilter",
            "LogicRibbonReader", "LogicRibbonWriter", "PixelPack", "HighEnergyParticleSpawner",
            "HighEnergyParticleRedirector", "HEPBattery", "UserNameable",
            "DecorPackA_MoodLamp", "Backwalls_Backwall",
        };

        // Keys left out of blueprintDataKeys because another field already says it better:
        // every building has a Prioritizable (`prioritizable` says whether the completed
        // building keeps a priority), and UserNameable is `userNameable`.
        public static readonly IReadOnlyCollection<string> Excluded = new HashSet<string>(StringComparer.Ordinal)
        {
            "Prioritizable", "UserNameable",
        };

        // The carrier table. Rules beyond presence, from the handlers:
        // - Artable: SkinHelper.TryStoreArtableSkin reads Artable; it stores only a chosen
        //   non-default, unlocked stage (runtime).
        // - BuildingFacade: TryStoreBuildingSkin stores only a non-original facade whose PrefabID
        //   is the building's own (ValidFacadeId), hence HasFacade.
        // - BuildingEnabledButton: on every building's base template; doors, logic/limit valves
        //   and a few others destroy it in their config, so presence is meaningful.
        // - StorageTile: the handler reads StorageTile.Instance and falls back to an empty object
        //   when only StorageTile.Def is present, so the Def is the carrier.
        // - FoodStorage: stores only when SpicedFoodOnly is on (runtime).
        // - TreeFilterable: skipped when copySettingsEnabled is false (Storage Tile). Storage
        //   buildings built on FilteredStorage get their TreeFilterable at spawn: see
        //   RuntimeAdded.
        // - FlatTagFilterable: skipped while currentlyUserAssignable is false. The Missile
        //   Launcher toggles it at runtime by research; the prefab default (true) is read.
        // - AccessControl: skipped unless controlEnabled.
        // - EnergyGenerator: an EnergyGenerator without ignoreBatteryRefillPercent, or a
        //   ManualGenerator.
        // - AutoDisinfectable: stores only when auto-disinfect is turned off (runtime).
        // - Repairable: stores only when repair is forbidden (runtime).
        // - Door: skipped for a Sealed door that has not been unsealed (runtime).
        // - SpaceHeater: skipped unless produceHeat.
        // - ITurboModeControl: TurboModeSideScreen.GetTurboModeControl: a component implementing
        //   it (SpaceHeater, available only when heatLiquid), else an SMI implementing it
        //   (AstronautTrainingCenter.Instance, always available).
        // - SuitLocker: reads the SuitLocker's smi, which every live dock has.
        // - IUserControlledCapacity: a component only. The handler never finds Storage Tile's
        //   SMI implementation; Storage Tile carries StorageTile instead.
        // - HEPBattery: like StorageTile, the Def is the carrier.
        // - DecorPackA_MoodLamp / Backwalls_Backwall: Aki's mods, matched by component name.
        public static readonly IReadOnlyList<BlueprintDataCarrier> Carriers = new[]
        {
            new BlueprintDataCarrier("Artable", "Artable"),
            new BlueprintDataCarrier("BuildingFacade", "BuildingFacade", condition: CarrierCondition.HasFacade),
            new BlueprintDataCarrier("Prioritizable", "Prioritizable"),
            new BlueprintDataCarrier("BuildingEnabledButton", "BuildingEnabledButton"),
            new BlueprintDataCarrier("SingleEntityReceptacle", "SingleEntityReceptacle"),
            new BlueprintDataCarrier("StorageTile", "StorageTile+Def", CarrierKind.Def),
            new BlueprintDataCarrier("Filterable", "Filterable"),
            new BlueprintDataCarrier("FoodStorage", "FoodStorage"),
            new BlueprintDataCarrier("TreeFilterable", "TreeFilterable", condition: CarrierCondition.CopySettingsEnabled),
            new BlueprintDataCarrier("FlatTagFilterable", "FlatTagFilterable", condition: CarrierCondition.CurrentlyUserAssignable),
            new BlueprintDataCarrier("Valve", "Valve"),
            new BlueprintDataCarrier("LimitValve", "LimitValve"),
            new BlueprintDataCarrier("AccessControl", "AccessControl", condition: CarrierCondition.ControlEnabled),
            new BlueprintDataCarrier("EnergyGenerator", "EnergyGenerator", condition: CarrierCondition.NotIgnoreBatteryRefillPercent),
            new BlueprintDataCarrier("EnergyGenerator", "ManualGenerator"),
            new BlueprintDataCarrier("AutoDisinfectable", "AutoDisinfectable"),
            new BlueprintDataCarrier("DirectionControl", "DirectionControl"),
            new BlueprintDataCarrier("Repairable", "Repairable"),
            new BlueprintDataCarrier("Door", "Door"),
            new BlueprintDataCarrier("Clinic", "Clinic"),
            new BlueprintDataCarrier("SpaceHeater", "SpaceHeater", condition: CarrierCondition.ProduceHeat),
            new BlueprintDataCarrier("ITurboModeControl", "ITurboModeControl", condition: CarrierCondition.TurboModeAvailable),
            new BlueprintDataCarrier("ITurboModeControl", "ITurboModeControl", CarrierKind.DefWithInstanceImplementing),
            new BlueprintDataCarrier("SuitLocker", "SuitLocker"),
            new BlueprintDataCarrier("Switch", "Switch"),
            new BlueprintDataCarrier("LogicAlarm", "LogicAlarm"),
            new BlueprintDataCarrier("LogicCritterCountSensor", "LogicCritterCountSensor"),
            new BlueprintDataCarrier("LogicTimeOfDaySensor", "LogicTimeOfDaySensor"),
            new BlueprintDataCarrier("LogicTimerSensor", "LogicTimerSensor"),
            new BlueprintDataCarrier("LogicClusterLocationSensor", "LogicClusterLocationSensor"),
            new BlueprintDataCarrier("LogicCounter", "LogicCounter"),
            new BlueprintDataCarrier("Automatable", "Automatable"),
            new BlueprintDataCarrier("IUserControlledCapacity", "IUserControlledCapacity"),
            new BlueprintDataCarrier("IActivationRangeTarget", "IActivationRangeTarget"),
            new BlueprintDataCarrier("IThresholdSwitch", "IThresholdSwitch"),
            new BlueprintDataCarrier("LogicGateBuffer", "LogicGateBuffer"),
            new BlueprintDataCarrier("LogicGateFilter", "LogicGateFilter"),
            new BlueprintDataCarrier("LogicRibbonReader", "LogicRibbonReader"),
            new BlueprintDataCarrier("LogicRibbonWriter", "LogicRibbonWriter"),
            new BlueprintDataCarrier("PixelPack", "PixelPack"),
            new BlueprintDataCarrier("HighEnergyParticleSpawner", "HighEnergyParticleSpawner"),
            new BlueprintDataCarrier("HighEnergyParticleRedirector", "HighEnergyParticleRedirector"),
            new BlueprintDataCarrier("HEPBattery", "HEPBattery+Def", CarrierKind.Def),
            new BlueprintDataCarrier("UserNameable", "UserNameable"),
            new BlueprintDataCarrier("DecorPackA_MoodLamp", "MoodLamp", CarrierKind.ModComponentByName),
            new BlueprintDataCarrier("Backwalls_Backwall", "Backwall", CarrierKind.ModComponentByName),
        };

        // Components added at spawn that a carrier above looks for. Every class that builds a
        // FilteredStorage in OnPrefabInit gets a TreeFilterable from its constructor
        // (root.FindOrAdd<TreeFilterable>()), with the class defaults (copySettingsEnabled true).
        // SpiceGrinder builds one too, but already has the component on its prefab. Found by
        // searching the U60 assembly for `new FilteredStorage`.
        public static readonly IReadOnlyList<RuntimeAddedComponent> RuntimeAdded = new[]
        {
            new RuntimeAddedComponent("StorageLocker", "TreeFilterable"),
            new RuntimeAddedComponent("Refrigerator", "TreeFilterable"),
            new RuntimeAddedComponent("RationBox", "TreeFilterable"),
            new RuntimeAddedComponent("ObjectDispenser", "TreeFilterable"),
            new RuntimeAddedComponent("SolidConduitInbox", "TreeFilterable"),
            new RuntimeAddedComponent("ElectrobankDischarger", "TreeFilterable"),
            new RuntimeAddedComponent("MaskStation", "TreeFilterable"),
            new RuntimeAddedComponent("OxidizerTank", "TreeFilterable", "supportsMultipleOxidizers"),
            new RuntimeAddedComponent("TinkerStation", "TreeFilterable", "useFilteredStorage"),
        };

        // The key BlueprintsV2 registers for another mod's type: "<AssemblyName>_<TypeName>",
        // unless the type's static Blueprints_ID() returns a string, which replaces it
        // (API_Methods.RegisterExtraData).
        public static string ModKey(string assemblyName, string typeName, string idOverride = null)
        {
            if (!string.IsNullOrEmpty(idOverride)) return idOverride;
            return assemblyName + "_" + typeName;
        }

        // What a building's blueprintDataKeys holds, given every key that matched it: distinct,
        // without the excluded keys, in ordinal order. Null when nothing is left, so the field
        // is omitted.
        public static List<string> ForExport(IEnumerable<string> matched)
        {
            if (matched == null) return null;
            var keys = matched
                .Where(k => !string.IsNullOrEmpty(k) && !Excluded.Contains(k))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToList();
            return keys.Count == 0 ? null : keys;
        }
    }
}
