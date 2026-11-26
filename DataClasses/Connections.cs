using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ArcadiaAPI.DataClasses
{
    // Root myDeserializedClass = JsonConvert.DeserializeObject<List<Root>>(myJsonResponse);

    public class LabelChange
    {
        public string label { get; set; }
    }

    public class ConnectionEventArgs
    {
        public string ChannelGID;
        public string EndpointGID;
        public string JoinType;
        public DateTime JoinTime;
    }

    public class ConnectionLabelArgs
    {
        public string ChannelGID;
        public string OldLabel;
        public string NewLabel;
    }


    public class Channel
    {
        public int id { get; set; }
        public string gid { get; set; }
        public string label { get; set; }
        public string res { get; set; }
        public string type { get; set; }
        public bool helixnetEnabled { get; set; }
    }


    public class Connections
    {
        
        public class Events
        {
            public bool call { get; set; }
            public bool talk { get; set; }
            public bool control { get; set; }
        }

        public class Participant
        {
            public int id { get; set; }
            public string joinState { get; set; }
            public string label { get; set; }
            public string gid { get; set; }
            public string state { get; set; }
            public string type { get; set; }
            public Events events { get; set; }
        }

        public class Root
        {
            public int id { get; set; }
            public string label { get; set; }
            public List<Participant> participants { get; set; }
            public string type { get; set; }
            public Events events { get; set; }
            public bool helixNetEnabled { get; set; }
        }


    }
}
