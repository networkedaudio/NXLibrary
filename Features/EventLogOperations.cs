using ArcadiaAPI.Connection;
using ArcadiaAPI.DataClasses;
using System.Text.Json;

namespace ArcadiaAPI.Features;

/// <summary>Read-only event-log access. Export is a JSON report, not a binary download; no purge/clear operation is exposed.</summary>
public static class EventLogOperations
{
    /// <summary>
    /// Reads desiredEvents and firmware pagination totals. Omit entityId (or use zero) for all entities.
    /// Event records retain firmware-specific fields in JSON; sort-column validity is enforced by firmware.
    /// </summary>
    public static Task<JsonElement> ReadAsync(EventLogQuery? query = null, int? entityId = null,
        CancellationToken cancellationToken = default)
    {
        var path = "api/1/events" + (entityId.HasValue ? $"/{FeatureRequest.Id(entityId.Value, nameof(entityId))}" : "");
        var values = new Dictionary<string, string>();
        if (query is not null)
        {
            if (query.Limit.HasValue)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(query.Limit.Value, nameof(query.Limit));
                values["limit"] = FeatureRequest.Number(query.Limit.Value);
            }
            if (query.Page.HasValue)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(query.Page.Value, nameof(query.Page));
                if (!query.Limit.HasValue) throw new ArgumentException("Page requires a limit to calculate the firmware offset.", nameof(query));
                values["page"] = FeatureRequest.Number(query.Page.Value);
            }
            FeatureRequest.Dates(query.StartDateTime, query.StopDateTime, requirePair: true);
            if (query.StartDateTime.HasValue) values["startDateTime"] = FeatureRequest.Date(query.StartDateTime.Value);
            if (query.StopDateTime.HasValue) values["stopDateTime"] = FeatureRequest.Date(query.StopDateTime.Value);
            if (query.TextSearch is not null) values["textSearch"] = query.TextSearch;
            if (query.OnlyExceptions) values["onlyExceptions"] = "true";
            if (query.SortColumn is not null)
            {
                values["sortColumn"] = FeatureRequest.Identity(query.SortColumn, nameof(query.SortColumn));
                values["sortOrder"] = query.SortDescending ? "DESC" : "ASC";
            }
            else if (query.SortDescending)
            {
                throw new ArgumentException("Descending sort requires a sort column.", nameof(query));
            }
        }
        return FeatureRequest.JsonAsync(ArcadiaConnection.Get(FeatureRequest.Query(path, values), cancellationToken));
    }

    /// <summary>
    /// Exports desiredEvents and wbsDateTime as JSON. Entity zero exports all entities.
    /// A numeric entity segment is always sent: the handler's segmentless export route is not implemented.
    /// Omitted dates default in firmware to epoch start/current time; text, exception, paging and sorting filters are not supported by export.
    /// </summary>
    public static Task<JsonElement> ExportAsync(int entityId = 0, DateTimeOffset? startDateTime = null,
        DateTimeOffset? stopDateTime = null, CancellationToken cancellationToken = default)
    {
        FeatureRequest.Dates(startDateTime, stopDateTime, requirePair: false);
        var values = new Dictionary<string, string>();
        if (startDateTime.HasValue) values["startDateTime"] = FeatureRequest.Date(startDateTime.Value);
        if (stopDateTime.HasValue) values["stopDateTime"] = FeatureRequest.Date(stopDateTime.Value);
        var path = $"api/1/events/export/{FeatureRequest.Id(entityId, nameof(entityId))}";
        return FeatureRequest.JsonAsync(ArcadiaConnection.Get(FeatureRequest.Query(path, values), cancellationToken));
    }
}
