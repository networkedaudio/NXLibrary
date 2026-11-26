using ArcadiaAPI.Connection;
using System.Text.Json;

namespace ArcadiaAPI.Features;

/// <summary>
/// Reads firmware capability documents without inventing feature flags or applying FSII limits to Arcadia.
/// Arcadia devices are NEP/NEP-ARCADIA; device-type lookup normalizes NEP variants in firmware.
/// These methods do not gate other operations; callers can inspect the returned documents.
/// </summary>
public static class CapabilityDiscovery
{
    /// <summary>Returns all device capabilities, or capabilities for a firmware device type.</summary>
    public static Task<JsonElement> GetDevicesAsync(string? type = null, CancellationToken cancellationToken = default) =>
        FeatureRequest.JsonAsync(ArcadiaConnection.Get(Path("devices", type), cancellationToken));

    /// <summary>Returns all interface capabilities, or capabilities for a firmware interface type.</summary>
    public static Task<JsonElement> GetInterfacesAsync(string? type = null, CancellationToken cancellationToken = default) =>
        FeatureRequest.JsonAsync(ArcadiaConnection.Get(Path("interfaces", type), cancellationToken));

    /// <summary>Returns all connection capabilities, or capabilities for a firmware connection type.</summary>
    public static Task<JsonElement> GetConnectionsAsync(string? type = null, CancellationToken cancellationToken = default) =>
        FeatureRequest.JsonAsync(ArcadiaConnection.Get(Path("connections", type), cancellationToken));

    /// <summary>Returns active link-group limits and operation restrictions for the authenticated user.</summary>
    public static Task<JsonElement> GetLinkGroupAsync(CancellationToken cancellationToken = default) =>
        FeatureRequest.JsonAsync(ArcadiaConnection.Get("api/1/capabilities/linkgroup", cancellationToken));

    /// <summary>
    /// Returns the firmware's advertised apiVersion from GET /api/version.
    /// This is the general API version, not the software version or the fixed version 2 roleset/keyset API version.
    /// It is not sufficient by itself to establish compatibility with every operation in this library.
    /// </summary>
    public static Task<JsonElement> GetApiVersionAsync(CancellationToken cancellationToken = default) =>
        FeatureRequest.JsonAsync(ArcadiaConnection.Get("api/version", cancellationToken));

    /// <summary>
    /// Returns device identities and firmware-reported live status from the locally connected server's database.
    /// Host versionSW/versionHW are available, but deprecated in firmware in favor of versions inside device_liveStatus.
    /// Do not use device_versionSW for compatibility checks: firmware deliberately returns the legacy value 0.9.
    /// No proxy target is supplied and no remote-host interrogation is requested.
    /// </summary>
    public static Task<JsonElement> GetLocalDeviceIdentitiesAsync(CancellationToken cancellationToken = default) =>
        FeatureRequest.JsonAsync(ArcadiaConnection.Get("api/1/devices", cancellationToken));

    /// <summary>
    /// Returns the connected host identity (device zero resolves to the host), including firmware version information.
    /// Check the installed software version and capability documents before using firmware-specific operations;
    /// advertised apiVersion alone does not establish installed-version compatibility.
    /// </summary>
    public static Task<JsonElement> GetHostIdentityAsync(CancellationToken cancellationToken = default) =>
        FeatureRequest.JsonAsync(ArcadiaConnection.Get("api/1/devices/0", cancellationToken));

    private static string Path(string category, string? type) => "api/1/capabilities/" + category +
        (type is null ? "" : "/" + FeatureRequest.Segment(type, nameof(type)));
}
