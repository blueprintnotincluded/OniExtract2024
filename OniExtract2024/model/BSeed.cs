using System.Collections.Generic;

namespace OniExtract2024
{
    public class BSeed
    {
        public string name;
        public string nameString;
        public BKprefabID kPrefabID;
        public HashSet<Tag> tags;
        public BVector2 kBoxCollider2D;
        public OutPickupable pickupable;
        public OutPrimaryElement primaryElement;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public OutPlantableSeed plantableSeed;
        public MutantPlant mutantPlant;

        public BSeed(string name, KPrefabID kPrefabID)
        {
            this.name = name;
            this.kPrefabID = new BKprefabID(kPrefabID);
            this.tags = kPrefabID.Tags;
        }

    }
}
