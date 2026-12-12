using System;
using System.Linq;
using Xunit;

namespace OniExtract2024.Tests
{
    public class BlueprintDataKeysTests
    {
        [Fact]
        public void EveryRegisteredKey_HasACarrier_AndEveryCarrierIsARegisteredKey()
        {
            var carried = BlueprintDataKeys.Carriers.Select(c => c.Key).Distinct().ToList();
            Assert.Equal(
                BlueprintDataKeys.RegisteredKeys.OrderBy(k => k, StringComparer.Ordinal),
                carried.OrderBy(k => k, StringComparer.Ordinal));
        }

        [Fact]
        public void RegisteredKeys_MatchBlueprintsV2_7_9_2()
        {
            // 42 game keys plus Aki's two, as API_Methods registers them.
            Assert.Equal(44, BlueprintDataKeys.RegisteredKeys.Count);
            Assert.Equal(BlueprintDataKeys.RegisteredKeys.Count, BlueprintDataKeys.RegisteredKeys.Distinct().Count());
            Assert.Equal("Artable", BlueprintDataKeys.RegisteredKeys.First());
            Assert.Contains("ITurboModeControl", BlueprintDataKeys.RegisteredKeys);
            Assert.Contains("SuitLocker", BlueprintDataKeys.RegisteredKeys);
        }

        [Fact]
        public void TableOrder_FollowsRegistrationOrder()
        {
            // Carriers read in the same order as the registration list, so a reviewer comparing
            // the table with the next decompiled BlueprintsV2 can walk both together.
            var carrierOrder = BlueprintDataKeys.Carriers.Select(c => c.Key).Distinct().ToList();
            Assert.Equal(BlueprintDataKeys.RegisteredKeys, carrierOrder);
        }

        [Fact]
        public void PrioritizableAndUserNameable_AreExcluded()
        {
            Assert.Contains("Prioritizable", BlueprintDataKeys.Excluded);
            Assert.Contains("UserNameable", BlueprintDataKeys.Excluded);
            Assert.Equal(2, BlueprintDataKeys.Excluded.Count);
        }

        [Theory]
        [InlineData("StorageTile", "StorageTile+Def", CarrierKind.Def)]
        [InlineData("HEPBattery", "HEPBattery+Def", CarrierKind.Def)]
        [InlineData("DecorPackA_MoodLamp", "MoodLamp", CarrierKind.ModComponentByName)]
        [InlineData("Backwalls_Backwall", "Backwall", CarrierKind.ModComponentByName)]
        public void StateMachineAndModCarriers_UseTheirOwnKind(string key, string typeName, CarrierKind kind)
        {
            var row = Assert.Single(BlueprintDataKeys.Carriers, c => c.Key == key);
            Assert.Equal(typeName, row.TypeName);
            Assert.Equal(kind, row.Kind);
        }

        [Fact]
        public void TurboMode_IsFoundOnAComponentOrAStateMachineInstance()
        {
            var rows = BlueprintDataKeys.Carriers.Where(c => c.Key == "ITurboModeControl").ToList();
            Assert.Equal(2, rows.Count);
            Assert.Contains(rows, r => r.Kind == CarrierKind.Component && r.Condition == CarrierCondition.TurboModeAvailable);
            Assert.Contains(rows, r => r.Kind == CarrierKind.DefWithInstanceImplementing);
        }

        [Fact]
        public void EnergyGenerator_HasBothCarriers()
        {
            var rows = BlueprintDataKeys.Carriers.Where(c => c.Key == "EnergyGenerator").ToList();
            Assert.Contains(rows, r => r.TypeName == "EnergyGenerator" && r.Condition == CarrierCondition.NotIgnoreBatteryRefillPercent);
            Assert.Contains(rows, r => r.TypeName == "ManualGenerator" && r.Condition == CarrierCondition.None);
        }

        [Theory]
        [InlineData("SpaceHeater", CarrierCondition.ProduceHeat)]
        [InlineData("TreeFilterable", CarrierCondition.CopySettingsEnabled)]
        [InlineData("FlatTagFilterable", CarrierCondition.CurrentlyUserAssignable)]
        [InlineData("AccessControl", CarrierCondition.ControlEnabled)]
        [InlineData("BuildingFacade", CarrierCondition.HasFacade)]
        public void FlaggedHandlers_CarryTheirCondition(string key, CarrierCondition condition)
        {
            Assert.Equal(condition, Assert.Single(BlueprintDataKeys.Carriers, c => c.Key == key).Condition);
        }

        [Fact]
        public void RuntimeAdded_OnlyAddsComponentsACarrierLooksFor()
        {
            var carrierTypes = BlueprintDataKeys.Carriers.Select(c => c.TypeName).ToList();
            Assert.All(BlueprintDataKeys.RuntimeAdded, r => Assert.Contains(r.AddedTypeName, carrierTypes));
            Assert.Contains(BlueprintDataKeys.RuntimeAdded, r => r.HostTypeName == "StorageLocker" && r.RequiredHostBoolField == null);
            Assert.Contains(BlueprintDataKeys.RuntimeAdded, r => r.HostTypeName == "OxidizerTank" && r.RequiredHostBoolField == "supportsMultipleOxidizers");
        }

        [Theory]
        [InlineData("ShapeProjector", "ShapeProjectorLogic", null, "ShapeProjector_ShapeProjectorLogic")]
        [InlineData("PaintYourPipes", "ColorableConduit", "", "PaintYourPipes_ColorableConduit")]
        [InlineData("SomeMod", "SomeType", "CustomKey", "CustomKey")]
        public void ModKey_IsAssemblyUnderscoreType_UnlessOverridden(string assembly, string type, string idOverride, string expected)
        {
            Assert.Equal(expected, BlueprintDataKeys.ModKey(assembly, type, idOverride));
        }

        [Fact]
        public void ForExport_SortsOrdinally_DropsExcludedAndDuplicates()
        {
            var keys = BlueprintDataKeys.ForExport(new[]
            {
                "TreeFilterable", "Prioritizable", "IUserControlledCapacity", "UserNameable",
                "BuildingFacade", "TreeFilterable", "ShapeProjector_ShapeProjectorLogic",
            });
            // Ordinal: upper-case before lower-case and "_" after letters, whatever the culture.
            Assert.Equal(new[] { "BuildingFacade", "IUserControlledCapacity", "ShapeProjector_ShapeProjectorLogic", "TreeFilterable" }, keys);
        }

        [Fact]
        public void ForExport_IsNullWhenNothingIsLeft()
        {
            Assert.Null(BlueprintDataKeys.ForExport(new[] { "Prioritizable", "UserNameable" }));
            Assert.Null(BlueprintDataKeys.ForExport(new string[0]));
            Assert.Null(BlueprintDataKeys.ForExport(null));
        }
    }

    public class ThresholdSwitchUnitsTests
    {
        [Theory]
        [InlineData("LogicTemperatureSensor", "kelvin")]
        [InlineData("ConduitTemperatureSensor", "kelvin")]
        [InlineData("LogicPressureSensor", "kg")]
        [InlineData("LogicMassSensor", "kg")]
        [InlineData("LogicDiseaseSensor", "germs")]
        [InlineData("LogicLightSensor", "lux")]
        [InlineData("LogicRadiationSensor", "rads")]
        [InlineData("LogicHEPSensor", "radbolts")]
        [InlineData("LogicWattageSensor", "watts")]
        [InlineData("LogicCritterCountSensor", "count")]
        public void KnownSensors_HaveTheirStoredUnit(string type, string unit)
        {
            Assert.Equal(unit, ThresholdSwitchUnits.StoredUnit(new[] { type, "KMonoBehaviour" }));
        }

        [Fact]
        public void ASubclass_InheritsItsBaseClassUnit()
        {
            Assert.Equal("kelvin", ThresholdSwitchUnits.StoredUnit(new[] { "ModdedThermoSensor", "LogicTemperatureSensor", "Switch" }));
        }

        [Fact]
        public void UnknownSensor_HasNoUnit()
        {
            Assert.Null(ThresholdSwitchUnits.StoredUnit(new[] { "SomeModSensor", "KMonoBehaviour" }));
            Assert.Null(ThresholdSwitchUnits.StoredUnit(null));
        }
    }
}
