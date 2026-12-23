using AwqatSalaat.Helpers;
using Xunit;

namespace AwqatSalaat.Settings.Tests
{
    public class DecimalParserTests
    {
        [Theory]
        [InlineData("41.0082", true, 41.0082)]
        [InlineData("41,0082", true, 41.0082)] // the usual form in Turkish
        [InlineData("-3,5", true, -3.5)]
        [InlineData(" 12 ", true, 12)]
        [InlineData("", false, 0)]
        [InlineData(null, false, 0)]
        [InlineData("north", false, 0)]
        [InlineData("999999999999999999999999999999999", false, 0)] // too big for a decimal
        public void Coordinates_AreReadWithADotOrAComma(string text, bool valid, double expected)
        {
            Assert.Equal(valid, DecimalParser.TryParse(text, out var number));
            Assert.Equal((decimal)expected, number);
        }
    }
}
