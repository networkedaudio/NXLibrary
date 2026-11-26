using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ArcadiaAPI.DataClasses
{
    public class ChannelChanges
    {
        public Root root;
        public ChannelChanges(string memberGID, string channelGID, string channelType, int channelID)
        {
            Dest dest = new Dest();
            dest.gid = channelGID;
            dest.id = channelID;
            dest.type = channelType;

            root = new Root();
            root.dest = dest;
            root.gid = memberGID;
            root.target = "/api/1/connections/" + channelID;
        }

        public class Dest
        {
            public string gid { get; set; }
            public int id { get; set; }
            public string type { get; set; }
        }

        public class Root
        {
            public string target { get; set; }
            public string gid { get; set; }
            public Dest dest { get; set; }
        }

        // leave: {"target":"/api/1/connections/1","gid":"3.06.ff0809fd.0003.0002","dest":{"gid":"3.20.WBmW32SK.0000.0001","id":1,"type":"partyline"}}
        // http://10.8.91.60/api/1/devices/1/interfaces/3/ports/66306/leave
        // join:  {"target":"/api/1/connections/1","gid":"3.06.ff0809fd.0003.0002","dest":{"gid":"3.20.WBmW32SK.0000.0001","id":1,"type":"partyline"}}
        // http://10.8.91.60/api/1/devices/1/interfaces/3/ports/66306/join
    }
}
