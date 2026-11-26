using ArcadiaAPI.Connection;
using ArcadiaAPI.DataClasses;
using RestSharp;

namespace ArcadiaAPI.Features;

/// <summary>Roleset lifecycle using the registered version 2 API. Limits are enforced by active link-group firmware capabilities.</summary>
public static class RolesetOperations
{
    /// <summary>
    /// Creates a roleset; firmware returns its numeric id. Does not implicitly create sessions or keysets:
    /// use <see cref="SessionOperations.CreateAsync"/> to add a session whose settings.defaultRole assigns a keyset.
    /// </summary>
    public static Task<RestResponse> CreateAsync(CreateRolesetRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        FeatureRequest.Identity(request.Name, nameof(request.Name));
        FeatureRequest.Identity(request.Label, nameof(request.Label));
        return ArcadiaConnection.Post("api/2/rolesets", request, cancellationToken);
    }

    /// <summary>Clones sessions with reused or newly cloned keysets. HelixNet sessions require the corresponding firmware license.</summary>
    public static Task<RestResponse> CloneAsync(int rolesetId, CloneRolesetRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Quantity is < 1 or > 99)
            throw new ArgumentOutOfRangeException(nameof(request.Quantity), "Clone quantity must be between 1 and 99.");
        return ArcadiaConnection.Post(Path(rolesetId) + "/clone", request, cancellationToken);
    }

    /// <summary>Deletes the roleset and its firmware-managed associations/sessions, subject to firmware protections.</summary>
    public static Task<RestResponse> DeleteAsync(int rolesetId, CancellationToken cancellationToken = default) =>
        ArcadiaConnection.Delete(Path(rolesetId), cancellationToken);

    private static string Path(int id) => $"api/2/rolesets/{FeatureRequest.Id(id, nameof(id))}";
}
