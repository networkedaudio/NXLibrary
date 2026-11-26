using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArcadiaAPI.DataClasses
{
    internal class EndpointLiveStatus
    {
        // Root myDeserializedClass = JsonConvert.DeserializeObject<List<Root>>(myJsonResponse);
        public class _0
        {
            public int keysetIndex { get; set; }
            public string currentState { get; set; }
            public int volume { get; set; }
        }

        public class _1
        {
            public int keysetIndex { get; set; }
            public string currentState { get; set; }
            public int volume { get; set; }
        }

        public class _2
        {
            public int keysetIndex { get; set; }
            public string currentState { get; set; }
            public int volume { get; set; }
        }

        public class _3
        {
            public int keysetIndex { get; set; }
            public string currentState { get; set; }
            public int volume { get; set; }
        }

        public class _4
        {
            public int keysetIndex { get; set; }
            public string currentState { get; set; }
            public int volume { get; set; }
        }

        public class AdditionalInfo
        {
            public int code { get; set; }
            public string status { get; set; }
            public string codeText { get; set; }
        }

        public class Association
        {
            public int dpId { get; set; }
            public string dpType { get; set; }
            public string dpGid { get; set; }
        }

        public class KeyState
        {
            [JsonPropertyName("0")]
            public _0 _0 { get; set; }

            [JsonPropertyName("1")]
            public _1 _1 { get; set; }

            [JsonPropertyName("2")]
            public _2 _2 { get; set; }

            [JsonPropertyName("3")]
            public _3 _3 { get; set; }

            [JsonPropertyName("4")]
            public _4 _4 { get; set; }
        }

        public class Longevity
        {
            public int hours { get; set; }
            public int minutes { get; set; }
        }

        public class Root
        {
            public int endpointId { get; set; }
            public string path { get; set; }
            public JsonElement value { get; set; }
        }

        public class Value
        {
            public string gid { get; set; }
            public int? antennaIndex { get; set; }
            public int? antennaSlot { get; set; }
            public string internalStatus { get; set; }
            public string session { get; set; }
            public string sessionRes { get; set; }
            public Association association { get; set; }
            public KeyState keyState { get; set; }
            public string batteryType { get; set; }
            public int? batteryLevel { get; set; }
            public int? batteryStatus { get; set; }
            public int? rssi { get; set; }
            public int? linkQuality { get; set; }
            public int? frameErrorRate { get; set; }
            public Longevity longevity { get; set; }
            public string status { get; set; }
            public List<AdditionalInfo> additionalInfo { get; set; }
        }




    }
}
