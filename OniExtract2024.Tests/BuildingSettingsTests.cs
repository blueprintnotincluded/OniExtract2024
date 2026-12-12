using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace OniExtract2024.Tests
{
    // JSON contract of the blueprint-setting range fields (BuildingSettingsBuilder output) under
    // the real export settings. The component readers themselves need live prefabs and are
    // verified by the in-game export; here we pin the shapes the website will parse.
    //
    // OutDoor / OutValve / OutLimitValve are deliberately absent from the probe: their
    // constructors take Door / ValveBase / LimitValve, and Newtonsoft's contract resolution
    // reflects over constructor parameters, which loads the KMonoBehaviour hierarchy and throws
    // TypeLoadException in the net48 test host (see docs/GAME_INTERNALS.md, "Probing the assembly").
    public class BuildingSettingsTests
    {
        // Mirrors the attributes on BBuildingEntity's settings fields exactly.
        private class SettingsProbe
        {
            [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool prioritizable;
            [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool userNameable;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public OutUserControlledCapacity userControlledCapacity = null;
        }

        [Fact]
        public void NoSettings_EmitsNothing()
        {
            var j = JObject.Parse(JsonConvert.SerializeObject(new SettingsProbe(), BaseExport.BuildSerializerSettings()));
            // A plain Wire/Tile adds zero keys to building.json. That depends on the builder
            // reading Prioritizable.IsPrioritizable(), not component presence: every building
            // has the component (first in-game export had prioritizable: true on all 487).
            Assert.Empty(j.Properties());
        }

        [Fact]
        public void PresenceFlags_EmittedOnlyWhenTrue()
        {
            var j = JObject.Parse(JsonConvert.SerializeObject(new SettingsProbe { prioritizable = true }, BaseExport.BuildSerializerSettings()));
            Assert.True(j["prioritizable"].Value<bool>());
            Assert.Null(j["userNameable"]);
        }

        [Fact]
        public void UserControlledCapacity_SerializesRangeUnitsAndSource()
        {
            var probe = new SettingsProbe
            {
                userControlledCapacity = new OutUserControlledCapacity
                {
                    minCapacity = 0f, maxCapacity = 20000f, wholeValues = false, units = "kg", source = "StorageLocker",
                },
            };
            var j = JObject.Parse(JsonConvert.SerializeObject(probe, BaseExport.BuildSerializerSettings()));
            var c = (JObject)j["userControlledCapacity"];
            Assert.Equal(0f, c["minCapacity"].Value<float>());
            Assert.Equal(20000f, c["maxCapacity"].Value<float>());
            Assert.False(c["wholeValues"].Value<bool>());
            Assert.Equal("kg", c["units"].Value<string>());
            Assert.Equal("StorageLocker", c["source"].Value<string>());
            Assert.Equal(
                new[] { "minCapacity", "maxCapacity", "wholeValues", "units", "source" },
                c.Properties().Select(p => p.Name).ToArray());
        }

        // Enum-typed fields must serialize as names, not ints: the website should not have to
        // track ONI's enum numbering across game updates. Checked on a stand-in that declares
        // the fields exactly as OutDoor / OutValve / OutLimitValve do (see class comment).
        [Fact]
        public void DoorType_AndConduitType_SerializeAsEnumNames()
        {
            var j = JObject.Parse(JsonConvert.SerializeObject(new EnumProbe
            {
                doorType = Door.DoorType.Sealed,
                conduitType = ConduitType.Liquid,
            }, BaseExport.BuildSerializerSettings()));
            Assert.Equal("Sealed", j["doorType"].Value<string>());
            Assert.Equal("Liquid", j["conduitType"].Value<string>());
        }

        private class EnumProbe
        {
            [JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
            public Door.DoorType doorType;
            [JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
            public ConduitType conduitType;
        }

        // ---- Blueprints Expanded keys and the facts behind them ----

        // Mirrors the attributes on BBuildingEntity's blueprint-settings fields exactly.
        private class BlueprintProbe
        {
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public System.Collections.Generic.List<string> blueprintDataKeys = null;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public OutTurboMode turboMode = null;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public OutSuitLocker suitLocker = null;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public OutThresholdSwitch thresholdSwitch = null;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public OutFilterable filterable = null;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public OutSpaceHeater spaceHeater = null;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public OutActivationRange activationRange = null;
        }

        private static JObject Serialize(object o)
        {
            return JObject.Parse(JsonConvert.SerializeObject(o, BaseExport.BuildSerializerSettings()));
        }

        [Fact]
        public void BlueprintFields_AreOmittedWhenAbsent()
        {
            Assert.Empty(Serialize(new BlueprintProbe()).Properties());
        }

        [Fact]
        public void BlueprintDataKeys_IsAPlainStringArray()
        {
            var j = Serialize(new BlueprintProbe { blueprintDataKeys = BlueprintDataKeys.ForExport(new[] { "TreeFilterable", "BuildingFacade" }) });
            Assert.Equal(new[] { "BuildingFacade", "TreeFilterable" }, j["blueprintDataKeys"].Values<string>().ToArray());
        }

        [Fact]
        public void TurboMode_Tepidizer_HasHeatAndNoEffects()
        {
            var j = Serialize(new BlueprintProbe
            {
                turboMode = new OutTurboMode
                {
                    source = "SpaceHeater", defaultOn = false, powerWatts = 960f, turboPowerWatts = 4000f,
                    heatKDTUPerSecond = 975.36f, turboHeatKDTUPerSecond = 4064f, temperatureLimitKelvin = 358.15f,
                    turboAnims = { "working_loop_turbo" },
                },
            });
            var t = (JObject)j["turboMode"];
            Assert.Equal(4000f, t["turboPowerWatts"].Value<float>());
            Assert.Equal(358.15f, t["temperatureLimitKelvin"].Value<float>());
            Assert.Null(t["effectId"]);
            Assert.Null(t["turboEffectMinRideFraction"]);
            Assert.Equal("STRINGS.UI.UISIDESCREENS.TURBOMODE_SIDE_SCREEN.LABEL", t["toggleLabelKey"].Value<string>());
        }

        [Fact]
        public void TurboMode_Centrifuge_HasEffectsAndNoHeat()
        {
            var j = Serialize(new BlueprintProbe
            {
                turboMode = new OutTurboMode
                {
                    source = "AstronautTrainingCenter", powerWatts = 1200f, turboPowerWatts = 2400f,
                    effectId = "AstronautTrainingCenter",
                    effectModifiers = new System.Collections.Generic.List<OutEffectModifier> { new OutEffectModifier { attributeId = "QualityOfLife", value = 5f } },
                    turboEffectId = "AstronautTrainingCenterTurbo", turboEffectMinRideFraction = 0.5f,
                },
            });
            var t = (JObject)j["turboMode"];
            Assert.Null(t["heatKDTUPerSecond"]);
            Assert.Null(t["temperatureLimitKelvin"]);
            Assert.Equal("QualityOfLife", t["effectModifiers"][0]["attributeId"].Value<string>());
            Assert.Equal(0.5f, t["turboEffectMinRideFraction"].Value<float>());
        }

        [Fact]
        public void SuitLocker_WaitingForSuitTrue_IsDeliverSuit()
        {
            var j = Serialize(new BlueprintProbe { suitLocker = new OutSuitLocker() });
            var options = (JArray)j["suitLocker"]["options"];
            Assert.Equal(2, options.Count);
            var deliver = options.Single(o => o["isWaitingForSuit"].Value<bool>());
            Assert.Equal("STRINGS.UI.UISIDESCREENS.SUIT_SIDE_SCREEN.CONFIG_REQUEST_SUIT", deliver["labelKey"].Value<string>());
            var leave = options.Single(o => !o["isWaitingForSuit"].Value<bool>());
            Assert.Equal("STRINGS.UI.UISIDESCREENS.SUIT_SIDE_SCREEN.CONFIG_NO_SUIT", leave["labelKey"].Value<string>());
            Assert.False(j["suitLocker"]["defaultIsWaitingForSuit"].Value<bool>());
        }

        [Fact]
        public void Filterable_AndThresholdLayout_SerializeAsEnumNames()
        {
            var j = Serialize(new BlueprintProbe
            {
                filterable = new OutFilterable { elementState = Filterable.ElementState.Solid, defaultSelectedTag = "Void" },
                thresholdSwitch = new OutThresholdSwitch { source = "LogicTemperatureSensor", storedUnit = "kelvin", layoutType = ThresholdScreenLayoutType.SliderBar },
            });
            Assert.Equal("Solid", j["filterable"]["elementState"].Value<string>());
            Assert.Equal("SliderBar", j["thresholdSwitch"]["layoutType"].Value<string>());
            Assert.Null(j["thresholdSwitch"]["titleKey"]);
        }

        [Fact]
        public void SpaceHeater_OmitsTargetTemperatureWhenItHasNone()
        {
            var j = Serialize(new BlueprintProbe { spaceHeater = new OutSpaceHeater { minPowerWatts = 960f, maxPowerWatts = 4000f } });
            Assert.Null(j["spaceHeater"]["targetTemperatureKelvin"]);
            Assert.Equal("STRINGS.UI.UISIDESCREENS.SPACEHEATERSIDESCREEN.TITLE", j["spaceHeater"]["sliderTitleKey"].Value<string>());
        }
    }
}
