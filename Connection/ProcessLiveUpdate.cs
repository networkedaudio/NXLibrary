using ArcadiaAPI.Entities;
using System.Text.Json;

namespace ArcadiaAPI.Connection
{
    internal static class ProcessLiveUpdate
    {
        internal static async Task ProcessAsync(string eventName, JsonElement payload,
            CancellationToken cancellationToken = default)
        {
            await ArcadiaConnection.StateUpdates.WaitAsync(cancellationToken);
            try
            {
                switch (eventName)
                {
                    case "EndpointUpdated":
                        Endpoints.ApplyEndpointUpdates(payload);
                        return;
                    case "EndpointRemoved":
                        Endpoints.RemoveEndpoints(payload);
                        return;
                    case "EndpointAdded":
                        await Endpoints.UpdateAsync(cancellationToken);
                        return;
                    case "LicensedPortsUsage":
                        LicensedPorts.LicensedPortsUpdate(payload.GetRawText());
                        return;
                    case "cc:event":
                        CCEvent.ProcessCCEvent(payload.GetRawText());
                        return;
                    case "PortAdded":
                    case "PortRemoved":
                    case "PortUpdated":
                    case "InterfaceUpdated":
                        await Ports.UpdateAsync(cancellationToken);
                        return;
                }

                if (!eventName.StartsWith("live:", StringComparison.Ordinal) || !HasUpdate(payload)) return;
                switch (eventName)
                {
                    case "live:connections":
                        await Connections.UpdateAsync(cancellationToken);
                        break;
                    case "live:roles":
                    case "live:keysets":
                    case "live:rolesets":
                    case "live:sessions":
                        await RoleSets.UpdateAsync(cancellationToken);
                        await KeySets.UpdateAsync(cancellationToken);
                        await Endpoints.UpdateAsync(cancellationToken);
                        break;
                    case "live:endpoints":
                        await Endpoints.UpdateAsync(cancellationToken);
                        break;
                    case "live:ports":
                    case "live:interfaces":
                        await Ports.UpdateAsync(cancellationToken);
                        break;
                    case "live:devices":
                        await Ports.UpdateAsync(cancellationToken);
                        await Endpoints.UpdateAsync(cancellationToken);
                        break;
                }
            }
            finally { ArcadiaConnection.StateUpdates.Release(); }
        }

        internal static bool HasUpdate(JsonElement payload) => payload.ValueKind switch
        {
            JsonValueKind.Array => payload.EnumerateArray().Any(HasUpdate),
            JsonValueKind.Object => payload.TryGetProperty("updated", out var updated) && updated.ValueKind == JsonValueKind.True,
            _ => throw new JsonException("Live invalidation must be an object or bundled array.")
        };
    }
}
