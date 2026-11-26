using ArcadiaAPI.Connection;
using ArcadiaAPI.DataClasses;
using RestSharp;
using System.Net;
using System.Text.Json;

namespace ArcadiaAPI.Features;

/// <summary>
/// Roleset session management on the registered version 2 routes (api/2/rolesets/{id}/sessions/{type}[/{sessionId}]).
/// A roleset holds at most one session per type; a session's settings.defaultRole selects the keyset it uses.
/// Keyset types per session type: S.NEP→NEP, B.FSII→FSII-BP, B.EDGE→E-BP, B.HBP→HBP-2X, B.HRM→HRM-4X, B.HKB→HKB-2X
/// (HelixNet types require the firmware license). Every write first confirms the roleset/session through a read and
/// fails closed with <see cref="InvalidOperationException"/> before writing when the target cannot be confirmed.
/// </summary>
public static class SessionOperations
{
    /// <summary>Session types with a registered firmware handler (P.LQAIC and A.CCM are rejected by roleset routes).</summary>
    public static IReadOnlyList<string> SupportedTypes { get; } = ["S.NEP", "B.FSII", "B.EDGE", "B.HBP", "B.HRM", "B.HKB"];

    private static readonly Dictionary<string, JsonValueKind?> CreateSettings = new()
    {
        ["login"] = JsonValueKind.String, ["password"] = JsonValueKind.String, ["pin"] = JsonValueKind.String,
        ["assignedDeviceId"] = JsonValueKind.Number, ["defaultRole"] = JsonValueKind.Number,
        ["role"] = JsonValueKind.String, ["roleOverride"] = JsonValueKind.Object, ["addressable"] = null
    };

    private static readonly Dictionary<string, JsonValueKind?> UpdateSettings = new()
    {
        ["login"] = JsonValueKind.String, ["password"] = JsonValueKind.String, ["pin"] = JsonValueKind.String,
        ["assignedDeviceId"] = JsonValueKind.Number, ["defaultRole"] = JsonValueKind.Number,
        ["roleOverride"] = JsonValueKind.Object
    };

    /// <summary>
    /// Returns the roleset's sessions object keyed by session type, read from GET api/2/rolesets/{id}.
    /// (The type-less GET .../sessions route is registered but its handler always rejects requests without a type.)
    /// HelixNet rolesets may include an empty object for their own type.
    /// </summary>
    public static async Task<JsonElement> ListAsync(int rolesetId, CancellationToken cancellationToken = default)
    {
        var roleset = await FeatureRequest.JsonAsync(ArcadiaConnection.Get(Roleset(rolesetId), cancellationToken)).ConfigureAwait(false);
        return roleset.ValueKind == JsonValueKind.Object && roleset.TryGetProperty("sessions", out var sessions) &&
               sessions.ValueKind == JsonValueKind.Object
            ? sessions.Clone()
            : throw new InvalidDataException("Firmware roleset response has no sessions object.");
    }

    /// <summary>
    /// Returns the roleset's session of <paramref name="sessionType"/> ({gid, data, res, live}), or null when none exists.
    /// Uses GET api/2/rolesets/{id}/sessions/{type}, which only returns sessions owned by that roleset.
    /// </summary>
    public static async Task<JsonElement?> GetAsync(int rolesetId, string sessionType, CancellationToken cancellationToken = default)
    {
        var type = Type(sessionType);
        var sessions = await FeatureRequest.JsonAsync(
            ArcadiaConnection.Get($"{Roleset(rolesetId)}/sessions/{Uri.EscapeDataString(type)}", cancellationToken)).ConfigureAwait(false);
        return sessions.ValueKind == JsonValueKind.Object && sessions.TryGetProperty(type, out var session) &&
               session.ValueKind == JsonValueKind.Object && session.TryGetProperty("gid", out var gid) && gid.ValueKind == JsonValueKind.String
            ? session.Clone()
            : null;
    }

    /// <summary>
    /// Creates the roleset's session of <paramref name="sessionType"/>. Firmware returns {id, gid, owner}.
    /// The roleset GID is first read from GET api/2/rolesets/{id} and sent as the schema-required owner: firmware takes the
    /// owner from the body and would otherwise create a new roleset for an unknown owner. Sessions are created non-addressable
    /// (settings.addressable is only stored); use <see cref="UpdateAsync"/> with Addressable to allocate a dynamic port.
    /// Firmware rejects a second session of the same type for a roleset.
    /// </summary>
    public static async Task<RestResponse> CreateAsync(int rolesetId, string sessionType, CreateRolesetSessionRequest request,
        CancellationToken cancellationToken = default)
    {
        var type = Type(sessionType);
        ArgumentNullException.ThrowIfNull(request);
        FeatureRequest.Identity(request.Label, nameof(request.Label));
        Settings(request.Settings, CreateSettings, nameof(request.Settings));
        var owner = await RolesetGidAsync(rolesetId, cancellationToken).ConfigureAwait(false);
        var body = new Dictionary<string, object> { ["owner"] = owner, ["label"] = request.Label, ["settings"] = request.Settings };
        return await ArcadiaConnection.Post($"{Roleset(rolesetId)}/sessions/{Uri.EscapeDataString(type)}", body, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Updates the roleset's session of <paramref name="sessionType"/>. The session is resolved through the roleset-owned
    /// read and addressed by its GID, because the firmware numeric-id lookup is not restricted to the roleset in the path.
    /// A settings object is always sent (empty when unchanged) because the handler requires it.
    /// settings.defaultRole -1 is only meaningful on create; firmware rejects it on update.
    /// </summary>
    public static async Task<RestResponse> UpdateAsync(int rolesetId, string sessionType, UpdateRolesetSessionRequest request,
        CancellationToken cancellationToken = default)
    {
        var type = Type(sessionType);
        ArgumentNullException.ThrowIfNull(request);
        if (request.Label is null && request.Addressable is null && request.Settings is null)
            throw new ArgumentException("Specify at least one of Label, Addressable or Settings.", nameof(request));
        FeatureRequest.OptionalIdentity(request.Label, nameof(request.Label));
        if (request.Settings.HasValue) Settings(request.Settings.Value, UpdateSettings, nameof(request.Settings));
        var (id, gid) = await SessionAsync(rolesetId, type, cancellationToken).ConfigureAwait(false);
        var body = new Dictionary<string, object> { ["gid"] = gid };
        if (request.Label is not null) body["label"] = request.Label;
        if (request.Addressable.HasValue) body["addressable"] = request.Addressable.Value;
        body["settings"] = request.Settings.HasValue ? request.Settings.Value : new Dictionary<string, object>();
        return await ArcadiaConnection.Put(SessionPath(rolesetId, type, id), body, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Deletes the roleset's session of <paramref name="sessionType"/> after confirming the roleset owns it.
    /// The delete is addressed by the confirmed numeric session id, which firmware allocates uniquely per session type.
    /// </summary>
    public static async Task<RestResponse> DeleteAsync(int rolesetId, string sessionType, CancellationToken cancellationToken = default)
    {
        var type = Type(sessionType);
        var (id, _) = await SessionAsync(rolesetId, type, cancellationToken).ConfigureAwait(false);
        return await ArcadiaConnection.Delete(SessionPath(rolesetId, type, id), cancellationToken).ConfigureAwait(false);
    }

    private static string Roleset(int rolesetId)
    {
        // GET api/2/rolesets/0 is handled as the roleset list, so id zero cannot be addressed.
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rolesetId);
        return $"api/2/rolesets/{FeatureRequest.Number(rolesetId)}";
    }

    private static string SessionPath(int rolesetId, string type, int sessionId) =>
        $"{Roleset(rolesetId)}/sessions/{Uri.EscapeDataString(type)}/{FeatureRequest.Number(sessionId)}";

    private static string Type(string sessionType)
    {
        FeatureRequest.Identity(sessionType, nameof(sessionType));
        if (!SupportedTypes.Contains(sessionType, StringComparer.Ordinal))
            throw new ArgumentException($"Session type must be one of: {string.Join(", ", SupportedTypes)}.", nameof(sessionType));
        return sessionType;
    }

    private static void Settings(JsonElement settings, Dictionary<string, JsonValueKind?> allowed, string name)
    {
        if (settings.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Settings must be a JSON object.", name);
        foreach (var property in settings.EnumerateObject())
        {
            if (!allowed.TryGetValue(property.Name, out var kind))
                throw new ArgumentException($"Setting '{property.Name}' is not accepted by the firmware session schema.", name);
            var value = property.Value;
            var valid = kind switch
            {
                null => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                JsonValueKind.Number => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
                _ => value.ValueKind == kind
            };
            if (!valid)
                throw new ArgumentException($"Setting '{property.Name}' must be {(kind is null ? "a boolean" : kind == JsonValueKind.Number ? "an integer" : "a JSON " + kind.ToString()!.ToLowerInvariant())}.", name);
        }
    }

    private static async Task<string> RolesetGidAsync(int rolesetId, CancellationToken cancellationToken)
    {
        JsonElement roleset;
        try
        {
            roleset = await FeatureRequest.JsonAsync(ArcadiaConnection.Get(Roleset(rolesetId), cancellationToken)).ConfigureAwait(false);
        }
        catch (HttpRequestException error) when (error.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException($"Roleset {rolesetId} was not found. No session was written.", error);
        }
        if (roleset.ValueKind == JsonValueKind.Object &&
            roleset.TryGetProperty("id", out var id) && id.TryGetInt32(out var number) && number == rolesetId &&
            roleset.TryGetProperty("gid", out var gid) && gid.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(gid.GetString()))
            return gid.GetString()!;
        throw new InvalidOperationException($"Roleset {rolesetId} could not be confirmed. No session was written.");
    }

    private static async Task<(int Id, string Gid)> SessionAsync(int rolesetId, string type, CancellationToken cancellationToken)
    {
        JsonElement? session;
        try
        {
            session = await GetAsync(rolesetId, type, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException error) when (error.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException($"Roleset {rolesetId} was not found. No session was written.", error);
        }
        if (session is { } s && s.TryGetProperty("gid", out var gid) && !string.IsNullOrWhiteSpace(gid.GetString()) &&
            s.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object &&
            data.TryGetProperty("id", out var id) && id.TryGetInt32(out var number) && number >= 0)
            return (number, gid.GetString()!);
        throw new InvalidOperationException($"Roleset {rolesetId} has no {type} session. No session was written.");
    }
}
