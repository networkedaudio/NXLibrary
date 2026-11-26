using ArcadiaAPI.CurrentState;
using ArcadiaAPI.DataClasses;
using System.Text.Json;

namespace ArcadiaAPI.Entities
{
    internal class LicensedPorts
    {
        internal static void LicensedPortsUpdate(string json)
        {
            using var document = JsonDocument.Parse(json);
            var data = document.RootElement;
            if (data.ValueKind == JsonValueKind.Array)
            {
                // Each bundled object is a complete snapshot; validate all before applying the latest.
                var snapshots = data.EnumerateArray().Select((item, index) =>
                {
                    try { return ReadLicenses(item); }
                    catch (JsonException ex)
                    {
                        throw new JsonException($"License bundle item {index} is invalid; no licenses were applied. {ex.Message}", ex);
                    }
                }).ToList();
                if (snapshots.Count == 0) throw new JsonException("A license bundle must contain at least one snapshot.");
                ProcessLicenses(snapshots[^1]);
            }
            else ProcessLicenses(ReadLicenses(data));
        }

        private static List<Licenses.LicensedPort> ReadLicenses(JsonElement data)
        {
            if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("licensedPorts", out var ports) ||
                ports.ValueKind != JsonValueKind.Array)
                throw new JsonException("Expected a license object with a licensedPorts array.");
            var result = new List<Licenses.LicensedPort>();
            var index = 0;
            foreach (var item in ports.EnumerateArray())
            {
                // liveLicenseMediator.ts writes slots by id into an array: unused slots are {id, ownerGid:""}
                // and never-written indices serialize as null holes. Both are valid and simply unallocated.
                if (item.ValueKind != JsonValueKind.Null)
                {
                    if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("ownerGid", out var owner) ||
                        owner.ValueKind != JsonValueKind.String)
                        throw new JsonException($"licensedPorts[{index}] requires a string ownerGid.");
                    var gid = owner.GetString()!;
                    if (gid.Length > 0)
                        result.Add(new Licenses.LicensedPort
                        {
                            id = item.TryGetProperty("id", out var id) && id.TryGetInt32(out var value) ? value : index,
                            ownerGid = gid
                        });
                }
                index++;
            }
            return result;
        }

        public static void ProcessLicenses(List<Licenses.LicensedPort> ports)
        {
            ArgumentNullException.ThrowIfNull(ports);
            if (ports.Any(p => p == null || p.ownerGid == null))
                throw new JsonException("Every licensed port requires an owner GID string.");
            var licensed = ports.Where(p => p.ownerGid.Length > 0).Select(p => p.ownerGid).ToHashSet();
            // Licensing is not presence: online/offline comes only from endpoint live status.
            State.Reconcile(State.BeltpackLicensed, State.BeltpackGIDToLabel.Keys.Union(licensed)
                .Select(gid => KeyValuePair.Create(gid, licensed.Contains(gid))));
        }
    }
}
