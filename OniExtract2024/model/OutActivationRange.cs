using Newtonsoft.Json;

namespace OniExtract2024
{
    // An activation range (buildingData.IActivationRangeTarget { ActivateValue, DeactivateValue }):
    // smart batteries, smart reservoirs, smart storage, the massage table. Values are what the
    // interface returns, which is not always the field of the same name: BatterySmart and
    // SmartReservoir swap them (ActivateValue reads deactivateValue), and their slider labels
    // swap to match, so read each label with the value it is paired with here.
    public class OutActivationRange
    {
        public string source;
        public float minValue;
        public float maxValue;
        public bool wholeNumbers;
        public float defaultActivateValue;
        public float defaultDeactivateValue;
        // Side-screen strings as full "STRINGS.*" keys, found by their text (the interface
        // returns plain strings); omitted when no single key has the text.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string titleKey;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string activateLabelKey;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string deactivateLabelKey;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string activateTooltipKey;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string deactivateTooltipKey;
    }
}
