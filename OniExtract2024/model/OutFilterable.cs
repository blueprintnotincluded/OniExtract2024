using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace OniExtract2024
{
    // An element filter (buildingData.Filterable.SelectedTag): filters, element sensors,
    // rocket interior output ports, dev pumps. elementState is the phase its picker offers.
    public class OutFilterable
    {
        // Filterable.filterElementState as its config assigns it ("Gas", "Liquid", "Solid";
        // "None" only if a config leaves it unset). DevPump sets it in OnSpawn from its
        // elementState field, which is read instead.
        [JsonConverter(typeof(StringEnumConverter))]
        public Filterable.ElementState elementState;
        // A freshly built building's selected tag ("Void" until the player picks one).
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string defaultSelectedTag;
    }
}
