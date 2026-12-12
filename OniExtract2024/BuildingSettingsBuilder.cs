using System;
using System.Collections.Generic;
using System.Linq;
using OniExtract2024.utils;
using UnityEngine;

namespace OniExtract2024
{
    // Static facts behind the per-building settings a blueprint can carry in `buildingData`
    // (Blueprints Included / BlueprintsV2 handler keys): whether a building is prioritizable or
    // nameable, the slider bounds for doors, valves, limit valves and capacity-controlled
    // storages, which Blueprints Expanded keys it can carry (BlueprintDataKeyDetector), and the
    // facts behind turbo mode, suit docks, threshold switches, element filters, item filters,
    // heaters and activation ranges. All read from the BuildingComplete prefab. Fields are
    // omitted from the JSON when the building lacks the component. See
    // docs/WEBSITE_ROCKET_MODULES.md ("Settings ranges") and docs/EXPORT_SCHEMA.md
    // ("Blueprint settings").
    public static class BuildingSettingsBuilder
    {
        public static void Apply(BBuildingEntity b, GameObject go)
        {
            // Every building has a Prioritizable component (BuildingConfigManager puts one on the
            // base template), so its presence says nothing. What makes a completed building
            // prioritizable is the config's Prioritizable.AddRef(go) in DoPostConfigureComplete:
            // it bumps the serialized refCount on the prefab, and the game only shows the
            // priority control while IsPrioritizable() (refCount > 0). Runtime AddRef calls
            // (e.g. Deconstructable while a deconstruct is queued) are transient and not on the
            // prefab.
            Prioritizable prioritizable = go.GetComponent<Prioritizable>();
            b.prioritizable = prioritizable != null && prioritizable.IsPrioritizable();
            b.userNameable = go.GetComponent<UserNameable>() != null;

            Door door = go.GetComponent<Door>();
            if (door != null) b.door = new OutDoor(door);

            // Valve is the flow-slider component (buildingData.Valve.DesiredFlow). ValveBase alone
            // is not enough: the shutoffs (GasLogicValve / LiquidLogicValve) are OperationalValve,
            // a ValveBase with no Valve and no slider.
            ValveBase valveBase = go.GetComponent<ValveBase>();
            if (valveBase != null && go.GetComponent<Valve>() != null) b.valve = new OutValve(valveBase);

            LimitValve limitValve = go.GetComponent<LimitValve>();
            if (limitValve != null) b.limitValve = new OutLimitValve(limitValve);

            b.userControlledCapacity = BuildCapacity(go);

            // Blueprints Expanded keys and the facts behind them. Each is read on its own: one
            // that throws costs that field on this building, not the building or the export.
            b.blueprintDataKeys = Safe("blueprintDataKeys", go, () => BlueprintDataKeyDetector.Detect(go));
            b.turboMode = Safe("turboMode", go, () => BuildTurboMode(go));
            b.suitLocker = Safe("suitLocker", go, () => BuildSuitLocker(go));
            b.thresholdSwitch = Safe("thresholdSwitch", go, () => BuildThresholdSwitch(go));
            b.filterable = Safe("filterable", go, () => BuildFilterable(go));
            b.spaceHeater = Safe("spaceHeater", go, () => BuildSpaceHeater(go));
            b.activationRange = Safe("activationRange", go, () => BuildActivationRange(go));
        }

        // The TreeFilterable on the prefab, or the one the game adds at spawn (FilteredStorage
        // hosts, BlueprintDataKeys.RuntimeAdded); null when the building has neither.
        public static OutTreeFilterable BuildTreeFilterable(GameObject go)
        {
            return Safe("treeFilterable", go, () =>
            {
                TreeFilterable tf = go.GetComponent<TreeFilterable>();
                if (tf != null) return new OutTreeFilterable(tf, FilterStorage(go, tf.storageToFilterTag));
                if (BlueprintDataKeyDetector.HasRuntimeAdded(go, typeof(TreeFilterable)))
                    return new OutTreeFilterable(FilterStorage(go, Tag.Invalid));
                return null;
            });
        }

        // TreeFilterable's storage: its [MyCmpReq] Storage (the first one), unless
        // storageToFilterTag names another by storageID (TreeFilterable.OnSpawn).
        private static Storage FilterStorage(GameObject go, Tag storageToFilterTag)
        {
            if (storageToFilterTag.IsValid)
                foreach (Storage s in go.GetComponents<Storage>())
                    if (s.storageID == storageToFilterTag) return s;
            return go.GetComponent<Storage>();
        }

        // ITurboModeControl, found the way TurboModeSideScreen.GetTurboModeControl finds it: a
        // component implementing it, else a state machine whose Instance does. See OutTurboMode
        // for what each implementer does. A new implementer gets the key in blueprintDataKeys
        // but no turboMode until it is read here; it is logged so the next export notices.
        private static OutTurboMode BuildTurboMode(GameObject go)
        {
            foreach (Component comp in go.GetComponents<Component>())
            {
                var control = comp as ITurboModeControl;
                if (control == null) continue;
                SpaceHeater heater = comp as SpaceHeater;
                if (heater != null) return heater.IsTurboModeAvailable ? TepidizerTurbo(heater) : null;
                Debug.LogWarning("OniExtract: " + go.name + ": turbo mode on " + comp.GetType().Name + " is not exported yet");
                return null;
            }
            if (go.GetDef<AstronautTrainingCenter.Def>() != null) return CentrifugeTurbo(go);
            return null;
        }

        // Literals in SpaceHeater (MonitorHeating, AddExhaustHeat): with turbo off a liquid heater
        // stops at 85 °C and caps its exhaust there.
        private const float LiquidHeaterTemperatureLimitKelvin = 358.15f;

        private static OutTurboMode TepidizerTurbo(SpaceHeater h)
        {
            return new OutTurboMode
            {
                source = nameof(SpaceHeater),
                defaultOn = h.IsTurboModeActive,
                powerWatts = h.minPower,
                turboPowerWatts = h.maxPower,
                heatKDTUPerSecond = h.MinSelfHeatKWs + h.MinExhaustedKWs,
                turboHeatKDTUPerSecond = h.maxSelfHeatKWs + h.maxExhaustedKWs,
                temperatureLimitKelvin = LiquidHeaterTemperatureLimitKelvin,
                turboAnims = new List<string> { "working_loop_turbo" },
            };
        }

        // AstronautTrainingCenter.Instance.RefreshTurboMode sets EnergyConsumer.BaseWattageRating
        // to these literals; the isTurboMode parameter starts false.
        private const float CentrifugeWatts = 1200f;
        private const float CentrifugeTurboWatts = 2400f;

        private static OutTurboMode CentrifugeTurbo(GameObject go)
        {
            var turbo = new OutTurboMode
            {
                source = nameof(AstronautTrainingCenter),
                defaultOn = false,
                powerWatts = CentrifugeWatts,
                turboPowerWatts = CentrifugeTurboWatts,
                // AstronautTrainingCenterWorkable.TURBO_WORK_ANIMS and TURBO_PST_ANIMS, which the
                // state machine also plays on the building.
                turboAnims = new List<string> { "turbo_working_pre", "turbo_working_loop", "turbo_working_pst" },
            };
            AstronautTrainingCenterWorkable workable = go.GetComponent<AstronautTrainingCenterWorkable>();
            if (workable != null)
            {
                turbo.effectId = workable.specificEffect;
                turbo.effectModifiers = EffectModifiers(workable.specificEffect);
                turbo.turboEffectId = workable.alternateSpecificEffect;
                turbo.turboEffectModifiers = EffectModifiers(workable.alternateSpecificEffect);
                turbo.turboEffectMinRideFraction = workable.minTurboTimeRatio;
            }
            return turbo;
        }

        private static List<OutEffectModifier> EffectModifiers(string effectId)
        {
            if (string.IsNullOrEmpty(effectId)) return null;
            Klei.AI.Effect effect = Db.Get().effects.TryGet(effectId);
            if (effect == null) return null;
            return effect.SelfModifiers
                .Select(m => new OutEffectModifier { attributeId = m.AttributeId, value = m.Value })
                .ToList();
        }

        private static OutSuitLocker BuildSuitLocker(GameObject go)
        {
            SuitLocker locker = go.GetComponent<SuitLocker>();
            if (locker == null) return null;
            var o = new OutSuitLocker();
            foreach (Tag tag in locker.OutfitTags ?? new Tag[0])
            {
                o.outfitTags.Add(tag.Name);
                GameObject suit = Assets.TryGetPrefab(tag);
                string name = suit != null ? suit.GetProperName() : TagManager.GetProperName(tag);
                o.outfitNames.Add(STRINGS.UI.StripLinkFormatting(name ?? tag.Name));
            }
            return o;
        }

        private static OutThresholdSwitch BuildThresholdSwitch(GameObject go)
        {
            foreach (Component comp in go.GetComponents<Component>())
            {
                var ts = comp as IThresholdSwitch;
                if (ts == null) continue;
                float min, max, threshold;
                bool above;
                if (!TryRead(() => ts.RangeMin, out min) || !TryRead(() => ts.RangeMax, out max)
                    || !TryRead(() => ts.Threshold, out threshold) || !TryRead(() => ts.ActivateAboveThreshold, out above))
                {
                    Debug.LogWarning("OniExtract: IThresholdSwitch on " + go.name + " (" + comp.GetType().Name + ") unreadable on the prefab; skipped");
                    return null;
                }
                string prefabId = PrefabId(go);
                var o = new OutThresholdSwitch
                {
                    source = comp.GetType().Name,
                    storedUnit = ThresholdSwitchUnits.StoredUnit(TypeChain(comp.GetType())),
                    rangeMin = min,
                    rangeMax = max,
                    defaultThreshold = threshold,
                    defaultActivateAboveThreshold = above,
                };
                ThresholdScreenLayoutType layout;
                if (TryRead(() => ts.LayoutType, out layout)) o.layoutType = layout;
                int increment;
                if (TryRead(() => ts.IncrementScale, out increment)) o.incrementScale = increment;
                LocString title, valueName;
                if (TryRead(() => ts.Title, out title)) o.titleKey = StringKeyIndex.KeyOf(title);
                if (TryRead(() => ts.ThresholdValueName, out valueName)) o.valueNameKey = StringKeyIndex.KeyOf(valueName);
                string aboveTip, belowTip;
                if (TryRead(() => ts.AboveToolTip, out aboveTip)) o.aboveTooltipKey = StringKeyIndex.KeyFor(aboveTip, prefabId);
                if (TryRead(() => ts.BelowToolTip, out belowTip)) o.belowTooltipKey = StringKeyIndex.KeyFor(belowTip, prefabId);
                return o;
            }
            return null;
        }

        private static OutFilterable BuildFilterable(GameObject go)
        {
            Filterable f = go.GetComponent<Filterable>();
            if (f == null) return null;
            // DevPump copies its elementState into filterElementState in OnSpawn.
            DevPump devPump = f as DevPump;
            Tag selected = f.SelectedTag;
            return new OutFilterable
            {
                elementState = devPump != null ? devPump.elementState : f.filterElementState,
                defaultSelectedTag = selected.IsValid ? selected.Name : null,
            };
        }

        // Every SpaceHeater with produceHeat, which is the handler's own test (see OutSpaceHeater).
        private static OutSpaceHeater BuildSpaceHeater(GameObject go)
        {
            SpaceHeater h = go.GetComponent<SpaceHeater>();
            if (h == null || !h.produceHeat) return null;
            return new OutSpaceHeater
            {
                minPowerWatts = h.minPower,
                maxPowerWatts = h.maxPower,
                defaultPowerWatts = h.CurrentPowerConsumption,
                sliderShown = !h.heatLiquid,
                minHeatKDTUPerSecond = h.MinSelfHeatKWs + h.MinExhaustedKWs,
                maxHeatKDTUPerSecond = h.maxSelfHeatKWs + h.maxExhaustedKWs,
                targetTemperatureKelvin = h.hasTargetTemperature ? (float?)h.targetTemperature : null,
            };
        }

        private static OutActivationRange BuildActivationRange(GameObject go)
        {
            foreach (Component comp in go.GetComponents<Component>())
            {
                var r = comp as IActivationRangeTarget;
                if (r == null) continue;
                float min, max, activate, deactivate;
                if (!TryRead(() => r.MinValue, out min) || !TryRead(() => r.MaxValue, out max)
                    || !TryRead(() => r.ActivateValue, out activate) || !TryRead(() => r.DeactivateValue, out deactivate))
                {
                    Debug.LogWarning("OniExtract: IActivationRangeTarget on " + go.name + " (" + comp.GetType().Name + ") unreadable on the prefab; skipped");
                    return null;
                }
                bool whole;
                if (!TryRead(() => r.UseWholeNumbers, out whole)) whole = false;
                string prefabId = PrefabId(go);
                string typeName = comp.GetType().Name;
                return new OutActivationRange
                {
                    source = typeName,
                    minValue = min,
                    maxValue = max,
                    wholeNumbers = whole,
                    defaultActivateValue = activate,
                    defaultDeactivateValue = deactivate,
                    titleKey = KeyForGetter(() => r.ActivationRangeTitleText, prefabId, typeName),
                    activateLabelKey = KeyForGetter(() => r.ActivateSliderLabelText, prefabId, typeName),
                    deactivateLabelKey = KeyForGetter(() => r.DeactivateSliderLabelText, prefabId, typeName),
                    activateTooltipKey = KeyForGetter(() => r.ActivateTooltip, prefabId, typeName),
                    deactivateTooltipKey = KeyForGetter(() => r.DeactivateTooltip, prefabId, typeName),
                };
            }
            return null;
        }

        private static string KeyForGetter(Func<string> read, params string[] preferFragments)
        {
            string text;
            return TryRead(read, out text) ? StringKeyIndex.KeyFor(text, preferFragments) : null;
        }

        private static string PrefabId(GameObject go)
        {
            KPrefabID id = go.GetComponent<KPrefabID>();
            return id != null ? id.PrefabTag.Name : go.name;
        }

        // The type's name and then each base class's, most derived first.
        private static IEnumerable<string> TypeChain(Type t)
        {
            for (; t != null; t = t.BaseType) yield return t.Name;
        }

        private static T Safe<T>(string field, GameObject go, Func<T> build) where T : class
        {
            try
            {
                return build();
            }
            catch (Exception e)
            {
                Debug.LogWarning("OniExtract: " + field + " failed on " + (go != null ? go.name : "?") + ": " + e);
                return null;
            }
        }

        // First component implementing IUserControlledCapacity wins (StorageLocker,
        // Refrigerator, RationBox, FuelTank, OxidizerTank, CargoBayCluster, ...). Storage Tiles
        // implement it on a state-machine Instance that does not exist on the prefab, so they
        // are read from StorageTile.Def instead.
        //
        // The getters are runtime code. Several (Refrigerator, RationBox, CargoBayCluster,
        // Bottler) implement MaxCapacity as `storage.capacityKg` through a [MyCmpReq] field that
        // is only bound in OnPrefabInit, so on the inactive BuildingComplete prefab they throw
        // NullReferenceException; StorageLocker/ObjectDispenser use GetComponent<Storage>() and
        // FuelTank/OxidizerTank plain fields, which work. Each property is therefore read on its
        // own, and a failed MaxCapacity falls back to the prefab's Storage.capacityKg -- the
        // value those implementations would have returned. Only when that is unavailable too is
        // the component skipped (one warning per building).
        public static OutUserControlledCapacity BuildCapacity(GameObject go)
        {
            foreach (Component comp in go.GetComponents<Component>())
            {
                var cap = comp as IUserControlledCapacity;
                if (cap == null) continue;

                float maxCapacity;
                bool haveMax = TryRead(() => cap.MaxCapacity, out maxCapacity);
                if (!haveMax)
                {
                    Storage storage = go.GetComponent<Storage>();
                    if (storage != null)
                    {
                        maxCapacity = storage.capacityKg;
                        haveMax = true;
                    }
                }
                if (!haveMax)
                {
                    Debug.LogWarning("OniExtract: IUserControlledCapacity.MaxCapacity unreadable on "
                        + go.name + " (" + comp.GetType().Name + "); skipped");
                    continue;
                }

                float minCapacity;
                if (!TryRead(() => cap.MinCapacity, out minCapacity)) minCapacity = 0f;
                bool wholeValues;
                if (!TryRead(() => cap.WholeValues, out wholeValues)) wholeValues = false;
                string units;
                if (!TryRead(() => LocStringToString(cap.CapacityUnits), out units)) units = null;

                return new OutUserControlledCapacity
                {
                    minCapacity = minCapacity,
                    maxCapacity = maxCapacity,
                    wholeValues = wholeValues,
                    units = units,
                    source = comp.GetType().Name,
                };
            }

            StorageTile.Def storageTile = go.GetDef<StorageTile.Def>();
            if (storageTile != null)
            {
                string units;
                try { units = LocStringToString(GameUtil.GetCurrentMassUnit()); }
                catch (Exception) { units = "kg"; }
                return new OutUserControlledCapacity
                {
                    minCapacity = 0f,
                    maxCapacity = storageTile.MaxCapacity,
                    wholeValues = false,
                    units = units,
                    source = "StorageTile.Def",
                };
            }
            return null;
        }

        // The game's unit strings are suffixes with a leading space (" kg", " Critters"); the
        // export carries the bare unit.
        private static string LocStringToString(LocString s)
        {
            return s == null ? null : s.ToString().Trim();
        }

        // Evaluates a prefab-time getter that may dereference unbound runtime fields.
        private static bool TryRead<T>(Func<T> read, out T value)
        {
            try
            {
                value = read();
                return true;
            }
            catch (Exception)
            {
                value = default(T);
                return false;
            }
        }
    }
}
