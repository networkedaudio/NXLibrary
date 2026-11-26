using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArcadiaAPI.DataClasses
{
    public class Endpoints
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

        public class Aes67
        {
            public int deviceType { get; set; }
            public string dhcpMode { get; set; }
            public string interfaceType { get; set; }
            public string ipAddress { get; set; }
            public string subnetMask { get; set; }
            public string gateway { get; set; }
            public string macAddress { get; set; }
        }

        public class Association
        {
            public int dpId { get; set; }
            public string dpType { get; set; }
            public string dpGid { get; set; }
        }

        public class DefaultAssociation
        {
            public string gid { get; set; }
            public int dpId { get; set; }
            public string dpType { get; set; }
            public string identity { get; set; }
        }

        public class IpConflicts
        {
            public bool inError { get; set; }
        }

        public class Ivc
        {
            public int deviceType { get; set; }
            public string dhcpMode { get; set; }
            public string interfaceType { get; set; }
            public string ipAddress { get; set; }
            public string subnetMask { get; set; }
            public string gateway { get; set; }
            public string macAddress { get; set; }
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

        public class LiveStatus
        {
            public string gid { get; set; }
            public int condition { get; set; }
            public string internalStatus { get; set; }
            public string syncState { get; set; }
            public string dectstatus { get; set; }
            public string ivpStatus { get; set; }
            public WirelessStatus wirelessStatus { get; set; }
            public Network network { get; set; }
            public string aesState { get; set; }
            public bool connected { get; set; }
            public string radioVersion { get; set; }
            public string fpgaVersion { get; set; }
            public string frequencyType { get; set; }
            public PtpStats ptpStats { get; set; }
            public PtpStatus ptpStatus { get; set; }
            public IpConflicts ipConflicts { get; set; }
            public string status { get; set; }
            public List<AdditionalInfo> additionalInfo { get; set; }
            public int? antennaIndex { get; set; }
            public int? antennaSlot { get; set; }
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
        }

        public class Longevity
        {
            public int hours { get; set; }
            public int minutes { get; set; }
        }

        public class Network
        {
            public Ivc ivc { get; set; }
            public Aes67 aes67 { get; set; }
            public string ip { get; set; }
        }

        public class PtpStats
        {
            public long ofmRms { get; set; }
            public long ofmMax { get; set; }
            public long freqMean { get; set; }
            public long freqStddev { get; set; }
            public long delayMean { get; set; }
            public long delayStddev { get; set; }
        }

        public class PtpStatus
        {
            public string masterId { get; set; }
            public string localId { get; set; }
            public string roleStatus { get; set; }
            public string lockStatus { get; set; }
            public int masterPriority1 { get; set; }
            public int masterPriority2 { get; set; }
            public int localPriority1 { get; set; }
            public int localPriority2 { get; set; }
            public int meanPathDelay { get; set; }
            public int offsetFromMaster { get; set; }
        }

        public class Root
        {
            public string res { get; set; }
            public object id { get; set; }
            public string gid { get; set; }
            public int device_id { get; set; }
            public string label { get; set; }
            public string type { get; set; }
            public string subType { get; set; }
            public LiveStatus liveStatus { get; set; }
            public List<string> roleTypes { get; set; }
            public bool isGateway { get; set; }
            public Settings settings { get; set; }
            public string versionSW { get; set; }
            public bool updateRequired { get; set; }
            public string frequencyType { get; set; }
            public int? revision { get; set; }
        }

        public class Settings
        {
            public string transport { get; set; }
            public Network network { get; set; }
            public string hostname { get; set; }
            public string mdnsHostname { get; set; }
            public int modelNumber { get; set; }
            public int powerLevel { get; set; }
            public int? default_role { get; set; }
            public DefaultAssociation default_association { get; set; }
            public int? e1Index { get; set; }
            public int? e1TcvrIndex { get; set; }
            public int? syncOffset { get; set; }
        }

        public class WirelessStatus
        {
            public int wirelessRegion { get; set; }
            public int channel1 { get; set; }
            public int channel1_status { get; set; }
            public int channel2 { get; set; }
            public int channel2_status { get; set; }
            public int powerLevel { get; set; }
            public int deviceRegion { get; set; }
        }




    }
}