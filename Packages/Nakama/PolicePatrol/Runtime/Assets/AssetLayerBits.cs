using System.Globalization;
using Newtonsoft.Json.Linq;

namespace PolicePatrol.Sdk.Assets
{
    public static class AssetLayerBits
    {
        public static int Read(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
            {
                return 0;
            }

            var raw = token.Type == JTokenType.String
                ? long.Parse((string)token, NumberStyles.Integer, CultureInfo.InvariantCulture)
                : token.Value<long>();
            return unchecked((int)(uint)(raw & 0xFFFFFFFFL));
        }
    }
}
