using Xunit;

namespace OniExtract2024.Core.Tests
{
    public class ReceptacleRulesTests
    {
        [Fact]
        public void For_FindsThePedestalRuleThroughTheTypeChain()
        {
            var rule = ReceptacleRules.For(new[] { "ModdedPedestal", "OrnamentReceptacle", "SingleEntityReceptacle" });

            Assert.NotNull(rule);
            Assert.Equal("PedestalDisplayable", rule.RequiredTag);
            Assert.Equal("Any", rule.Direction);
        }

        [Fact]
        public void For_HasNoRuleForPlotsOrIncubators()
        {
            Assert.Null(ReceptacleRules.For(new[] { "PlantablePlot", "SingleEntityReceptacle" }));
            Assert.Null(ReceptacleRules.For(new[] { "EggIncubator", "SingleEntityReceptacle" }));
        }

        [Theory]
        [InlineData("Top", false, "Top", true)]
        [InlineData("Top", false, "Bottom", false)]
        [InlineData("Top", true, "Bottom", true)]   // a rotatable farm tile turns with the building
        [InlineData("Any", false, "Side", true)]
        [InlineData("Bottom", false, null, true)]   // an egg has no direction
        public void DirectionAccepts_MirrorsIsValidEntity(string receptacle, bool rotatable, string entity, bool expected)
        {
            Assert.Equal(expected, ReceptacleRules.DirectionAccepts(receptacle, rotatable, entity));
        }
    }
}
