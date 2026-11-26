using System.Text.Json;
using ArcadiaAPI.Connection;

namespace ArcadiaAPI.Features;

/// <summary>Reads device, audio-interface, port and endpoint information from the connected host.</summary>
/// <remarks>Responses can include network settings and credentials; callers must protect and redact them.</remarks>
public static class DeviceInformation
{
    /// <summary>Returns the connected host, including firmware-reported network configuration and live status.</summary>
    public static async Task<JsonElement> GetHostAsync(CancellationToken cancellationToken = default) =>
        InformationResponse.Object(await FeatureRequest.JsonAsync(ArcadiaConnection.Get("api/1/devices/0", cancellationToken)), "device");

    /// <summary>Returns all device records, including network settings and live status where supplied.</summary>
    public static async Task<JsonElement> GetDevicesAsync(CancellationToken cancellationToken = default) =>
        InformationResponse.Array(await FeatureRequest.JsonAsync(ArcadiaConnection.Get("api/1/devices", cancellationToken)), "devices");

    /// <summary>Returns all audio interfaces; these are not the host Ethernet interfaces.</summary>
    public static async Task<JsonElement> GetInterfacesAsync(CancellationToken cancellationToken = default) =>
        InformationResponse.Array(await FeatureRequest.JsonAsync(ArcadiaConnection.Get("api/1/devices/interfaces", cancellationToken)), "interfaces");

    /// <summary>Returns all audio ports, including firmware-reported IVC configuration.</summary>
    public static async Task<JsonElement> GetPortsAsync(CancellationToken cancellationToken = default) =>
        InformationResponse.Array(await FeatureRequest.JsonAsync(ArcadiaConnection.Get("api/1/devices/interfaces/ports", cancellationToken)), "ports");

    /// <summary>Returns all endpoints, including IVC and AES67 network details where supplied.</summary>
    public static async Task<JsonElement> GetEndpointsAsync(CancellationToken cancellationToken = default) =>
        InformationResponse.Array(await FeatureRequest.JsonAsync(ArcadiaConnection.Get("api/1/devices/endpoints", cancellationToken)), "endpoints");
}

internal static class InformationResponse
{
    internal static JsonElement Object(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new JsonException($"Expected a {name} object.");
        return value;
    }

    internal static JsonElement Array(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.Object))
            throw new JsonException($"Expected an array of {name} objects.");
        return value;
    }
}
