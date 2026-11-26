using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArcadiaAPI.DataClasses;

/// <summary>Creates a roleset; capacity and label-length limits come from link-group capabilities.</summary>
public sealed record CreateRolesetRequest(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("addressable")] bool Addressable);

/// <summary>Clones a roleset and its sessions. Quantity must be between 1 and 99.</summary>
public sealed record CloneRolesetRequest(
    [property: JsonPropertyName("quantity")] int Quantity,
    [property: JsonPropertyName("reuseKeyset")] bool ReuseKeyset);

/// <summary>
/// Creates a roleset session (sessions_post_add.schema.json). Settings is a JSON object limited to the schema keys
/// login, password, pin (strings), assignedDeviceId, defaultRole (integers), role (string), roleOverride (object)
/// and addressable (boolean). settings.defaultRole selects the keyset id; -1 selects the default keyset of the matching type.
/// </summary>
public sealed record CreateRolesetSessionRequest(string Label, JsonElement Settings);

/// <summary>
/// Updates a roleset session (sessions_put_update.schema.json). Null members are omitted; at least one must be set.
/// Settings keys: login, password, pin (strings), assignedDeviceId, defaultRole (integers), roleOverride (object).
/// </summary>
public sealed record UpdateRolesetSessionRequest(string? Label = null, bool? Addressable = null, JsonElement? Settings = null);

/// <summary>
/// Creates a keyset using a settings object from keysets_post_add_2.schema.json.
/// Arcadia station keysets use type NEP, not FSII-BP. Settings and capacity limits vary by type.
/// </summary>
public sealed record CreateKeysetRequest(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("settings")] JsonElement Settings,
    [property: JsonPropertyName("label"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Label = null,
    [property: JsonPropertyName("description"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description = null);

/// <summary>A null GID removes the default association (and the default role).</summary>
public sealed record EndpointAssociation(
    [property: JsonPropertyName("gid"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Gid);

/// <summary>Changes an endpoint association. Optional GID overrides numeric endpoint lookup.</summary>
public sealed record ChangeEndpointAssociationRequest(
    [property: JsonPropertyName("association")] EndpointAssociation Association,
    [property: JsonPropertyName("gid"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Gid = null);

/// <summary>
/// Starts or stops an endpoint call indication, not a SIP/IVC telephone call.
/// The target is chosen by the operation (validated endpoint GID or explicit call-all), never by this payload.
/// </summary>
public sealed record EndpointCallRequest(
    [property: JsonPropertyName("active")] bool Active,
    [property: JsonPropertyName("text"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Text = null);

/// <summary>Forces a GPIO state; null Enabled releases the override back to the system.</summary>
public sealed record SetGpioRequest(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("enabled"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] bool? Enabled);

public enum GpioDirection { Input, Output }
public enum GpiEventAction { Crosspoint, Call }
public enum GpoEventAction { Talk, TalkListen, Call }

/// <summary>Source and destination are nonempty firmware resource identities; Crosspoint maps to xpt.</summary>
public sealed record GpiEventRequest(string Source, string Destination, GpiEventAction Action);

/// <summary>Null fields are omitted from the update.</summary>
public sealed record UpdateGpiEventRequest(string? Source = null, string? Destination = null, GpiEventAction? Action = null);

/// <summary>Resource is the nonempty firmware res identity.</summary>
public sealed record GpoEventRequest(string Resource, GpoEventAction Action);

/// <summary>Null fields are omitted from the update.</summary>
public sealed record UpdateGpoEventRequest(string? Resource = null, GpoEventAction? Action = null);

/// <summary>
/// Event-log read options. Dates must be supplied together; firmware only applies a read date filter when both exist.
/// No device-specific page-size ceiling is imposed. Page numbering starts at one.
/// </summary>
public sealed record EventLogQuery(
    int? Limit = null,
    int? Page = null,
    string? TextSearch = null,
    DateTimeOffset? StartDateTime = null,
    DateTimeOffset? StopDateTime = null,
    bool OnlyExceptions = false,
    string? SortColumn = null,
    bool SortDescending = false);
