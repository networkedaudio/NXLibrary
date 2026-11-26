using System.Text.Json.Serialization;

namespace ArcadiaAPI.DataClasses
{
    public class InputLevel
    {
        public int inputGain { get; set; }
        public string res { get; set; }
    }

    public class OutputLevel
    {
        public int outputGain { get; set; }
        public string res { get; set; }
    }

    public class Ports
    {
        // Root myDeserializedClass = JsonConvert.DeserializeObject<List<Root>>(myJsonResponse);

       
    public class _1
        {
            public string res { get; set; }
            public string type { get; set; }
            public int connectionState { get; set; }
        }

        public class LiveStatus
        {
            public bool pending { get; set; }
            public bool? online { get; set; }
            public string subscriptionStatus { get; set; }
            public bool? error { get; set; }
            public string statusDesc { get; set; }
        }

        public class PortConnections
        {
            [JsonPropertyName("1")]
            public _1 _1 { get; set; }
        }

        public class PortSettings
        {
            public bool termination { get; set; }
            public int inputGain { get; set; }
            public int outputGain { get; set; }
            public bool callSignal { get; set; }
            public string pinout { get; set; }
            public Serial serial { get; set; }
            public SplitLabel splitLabel { get; set; }
            public Vox vox { get; set; }
            public int? associatedDanteChannel { get; set; }
            public string? associatedEndpoint { get; set; }
            public Authentication? authentication { get; set; }
        }

        public class Authentication
        {
            public string? username { get; set; }
        }

        public class Root
        {
            public string port_label { get; set; }
            public int port_id { get; set; }
            public string gid { get; set; }
            public string res { get; set; }
            public int? device_id { get; set; }
            public int port_userId { get; set; }
            public int port_hwIndex { get; set; }
            public PortConnections port_connections { get; set; }
            public PortSettings port_settings { get; set; }
            public int audioInterface_id_AudioInterface { get; set; }
            public string audioInterfaceType_shortName { get; set; }
            public string audioInterfaceType_longName { get; set; }
            public LiveStatus liveStatus { get; set; }
            public int port_dver { get; set; }
            public string port_desc { get; set; }
            public string port_config_type { get; set; }
        }

        public class Serial
        {
            public string state { get; set; }
            public int baudRate { get; set; }
            public int data { get; set; }
            public int parity { get; set; }
            public int stop { get; set; }
            public string flowControl { get; set; }
            public string framingType { get; set; }
        }

        public class SplitLabel
        {
            public int otherPortId { get; set; }
            public string direction { get; set; }
        }

        public class Vox
        {
            public string state { get; set; }
            public int threshold { get; set; }
            public int delay { get; set; }
            public List<object> events { get; set; }
        }


    }
}
