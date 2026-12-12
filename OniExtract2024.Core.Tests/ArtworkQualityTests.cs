using Xunit;

namespace OniExtract2024.Core.Tests
{
    public class ArtworkQualityTests
    {
        [Theory]
        [InlineData("LookingUgly", "Bad")]
        [InlineData("LookingOkay", "Okay")]
        [InlineData("LookingGreat", "Great")]
        [InlineData("AwaitingArting", null)]
        [InlineData(null, null)]
        public void ForStatus_NamesTheThreeLooks(string status, string quality)
        {
            Assert.Equal(quality, ArtworkQuality.ForStatus(status));
        }
    }
}
