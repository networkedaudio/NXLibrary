using ArcadiaAPI.Connection;
using ArcadiaAPI.DataClasses;
using RestSharp;
using System.Text.Json;

namespace ArcadiaAPI.Features;

/// <summary>
/// GPIO reads, overrides and event programming. Availability and resource identities come from firmware discovery.
/// No fixed GPIO count or speculative feature flag is assumed; firmware enforces supported devices and event capacity.
/// Event-programming handlers require a concrete device id: unlike reads, they do not resolve device zero to the host.
/// GPIO set is the opposite: it only accepts host alias zero because firmware ignores its device id.
/// </summary>
public static class GpioOperations
{
    /// <summary>Reads input/output configuration, live state and programmed settings.events. Omit gpioId to read all of that direction.</summary>
    public static Task<JsonElement> GetAsync(int deviceId, GpioDirection direction, int? gpioId = null,
        CancellationToken cancellationToken = default) =>
        FeatureRequest.JsonAsync(ArcadiaConnection.Get(Path(deviceId, direction, gpioId), cancellationToken));

    /// <summary>Reads both GPIO directions, including configuration and live state. Device zero resolves to the host.</summary>
    public static Task<JsonElement> GetAllAsync(int deviceId, CancellationToken cancellationToken = default) =>
        FeatureRequest.JsonAsync(ArcadiaConnection.Get(FeatureRequest.Device(deviceId) + "/gpio", cancellationToken));

    /// <summary>Reads the programmed event array through the GPIO read route; there is no separate GET /events registration.</summary>
    public static async Task<JsonElement> GetEventsAsync(int deviceId, GpioDirection direction, int gpioId,
        CancellationToken cancellationToken = default)
    {
        var gpio = await GetAsync(deviceId, direction, gpioId, cancellationToken).ConfigureAwait(false);
        return gpio.GetProperty("settings").GetProperty("events").Clone();
    }

    /// <summary>
    /// Overrides GPIO state on the contacted host, or releases the override with Enabled=null.
    /// The firmware setGPI/setGPO handlers ignore the route deviceId and always act on the host that receives the
    /// request, so only the host alias deviceId 0 is accepted; any other value throws before sending, to avoid
    /// silently controlling a different unit than requested. To control another unit, connect to that unit.
    /// </summary>
    public static Task<RestResponse> SetAsync(int deviceId, GpioDirection direction, SetGpioRequest request,
        CancellationToken cancellationToken = default)
    {
        if (deviceId != 0)
            throw new ArgumentOutOfRangeException(nameof(deviceId), deviceId,
                "GPIO set only supports deviceId 0 (the contacted host): firmware ignores the device id for setGPI/setGPO. Connect to the target unit instead.");
        ArgumentNullException.ThrowIfNull(request);
        FeatureRequest.Id(request.Id, nameof(request.Id));
        var action = direction switch
        {
            GpioDirection.Input => "setGPI",
            GpioDirection.Output => "setGPO",
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };
        return ArcadiaConnection.Post(FeatureRequest.Device(deviceId) + "/" + action, request, cancellationToken);
    }

    /// <summary>Updates only the GPIO label; other GPIO settings are not accepted by this handler.</summary>
    public static Task<RestResponse> SetLabelAsync(int deviceId, GpioDirection direction, int gpioId, string label,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(label);
        return ArcadiaConnection.Put(Path(deviceId, direction, gpioId), new { label }, cancellationToken);
    }

    /// <summary>Adds an input event using nonempty source and destination firmware resource identities.</summary>
    public static Task<RestResponse> CreateInputEventAsync(int deviceId, int gpioId, GpiEventRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = new
        {
            source = FeatureRequest.Identity(request.Source, nameof(request.Source)),
            destination = FeatureRequest.Identity(request.Destination, nameof(request.Destination)),
            action = Action(request.Action)
        };
        return ArcadiaConnection.Post(Events(deviceId, GpioDirection.Input, gpioId), body, cancellationToken);
    }

    /// <summary>Partially updates an input event; null fields are omitted, not sent as JSON null.</summary>
    public static Task<RestResponse> UpdateInputEventAsync(int deviceId, int gpioId, int eventId, UpdateGpiEventRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = new Dictionary<string, object>();
        if (request.Source is not null) body["source"] = FeatureRequest.Identity(request.Source, nameof(request.Source));
        if (request.Destination is not null) body["destination"] = FeatureRequest.Identity(request.Destination, nameof(request.Destination));
        if (request.Action.HasValue) body["action"] = Action(request.Action.Value);
        return ArcadiaConnection.Put(Event(deviceId, GpioDirection.Input, gpioId, eventId), body, cancellationToken);
    }

    /// <summary>Adds an output event using a nonempty firmware res identity.</summary>
    public static Task<RestResponse> CreateOutputEventAsync(int deviceId, int gpioId, GpoEventRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = new
        {
            res = FeatureRequest.Identity(request.Resource, nameof(request.Resource)),
            action = Action(request.Action)
        };
        return ArcadiaConnection.Post(Events(deviceId, GpioDirection.Output, gpioId), body, cancellationToken);
    }

    /// <summary>Partially updates an output event; null fields are omitted, not sent as JSON null.</summary>
    public static Task<RestResponse> UpdateOutputEventAsync(int deviceId, int gpioId, int eventId, UpdateGpoEventRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = new Dictionary<string, object>();
        if (request.Resource is not null) body["res"] = FeatureRequest.Identity(request.Resource, nameof(request.Resource));
        if (request.Action.HasValue) body["action"] = Action(request.Action.Value);
        return ArcadiaConnection.Put(Event(deviceId, GpioDirection.Output, gpioId, eventId), body, cancellationToken);
    }

    /// <summary>Deletes one programmed input or output event, not the GPIO itself.</summary>
    public static Task<RestResponse> DeleteEventAsync(int deviceId, GpioDirection direction, int gpioId, int eventId,
        CancellationToken cancellationToken = default) =>
        ArcadiaConnection.Delete(Event(deviceId, direction, gpioId, eventId), cancellationToken);

    private static string Path(int deviceId, GpioDirection direction, int? gpioId)
    {
        var category = direction switch
        {
            GpioDirection.Input => "gpi",
            GpioDirection.Output => "gpo",
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };
        return FeatureRequest.Device(deviceId) + "/" + category +
            (gpioId.HasValue ? $"/{FeatureRequest.Id(gpioId.Value, nameof(gpioId))}" : "");
    }

    private static string Events(int deviceId, GpioDirection direction, int gpioId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(deviceId);
        return Path(deviceId, direction, gpioId) + "/events";
    }

    private static string Event(int deviceId, GpioDirection direction, int gpioId, int eventId) =>
        Events(deviceId, direction, gpioId) + $"/{FeatureRequest.Id(eventId, nameof(eventId))}";

    private static string Action(GpiEventAction action) => action switch
    {
        GpiEventAction.Crosspoint => "xpt",
        GpiEventAction.Call => "call",
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };

    private static string Action(GpoEventAction action) => action switch
    {
        GpoEventAction.Talk => "talk",
        GpoEventAction.TalkListen => "talklisten",
        GpoEventAction.Call => "call",
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };
}
