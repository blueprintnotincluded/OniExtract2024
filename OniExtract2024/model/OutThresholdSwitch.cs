using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace OniExtract2024
{
    // A threshold switch (buildingData.IThresholdSwitch { Threshold, ActivateAboveThreshold }):
    // the sensors and the conduit sensors. Read from the first component implementing
    // IThresholdSwitch on the prefab.
    public class OutThresholdSwitch
    {
        // The implementing game type ("LogicTemperatureSensor", ...).
        public string source;
        // What Threshold is stored in: kelvin, kg, germs, lux, rads, radbolts, watts or count
        // (see ThresholdSwitchUnits). Omitted for another mod's sensor this export does not know.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string storedUnit;
        public float rangeMin;
        public float rangeMax;
        // A freshly built sensor's Threshold and ActivateAboveThreshold.
        public float defaultThreshold;
        public bool defaultActivateAboveThreshold;
        // IThresholdSwitch.LayoutType: "SliderBar" or "InputField" (ThresholdScreenLayoutType name).
        [JsonConverter(typeof(StringEnumConverter))]
        public ThresholdScreenLayoutType layoutType;
        public int incrementScale;
        // Side-screen strings, as full "STRINGS.*" keys. Title and value name come from the
        // LocStrings the interface returns; the tooltips are found by their text and omitted
        // when no single key has it.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string titleKey;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string valueNameKey;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string aboveTooltipKey;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string belowTooltipKey;
    }
}
