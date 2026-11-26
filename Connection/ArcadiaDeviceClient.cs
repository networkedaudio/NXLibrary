using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArcadiaAPI.DataClasses;

namespace ArcadiaAPI.Connection;

/// <summary>An independently authenticated REST client for one Arcadia origin.</summary>
public sealed class ArcadiaDeviceClient : IDisposable
{
    private static readonly Regex PortResource = new(@"\A/api/1/devices/[0-9]+/interfaces/[0-9]+/ports/[0-9]+\z");
    private readonly HttpClient http;
    private readonly string basicCredentials;
    private readonly SemaphoreSlim authentication = new(1, 1);
    private string? token;
    private bool disposed;

    /// <summary>Creates a client without connecting. The client owns and disposes the supplied handler.</summary>
    public ArcadiaDeviceClient(string origin, string username, string password, HttpMessageHandler? handler = null)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0)
            throw new ArgumentException("Use an absolute HTTP(S) origin without a path or credentials.", nameof(origin));
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        if (username.Contains(':')) throw new ArgumentException("Basic authentication usernames cannot contain ':'.", nameof(username));
        basicCredentials = Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + password));
        if (handler is HttpClientHandler clientHandler) clientHandler.AllowAutoRedirect = false;
        if (handler is SocketsHttpHandler socketsHandler) socketsHandler.AllowAutoRedirect = false;
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(uri.GetLeftPart(UriPartial.Authority) + "/"),
            Timeout = TimeSpan.FromSeconds(15)
        };
    }

    /// <summary>The selected HTTP(S) origin, without credentials.</summary>
    public Uri Origin => http.BaseAddress!;

    /// <summary>Authenticates without issuing a device operation.</summary>
    public async Task AuthenticateAsync(CancellationToken cancellationToken = default) =>
        _ = await GetTokenAsync(null, cancellationToken);

    /// <summary>Reads the host record, including network settings and live status where available.</summary>
    /// <remarks>The returned object may contain sensitive configuration; protect and redact it.</remarks>
    public async Task<JsonElement> GetHostAsync(CancellationToken cancellationToken = default) =>
        Features.InformationResponse.Object(await GetJsonAsync("api/1/devices/0", cancellationToken), "device");

    /// <summary>Reads all device records, including network settings and live status where available.</summary>
    public async Task<JsonElement> GetDevicesAsync(CancellationToken cancellationToken = default) =>
        Features.InformationResponse.Array(await GetJsonAsync("api/1/devices", cancellationToken), "devices");

    /// <summary>Reads version 2 device records, including reported network interfaces.</summary>
    public async Task<JsonElement> GetDevicesV2Async(CancellationToken cancellationToken = default) =>
        Features.InformationResponse.Array(await GetJsonAsync("api/2/devices", cancellationToken), "devices");

    /// <summary>Reads all audio interfaces; these are distinct from Ethernet interfaces.</summary>
    public async Task<JsonElement> GetInterfacesAsync(CancellationToken cancellationToken = default) =>
        Features.InformationResponse.Array(await GetJsonAsync("api/1/devices/interfaces", cancellationToken), "interfaces");

    /// <summary>Reads all audio ports, including IVC settings where reported.</summary>
    public async Task<JsonElement> GetPortsAsync(CancellationToken cancellationToken = default) =>
        Features.InformationResponse.Array(await GetJsonAsync("api/1/devices/interfaces/ports", cancellationToken), "ports");

    /// <summary>Reads configured IFBs.</summary>
    public async Task<JsonElement> GetIfbsAsync(CancellationToken cancellationToken = default) =>
        Features.InformationResponse.Array(await GetJsonAsync("api/1/ifbs", cancellationToken), "IFBs");

    /// <summary>Reads all endpoints, including IVC and AES67 network details where reported.</summary>
    /// <remarks>Endpoint settings may contain credentials; protect and redact the returned data.</remarks>
    public async Task<JsonElement> GetEndpointsAsync(CancellationToken cancellationToken = default) =>
        Features.InformationResponse.Array(await GetJsonAsync("api/1/devices/endpoints", cancellationToken), "endpoints");

    public async Task<ArcadiaDeviceSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default)
    {
        var ports = await GetValidatedPortsAsync(cancellationToken);
        var channels = await GetValidatedChannelsAsync(cancellationToken);
        var connections = await GetConnectionStatusAsync(cancellationToken);
        var interfaces = await GetJsonAsync("api/1/devices/interfaces", cancellationToken);
        if (interfaces.ValueKind != JsonValueKind.Array || interfaces.EnumerateArray().Any(i => i.ValueKind != JsonValueKind.Object))
            throw new JsonException("Expected an interfaces array of objects.");
        return new ArcadiaDeviceSnapshot(ports, channels, connections, interfaces);
    }

    /// <summary>Reads only identity metadata used by aggregate listen monitoring.</summary>
    public async Task<(IReadOnlyList<DataClasses.Ports.Root> Ports, IReadOnlyList<Channel> Channels, JsonElement Endpoints)>
        GetListenConfigurationAsync(CancellationToken cancellationToken = default) =>
        (await GetValidatedPortsAsync(cancellationToken), await GetValidatedChannelsAsync(cancellationToken), await GetEndpointsAsync(cancellationToken));

    private async Task<IReadOnlyList<DataClasses.Ports.Root>> GetValidatedPortsAsync(CancellationToken cancellationToken)
    {
        var ports = ReadArray<DataClasses.Ports.Root>(await GetJsonAsync("api/2/devices/interfaces/ports", cancellationToken));
        if (ports.Any(p => string.IsNullOrWhiteSpace(p.gid) || p.port_label == null || !ValidPortResource(p.res)) ||
            ports.Select(p => p.gid).Distinct().Count() != ports.Count)
            throw new JsonException("Ports require unique GIDs, labels and valid port resources.");
        return ports.AsReadOnly();
    }

    private async Task<IReadOnlyList<Channel>> GetValidatedChannelsAsync(CancellationToken cancellationToken)
    {
        var channels = ReadArray<Channel>(await GetJsonAsync("api/1/connections", cancellationToken));
        if (channels.Any(c => c.id <= 0 || string.IsNullOrWhiteSpace(c.gid) || string.IsNullOrWhiteSpace(c.type) || c.label == null) ||
            channels.Select(c => c.id).Distinct().Count() != channels.Count ||
            channels.Select(c => c.gid).Distinct().Count() != channels.Count)
            throw new JsonException("Channels require unique positive IDs, GIDs, types and labels.");
        return channels.AsReadOnly();
    }

    /// <summary>Reads only live connection membership, without refetching device configuration.</summary>
    public async Task<IReadOnlyList<DataClasses.Connections.Root>> GetConnectionStatusAsync(CancellationToken cancellationToken = default)
    {
        var connections = ReadArray<DataClasses.Connections.Root>(await GetJsonAsync("api/2/connections/liveStatus", cancellationToken));
        if (connections.Any(c => c.id <= 0 || string.IsNullOrWhiteSpace(c.type) || c.participants == null ||
                c.participants.Any(p => p == null || string.IsNullOrWhiteSpace(p.gid))) ||
            connections.Select(c => c.id).Distinct().Count() != connections.Count)
            throw new JsonException("Live connections require unique positive IDs, types and participants with GIDs.");
        return connections.AsReadOnly();
    }

    public async Task SetMembershipAsync(DataClasses.Ports.Root port, Channel channel, bool joined,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(port);
        ArgumentNullException.ThrowIfNull(channel);
        if (!ValidPortResource(port.res))
            throw new ArgumentException("Expected '/api/1/devices/{d}/interfaces/{i}/ports/{p}' with numeric IDs.", nameof(port));
        if (string.IsNullOrWhiteSpace(port.gid)) throw new ArgumentException("A port GID is required.", nameof(port));
        if (channel.id <= 0 || string.IsNullOrWhiteSpace(channel.gid) || string.IsNullOrWhiteSpace(channel.type))
            throw new ArgumentException("A positive channel ID, GID and type are required.", nameof(channel));
        var body = JsonSerializer.Serialize(new ChannelChanges(port.gid, channel.gid, channel.type, channel.id).root);
        using var response = await SendAsync(HttpMethod.Post, port.res.TrimStart('/') + (joined ? "/join" : "/leave"), body, cancellationToken);
    }

    private static bool ValidPortResource(string? resource) => resource != null && PortResource.IsMatch(resource);

    private static List<T> ReadArray<T>(JsonElement json) where T : class
    {
        if (json.ValueKind != JsonValueKind.Array) throw new JsonException("Expected a JSON array.");
        var items = json.Deserialize<List<T>>()!;
        if (items.Any(i => i == null)) throw new JsonException("Array entries cannot be null.");
        return items;
    }

    private async Task<JsonElement> GetJsonAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, path, null, cancellationToken);
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        return document.RootElement.Clone();
    }

    private async Task<string> GetTokenAsync(string? rejectedToken, CancellationToken cancellationToken)
    {
        await authentication.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (token != null && token != rejectedToken) return token;
            using var request = new HttpRequestMessage(HttpMethod.Post, "auth/token");
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basicCredentials);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var response = await http.SendAsync(request, cancellationToken);
            EnsureSuccess(response, "authentication");
            using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("token", out var value) || value.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(value.GetString()) || value.GetString()!.Any(c => c <= ' ' || c > '~'))
                throw new JsonException("Authentication response requires a nonempty token without whitespace or control characters.");
            return token = value.GetString()!;
        }
        finally { authentication.Release(); }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? body, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var accessToken = await GetTokenAsync(null, cancellationToken);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                response.Dispose();
                accessToken = await GetTokenAsync(accessToken, cancellationToken);
                continue;
            }
            if (!response.IsSuccessStatusCode)
            {
                using (response) EnsureSuccess(response, "request");
            }
            return response;
        }
        throw new InvalidOperationException("Authentication retry exhausted.");
    }

    private static void EnsureSuccess(HttpResponseMessage response, string operation)
    {
        if (!response.IsSuccessStatusCode)
            throw new ArcadiaRequestException($"Arcadia {operation} failed: HTTP {(int)response.StatusCode}.", null, response.StatusCode, null,
                isAuthenticationFailure: operation == "authentication");
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        token = null;
        http.Dispose();
        // In-flight requests may still release the authentication semaphore.
    }
}

/// <summary>A detached REST snapshot; DTOs remain mutable for compatibility with the existing data classes.</summary>
public sealed class ArcadiaDeviceSnapshot
{
    internal ArcadiaDeviceSnapshot(IReadOnlyList<DataClasses.Ports.Root> ports, IReadOnlyList<Channel> channels,
        IReadOnlyList<DataClasses.Connections.Root> connections, JsonElement interfaces)
    {
        Ports = ports;
        Channels = channels;
        Connections = connections;
        Interfaces = interfaces;
    }

    public IReadOnlyList<DataClasses.Ports.Root> Ports { get; }
    public IReadOnlyList<Channel> Channels { get; }
    public IReadOnlyList<DataClasses.Connections.Root> Connections { get; }
    public JsonElement Interfaces { get; }
}
