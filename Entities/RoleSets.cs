using ArcadiaAPI.Connection;
using ArcadiaAPI.CurrentState;
using System.Text.Json;

namespace ArcadiaAPI
{
    public class RoleSets
    {
        public static async Task UpdateAsync(CancellationToken cancellationToken = default)
        {
            var response = await ArcadiaConnection.Get("api/2/rolesets", cancellationToken);
            ProcessLiveUpdate(response.Content!);
        }

        internal static void ProcessLiveUpdate(string json)
        {
            var roles = JsonSerializer.Deserialize<List<DataClasses.RoleSets.Root>>(json)
                ?? throw new JsonException("Expected a rolesets array.");
            if (roles.Any(r => string.IsNullOrWhiteSpace(r.gid) || r.label == null))
                throw new JsonException("Every roleset requires a GID and label.");
            State.Reconcile(State.RoleGIDToRole, roles.Select(r => KeyValuePair.Create(r.gid, r)));
            State.Reconcile(State.RoleGIDToLabel, roles.Select(r => KeyValuePair.Create(r.gid, r.label)));
            State.Reconcile(State.RoleGIDToHWID, roles.Select(r => KeyValuePair.Create(r.gid, r.id)));
            State.Reconcile(State.RoleLabelToRoleID, roles.GroupBy(r => r.label).Select(g => KeyValuePair.Create(g.Key, g.Last().id)));
            var beltpacks = roles.Where(r => r.sessions?.BFSII?.data?.settings != null).ToList();
            State.Reconcile(State.RoleGIDtoKeysetID, beltpacks.Select(r => KeyValuePair.Create(r.gid, r.sessions.BFSII.data.settings.defaultRole)));
            State.Reconcile(State.BeltpackGIDToLabel, beltpacks.Select(r => KeyValuePair.Create(r.gid, r.label)));
            foreach (var gid in State.BeltpackLicensed.Keys)
                if (!State.BeltpackGIDToLabel.ContainsKey(gid)) State.BeltpackLicensed.TryRemove(gid, out _);
        }

        public static async Task RenameRole(int HWID, string newLabel)
        {
            if (HWID <= 0) throw new ArgumentOutOfRangeException(nameof(HWID));
            ArgumentException.ThrowIfNullOrWhiteSpace(newLabel);
            await ArcadiaConnection.Put("api/2/rolesets/" + HWID,
                new DataClasses.RenameLabel { label = newLabel, name = newLabel });
        }
    }
}
