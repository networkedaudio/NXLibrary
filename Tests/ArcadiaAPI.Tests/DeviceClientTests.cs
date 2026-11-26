using ArcadiaAPI.Connection;
using ArcadiaAPI.DataClasses;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ArcadiaAPI.Tests;

public sealed class DeviceClientTests
{
    private const string PortPath = "/api/1/devices/7/interfaces/2/ports/131330";
    private const string Ports = "[{\"gid\":\"port-1\",\"port_label\":\"Dante 1\",\"res\":\"" + PortPath + "\",\"port_hwIndex\":0,\"port_config_type\":\"dante\"}]";
    private const string Channels = "[{\"id\":5,\"gid\":\"channel-5\",\"type\":\"partyline\",\"label\":\"Show\"}]";
    private const string Live = "[{\"id\":5,\"type\":\"partyline\",\"participants\":[{\"gid\":\"port-1\",\"joinState\":\"duplex\"}]}]";
    private const string Interfaces = "[{\"audioInterface_id\":2,\"audioInterface_liveStatus\":{\"danteStatus\":{\"deviceName\":\"stage-dante\",\"hardwareName\":\"Brooklyn\"}}}]";

    [Fact]
    public async Task IndependentDevicesHaveSeparateCredentialsTokensAndDetachedSnapshots()
    {
        var firstHandler = new Handler(r => SnapshotResponse(r, "first"));
        var secondHandler = new Handler(r => SnapshotResponse(r, "second"));
        using var first = new ArcadiaDeviceClient("https://first.invalid", "first-user", "p&+=é", firstHandler);
        using var second = new ArcadiaDeviceClient("https://second.invalid", "second-user", "other-password", secondHandler);
        var snapshots = await Task.WhenAll(first.GetSnapshotAsync(), second.GetSnapshotAsync());
        foreach (var (handler, device, user, password) in new[] {
            (firstHandler, "first", "first-user", "p&+=é"),
            (secondHandler, "second", "second-user", "other-password") })
        {
            Assert.Equal(new[] { "/auth/token", "/api/2/devices/interfaces/ports", "/api/1/connections", "/api/2/connections/liveStatus", "/api/1/devices/interfaces" }, handler.Requests.Select(r => r.Path));
            Assert.All(handler.Requests, r => Assert.Equal(device + ".invalid", r.Host));
            Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + password)), handler.Requests[0].Authorization);
            Assert.All(handler.Requests.Skip(1), r => Assert.Equal("Bearer " + device, r.Authorization));
        }
        Assert.Equal("Dante 1", Assert.Single(snapshots[0].Ports).port_label);
        Assert.Equal("channel-5", Assert.Single(snapshots[0].Channels).gid);
        Assert.Equal("duplex", Assert.Single(Assert.Single(snapshots[0].Connections).participants).joinState);
        snapshots[0].Ports[0].port_label = "Changed";
        Assert.Equal("Dante 1", snapshots[1].Ports[0].port_label);
        var refreshed = await first.GetSnapshotAsync();
        Assert.Equal("Dante 1", refreshed.Ports[0].port_label);
        Assert.Equal(1, firstHandler.Requests.Count(r => r.Path == "/auth/token"));
        var status = snapshots[0].Interfaces[0].GetProperty("audioInterface_liveStatus").GetProperty("danteStatus");
        first.Dispose();
        Assert.Equal("stage-dante", status.GetProperty("deviceName").GetString());
        Assert.Equal("Brooklyn", status.GetProperty("hardwareName").GetString());
        Assert.True(firstHandler.Disposed);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => first.GetSnapshotAsync());
        await second.GetSnapshotAsync();
    }

    [Theory]
    [InlineData(true, "join")]
    [InlineData(false, "leave")]
    public async Task MembershipUsesPortResourceAndExistingChannelChangesPayload(bool joined, string action)
    {
        var handler = new Handler(r => r.Path == "/auth/token" ? Json("{\"token\":\"valid\"}") : new HttpResponseMessage(HttpStatusCode.NoContent));
        using var client = new ArcadiaDeviceClient("https://device.invalid", "user", "password", handler);
        await client.SetMembershipAsync(Port(), Channel(), joined);
        var request = handler.Requests[1];
        Assert.Equal("POST", request.Method);
        Assert.Equal(PortPath + "/" + action, request.Path);
        Assert.Equal("Bearer valid", request.Authorization);
        Assert.Equal("application/json; charset=utf-8", request.ContentType);
        using var document = JsonDocument.Parse(request.Body!);
        var body = document.RootElement;
        Assert.Equal(3, body.EnumerateObject().Count());
        Assert.Equal("/api/1/connections/5", body.GetProperty("target").GetString());
        Assert.Equal("port-1", body.GetProperty("gid").GetString());
        Assert.Equal("channel-5", body.GetProperty("dest").GetProperty("gid").GetString());
        Assert.Equal(5, body.GetProperty("dest").GetProperty("id").GetInt32());
        Assert.Equal("partyline", body.GetProperty("dest").GetProperty("type").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnauthorizedRefreshesOnceAndReplaysIdenticalMembership(bool alwaysUnauthorized)
    {
        var logins = 0;
        var writes = 0;
        var handler = new Handler(r => r.Path == "/auth/token"
            ? Json("{\"token\":\"token-" + ++logins + "\"}")
            : new HttpResponseMessage(++writes == 1 || alwaysUnauthorized ? HttpStatusCode.Unauthorized : HttpStatusCode.NoContent));
        using var client = new ArcadiaDeviceClient("https://device.invalid", "user", "password", handler);
        if (alwaysUnauthorized)
        {
            var exception = await Assert.ThrowsAsync<ArcadiaRequestException>(() => client.SetMembershipAsync(Port(), Channel(), true));
            Assert.Equal(HttpStatusCode.Unauthorized, exception.StatusCode);
        }
        else await client.SetMembershipAsync(Port(), Channel(), true);
        Assert.Equal(2, logins);
        Assert.Equal(2, writes);
        Assert.Equal(handler.Requests[1].Body, handler.Requests[3].Body);
        Assert.Equal("Bearer token-1", handler.Requests[1].Authorization);
        Assert.Equal("Bearer token-2", handler.Requests[3].Authorization);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{\"token\":null}")]
    [InlineData("{\"token\":5}")]
    [InlineData("{\"token\":\"\"}")]
    [InlineData("{\"token\":\"bad\\r\\nheader\"}")]
    [InlineData("not-json")]
    public async Task MalformedAuthenticationIsRejected(string payload)
    {
        var handler = new Handler(_ => Json(payload));
        using var client = new ArcadiaDeviceClient("https://device.invalid", "user", "password", handler);
        await Assert.ThrowsAnyAsync<JsonException>(() => client.GetSnapshotAsync());
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData("/api/2/devices/interfaces/ports", "null")]
    [InlineData("/api/2/devices/interfaces/ports", "{}")]
    [InlineData("/api/2/devices/interfaces/ports", "[null]")]
    [InlineData("/api/2/devices/interfaces/ports", "[{}]")]
    [InlineData("/api/1/connections", "[null]")]
    [InlineData("/api/1/connections", "[{}]")]
    [InlineData("/api/2/connections/liveStatus", "[null]")]
    [InlineData("/api/2/connections/liveStatus", "[{\"id\":5,\"type\":\"partyline\",\"participants\":[null]}]")]
    [InlineData("/api/2/connections/liveStatus", "[{\"id\":5,\"type\":\"partyline\",\"participants\":[{}]}]")]
    [InlineData("/api/2/connections/liveStatus", "[{\"id\":5,\"type\":\"partyline\"}]")]
    [InlineData("/api/1/devices/interfaces", "null")]
    [InlineData("/api/1/devices/interfaces", "{}")]
    [InlineData("/api/1/devices/interfaces", "[null]")]
    [InlineData("/api/1/devices/interfaces", "invalid")]
    public async Task MalformedSnapshotsFailWithoutPoisoningNextRead(string path, string payload)
    {
        var broken = true;
        var handler = new Handler(r => broken && r.Path == path ? Json(payload) : SnapshotResponse(r, "valid"));
        using var client = new ArcadiaDeviceClient("https://device.invalid", "user", "password", handler);
        await Assert.ThrowsAnyAsync<JsonException>(() => client.GetSnapshotAsync());
        broken = false;
        var snapshot = await client.GetSnapshotAsync();
        Assert.Equal("port-1", Assert.Single(snapshot.Ports).gid);
        Assert.Equal(5, Assert.Single(snapshot.Channels).id);
        Assert.Single(snapshot.Connections);
        Assert.Equal(JsonValueKind.Array, snapshot.Interfaces.ValueKind);
    }

    [Theory]
    [InlineData("https://other.invalid/api/1/devices/7/interfaces/2/ports/3")]
    [InlineData("//other.invalid/api/1/devices/7/interfaces/2/ports/3")]
    [InlineData("/api/1/devices/7/interfaces/2/ports/3/../4")]
    [InlineData("/api/1/devices/7/interfaces/2/ports/%33")]
    [InlineData("/api/1/devices/7/interfaces/2/ports/3?next=other")]
    [InlineData("/api/1/devices/7/interfaces/2/ports/3#fragment")]
    [InlineData("/api/1/devices/7/interfaces/2/ports/3\\join")]
    [InlineData("/api/1/devices/7/interfaces/2/ports/3\n")]
    [InlineData("")]
    public async Task InvalidPortResourcesNeverAuthenticateOrSend(string resource)
    {
        var handler = new Handler(_ => throw new InvalidOperationException("No request expected."));
        using var client = new ArcadiaDeviceClient("https://device.invalid", "user", "password", handler);
        var port = Port();
        port.res = resource;
        await Assert.ThrowsAsync<ArgumentException>(() => client.SetMembershipAsync(port, Channel(), true));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("port")]
    [InlineData("channel")]
    [InlineData("type")]
    [InlineData("id")]
    public async Task IncompleteMembershipNeverSends(string missing)
    {
        var handler = new Handler(_ => throw new InvalidOperationException("No request expected."));
        using var client = new ArcadiaDeviceClient("https://device.invalid", "user", "password", handler);
        var port = Port();
        var channel = Channel();
        if (missing == "port") port.gid = "";
        if (missing == "channel") channel.gid = "";
        if (missing == "type") channel.type = "";
        if (missing == "id") channel.id = 0;
        await Assert.ThrowsAsync<ArgumentException>(() => client.SetMembershipAsync(port, channel, true));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("https://device.invalid/path")]
    [InlineData("https://user:secret@device.invalid")]
    [InlineData("https://device.invalid/?secret=value")]
    [InlineData("https://device.invalid/#fragment")]
    [InlineData("ftp://device.invalid")]
    [InlineData("device.invalid")]
    public void InvalidOriginsAreRejected(string origin)
    {
        Assert.Throws<ArgumentException>(() => new ArcadiaDeviceClient(origin, "user", "password"));
    }

    [Theory]
    [InlineData(true, HttpStatusCode.Redirect)]
    [InlineData(false, HttpStatusCode.TemporaryRedirect)]
    [InlineData(false, HttpStatusCode.InternalServerError)]
    public async Task RedirectsAndServerErrorsAreNotRetriedOrExposed(bool authenticationFailure, HttpStatusCode status)
    {
        var handler = new Handler(r => r.Path == "/auth/token" && !authenticationFailure
            ? Json("{\"token\":\"valid\"}")
            : new HttpResponseMessage(status) { Content = new StringContent("secret-body"), Headers = { Location = new Uri("https://other.invalid") } });
        using var client = new ArcadiaDeviceClient("https://device.invalid", "user", "password", handler);
        var exception = await Assert.ThrowsAsync<ArcadiaRequestException>(() => client.GetSnapshotAsync());
        Assert.Equal(status, exception.StatusCode);
        Assert.Null(exception.ResponseBody);
        Assert.DoesNotContain("secret-body", exception.ToString());
        Assert.Equal(authenticationFailure ? 1 : 2, handler.Requests.Count);
    }

    [Fact]
    public async Task CancellationDoesNotAuthenticate()
    {
        var handler = new Handler(_ => throw new InvalidOperationException("No request expected."));
        using var client = new ArcadiaDeviceClient("https://device.invalid", "user", "password", handler);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetSnapshotAsync(cancelled.Token));
        Assert.Empty(handler.Requests);
    }

    private static DataClasses.Ports.Root Port() => new() { gid = "port-1", res = PortPath };
    private static Channel Channel() => new() { id = 5, gid = "channel-5", type = "partyline" };

    private static HttpResponseMessage SnapshotResponse(Request request, string token) => request.Path switch
    {
        "/auth/token" => Json("{\"token\":\"" + token + "\"}"),
        "/api/2/devices/interfaces/ports" => Json(Ports),
        "/api/1/connections" => Json(Channels),
        "/api/2/connections/liveStatus" => Json(Live),
        "/api/1/devices/interfaces" => Json(Interfaces),
        _ => throw new InvalidOperationException("Unexpected route.")
    };

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    private sealed record Request(string Host, string Path, string Method, string? Authorization, string? Body, string? ContentType);

    private sealed class Handler(Func<Request, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<Request> Requests { get; } = [];
        public bool Disposed { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var recorded = new Request(request.RequestUri!.Host, request.RequestUri.AbsolutePath, request.Method.Method,
                request.Headers.Authorization?.ToString(), request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken),
                request.Content?.Headers.ContentType?.ToString());
            Requests.Add(recorded);
            return respond(recorded);
        }
        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
