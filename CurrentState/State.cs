using System.Collections.Concurrent;
using System.Text.Json;


namespace ArcadiaAPI.CurrentState
{
    public class State
    {
        public static ConcurrentDictionary<int, string> ChannelIDToName = new ConcurrentDictionary<int, string>();
        public static ConcurrentDictionary<int, DataClasses.Channel> ChannelIDToChannel = new ConcurrentDictionary<int, DataClasses.Channel>();
        public static ConcurrentDictionary<string, string> PortGIDToLabel = new ConcurrentDictionary<string, string>();
        public static ConcurrentDictionary<string, DataClasses.Ports.Root> PortGIDToPort = new();
        public static ConcurrentDictionary<string, JsonElement> EndpointGIDToJson = new();
        public static ConcurrentDictionary<string, bool> BeltpackLicensed = new();
        public static ConcurrentDictionary<string, int> PortGIDToID = new ConcurrentDictionary<string, int>();
        public static ConcurrentDictionary<string, string> RoleGIDToLabel = new ConcurrentDictionary<string, string>();
        public static ConcurrentDictionary<int, DataClasses.Keysets.Root> RoleIDToRole = new ConcurrentDictionary<int, DataClasses.Keysets.Root>();
        public static ConcurrentDictionary<string, int> RoleLabelToRoleID = new ConcurrentDictionary<string,int>();
        public static ConcurrentDictionary<string, DataClasses.Endpoints.Root> EndpointGIDToSettings = new ConcurrentDictionary<string, DataClasses.Endpoints.Root>();

        public static ConcurrentDictionary<string, bool> BeltpackStatus = new ConcurrentDictionary<string, bool>();

        public static ConcurrentDictionary<string, string> EndpointGIDToBeltpackID = new ConcurrentDictionary<string, string>();
        public static ConcurrentDictionary<string, string> EndpointGIDToLabel = new ConcurrentDictionary<string, string>();
        
        public static ConcurrentDictionary<string, string> PortLabelToGID = new ConcurrentDictionary<string, string>();

        public static ConcurrentDictionary<int, DataClasses.Ports.Root> PortDeviceIDToPortSettings = new ConcurrentDictionary<int, DataClasses.Ports.Root>();
        public static ConcurrentDictionary<string, string> OperatorPorts = new ConcurrentDictionary<string, string>();
        public static ConcurrentDictionary<string, string> BeltpackGIDToLabel = new ConcurrentDictionary<string, string>();
        public static ConcurrentDictionary<string, DataClasses.RoleSets.Root> RoleGIDToRole = new ConcurrentDictionary<string, DataClasses.RoleSets.Root>();
      
        public static ConcurrentDictionary<int, DataClasses.Connections.Root> LiveChannels = new ConcurrentDictionary<int, DataClasses.Connections.Root>();

        public static ConcurrentDictionary<string, DataFormats.WirelessHealth> BeltpackHealth = new ConcurrentDictionary<string, DataFormats.WirelessHealth>();
        public static ConcurrentDictionary<int, DataClasses.Keysets.Settings> RoleIDToSettings = new ConcurrentDictionary<int, DataClasses.Keysets.Settings>();


        public static ConcurrentDictionary<string, int> RoleGIDtoKeysetID = new ConcurrentDictionary<string, int>();

        public static ConcurrentDictionary<string, int> RoleLabelToKeysetID = new ConcurrentDictionary<string, int>();
        public static ConcurrentDictionary<string, int> RoleGIDToHWID = new ConcurrentDictionary<string, int>();

        // Refresh existing dictionary instances so consumers do not retain stale references.
        internal static void Reconcile<TKey, TValue>(ConcurrentDictionary<TKey, TValue> destination,
            IEnumerable<KeyValuePair<TKey, TValue>> snapshot) where TKey : notnull
        {
            var values = snapshot.ToDictionary(pair => pair.Key, pair => pair.Value);
            foreach (var key in destination.Keys)
                if (!values.ContainsKey(key)) destination.TryRemove(key, out _);
            foreach (var pair in values) destination[pair.Key] = pair.Value;
        }

        public static void Clear()
        {
            ChannelIDToName.Clear();
            ChannelIDToChannel.Clear();
            PortGIDToLabel.Clear();
            PortGIDToPort.Clear();
            EndpointGIDToJson.Clear();
            BeltpackLicensed.Clear();
            PortGIDToID.Clear();
            RoleGIDToLabel.Clear();
            RoleIDToRole.Clear();
            RoleLabelToRoleID.Clear();
            EndpointGIDToSettings.Clear();
            BeltpackStatus.Clear();
            EndpointGIDToBeltpackID.Clear();
            EndpointGIDToLabel.Clear();
            PortLabelToGID.Clear();
            PortDeviceIDToPortSettings.Clear();
            OperatorPorts.Clear();
            BeltpackGIDToLabel.Clear();
            RoleGIDToRole.Clear();
            LiveChannels.Clear();
            BeltpackHealth.Clear();
            RoleIDToSettings.Clear();
            RoleGIDtoKeysetID.Clear();
            RoleLabelToKeysetID.Clear();
            RoleGIDToHWID.Clear();
        }
    }
}
