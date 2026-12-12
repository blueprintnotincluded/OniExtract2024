using System;
using System.Collections.Generic;

namespace OniExtract2024
{
    // What the number a threshold switch stores (IThresholdSwitch.Threshold, and so the
    // blueprint's buildingData.IThresholdSwitch.Threshold) is measured in. The side screen shows
    // it converted (temperature in the player's unit, gas pressure in grams), so the display unit
    // the game reports says nothing reliable about the stored one. Read from each implementer's
    // CurrentValue / Format in the U60 assembly:
    //   kelvin   — LogicTemperatureSensor, ConduitTemperatureSensor, TemperatureControlledSwitch
    //   kg       — LogicPressureSensor and PressureSwitch (mass in a cell; Format shows grams for
    //              gas), LogicMassSensor (mass on the plate)
    //   germs    — LogicDiseaseSensor, ConduitDiseaseSensor
    //   lux      — LogicLightSensor
    //   rads     — LogicRadiationSensor (rads per cycle)
    //   radbolts — LogicHEPSensor (radbolt payload passing over it)
    //   watts    — LogicWattageSensor
    //   count    — LogicCritterCountSensor
    public static class ThresholdSwitchUnits
    {
        private static readonly Dictionary<string, string> StoredUnitByType = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "LogicTemperatureSensor", "kelvin" },
            { "ConduitTemperatureSensor", "kelvin" },
            { "TemperatureControlledSwitch", "kelvin" },
            { "LogicPressureSensor", "kg" },
            { "PressureSwitch", "kg" },
            { "LogicMassSensor", "kg" },
            { "LogicDiseaseSensor", "germs" },
            { "ConduitDiseaseSensor", "germs" },
            { "LogicLightSensor", "lux" },
            { "LogicRadiationSensor", "rads" },
            { "LogicHEPSensor", "radbolts" },
            { "LogicWattageSensor", "watts" },
            { "LogicCritterCountSensor", "count" },
        };

        // The stored unit for an implementing type, or null when this export does not know it
        // (another mod's sensor). typeNames is the implementer and then its base classes, most
        // derived first, so a subclass of a known sensor inherits its unit.
        public static string StoredUnit(IEnumerable<string> typeNames)
        {
            if (typeNames == null) return null;
            foreach (string name in typeNames)
            {
                string unit;
                if (name != null && StoredUnitByType.TryGetValue(name, out unit)) return unit;
            }
            return null;
        }
    }
}
