using ArcadiaAPI.Connection;
using ArcadiaAPI.CurrentState;
using ArcadiaAPI.DataClasses;
using ArcadiaAPI.Features;
using System.Net;
using System.Text.Json;

namespace ArcadiaAPI.Tests;

/// <summary>
/// Offline route/body contracts for the firmware-backed feature API. Expected shapes mirror
/// firmware/web/server/init.ts registrations and common/rest request schemas; no firmware is read at runtime.
/// </summary>
public sealed class FeatureContractTests : IAsyncLifetime
{
    private RecordingHandler handler = null!;
    private Func<RecordedRequest, string> respond = _ => "{}";
    private Func<RecordedRequest, HttpStatusCode> respondStatus = _ => HttpStatusCode.OK;

    public async Task InitializeAsync()
    {
        State.Clear();
        handler = new RecordingHandler(r => r.Path == "/auth/token"
            ? RecordingHandler.Json("{\"token\":\"test-token\"}")
            : RecordingHandler.Json(respond(r), respondStatus(r)));
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);
    }

    public Task DisposeAsync() => ArcadiaConnection.DisconnectAsync();

    private RecordedRequest Last => Assert.Single(handler.Requests, r => r.Path != "/auth/token");

    private void AssertNoWrite() => Assert.All(handler.Requests, r => Assert.Equal("/auth/token", r.Path));

    private void AssertRequest(string method, string path, string? body)
    {
        var request = Last;
        Assert.Equal(method, request.Method);
        Assert.Equal(path, request.Path);
        if (body is null) Assert.True(string.IsNullOrEmpty(request.Body), $"Unexpected body: {request.Body}");
        else AssertJson(body, request.Body);
    }

    private static void AssertJson(string expected, string? actual)
    {
        Assert.NotNull(actual);
        using var e = JsonDocument.Parse(expected);
        using var a = JsonDocument.Parse(actual!);
        Assert.True(JsonEquals(e.RootElement, a.RootElement), $"Expected {expected} but was {actual}");
    }

    private static bool JsonEquals(JsonElement x, JsonElement y)
    {
        if (x.ValueKind != y.ValueKind) return false;
        switch (x.ValueKind)
        {
            case JsonValueKind.Object:
                var xs = x.EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
                var ys = y.EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
                return xs.Count == ys.Count && xs.All(p => ys.TryGetValue(p.Key, out var v) && JsonEquals(p.Value, v));
            case JsonValueKind.Array:
                return x.GetArrayLength() == y.GetArrayLength() && x.EnumerateArray().Zip(y.EnumerateArray()).All(p => JsonEquals(p.First, p.Second));
            default:
                return x.GetRawText() == y.GetRawText();
        }
    }

    private static (string Path, Dictionary<string, string> Query) SplitQuery(string pathAndQuery)
    {
        var parts = pathAndQuery.Split('?', 2);
        var query = parts.Length == 1 ? new Dictionary<string, string>() : parts[1].Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
        return (parts[0], query);
    }

    // init.ts 1112-1146: GET api/:version/capabilities/{devices|interfaces|connections}/:type?, capabilities/linkgroup.
    [Fact]
    public async Task CapabilityDiscoveryUsesVersionOneReadRoutes()
    {
        respond = _ => "{\"fixture\":true}";
        var results = new[]
        {
            await CapabilityDiscovery.GetDevicesAsync(),
            await CapabilityDiscovery.GetDevicesAsync("NEP-ARCADIA"),
            await CapabilityDiscovery.GetInterfacesAsync("AIC"),
            await CapabilityDiscovery.GetConnectionsAsync(),
            await CapabilityDiscovery.GetLinkGroupAsync(),
            await CapabilityDiscovery.GetApiVersionAsync(),
            await CapabilityDiscovery.GetLocalDeviceIdentitiesAsync(),
            await CapabilityDiscovery.GetHostIdentityAsync()
        };
        Assert.All(results, r => Assert.True(r.GetProperty("fixture").GetBoolean()));
        var calls = handler.Requests.Skip(1).ToArray();
        Assert.All(calls, r => { Assert.Equal("GET", r.Method); Assert.True(string.IsNullOrEmpty(r.Body)); });
        Assert.Equal(new[]
        {
            "/api/1/capabilities/devices",
            "/api/1/capabilities/devices/NEP-ARCADIA",
            "/api/1/capabilities/interfaces/AIC",
            "/api/1/capabilities/connections",
            "/api/1/capabilities/linkgroup",
            "/api/version",
            "/api/1/devices",
            "/api/1/devices/0"
        }, calls.Select(r => r.Path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task CapabilityTypeMustBeNonEmpty(string type)
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => CapabilityDiscovery.GetDevicesAsync(type));
        AssertNoWrite();
    }

    // init.ts 1703-1731 (userApi=2), rolesets_post_add / rolesets_post_clone schemas.
    [Fact]
    public async Task RolesetCreateCloneDeleteUseVersionTwoContracts()
    {
        await RolesetOperations.CreateAsync(new CreateRolesetRequest("Director", "DIR", true));
        AssertRequest("POST", "/api/2/rolesets", "{\"name\":\"Director\",\"label\":\"DIR\",\"addressable\":true}");
        handler.Requests.Clear();

        await RolesetOperations.CloneAsync(7, new CloneRolesetRequest(99, false));
        AssertRequest("POST", "/api/2/rolesets/7/clone", "{\"quantity\":99,\"reuseKeyset\":false}");
        handler.Requests.Clear();

        await RolesetOperations.DeleteAsync(7);
        AssertRequest("DELETE", "/api/2/rolesets/7", null);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(-1)]
    public async Task RolesetCloneQuantityOutsideOneToNinetyNineDoesNotWrite(int quantity)
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => RolesetOperations.CloneAsync(7, new CloneRolesetRequest(quantity, true)));
        AssertNoWrite();
    }

    [Fact]
    public async Task RolesetInvalidIdentitiesDoNotWrite()
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => RolesetOperations.CreateAsync(new CreateRolesetRequest("", "DIR", false)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => RolesetOperations.CreateAsync(new CreateRolesetRequest("Director", " ", false)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => RolesetOperations.CloneAsync(-1, new CloneRolesetRequest(1, true)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => RolesetOperations.DeleteAsync(-1));
        AssertNoWrite();
    }

    // init.ts 1733-1752 roleset session routes; sessions_post_add / sessions_put_update schemas;
    // rolesetRoute.ts 138-215 (roleset GET with gid + sessions), 523-735 (session handlers); sessionConfigRoute.ts 127-470.
    private const string Roleset7 = "{\"id\":7,\"gid\":\"rs-gid\",\"label\":\"DIR\",\"sessions\":{\"S.NEP\":{\"gid\":\"s-gid\",\"data\":{\"id\":3,\"type\":\"S.NEP\"}}}}";
    private const string NepSession = "{\"S.NEP\":{\"gid\":\"s-gid\",\"data\":{\"id\":3,\"type\":\"S.NEP\",\"label\":\"Panel\"},\"res\":\"r\",\"live\":{}}}";

    [Fact]
    public async Task SessionReadsUseRolesetAndTypedRoutes()
    {
        respond = r => r.Path == "/api/2/rolesets/7" ? Roleset7 : NepSession;
        var list = await SessionOperations.ListAsync(7);
        Assert.True(list.TryGetProperty("S.NEP", out _));
        var session = await SessionOperations.GetAsync(7, "S.NEP");
        Assert.Equal("s-gid", session!.Value.GetProperty("gid").GetString());
        Assert.Equal(new[] { "/api/2/rolesets/7", "/api/2/rolesets/7/sessions/S.NEP" }, Calls.Select(r => r.Path));
        Assert.All(Calls, r => Assert.Equal("GET", r.Method));

        respond = _ => "{}";
        Assert.Null(await SessionOperations.GetAsync(7, "B.FSII"));
    }

    [Fact]
    public async Task SessionCreateSendsConfirmedRolesetGidAsOwner()
    {
        respond = r => r.Method == "GET" ? Roleset7 : "{\"id\":3,\"gid\":\"s-gid\",\"owner\":\"rs-gid\"}";
        using var settings = JsonDocument.Parse("{\"defaultRole\":12,\"assignedDeviceId\":1,\"pin\":\"1234\"}");
        await SessionOperations.CreateAsync(7, "S.NEP", new CreateRolesetSessionRequest("Panel", settings.RootElement));
        var calls = Calls;
        Assert.Equal(2, calls.Length);
        Assert.Equal(("GET", "/api/2/rolesets/7"), (calls[0].Method, calls[0].Path));
        Assert.Equal(("POST", "/api/2/rolesets/7/sessions/S.NEP"), (calls[1].Method, calls[1].Path));
        AssertJson("{\"owner\":\"rs-gid\",\"label\":\"Panel\",\"settings\":{\"defaultRole\":12,\"assignedDeviceId\":1,\"pin\":\"1234\"}}", calls[1].Body);
    }

    [Fact]
    public async Task SessionUpdateAndDeleteTargetRolesetOwnedSession()
    {
        respond = r => r.Method == "GET" ? NepSession : "{}";
        using var settings = JsonDocument.Parse("{\"defaultRole\":14}");
        await SessionOperations.UpdateAsync(7, "S.NEP", new UpdateRolesetSessionRequest(Settings: settings.RootElement));
        Assert.Equal(("GET", "/api/2/rolesets/7/sessions/S.NEP"), (Calls[0].Method, Calls[0].Path));
        Assert.Equal(("PUT", "/api/2/rolesets/7/sessions/S.NEP/3"), (Calls[1].Method, Calls[1].Path));
        AssertJson("{\"gid\":\"s-gid\",\"settings\":{\"defaultRole\":14}}", Calls[1].Body);
        handler.Requests.Clear();

        await SessionOperations.UpdateAsync(7, "S.NEP", new UpdateRolesetSessionRequest("Renamed", true));
        AssertJson("{\"gid\":\"s-gid\",\"label\":\"Renamed\",\"addressable\":true,\"settings\":{}}", Calls[1].Body);
        handler.Requests.Clear();

        await SessionOperations.DeleteAsync(7, "S.NEP");
        Assert.Equal(("DELETE", "/api/2/rolesets/7/sessions/S.NEP/3"), (Calls[1].Method, Calls[1].Path));
        Assert.True(string.IsNullOrEmpty(Calls[1].Body));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"S.NEP\":{}}")]
    [InlineData("{\"S.NEP\":{\"gid\":\"s-gid\",\"data\":{}}}")]
    [InlineData("{\"S.NEP\":{\"gid\":\"s-gid\",\"data\":{\"id\":-1}}}")]
    public async Task MissingSessionFailsClosedWithoutWrite(string sessions)
    {
        respond = _ => sessions;
        await Assert.ThrowsAsync<InvalidOperationException>(() => SessionOperations.UpdateAsync(7, "S.NEP", new UpdateRolesetSessionRequest("x")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => SessionOperations.DeleteAsync(7, "S.NEP"));
        AssertNoMutation();
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "{\"ok\":false,\"message\":\"Cannot find user\"}")]
    [InlineData(HttpStatusCode.OK, "{\"id\":8,\"gid\":\"other\"}")]
    [InlineData(HttpStatusCode.OK, "{\"id\":7,\"gid\":\"\"}")]
    [InlineData(HttpStatusCode.OK, "[]")]
    public async Task UnconfirmedRolesetNeverCreatesSession(HttpStatusCode status, string roleset)
    {
        respondStatus = _ => status;
        respond = _ => roleset;
        using var settings = JsonDocument.Parse("{}");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SessionOperations.CreateAsync(7, "S.NEP", new CreateRolesetSessionRequest("Panel", settings.RootElement)));
        AssertNoMutation();
    }

    [Theory]
    [InlineData("S.NEP", "Panel", "[]")]
    [InlineData("S.NEP", "Panel", "{\"unknown\":1}")]
    [InlineData("S.NEP", "Panel", "{\"defaultRole\":\"12\"}")]
    [InlineData("S.NEP", "Panel", "{\"defaultRole\":1.5}")]
    [InlineData("S.NEP", "Panel", "{\"pin\":1234}")]
    [InlineData("S.NEP", "Panel", "{\"roleOverride\":[]}")]
    [InlineData("S.NEP", "Panel", "{\"addressable\":\"yes\"}")]
    [InlineData("S.NEP", "", "{}")]
    [InlineData("A.CCM", "Panel", "{}")]
    [InlineData("P.LQAIC", "Panel", "{}")]
    [InlineData("s.nep", "Panel", "{}")]
    public async Task InvalidSessionCreateSendsNothing(string type, string label, string settings)
    {
        using var json = JsonDocument.Parse(settings);
        await Assert.ThrowsAnyAsync<ArgumentException>(() => SessionOperations.CreateAsync(7, type, new CreateRolesetSessionRequest(label, json.RootElement)));
        AssertNoWrite();
    }

    [Fact]
    public async Task InvalidSessionUpdateAndIdsSendNothing()
    {
        using var role = JsonDocument.Parse("{\"role\":\"x\"}");
        using var addressable = JsonDocument.Parse("{\"addressable\":true}");
        using var empty = JsonDocument.Parse("{}");
        await Assert.ThrowsAnyAsync<ArgumentException>(() => SessionOperations.UpdateAsync(7, "S.NEP", new UpdateRolesetSessionRequest()));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => SessionOperations.UpdateAsync(7, "S.NEP", new UpdateRolesetSessionRequest(" ")));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => SessionOperations.UpdateAsync(7, "S.NEP", new UpdateRolesetSessionRequest(Settings: role.RootElement)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => SessionOperations.UpdateAsync(7, "S.NEP", new UpdateRolesetSessionRequest(Settings: addressable.RootElement)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => SessionOperations.UpdateAsync(7, "S.NEP", null!));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => SessionOperations.CreateAsync(0, "S.NEP", new CreateRolesetSessionRequest("P", empty.RootElement)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => SessionOperations.DeleteAsync(-1, "S.NEP"));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => SessionOperations.ListAsync(0));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => SessionOperations.GetAsync(7, "S.CCM"));
        AssertNoWrite();
    }

    // init.ts 1615-1638 (roleApi=2), keysets_post_add_2 / keysets_post_reset schemas.
    [Fact]
    public async Task KeysetCreateDeleteResetUseVersionTwoContracts()
    {
        using var settings = JsonDocument.Parse("{\"keys\":[]}");
        await KeysetOperations.CreateAsync(new CreateKeysetRequest("NEP", settings.RootElement, "Station"));
        AssertRequest("POST", "/api/2/keysets", "{\"type\":\"NEP\",\"settings\":{\"keys\":[]},\"label\":\"Station\"}");
        handler.Requests.Clear();

        await KeysetOperations.ResetAsync(12);
        AssertRequest("POST", "/api/2/keysets/12/reset", "{}");
        handler.Requests.Clear();

        await KeysetOperations.DeleteAsync(12);
        AssertRequest("DELETE", "/api/2/keysets/12", null);
    }

    [Fact]
    public async Task KeysetInvalidContractsDoNotWrite()
    {
        using var settings = JsonDocument.Parse("{}");
        using var array = JsonDocument.Parse("[]");
        await Assert.ThrowsAnyAsync<ArgumentException>(() => KeysetOperations.CreateAsync(new CreateKeysetRequest("NEP-ARCADIA", settings.RootElement)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => KeysetOperations.CreateAsync(new CreateKeysetRequest("", settings.RootElement)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => KeysetOperations.CreateAsync(new CreateKeysetRequest("NEP", array.RootElement)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => KeysetOperations.CreateAsync(new CreateKeysetRequest("NEP", default)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => KeysetOperations.CreateAsync(new CreateKeysetRequest("NEP", settings.RootElement, " ")));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => KeysetOperations.CreateAsync(new CreateKeysetRequest("NEP", settings.RootElement, null, new string('d', 101))));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => KeysetOperations.ResetAsync(-1));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => KeysetOperations.DeleteAsync(-1));
        AssertNoWrite();
    }

    // init.ts 1404-1411 NEP-only changeassociation, endpoints_post_changeassociation schema (association.gid nullable).
    [Fact]
    public async Task ChangeAssociationSendsExplicitNullForRemoval()
    {
        await EndpointOperations.ChangeAssociationAsync(3, 9, new ChangeEndpointAssociationRequest(new EndpointAssociation(null)));
        AssertRequest("POST", "/api/1/devices/3/endpoints/9/changeassociation", "{\"association\":{\"gid\":null}}");
        handler.Requests.Clear();

        await EndpointOperations.ChangeAssociationAsync(0, 9, new ChangeEndpointAssociationRequest(new EndpointAssociation("role-gid"), "endpoint-gid"));
        AssertRequest("POST", "/api/1/devices/0/endpoints/9/changeassociation", "{\"association\":{\"gid\":\"role-gid\"},\"gid\":\"endpoint-gid\"}");
    }

    [Fact]
    public async Task ChangeAssociationInvalidIdentitiesDoNotWrite()
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.ChangeAssociationAsync(3, 9, new ChangeEndpointAssociationRequest(new EndpointAssociation(""))));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.ChangeAssociationAsync(3, 9, new ChangeEndpointAssociationRequest(new EndpointAssociation("g"), " ")));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.ChangeAssociationAsync(3, 9, new ChangeEndpointAssociationRequest(null!)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.ChangeAssociationAsync(-1, 9, new ChangeEndpointAssociationRequest(new EndpointAssociation(null))));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.ChangeAssociationAsync(3, -1, new ChangeEndpointAssociationRequest(new EndpointAssociation(null))));
        AssertNoWrite();
    }

    // init.ts 1434-1441: POST endpoints/:endpointId?/rmk and /call. endpointRoute.ts 2855-3050: an unresolved numeric
    // endpointId falls through to the all-endpoints branch, while a body gid that does not resolve returns 404.
    // init.ts 1371 + endpointRoute.ts 388-560: GET endpoints?gids= returns only that device's endpoints, 404 when none match.
    private const string KnownEndpoints = "[{\"id\":5,\"gid\":\"ep-gid\",\"device_id\":2,\"type\":\"FSII-BP\"}]";

    private void AssertNoMutation() =>
        Assert.All(handler.Requests, r => Assert.True(r.Path == "/auth/token" || r.Method == "GET", $"Unexpected {r.Method} {r.Path}"));

    private void AssertNeverBroadcast() =>
        Assert.DoesNotContain(handler.Requests, r => r.Path.EndsWith("/endpoints/rmk") || r.Path.EndsWith("/endpoints/call"));

    private RecordedRequest[] Calls => handler.Requests.Where(r => r.Path != "/auth/token").ToArray();

    [Fact]
    public async Task TargetedRemoteMicrophoneKillConfirmsGidThenRoutesByGid()
    {
        respond = r => r.Method == "GET" ? KnownEndpoints : "{}";
        await EndpointOperations.RemoteMicrophoneKillAsync(2, "ep-gid");
        var calls = Calls;
        Assert.Equal(2, calls.Length);
        Assert.Equal("GET", calls[0].Method);
        Assert.Equal("/api/1/devices/2/endpoints?gids=ep-gid", calls[0].Path);
        Assert.Equal("POST", calls[1].Method);
        Assert.Equal("/api/1/devices/2/endpoints/5/rmk", calls[1].Path);
        AssertJson("{\"gid\":\"ep-gid\"}", calls[1].Body);
        AssertNeverBroadcast();
    }

    [Theory]
    [InlineData(true, "Stage", "{\"gid\":\"ep-gid\",\"active\":true,\"text\":\"Stage\"}")]
    [InlineData(false, null, "{\"gid\":\"ep-gid\",\"active\":false}")]
    public async Task TargetedCallConfirmsGidThenRoutesByGid(bool active, string? text, string body)
    {
        respond = r => r.Method == "GET" ? KnownEndpoints : "{}";
        await EndpointOperations.CallAsync(2, "ep-gid", new EndpointCallRequest(active, text));
        var calls = Calls;
        Assert.Equal(2, calls.Length);
        Assert.Equal("/api/1/devices/2/endpoints?gids=ep-gid", calls[0].Path);
        Assert.Equal("POST", calls[1].Method);
        Assert.Equal("/api/1/devices/2/endpoints/5/call", calls[1].Path);
        AssertJson(body, calls[1].Body);
        AssertNeverBroadcast();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("[{\"id\":5,\"gid\":\"other-gid\",\"type\":\"FSII-BP\"}]")]
    [InlineData("[{\"id\":-1,\"gid\":\"ep-gid\",\"type\":\"FSII-BP\"}]")]
    [InlineData("[{\"gid\":\"ep-gid\",\"type\":\"FSII-BP\"}]")]
    public async Task MissingTargetFailsClosedWithoutCommand(string discovery)
    {
        respond = _ => discovery;
        await Assert.ThrowsAsync<InvalidOperationException>(() => EndpointOperations.RemoteMicrophoneKillAsync(2, "ep-gid"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => EndpointOperations.CallAsync(2, "ep-gid", new EndpointCallRequest(true)));
        AssertNoMutation();
    }

    [Fact]
    public async Task RemovedOrForeignEndpointGidReturns404FromDiscoveryAndDoesNotCommand()
    {
        respondStatus = r => r.Method == "GET" ? HttpStatusCode.NotFound : HttpStatusCode.OK;
        respond = r => r.Method == "GET" ? "{\"ok\":false,\"message\":\"Failed to find Endpoint with gids ep-gid\"}" : "{}";
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => EndpointOperations.RemoteMicrophoneKillAsync(2, "ep-gid"));
        Assert.IsAssignableFrom<HttpRequestException>(error.InnerException);
        await Assert.ThrowsAsync<InvalidOperationException>(() => EndpointOperations.CallAsync(2, "ep-gid", new EndpointCallRequest(true)));
        AssertNoMutation();
    }

    [Fact]
    public async Task EndpointRemovedAfterDiscoveryPropagatesFirmware404WithoutRetryOrBroadcast()
    {
        respondStatus = r => r.Method == "POST" ? HttpStatusCode.NotFound : HttpStatusCode.OK;
        respond = r => r.Method == "GET" ? KnownEndpoints : "{\"ok\":false}";
        var error = await Assert.ThrowsAnyAsync<HttpRequestException>(() => EndpointOperations.RemoteMicrophoneKillAsync(2, "ep-gid"));
        Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
        Assert.Single(Calls, r => r.Method == "POST");
        AssertNeverBroadcast();
    }

    [Theory]
    [InlineData("HBP-2X")]
    [InlineData("NEP")]
    public async Task TargetedCallRejectsTypesFirmwareNeverAnswers(string type)
    {
        respond = _ => $"[{{\"id\":5,\"gid\":\"ep-gid\",\"type\":\"{type}\"}}]";
        await Assert.ThrowsAsync<InvalidOperationException>(() => EndpointOperations.CallAsync(2, "ep-gid", new EndpointCallRequest(true)));
        AssertNoMutation();
    }

    [Fact]
    public async Task BroadcastRequiresExplicitAllMethods()
    {
        await EndpointOperations.RemoteMicrophoneKillAllAsync(2);
        AssertRequest("POST", "/api/1/devices/2/endpoints/rmk", "{}");
        handler.Requests.Clear();

        await EndpointOperations.CallAllAsync(0, new EndpointCallRequest(true, "All"));
        AssertRequest("POST", "/api/1/devices/0/endpoints/call", "{\"active\":true,\"text\":\"All\"}");
        handler.Requests.Clear();

        await EndpointOperations.CallAllAsync(2, new EndpointCallRequest(false));
        AssertRequest("POST", "/api/1/devices/2/endpoints/call", "{\"active\":false}");
    }

    [Fact]
    public async Task EndpointCommandInvalidIdentitiesSendNothing()
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.RemoteMicrophoneKillAsync(2, ""));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.RemoteMicrophoneKillAsync(2, " "));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.RemoteMicrophoneKillAsync(2, null!));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.RemoteMicrophoneKillAsync(2, "a,b"));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.RemoteMicrophoneKillAsync(-1, "ep-gid"));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.CallAsync(2, " ", new EndpointCallRequest(true)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.CallAsync(2, "ep-gid", null!));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.CallAllAsync(2, null!));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EndpointOperations.RemoteMicrophoneKillAllAsync(-1));
        AssertNoWrite();
    }

    // init.ts 1305-1362: GPIO reads, setGPI/setGPO, label PUT, event POST/PUT/DELETE; gpi/gpo_events schemas.
    [Fact]
    public async Task GpioReadsUseDirectionRoutesAndExtractEvents()
    {
        respond = _ => "{\"id\":4,\"settings\":{\"events\":[{\"id\":1,\"action\":\"xpt\"}]}}";
        await GpioOperations.GetAsync(0, GpioDirection.Input);
        await GpioOperations.GetAsync(1, GpioDirection.Output, 4);
        await GpioOperations.GetAllAsync(1);
        var events = await GpioOperations.GetEventsAsync(1, GpioDirection.Input, 4);
        Assert.Equal("xpt", Assert.Single(events.EnumerateArray()).GetProperty("action").GetString());
        var calls = handler.Requests.Skip(1).ToArray();
        Assert.All(calls, r => Assert.Equal("GET", r.Method));
        Assert.Equal(new[] { "/api/1/devices/0/gpi", "/api/1/devices/1/gpo/4", "/api/1/devices/1/gpio", "/api/1/devices/1/gpi/4" },
            calls.Select(r => r.Path));
    }

    [Theory]
    [InlineData(GpioDirection.Input, true, "/api/1/devices/0/setGPI", "{\"id\":2,\"enabled\":true}")]
    [InlineData(GpioDirection.Output, false, "/api/1/devices/0/setGPO", "{\"id\":2,\"enabled\":false}")]
    [InlineData(GpioDirection.Output, null, "/api/1/devices/0/setGPO", "{\"id\":2,\"enabled\":null}")]
    public async Task GpioSetSendsEnabledIncludingNullRelease(GpioDirection direction, bool? enabled, string path, string body)
    {
        await GpioOperations.SetAsync(0, direction, new SetGpioRequest(2, enabled));
        AssertRequest("POST", path, body);
    }

    // setGPI/setGPO handlers ignore deviceId and act on the contacted host; only host alias 0 is accepted.
    [Theory]
    [InlineData(1, GpioDirection.Input)]
    [InlineData(2, GpioDirection.Output)]
    [InlineData(-1, GpioDirection.Input)]
    public async Task GpioSetRejectsNonHostDeviceWithoutSending(int deviceId, GpioDirection direction)
    {
        var error = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => GpioOperations.SetAsync(deviceId, direction, new SetGpioRequest(2, true)));
        Assert.Equal("deviceId", error.ParamName);
        Assert.Contains("deviceId 0", error.Message);
        AssertNoWrite();
    }

    [Fact]
    public async Task GpioLabelAndEventProgrammingContracts()
    {
        await GpioOperations.SetLabelAsync(1, GpioDirection.Input, 2, "Door");
        AssertRequest("PUT", "/api/1/devices/1/gpi/2", "{\"label\":\"Door\"}");
        handler.Requests.Clear();

        await GpioOperations.CreateInputEventAsync(1, 2, new GpiEventRequest("src-res", "dst-res", GpiEventAction.Crosspoint));
        AssertRequest("POST", "/api/1/devices/1/gpi/2/events", "{\"source\":\"src-res\",\"destination\":\"dst-res\",\"action\":\"xpt\"}");
        handler.Requests.Clear();

        await GpioOperations.UpdateInputEventAsync(1, 2, 6, new UpdateGpiEventRequest(Action: GpiEventAction.Call));
        AssertRequest("PUT", "/api/1/devices/1/gpi/2/events/6", "{\"action\":\"call\"}");
        handler.Requests.Clear();

        await GpioOperations.CreateOutputEventAsync(1, 3, new GpoEventRequest("port-res", GpoEventAction.TalkListen));
        AssertRequest("POST", "/api/1/devices/1/gpo/3/events", "{\"res\":\"port-res\",\"action\":\"talklisten\"}");
        handler.Requests.Clear();

        await GpioOperations.UpdateOutputEventAsync(1, 3, 8, new UpdateGpoEventRequest("other-res"));
        AssertRequest("PUT", "/api/1/devices/1/gpo/3/events/8", "{\"res\":\"other-res\"}");
        handler.Requests.Clear();

        await GpioOperations.DeleteEventAsync(1, GpioDirection.Output, 3, 8);
        AssertRequest("DELETE", "/api/1/devices/1/gpo/3/events/8", null);
    }

    [Fact]
    public async Task GpioInvalidRangesAndIdentitiesDoNotWrite()
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.SetAsync(0, GpioDirection.Input, new SetGpioRequest(-1, true)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.SetAsync(0, (GpioDirection)9, new SetGpioRequest(1, true)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.SetLabelAsync(1, GpioDirection.Input, -1, "x"));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.SetLabelAsync(1, GpioDirection.Input, 1, null!));
        // Event handlers do not resolve device zero to the host.
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.CreateInputEventAsync(0, 1, new GpiEventRequest("s", "d", GpiEventAction.Call)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.CreateInputEventAsync(1, 1, new GpiEventRequest("", "d", GpiEventAction.Call)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.CreateInputEventAsync(1, 1, new GpiEventRequest("s", " ", GpiEventAction.Call)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.CreateInputEventAsync(1, 1, new GpiEventRequest("s", "d", (GpiEventAction)9)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.UpdateInputEventAsync(1, 1, 1, new UpdateGpiEventRequest(Source: "")));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.CreateOutputEventAsync(0, 1, new GpoEventRequest("r", GpoEventAction.Talk)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.CreateOutputEventAsync(1, 1, new GpoEventRequest(" ", GpoEventAction.Talk)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.CreateOutputEventAsync(1, 1, new GpoEventRequest("r", (GpoEventAction)9)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.UpdateOutputEventAsync(1, 1, -1, new UpdateGpoEventRequest("r")));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.DeleteEventAsync(0, GpioDirection.Input, 1, 1));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => GpioOperations.DeleteEventAsync(1, GpioDirection.Input, 1, -1));
        AssertNoWrite();
    }

    // init.ts 1112-1146 events/export/:entityId?; handler returns JSON desiredEvents + wbsDateTime.
    [Fact]
    public async Task EventExportDefaultsToEntityZeroAndReturnsJson()
    {
        respond = _ => "{\"desiredEvents\":[{\"id\":1}],\"wbsDateTime\":\"2026-01-01T00:00:00Z\"}";
        var export = await EventLogOperations.ExportAsync();
        AssertRequest("GET", "/api/1/events/export/0", null);
        Assert.Equal(1, export.GetProperty("desiredEvents").GetArrayLength());
        Assert.Equal("2026-01-01T00:00:00Z", export.GetProperty("wbsDateTime").GetString());
    }

    [Fact]
    public async Task EventExportSendsOnlyDateFilters()
    {
        var start = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(-5));
        var stop = start.AddHours(1);
        await EventLogOperations.ExportAsync(4, start, stop);
        var request = Last;
        Assert.Equal("GET", request.Method);
        var (path, query) = SplitQuery(request.Path);
        Assert.Equal("/api/1/events/export/4", path);
        Assert.Equal(2, query.Count);
        Assert.Equal(start.UtcDateTime, DateTimeOffset.Parse(query["startDateTime"]).UtcDateTime);
        Assert.Equal(stop.UtcDateTime, DateTimeOffset.Parse(query["stopDateTime"]).UtcDateTime);
    }

    [Fact]
    public async Task EventReadSendsSupportedQueryKeys()
    {
        var start = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);
        await EventLogOperations.ReadAsync(new EventLogQuery(50, 2, "mic kill", start, start.AddDays(1), true, "dateTime", true), 3);
        var (path, query) = SplitQuery(Last.Path);
        Assert.Equal("/api/1/events/3", path);
        Assert.Equal(new[] { "limit", "onlyExceptions", "page", "sortColumn", "sortOrder", "startDateTime", "stopDateTime", "textSearch" },
            query.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal("50", query["limit"]);
        Assert.Equal("2", query["page"]);
        Assert.Equal("mic kill", query["textSearch"]);
        Assert.Equal("true", query["onlyExceptions"]);
        Assert.Equal("dateTime", query["sortColumn"]);
        Assert.Equal("DESC", query["sortOrder"]);
    }

    [Fact]
    public async Task EventInvalidQueriesDoNotRequest()
    {
        var start = DateTimeOffset.UtcNow;
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EventLogOperations.ExportAsync(-1));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EventLogOperations.ExportAsync(0, start, start.AddHours(-1)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EventLogOperations.ReadAsync(new EventLogQuery(StartDateTime: start)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EventLogOperations.ReadAsync(new EventLogQuery(Limit: 0)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EventLogOperations.ReadAsync(new EventLogQuery(Page: 1)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EventLogOperations.ReadAsync(new EventLogQuery(SortDescending: true)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => EventLogOperations.ReadAsync(entityId: -1));
        AssertNoWrite();
    }
}
