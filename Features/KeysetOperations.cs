using ArcadiaAPI.Connection;
using ArcadiaAPI.DataClasses;
using RestSharp;
using System.Text.Json;

namespace ArcadiaAPI.Features;

/// <summary>
/// Version 2 keyset lifecycle. Settings remain schema-backed JSON because NEP, wireless and HelixNet settings differ.
/// Firmware validates type-specific settings, capacity and label limits; HelixNet types require a license.
/// </summary>
public static class KeysetOperations
{
    /// <summary>
    /// Creates a keyset with an object matching keysets_post_add_2.schema.json settings for its type.
    /// NEP is the Arcadia station keyset type. No FSII key-count or level limits are imposed on NEP.
    /// </summary>
    public static Task<RestResponse> CreateAsync(CreateKeysetRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        FeatureRequest.Identity(request.Type, nameof(request.Type));
        if (request.Type is not ("NEP" or "FSII-BP" or "E-BP" or "LQ-AIC" or "HMS-4X" or "HRM-4X" or "HKB-2X" or "HBP-2X"))
            throw new ArgumentException("Type is not supported by keysets_post_add_2.schema.json.", nameof(request.Type));
        if (request.Settings.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Settings must be a JSON object matching the selected firmware keyset type.", nameof(request.Settings));
        FeatureRequest.OptionalIdentity(request.Label, nameof(request.Label));
        if (request.Description?.Length > 100)
            throw new ArgumentOutOfRangeException(nameof(request.Description), "Description must not exceed 100 characters.");
        return ArcadiaConnection.Post("api/2/keysets", request, cancellationToken);
    }

    /// <summary>Deletes a nondefault keyset. Firmware rejects deletion of default keysets.</summary>
    public static Task<RestResponse> DeleteAsync(int keysetId, CancellationToken cancellationToken = default) =>
        ArcadiaConnection.Delete(Path(keysetId), cancellationToken);

    /// <summary>Resets a keyset to its type-specific defaults. The registered reset schema requires an empty object.</summary>
    public static Task<RestResponse> ResetAsync(int keysetId, CancellationToken cancellationToken = default) =>
        ArcadiaConnection.Post(Path(keysetId) + "/reset", new { }, cancellationToken);

    private static string Path(int id) => $"api/2/keysets/{FeatureRequest.Id(id, nameof(id))}";
}
