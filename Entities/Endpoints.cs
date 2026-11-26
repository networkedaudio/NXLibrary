using ArcadiaAPI.CurrentState;
using ArcadiaAPI.DataFormats;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArcadiaAPI
{
    public class Endpoints
    {
        public static async Task UpdateAsync(CancellationToken cancellationToken = default)
        {
            var response = await Connection.ArcadiaConnection.Get("api/2/devices/endpoints", cancellationToken);
            ProcessLiveUpdate(response.Content!);
        }

        internal static void ProcessLiveUpdate(string json)
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new JsonException("Expected an endpoints snapshot array.");
            var snapshot = document.RootElement.EnumerateArray().Select(endpoint =>
            {
                if (!endpoint.TryGetProperty("gid", out var gid) || string.IsNullOrWhiteSpace(gid.GetString()))
                    throw new JsonException("Every endpoint requires a GID.");
                return KeyValuePair.Create(gid.GetString()!, endpoint.Clone());
            }).ToArray();
            // Deserialize the complete batch before replacing the cache.
            foreach (var pair in snapshot) Deserialize(pair.Value);
            if (snapshot.Select(p => p.Key).Distinct().Count() != snapshot.Length)
                throw new JsonException("Duplicate endpoint GIDs in snapshot.");
            // A snapshot is a fresh observation of every endpoint's live status, even when values repeat.
            Commit(snapshot.ToDictionary(p => p.Key, p => p.Value), snapshot.Select(p => p.Key).ToHashSet());
        }

        internal static void EndpointLiveUpdate(string jsonUpdate)
        {
            using var document = JsonDocument.Parse(jsonUpdate);
            ApplyEndpointUpdates(document.RootElement);
        }

        // Callers pass the first Socket.IO argument, not the outer argument envelope.
        // A bundle is validated against a working copy, then committed only if every item succeeds.
        internal static void ApplyEndpointUpdates(JsonElement updates)
        {
            var working = new Dictionary<string, JsonElement>(State.EndpointGIDToJson);
            var observed = new HashSet<string>();
            if (updates.ValueKind == JsonValueKind.Array)
            {
                var index = 0;
                foreach (var update in updates.EnumerateArray())
                {
                    try { ApplyEndpointUpdate(working, update, observed); }
                    catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
                    {
                        throw new JsonException($"Endpoint update bundle item {index} is invalid; no updates were applied. {ex.Message}", ex);
                    }
                    index++;
                }
            }
            else ApplyEndpointUpdate(working, updates, observed);
            Commit(working, observed);
        }

        private static void ApplyEndpointUpdate(Dictionary<string, JsonElement> working, JsonElement updates, HashSet<string> observed)
        {
            if (updates.ValueKind != JsonValueKind.Object)
                throw new JsonException("An endpoint update must be an object or a bundled array.");
            if (!updates.TryGetProperty("value", out var value))
                throw new JsonException("An endpoint update requires a value.");
            var path = "";
            if (updates.TryGetProperty("path", out var pathElement))
            {
                if (pathElement.ValueKind != JsonValueKind.String) throw new JsonException("An endpoint update path must be a string.");
                path = pathElement.GetString()!;
            }
            var id = updates.TryGetProperty("endpointId", out var idElement) ? Identity(idElement) : null;
            string? gid = null;
            if (updates.TryGetProperty("gid", out var gidElement)) gid = gidElement.GetString();
            if (gid == null && id != null)
                gid = working.FirstOrDefault(pair =>
                    pair.Value.TryGetProperty("id", out var cachedId) && Identity(cachedId) == id).Key;
            // value.gid names the endpoint only when value is the endpoint itself (or its full liveStatus);
            // nested subtrees such as settings.default_association carry foreign (role/channel) GIDs.
            var normalized = path.Replace("[", ".").Replace("]", "").Replace('/', '.').Trim('.');
            if (gid == null && (normalized.Length == 0 || normalized == "liveStatus") &&
                value.ValueKind == JsonValueKind.Object && value.TryGetProperty("gid", out gidElement) &&
                gidElement.ValueKind == JsonValueKind.String)
                gid = gidElement.GetString();
            if (gid == null) throw new KeyNotFoundException($"No cached endpoint for update ID {id ?? "(missing)"}.");

            var cachedId = idElement.ValueKind == JsonValueKind.Undefined ? null : JsonNode.Parse(idElement.GetRawText());
            JsonNode endpoint = working.TryGetValue(gid, out var previous)
                ? JsonNode.Parse(previous.GetRawText())!
                : new JsonObject { ["gid"] = gid, ["id"] = cachedId };
            var incoming = JsonNode.Parse(value.GetRawText());
            var parts = path.Replace("[", ".").Replace("]", "").Replace('/', '.').Split('.', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                // Firmware always sends a path; a path-less object is treated as the complete endpoint.
                if (incoming is not JsonObject replacement) throw new JsonException("A root endpoint update requires an object.");
                replacement["gid"] ??= gid;
                if (!replacement.ContainsKey("id")) replacement["id"] = endpoint["id"]?.DeepClone();
                endpoint = replacement;
            }
            else
                SetPath(endpoint, parts, 0, incoming);
            var updated = JsonSerializer.SerializeToElement(endpoint);
            var settings = Deserialize(updated);
            if (string.IsNullOrWhiteSpace(settings.gid)) throw new JsonException("An endpoint update cannot remove its GID.");
            working.Remove(gid);
            working[settings.gid] = updated;
            // Only liveStatus carries RF/battery/presence observations; label/settings patches do not.
            var observes = parts.Length == 0 ? value.TryGetProperty("liveStatus", out _) : parts[0] == "liveStatus";
            if (observes) observed.Add(settings.gid);
            else if (observed.Remove(gid)) observed.Add(settings.gid);
        }

        internal static void RemoveEndpoints(JsonElement removed)
        {
            var working = new Dictionary<string, JsonElement>(State.EndpointGIDToJson);
            RemoveEndpoints(working, removed);
            Commit(working, new HashSet<string>());
        }

        private static void RemoveEndpoints(Dictionary<string, JsonElement> working, JsonElement removed)
        {
            if (removed.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in removed.EnumerateArray()) RemoveEndpoints(working, item);
                return;
            }
            if (removed.ValueKind == JsonValueKind.Object && removed.TryGetProperty("gids", out var gids))
            {
                if (gids.ValueKind != JsonValueKind.Array) throw new JsonException("EndpointRemoved.gids must be an array.");
                foreach (var gid in gids.EnumerateArray()) RemoveEndpoints(working, gid);
                return;
            }
            string? key = null;
            string? id = null;
            if (removed.ValueKind == JsonValueKind.String) key = removed.GetString();
            else if (removed.ValueKind == JsonValueKind.Number) id = Identity(removed);
            else if (removed.ValueKind == JsonValueKind.Object)
            {
                if (removed.TryGetProperty("gid", out var gid))
                {
                    if (gid.ValueKind != JsonValueKind.String) throw new JsonException("An endpoint removal GID must be a string.");
                    key = gid.GetString();
                }
                if (removed.TryGetProperty("endpointId", out var endpointId) || removed.TryGetProperty("id", out endpointId))
                    id = Identity(endpointId);
            }
            else throw new JsonException("An endpoint removal requires GIDs or endpoint IDs.");
            if (string.IsNullOrWhiteSpace(key) && id == null)
                throw new JsonException("An endpoint removal requires a GID or endpoint ID.");
            if (string.IsNullOrWhiteSpace(key))
                key = working.FirstOrDefault(pair => pair.Value.TryGetProperty("id", out var endpointId) && Identity(endpointId) == id).Key;
            // Unknown removals are idempotent: the endpoint is already absent from the cache.
            if (key != null) working.Remove(key);
        }

        private static void Commit(Dictionary<string, JsonElement> working, IReadOnlySet<string> observed)
        {
            var previous = new Dictionary<string, JsonElement>(State.EndpointGIDToJson);
            State.Reconcile(State.EndpointGIDToJson, working);
            RebuildDerivedState(previous, observed);
        }

        private static string? Identity(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => throw new JsonException("Endpoint IDs must be strings or numbers.")
        };

        // Mirrors ccm_ui CollectionUtil.setPropertyByPath: missing or scalar intermediates become objects, and the
        // leaf becomes exactly the incoming value (compareObjectsJustUpdateChanges deletes omitted properties and
        // truncates arrays). Siblings outside the path are untouched.
        private static void SetPath(JsonNode node, string[] parts, int index, JsonNode? value)
        {
            var part = parts[index];
            var last = index == parts.Length - 1;
            if (node is JsonObject obj)
            {
                if (last) obj[part] = value;
                else
                {
                    if (obj[part] is not JsonObject and not JsonArray) obj[part] = new JsonObject();
                    SetPath(obj[part]!, parts, index + 1, value);
                }
            }
            else if (node is JsonArray array && int.TryParse(part, out var position) && position >= 0 && position < array.Count)
            {
                if (last) array[position] = value;
                else
                {
                    if (array[position] is not JsonObject and not JsonArray) array[position] = new JsonObject();
                    SetPath(array[position]!, parts, index + 1, value);
                }
            }
            else throw new JsonException($"Cannot apply endpoint patch path at '{part}'.");
        }

        private static DataClasses.Endpoints.Root Deserialize(JsonElement json) =>
            json.Deserialize<DataClasses.Endpoints.Root>() ?? throw new JsonException("Invalid endpoint object.");

        private static void RebuildDerivedState(IReadOnlyDictionary<string, JsonElement> previous, IReadOnlySet<string> observed)
        {
            var raw = State.EndpointGIDToJson.ToArray();
            var endpoints = raw.Select(pair => Deserialize(pair.Value)).ToArray();
            var unchanged = raw.Where(pair => previous.TryGetValue(pair.Key, out var old) && old.GetRawText() == pair.Value.GetRawText())
                .Select(pair => pair.Key).ToHashSet();
            State.Reconcile(State.EndpointGIDToSettings, endpoints.Select(e => KeyValuePair.Create(e.gid, e)));
            State.Reconcile(State.EndpointGIDToLabel, endpoints.Where(e => e.label != null).Select(e => KeyValuePair.Create(e.gid, e.label)));
            State.Reconcile(State.EndpointGIDToBeltpackID, endpoints.Select(e => KeyValuePair.Create(e.gid, RoleGid(e))));
            var health = new Dictionary<string, WirelessHealth>();
            var presence = new Dictionary<string, bool>();
            foreach (var endpoint in endpoints.Where(e => e.type == "FSII-BP" || e.roleTypes?.Contains("FSII-BP") == true))
            {
                var live = endpoint.liveStatus;
                if (live == null) continue;
                var role = RoleGid(endpoint);
                var key = role == "None" ? endpoint.gid : role;
                // FSBPLiveModule treats internalStatus as authoritative; status is only a fallback when it is absent.
                var status = live.internalStatus ?? live.status;
                bool? online = status == "online" ? true : status == "offline" ? false : null;
                if (online.HasValue) presence[key] = online.Value;
                var isObserved = observed.Contains(endpoint.gid);
                if (!isObserved && unchanged.Contains(endpoint.gid) && State.BeltpackHealth.TryGetValue(key, out var existing))
                {
                    health[key] = existing;
                    continue;
                }
                // Non-liveStatus edits (label, settings, association) rebuild the record but keep the time of the
                // last real observation, looked up under the endpoint's previous health key.
                var receivedAt = DateTime.Now;
                if (!isObserved && previous.TryGetValue(endpoint.gid, out var oldJson))
                {
                    var oldRole = RoleGid(Deserialize(oldJson));
                    if (State.BeltpackHealth.TryGetValue(oldRole == "None" ? endpoint.gid : oldRole, out var prior))
                        receivedAt = prior.ReceivedDateTime;
                }
                int.TryParse(endpoint.id?.ToString(), out var endpointId);
                health[key] = new WirelessHealth
                {
                    BeltpackId = endpointId, IsOnline = online, ReceivedDateTime = receivedAt,
                    BatteryLevel = live.batteryLevel, AABatteryRegion = live.batteryStatus,
                    Battery = live.batteryType switch
                    {
                        "AA" => WirelessHealth.BatteryType.AA,
                        "Li-Ion" => WirelessHealth.BatteryType.Lithium,
                        _ => WirelessHealth.BatteryType.Unknown
                    },
                    Rssi = live.rssi.HasValue ? new[] { live.rssi.Value } : Array.Empty<int>(),
                    Fer = live.frameErrorRate.HasValue ? new[] { live.frameErrorRate.Value } : Array.Empty<int>(),
                    CFer = live.frameErrorRate, LinkQuality = live.linkQuality
                };
            }
            State.Reconcile(State.BeltpackStatus, presence);
            State.Reconcile(State.BeltpackHealth, health);
        }

        private static string RoleGid(DataClasses.Endpoints.Root endpoint) =>
            endpoint.liveStatus?.association?.dpGid ?? endpoint.settings?.default_association?.gid ?? "None";
    }
}
