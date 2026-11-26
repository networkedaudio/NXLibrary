using ArcadiaAPI.CurrentState;
using ArcadiaAPI.DataFormats;
using ArcadiaAPI.DataClasses;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArcadiaAPI.Connection;

namespace ArcadiaAPI
{
    public class KeySets
    {
        public static async Task UpdateAsync(CancellationToken cancellationToken = default)
        {
            var response = await ArcadiaConnection.Get("api/2/keysets", cancellationToken);
            ProcessLiveUpdate(response.Content!);
        }

        internal static void ProcessLiveUpdate(string json)
        {
            var roles = JsonSerializer.Deserialize<List<DataClasses.Keysets.Root>>(json)
                ?? throw new JsonException("Expected a keysets array.");
            if (roles.Any(r => r.label == null || r.settings == null))
                throw new JsonException("Every keyset requires a label and settings.");
            using var document = JsonDocument.Parse(json);
            for (var index = 0; index < roles.Count; index++)
                roles[index].OutboundSettings = document.RootElement[index].GetProperty("settings").Clone();
            foreach (var role in roles)
            {
                var gid = State.RoleGIDtoKeysetID.FirstOrDefault(pair => pair.Value == role.id).Key ?? "";
                if (State.RoleIDToSettings.TryGetValue(role.id, out var previous))
                {
                    if (previous.portInputGain.HasValue && role.settings.portInputGain.HasValue &&
                        previous.portInputGain != role.settings.portInputGain)
                        SendLevelUpdate(gid, Enums.InputOutput.Input, role.settings.portInputGain.Value);
                    if (previous.portOutputGain.HasValue && role.settings.portOutputGain.HasValue &&
                        previous.portOutputGain != role.settings.portOutputGain)
                        SendLevelUpdate(gid, Enums.InputOutput.Output, role.settings.portOutputGain.Value);
                    var previousType = State.RoleIDToRole.TryGetValue(role.id, out var previousRole) ? previousRole.type : role.type;
                    var before = ReplyTarget(previousType, previous, gid);
                    var after = ReplyTarget(role.type, role.settings, gid);
                    if (before != after)
                        ArcadiaConnection.LiveKeysetEvents.OnReplyKeyChanged(new KeysetEventArgs
                        { EventTime = DateTime.Now, RoleGID = gid, EndpointGID = after });
                }
            }
            State.Reconcile(State.RoleIDToRole, roles.Select(r => KeyValuePair.Create(r.id, r)));
            State.Reconcile(State.RoleIDToSettings, roles.Select(r => KeyValuePair.Create(r.id, r.settings)));
            State.Reconcile(State.RoleLabelToKeysetID, roles.GroupBy(r => r.label.Replace(" ", ""))
                .Select(g => KeyValuePair.Create(g.Key, g.Last().id)));
        }

        // keysetsRoute.ts KEY_RULES_BY_KEYSET_TYPE gives only FSII-BP a fixed reply slot (index 4);
        // every other keyset type marks reply keys solely through isReplyKey.
        internal static bool IsReplyKey(string? keysetType, DataClasses.Keysets.Keyset key) =>
            key.isReplyKey == true || (keysetType == "FSII-BP" && key.keysetIndex == 4);

        private static string ReplyTarget(string? keysetType, DataClasses.Keysets.Settings settings, string gid)
        {
            if (string.IsNullOrEmpty(gid)) return "";
            return settings.keysets?.Any(k => IsReplyKey(keysetType, k) && k.activationState != "none" &&
                k.entities?.Count == 1 && k.entities[0].gid == gid) == true ? gid : "";
        }

        private static void SendLevelUpdate(string gid, Enums.InputOutput direction, int level) =>
            ArcadiaConnection.LivePortEvents.OnLevelChanged(new LevelEventArgs
            { Direction = direction, EventTime = DateTime.Now, NewLevel = level, RoleGID = gid });

        internal static async Task ResetRoleAsync(int roleID)
        {
            if (roleID <= 0) throw new ArgumentOutOfRangeException(nameof(roleID));
            // Firmware init.ts registers POST /api/2/keysets/:roleId/reset; the schema requires an empty object.
            await ArcadiaConnection.Post("api/2/keysets/" + roleID + "/reset", new { });
        }

        public static async Task ModifyKeys(int roleID, int keyPosition, Keysets.Entity? entity, Enums.TalkTypes talkType)
        {
            if (roleID <= 0) throw new ArgumentOutOfRangeException(nameof(roleID));
            if (!Enum.IsDefined(talkType)) throw new ArgumentOutOfRangeException(nameof(talkType));
            if (!State.RoleIDToRole.TryGetValue(roleID, out var role))
                throw new KeyNotFoundException($"Unknown keyset ID: {roleID}.");
            var copy = new KeyEntities(role);
            if (keyPosition < 0 || copy.root.settings?.keysets == null || keyPosition >= copy.root.settings.keysets.Count)
                throw new ArgumentOutOfRangeException(nameof(keyPosition));
            if (entity != null && (string.IsNullOrWhiteSpace(entity.res) || string.IsNullOrWhiteSpace(entity.gid) ||
                !Enum.IsDefined(typeof(Enums.EntityType), entity.type)))
                throw new ArgumentException("A key destination requires a resource, GID and supported type.", nameof(entity));
            var key = copy.root.settings.keysets[keyPosition];
            key.activationState = talkType.ToString();
            key.isCallKey = false;
            key.isReplyKey = false;
            key.entities = entity == null ? new() : new()
            { JsonSerializer.Deserialize<Keysets.Entity>(JsonSerializer.Serialize(entity))! };
            object outbound = copy.root;
            if (role.OutboundSettings.HasValue)
            {
                // Preserve property presence too: emitting model defaults for absent firmware fields fails its schema.
                var settings = JsonNode.Parse(role.OutboundSettings.Value.GetRawText())!.AsObject();
                var destination = settings["keysets"]![keyPosition]!.AsObject();
                destination["activationState"] = key.activationState;
                destination["isCallKey"] = key.isCallKey;
                destination["isReplyKey"] = key.isReplyKey;
                destination["entities"] = entity == null ? new JsonArray() :
                    new JsonArray(JsonSerializer.SerializeToNode(entity));
                outbound = new JsonObject { ["type"] = role.type, ["settings"] = settings };
            }
            await ArcadiaConnection.Put("api/2/keysets/" + roleID, outbound);
        }

        public static async Task SetInputLevel(int roleID, PortInput portInput)
        {
            if (roleID <= 0) throw new ArgumentOutOfRangeException(nameof(roleID));
            ArgumentNullException.ThrowIfNull(portInput);
            if (portInput.settings == null || string.IsNullOrWhiteSpace(portInput.type))
                throw new ArgumentException("Type and input settings are required.", nameof(portInput));
            await ArcadiaConnection.Put("api/2/keysets/" + roleID, portInput);
        }

        public static async Task SetOutputLevel(int roleID, PortOutput portOutput)
        {
            if (roleID <= 0) throw new ArgumentOutOfRangeException(nameof(roleID));
            ArgumentNullException.ThrowIfNull(portOutput);
            if (portOutput.settings == null || string.IsNullOrWhiteSpace(portOutput.type))
                throw new ArgumentException("Type and output settings are required.", nameof(portOutput));
            await ArcadiaConnection.Put("api/2/keysets/" + roleID, portOutput);
        }

        public static int[] GetAvailableKeys(int roleHWID, bool avoidReplyKey)
        {
            if (!State.RoleIDToSettings.TryGetValue(roleHWID, out var settings)) return Array.Empty<int>();
            var keysetType = State.RoleIDToRole.TryGetValue(roleHWID, out var role) ? role.type : null;
            return (settings.keysets ?? new()).Select((key, index) => (key, index))
                .Where(x => (!avoidReplyKey || !IsReplyKey(keysetType, x.key)) &&
                    (x.key.entities == null || x.key.entities.Count == 0)).Select(x => x.index).ToArray();
        }

        public static List<int> FindLocationOfKey(string channelGID, int roleHWID)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(channelGID);
            if (!State.RoleIDToSettings.TryGetValue(roleHWID, out var settings)) return new();
            return (settings.keysets ?? new()).Select((key, index) => (key, index))
                .Where(x => x.key.entities?.Any(e => e.gid == channelGID) == true).Select(x => x.index).ToList();
        }
    }
}
