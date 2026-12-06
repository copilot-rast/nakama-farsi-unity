using FluentAssertions;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Assets;
using Xunit;

namespace PolicePatrol.Sdk.Tests
{
    public class AssetLayerBitsTests
    {
        [Theory]
        [InlineData("4294967295", -1)]
        [InlineData("-1", -1)]
        [InlineData("0", 0)]
        [InlineData("192", 192)]
        [InlineData("2147483648", int.MinValue)]
        [InlineData("-2147483648", int.MinValue)]
        public void ReadsSignedAndUnsignedMasks(string json, int want)
        {
            AssetLayerBits.Read(JToken.Parse(json)).Should().Be(want);
        }

        [Fact]
        public void ReadsStringAndNull()
        {
            AssetLayerBits.Read(new JValue("4294967295")).Should().Be(-1);
            AssetLayerBits.Read(JValue.CreateNull()).Should().Be(0);
        }
    }
}
