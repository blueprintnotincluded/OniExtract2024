using System.Collections.Generic;
using System.ComponentModel;
using Newtonsoft.Json;

namespace OniExtract2024
{
    // A SingleEntityReceptacle on a building: what can be put in it. Built by ReceptacleBuilder.
    public class OutReceptacle
    {
        // The receptacle class: PlantablePlot, EggIncubator, OrnamentReceptacle, ...
        public string type;
        // possibleDepositObjectTags: an entity needs one of these to be offered at all.
        public List<string> depositTags;
        // ReceptacleDirection name (Top, Side, Bottom, Any) on an unrotated building.
        public string direction;
        // A rotatable receptacle skips the direction test: a farm tile's direction turns with it.
        public bool rotatable;
        // A tag every accepted entity must also carry (pedestals: PedestalDisplayable).
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string requiredTag;
        // Natural Construction: a plant planted here is set free as a wild plant and the planter
        // turns back into natural tile (MakePlantedPlantWild).
        [DefaultValue(false)]
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool plantedWild;
        // Every prefab id the side screen would offer, sorted (undiscovered ones included).
        public List<string> acceptedEntities;
    }
}
