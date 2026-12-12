using Xunit;

namespace OniExtract2024.Core.Tests
{
    public class RadboltDirectionTests
    {
        [Theory]
        // The Radbolt Joint Plate: in at (1,0), out at (0,0).
        [InlineData(1, 0, 0, 0, "Left")]
        [InlineData(0, 0, 1, 0, "Right")]
        [InlineData(0, 0, 0, 1, "Up")]
        [InlineData(0, 1, 0, 0, "Down")]
        [InlineData(0, 0, 1, 1, "UpRight")]
        [InlineData(0, 0, -1, 1, "UpLeft")]
        [InlineData(0, 0, 1, -1, "DownRight")]
        [InlineData(0, 0, -1, -1, "DownLeft")]
        // Distance does not matter, only the heading.
        [InlineData(0, 0, -3, 0, "Left")]
        public void ThroughNamesTheHeadingFromInputToOutput(int ix, int iy, int ox, int oy, string expected)
        {
            Assert.Equal(expected, RadboltDirection.Through(ix, iy, ox, oy));
        }

        [Fact]
        public void ThroughIsNullWhenBothPortsShareACell()
        {
            Assert.Null(RadboltDirection.Through(2, 1, 2, 1));
        }
    }
}
