using ArcadiaAPI.Connection;
using ArcadiaAPI.DataClasses;
using RestSharp;
using System.Net;
using System.Text.Json;

namespace ArcadiaAPI.Features;

/// <summary>Endpoint commands. Device zero selects the host. No speculative capability gating is applied.</summary>
public static class EndpointOperations
{
    /// <summary>
    /// NEP-only registered association change route. A null association GID removes the association and default role.
    /// Firmware enforces wireless role uniqueness and handles HelixNet association changes separately.
    /// </summary>
    public static Task<RestResponse> ChangeAssociationAsync(int deviceId, int endpointId, ChangeEndpointAssociationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Association);
        FeatureRequest.OptionalIdentity(request.Gid, nameof(request.Gid));
        FeatureRequest.OptionalIdentity(request.Association.Gid, nameof(request.Association.Gid));
        return ArcadiaConnection.Post(FeatureRequest.Endpoint(deviceId, endpointId) + "/changeassociation", request, cancellationToken);
    }

    /// <summary>
    /// Remote microphone kill for one endpoint, identified by its endpoint GID.
    /// The firmware handler broadcasts to every endpoint when a numeric endpoint id does not resolve, so this method never
    /// targets by number. It first confirms the GID is an endpoint of <paramref name="deviceId"/> using
    /// GET endpoints?gids=, then sends the GID in the body; firmware resolves a body GID directly and returns 404
    /// (no broadcast) if it disappeared in between. Throws <see cref="InvalidOperationException"/> without sending
    /// when the endpoint is not found. Use <see cref="RemoteMicrophoneKillAllAsync"/> to intentionally kill all.
    /// </summary>
    public static async Task<RestResponse> RemoteMicrophoneKillAsync(int deviceId, string endpointGid,
        CancellationToken cancellationToken = default)
    {
        var target = await ResolveTargetAsync(deviceId, endpointGid, cancellationToken).ConfigureAwait(false);
        return await ArcadiaConnection.Post(FeatureRequest.Endpoint(deviceId, target.Id) + "/rmk",
            new { gid = endpointGid }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Intentionally sends remote microphone kill to all endpoints of the device (zero selects the host).</summary>
    public static Task<RestResponse> RemoteMicrophoneKillAllAsync(int deviceId, CancellationToken cancellationToken = default) =>
        ArcadiaConnection.Post(FeatureRequest.Endpoint(deviceId, null) + "/rmk", new { }, cancellationToken);

    /// <summary>
    /// Starts/stops a call indication on one FSII-BP endpoint (including wireless beltpacks on NEP), identified by GID.
    /// Targeting follows <see cref="RemoteMicrophoneKillAsync"/>: the GID is confirmed via GET endpoints?gids= and sent
    /// in the body, so a missing endpoint fails (locally or with firmware 404) instead of calling every endpoint.
    /// Other endpoint types are rejected without sending because the firmware handler never responds for them.
    /// This is not a SIP call API. Use <see cref="CallAllAsync"/> to intentionally call all endpoints.
    /// </summary>
    public static async Task<RestResponse> CallAsync(int deviceId, string endpointGid, EndpointCallRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var target = await ResolveTargetAsync(deviceId, endpointGid, cancellationToken).ConfigureAwait(false);
        if (target.Type != "FSII-BP")
            throw new InvalidOperationException(
                $"Endpoint '{endpointGid}' has type '{target.Type}'; firmware implements individual calls only for FSII-BP. No command was sent.");
        return await ArcadiaConnection.Post(FeatureRequest.Endpoint(deviceId, target.Id) + "/call",
            new { gid = endpointGid, active = request.Active, text = request.Text }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Intentionally starts/stops the call indication on all endpoints of the device (zero selects the host).</summary>
    public static Task<RestResponse> CallAllAsync(int deviceId, EndpointCallRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ArcadiaConnection.Post(FeatureRequest.Endpoint(deviceId, null) + "/call", request, cancellationToken);
    }

    private static async Task<(int Id, string? Type)> ResolveTargetAsync(int deviceId, string endpointGid,
        CancellationToken cancellationToken)
    {
        FeatureRequest.Identity(endpointGid, nameof(endpointGid));
        if (endpointGid.Contains(','))
            throw new ArgumentException("Endpoint GID cannot contain ',' (firmware splits the gids filter on commas).", nameof(endpointGid));
        var path = FeatureRequest.Query(FeatureRequest.Endpoint(deviceId, null),
            new Dictionary<string, string> { ["gids"] = endpointGid });
        JsonElement endpoints;
        try
        {
            endpoints = await FeatureRequest.JsonAsync(ArcadiaConnection.Get(path, cancellationToken)).ConfigureAwait(false);
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException($"Endpoint '{endpointGid}' was not found on device {deviceId}. No command was sent.", error);
        }
        if (endpoints.ValueKind == JsonValueKind.Array)
        {
            foreach (var endpoint in endpoints.EnumerateArray())
            {
                if (endpoint.ValueKind == JsonValueKind.Object &&
                    endpoint.TryGetProperty("gid", out var gid) && gid.ValueKind == JsonValueKind.String && gid.GetString() == endpointGid &&
                    endpoint.TryGetProperty("id", out var id) && id.TryGetInt32(out var number) && number >= 0)
                {
                    var type = endpoint.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                    return (number, type);
                }
            }
        }
        throw new InvalidOperationException($"Endpoint '{endpointGid}' was not found on device {deviceId}. No command was sent.");
    }
}
