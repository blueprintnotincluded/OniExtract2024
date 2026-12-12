using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using static TreeFilterable;
using UnityEngine;

namespace OniExtract2024
{
    // TreeFilterable: the item picker behind buildingData.TreeFilterable { acceptedTagSet,
    // onlyFetchMarkedItems }. Emitted for a TreeFilterable on the prefab and, since the
    // blueprint-settings export, for one the game adds when the building spawns (storage built on
    // FilteredStorage: Storage Locker, Refrigerator, Ration Box, ...; see
    // BlueprintDataKeys.RuntimeAdded), with the class defaults and addedAtSpawn true.
    public class OutTreeFilterable
    {
        public BColor filterTint = null;
        public BColor noFilterTint = null;
        [SerializeField]
        public bool dropIncorrectOnFilterChange = true;
        [SerializeField]
        public bool autoSelectStoredOnLoad = true;
        public bool showUserMenu = true;
        public bool copySettingsEnabled = true;
        public bool preventAutoAddOnDiscovery;
        public bool filterAllStoragesOnBuilding;
        public UISideScreenHeight uiHeight = UISideScreenHeight.Tall;
        public HashSet<Tag> AcceptedTags;
        public HashSet<Tag> acceptedTagSet;
        public bool filterByStorageCategoriesOnSpawn = true;

        // Tag names the picker offers: the filter storage's storageFilters (the storage whose
        // storageID is storageToFilterTag when that is set, else the first Storage). The side
        // screen lists the discovered items under these categories. Omitted when the building
        // has no such storage.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<string> storageFilters = null;
        // A freshly built building's "sweep only" setting (Storage.GetOnlyFetchMarkedItems), and
        // whether the side screen lets the player change it.
        public bool onlyFetchMarkedItems;
        public bool allowSettingOnlyFetchMarkedItems;
        // true when the prefab has no TreeFilterable and the game adds one at spawn; the fields
        // above are then the class defaults.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool addedAtSpawn;

        public OutTreeFilterable(TreeFilterable obj, Storage filterStorage) {
            this.filterTint = new BColor(obj.filterTint);
            this.noFilterTint = new BColor(obj.noFilterTint);
            this.dropIncorrectOnFilterChange |= obj.dropIncorrectOnFilterChange;
            this.autoSelectStoredOnLoad = obj.autoSelectStoredOnLoad;
            this.showUserMenu = obj.showUserMenu;
            this.copySettingsEnabled = obj.copySettingsEnabled;
            this.preventAutoAddOnDiscovery = obj.preventAutoAddOnDiscovery;
            this.filterAllStoragesOnBuilding = obj.filterAllStoragesOnBuilding;
            this.uiHeight = obj.uiHeight;
            this.AcceptedTags = obj.AcceptedTags;
            this.acceptedTagSet = obj.GetTags();
            this.filterAllStoragesOnBuilding |= obj.filterAllStoragesOnBuilding;
            ApplyStorage(filterStorage);
        }

        // A TreeFilterable the game adds at spawn: TreeFilterable's own field defaults.
        public OutTreeFilterable(Storage filterStorage)
        {
            this.filterTint = new BColor(TreeFilterable.FILTER_TINT);
            this.noFilterTint = new BColor(TreeFilterable.NO_FILTER_TINT);
            this.AcceptedTags = new HashSet<Tag>();
            this.acceptedTagSet = new HashSet<Tag>();
            this.addedAtSpawn = true;
            ApplyStorage(filterStorage);
        }

        private void ApplyStorage(Storage storage)
        {
            if (storage == null) return;
            if (storage.storageFilters != null)
                this.storageFilters = storage.storageFilters.Select(t => t.Name).ToList();
            this.onlyFetchMarkedItems = storage.GetOnlyFetchMarkedItems();
            this.allowSettingOnlyFetchMarkedItems = storage.allowSettingOnlyFetchMarkedItems;
        }
    }
}
