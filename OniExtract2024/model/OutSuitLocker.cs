using System.Collections.Generic;

namespace OniExtract2024
{
    // A suit dock (buildingData.SuitLocker { isConfigured, isWaitingForSuit }). BlueprintsV2
    // 7.8+ stores both flags, always. The side screen (SuitLockerSideScreen) first shows two
    // buttons on an unconfigured dock; either sets isConfigured. A configured dock then offers
    // "Deliver Suit" / "Cancel Request" (toggling isWaitingForSuit) and "Undock Suit".
    public class OutSuitLocker
    {
        // SuitLocker.OutfitTags: prefab ids of the suits it holds ("Atmo_Suit", "Jet_Suit",
        // "Lead_Suit", "Oxygen_Mask"), and each suit's display name.
        public List<string> outfitTags = new List<string>();
        public List<string> outfitNames = new List<string>();
        // SuitLocker.States parameters start false on a new dock: unconfigured, not waiting.
        public bool defaultIsConfigured = false;
        public bool defaultIsWaitingForSuit = false;
        // The two choices, as the game labels them. isWaitingForSuit true is "Deliver Suit"
        // (ConfigRequestSuit: a Duplicant fetches the nearest unequipped suit); false is "Leave
        // Empty" (ConfigNoSuit: the next suited Duplicant passing by docks theirs).
        public List<OutSuitLockerOption> options = new List<OutSuitLockerOption>
        {
            new OutSuitLockerOption
            {
                isWaitingForSuit = true,
                labelKey = "STRINGS.UI.UISIDESCREENS.SUIT_SIDE_SCREEN.CONFIG_REQUEST_SUIT",
                tooltipKey = "STRINGS.UI.UISIDESCREENS.SUIT_SIDE_SCREEN.CONFIG_REQUEST_SUIT_TOOLTIP",
            },
            new OutSuitLockerOption
            {
                isWaitingForSuit = false,
                labelKey = "STRINGS.UI.UISIDESCREENS.SUIT_SIDE_SCREEN.CONFIG_NO_SUIT",
                tooltipKey = "STRINGS.UI.UISIDESCREENS.SUIT_SIDE_SCREEN.CONFIG_NO_SUIT_TOOLTIP",
            },
        };
        public string sideScreenTitleKey = "STRINGS.UI.UISIDESCREENS.SUIT_SIDE_SCREEN.TITLE";
    }

    public class OutSuitLockerOption
    {
        public bool isWaitingForSuit;
        public string labelKey;
        public string tooltipKey;
    }
}
