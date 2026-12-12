using System.Collections.Generic;
using System.Linq;

namespace OniExtract2024
{
    /// <summary>
    /// A filter a receptacle class adds to itself only when it spawns, out of reach of the
    /// export, which reads the BuildingComplete prefab: copied here from the game's source.
    /// </summary>
    public sealed class ReceptacleSpawnRule
    {
        /// <summary>The receptacle class (or a base class) that adds the rule, by simple name.</summary>
        public string TypeName { get; }

        /// <summary>A tag every accepted entity must carry; null for none.</summary>
        public string RequiredTag { get; }

        /// <summary>The <c>ReceptacleDirection</c> name it sets; null to keep the prefab's.</summary>
        public string Direction { get; }

        public ReceptacleSpawnRule(string typeName, string requiredTag, string direction)
        {
            TypeName = typeName;
            RequiredTag = requiredTag;
            Direction = direction;
        }
    }

    /// <summary>
    /// How a <c>SingleEntityReceptacle</c> (farm tiles, planters, incubators, pedestals) decides
    /// what it accepts, as far as that is not read from the game: the rules added at spawn and the
    /// direction test of <c>SingleEntityReceptacle.IsValidEntity</c>.
    /// </summary>
    public static class ReceptacleRules
    {
        public const string Any = "Any";

        /// <summary>
        /// <c>OrnamentReceptacle.OnSpawn</c> (pedestals, shelves) sets direction Any and accepts
        /// only <c>PedestalDisplayable</c> entities (U60, checked 2026-12-11).
        /// </summary>
        public static readonly IReadOnlyList<ReceptacleSpawnRule> SpawnRules = new[]
        {
            new ReceptacleSpawnRule("OrnamentReceptacle", "PedestalDisplayable", Any),
        };

        /// <summary>The spawn rule for the first class in <paramref name="typeChain"/> that has one.</summary>
        public static ReceptacleSpawnRule For(IEnumerable<string> typeChain)
        {
            foreach (string type in typeChain)
            {
                var rule = SpawnRules.FirstOrDefault(r => r.TypeName == type);
                if (rule != null)
                    return rule;
            }
            return null;
        }

        /// <summary>
        /// The direction test of <c>SingleEntityReceptacle.IsValidEntity</c>: an entity fits when
        /// the receptacle accepts any direction, or can be rotated (a farm tile turns its
        /// direction with the building), or the entity has no direction, or the two match.
        /// </summary>
        public static bool DirectionAccepts(string receptacleDirection, bool rotatable, string entityDirection)
        {
            return receptacleDirection == Any || rotatable || entityDirection == null
                || entityDirection == receptacleDirection;
        }
    }
}
