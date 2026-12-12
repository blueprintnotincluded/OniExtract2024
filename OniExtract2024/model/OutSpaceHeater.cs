using Newtonsoft.Json;

namespace OniExtract2024
{
    // A heater's power setting (buildingData.SpaceHeater.CurrentPowerConsumption, in watts).
    // Present on every SpaceHeater with produceHeat, which is what the handler checks: the Space
    // Heater, which shows a slider, and the Liquid Tepidizer, which shows no slider (its
    // GetSliderMin/Max return 0) and is set through turbo mode instead (see turboMode), so a
    // blueprint holds one of the two endpoints there.
    public class OutSpaceHeater
    {
        public float minPowerWatts;
        public float maxPowerWatts;
        // A freshly built heater's power (UserSliderSetting 0 -> minPowerWatts).
        public float defaultPowerWatts;
        public bool sliderShown;
        // Heat output (self heat + exhaust, kDTU/s) at each end of the range.
        public float minHeatKDTUPerSecond;
        public float maxHeatKDTUPerSecond;
        // SpaceHeater.targetTemperature (K) when it has one: it stops heating above it.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public float? targetTemperatureKelvin;
        public string sliderTitleKey = "STRINGS.UI.UISIDESCREENS.SPACEHEATERSIDESCREEN.TITLE";
        public string sliderTooltipKey = "STRINGS.UI.UISIDESCREENS.SPACEHEATERSIDESCREEN.TOOLTIP";
    }
}
