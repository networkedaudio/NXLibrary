using System.Text.Json;

namespace ArcadiaAPI.Entities
{
    internal class CCEvent
    {
        internal static void ProcessCCEvent(string jsonUpdate)
        {
            using var document = JsonDocument.Parse(jsonUpdate);
            var data = document.RootElement;
            if (data.ValueKind != JsonValueKind.Object)
                throw new JsonException("cc:event expects its unwrapped object argument.");
            // Other cc:event messages are unrelated to licensing.
            if (!data.TryGetProperty("liveStatus", out var live)) return;
            if (live.ValueKind != JsonValueKind.Object) throw new JsonException("cc:event.liveStatus must be an object.");
            if (!live.TryGetProperty("licenses", out var licenses)) return;
            LicensedPorts.LicensedPortsUpdate(licenses.GetRawText());
        }
    }
}
