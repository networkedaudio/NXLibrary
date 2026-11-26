using System.Text.Json.Serialization;

namespace ArcadiaAPI.DataClasses
{
    public class RenameLabel
    {
        public string label { get; set; }
        public string name { get; set; }
    }



    public class AlertEventArgs
    {
        public string EndpointGID;
        public DateTime AlertTime;
    }

    public class RoleSets
    {
        // Root myDeserializedClass = JsonConvert.DeserializeObject<List<Root>>(myJsonResponse);
        public class BFSII
        {
            public string gid { get; set; }
            public Data data { get; set; }
            public string res { get; set; }
            public Live live { get; set; }
        }

        public class BHBP
        {
            public string gid { get; set; }
            public Data data { get; set; }
            public string res { get; set; }
            public Live live { get; set; }
        }

        public class Data
        {
            public int id { get; set; }
            public string type { get; set; }
            public string label { get; set; }
            public Settings settings { get; set; }
            public bool addressable { get; set; }
            public List<string> auth { get; set; }
        }

        public class Live
        {
        }

        public class Root
        {
            public int id { get; set; }
            public string gid { get; set; }
            public string name { get; set; }
            public string label { get; set; }
            public bool addressable { get; set; }
            public Sessions sessions { get; set; }
            public string res { get; set; }
        }

        public class Sessions
        {
            [JsonPropertyName("S.NEP")]
            public SNEP SNEP { get; set; }

            [JsonPropertyName("B.HBP")]
            public BHBP BHBP { get; set; }

            [JsonPropertyName("B.FSII")]
            public BFSII BFSII { get; set; }
        }

        public class Settings
        {
            public int defaultRole { get; set; }
        }

        public class SNEP
        {
            public string gid { get; set; }
            public Data data { get; set; }
            public string res { get; set; }
            public Live live { get; set; }
        }


    }
}
