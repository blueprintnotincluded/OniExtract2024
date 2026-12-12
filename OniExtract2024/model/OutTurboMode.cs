using System.Collections.Generic;
using Newtonsoft.Json;

namespace OniExtract2024
{
    // What the U60 turbo-mode toggle (buildingData.ITurboModeControl.IsTurboModeActive) does on
    // this building. Two implementers in U60, which share only the power fields:
    //   SpaceHeater (Liquid Tepidizer, available only when heatLiquid): turbo is the power level
    //     itself. SetTurboModeActive sets the heater to maxPower (on) or minPower (off), and
    //     IsTurboModeActive is UserSliderSetting > 0. On, it boils: the 85 °C stop is skipped
    //     and exhaust heat is no longer capped at 85 °C. Plays working_loop_turbo.
    //   AstronautTrainingCenter (Space Cadet Centrifuge, an SMI implementer): power 1200 -> 2400 W
    //     (literals in Instance.RefreshTurboMode) and the ride grants the alternate effect when
    //     at least turboEffectMinRideFraction of it ran in turbo. Plays turbo_working_*.
    // Strings: side-screen keys are the game's full "STRINGS.*" keys; drop the leading
    // "STRINGS." to look one up in po_string.json.
    public class OutTurboMode
    {
        // The game type implementing ITurboModeControl.
        public string source;
        // State of a freshly built building.
        public bool defaultOn;
        public float powerWatts;
        public float turboPowerWatts;

        // SpaceHeater only: heat output (self heat + exhaust, kDTU/s) at each power level.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public float? heatKDTUPerSecond = null;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public float? turboHeatKDTUPerSecond = null;
        // SpaceHeater only: the liquid temperature (K) at which it stops heating when turbo is
        // off; turbo removes the limit.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public float? temperatureLimitKelvin = null;

        // Recreation buildings: the effect a ride grants normally and in turbo (Db effect ids,
        // with their attribute modifiers), and the share of the ride that must run in turbo for
        // the turbo effect.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string effectId = null;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<OutEffectModifier> effectModifiers = null;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string turboEffectId = null;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<OutEffectModifier> turboEffectModifiers = null;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public float? turboEffectMinRideFraction = null;

        // Anims the building plays only in turbo.
        public List<string> turboAnims = new List<string>();

        public string sideScreenTitleKey = "STRINGS.UI.UISIDESCREENS.TURBOMODE_SIDE_SCREEN.TITLE";
        public string toggleLabelKey = "STRINGS.UI.UISIDESCREENS.TURBOMODE_SIDE_SCREEN.LABEL";
        public string toggleTooltipKey = "STRINGS.UI.UISIDESCREENS.TURBOMODE_SIDE_SCREEN.TOGGLE_TOOLTIP";
        public string statusItemNameKey = "STRINGS.BUILDING.STATUSITEMS.TURBOMODE.NAME";
    }

    // One attribute modifier of a Db effect.
    public class OutEffectModifier
    {
        public string attributeId;
        public float value;
    }
}
