using RestSharp;
using System.Globalization;
using System.Text.Json;

namespace ArcadiaAPI.Features;

internal static class FeatureRequest
{
    internal static int Id(int value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value, name);
        return value;
    }

    internal static string Identity(string value, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        return value;
    }

    internal static void OptionalIdentity(string? value, string name)
    {
        if (value is not null) Identity(value, name);
    }

    internal static string Segment(string value, string name) => Uri.EscapeDataString(Identity(value, name));

    internal static string Device(int deviceId) => $"api/1/devices/{Id(deviceId, nameof(deviceId))}";

    internal static string Endpoint(int deviceId, int? endpointId) =>
        Device(deviceId) + "/endpoints" + (endpointId.HasValue ? $"/{Id(endpointId.Value, nameof(endpointId))}" : "");

    internal static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    internal static async Task<JsonElement> JsonAsync(Task<RestResponse> request)
    {
        var response = await request.ConfigureAwait(false);
        using var document = JsonDocument.Parse(response.Content ?? throw new InvalidDataException("Firmware returned no JSON content."));
        return document.RootElement.Clone();
    }

    internal static void Dates(DateTimeOffset? start, DateTimeOffset? stop, bool requirePair)
    {
        if (requirePair && start.HasValue != stop.HasValue)
            throw new ArgumentException("Supply both start and stop dates, or neither.");
        if (start.HasValue && stop.HasValue && start.Value > stop.Value)
            throw new ArgumentException("Start date must not be after stop date.");
    }

    internal static string Query(string path, IEnumerable<KeyValuePair<string, string>> values)
    {
        var query = string.Join("&", values.Select(pair => Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value)));
        return query.Length == 0 ? path : path + "?" + query;
    }

    internal static string Date(DateTimeOffset value) => value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
}
