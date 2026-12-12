using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace OniExtract2024
{
    // Connection port types used by buildings. Serialised as the enum name string.
    // The indicator sprite for each type is exported to ui_image/ using the names:
    //   input / output             -> gas, liquid, solid conduit ports
    //   electrical_disconnected    -> power ports
    //   logicInput / logicOutput   -> logic ports
    //   logicResetUpdate           -> logic reset/update ports
    //   logic_ribbon_all_in / out  -> logic ribbon ports
    [JsonConverter(typeof(StringEnumConverter))]
    public enum ConnectionType
    {
        PowerInput,
        PowerOutput,
        GasInput,
        GasOutput,
        LiquidInput,
        LiquidOutput,
        SolidInput,
        SolidOutput,
        LogicInput,
        LogicOutput,
        LogicRibbonInput,
        LogicRibbonOutput,
        LogicReset,
        // Radbolt ports (Spaced Out). Not a pipe or wire network: the cell a radbolt enters
        // the building at, and the cell it leaves from. Drawn with
        // legend_high_energy_particles_input and legend_high_energy_particles_<direction>.
        HighEnergyParticleInput,
        HighEnergyParticleOutput,
    }

    // One entry per utility port on a building.
    // offset is a cell offset from the building's origin cell (bottom row, column floor((width-1)/2)), pre-rotation.
    public class OutUtilityPort
    {
        public BVector2 offset;
        public ConnectionType type;
        public bool isSecondary;
        // HighEnergyParticleOutput only, omitted otherwise: the EightDirection name (Up, UpLeft,
        // Left, DownLeft, Down, DownRight, Right, UpRight) the building fires radbolts in as
        // built, unrotated. The player can change it on the generators and the reflector; the
        // joint plate's turns with the building. Omitted when the building has no direction
        // of its own (the Radbolt Chamber), where the game draws the Up arrow.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string direction;

        public OutUtilityPort(CellOffset offset, ConnectionType type, bool isSecondary)
        {
            this.offset = new BVector2(offset);
            this.type = type;
            this.isSecondary = isSecondary;
        }
    }
}
