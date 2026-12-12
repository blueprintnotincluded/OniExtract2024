using Newtonsoft.Json;

namespace OniExtract2024
{
    // PlantableSeed on a seed: the plant it grows into and how it must be planted.
    public class OutPlantableSeed
    {
        // Prefab id of the plant (entities.json).
        public string plantId;
        // Prefab id of the plant's placement preview.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string previewId;
        // ReceptacleDirection name: Top grows up from a floor, Bottom hangs from a ceiling, Side
        // from a wall. A receptacle offers the seed only when its direction allows this one.
        public string direction;
        // The element tag the cell must be for the seed to plant itself (a self-planting seed
        // in the wild); omitted when any natural ground will do.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string replantGroundTag;
        // Needs a backwall behind its cell to plant (Prehistoric Planet corals and urchins).
        public bool requireBackWallPlantable;

        public OutPlantableSeed(PlantableSeed seed)
        {
            plantId = seed.PlantID.IsValid ? seed.PlantID.Name : null;
            previewId = seed.PreviewID.IsValid ? seed.PreviewID.Name : null;
            direction = seed.direction.ToString();
            replantGroundTag = seed.replantGroundTag.IsValid ? seed.replantGroundTag.Name : null;
            requireBackWallPlantable = seed.requireBackWallPlantable;
        }
    }
}
