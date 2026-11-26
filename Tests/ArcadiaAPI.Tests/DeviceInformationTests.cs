using System.Net;
using System.Text;
using System.Text.Json;
using ArcadiaAPI.Connection;
using ArcadiaAPI.Features;
using Xunit;

namespace ArcadiaAPI.Tests;

public sealed class DeviceInformationTests
{
    private const string Device = "{\"device_id\":7,\"device_settings\":{\"network\":[{\"interface\":\"admin\",\"rearConnector\":1},{\"interface\":\"ivc\",\"extport\":6001},{\"interface\":\"aes67\",\"mode\":\"dhcp\"}]},\"device_liveStatus\":{\"network\":[{\"interface\":\"admin\",\"ipAddress\":\"192.0.2.1\"}]}}";
    private const string Endpoint = "[{\"gid\":\"panel\",\"type\":\"Access\",\"accessKind\":\"IVC_VSERIES\",\"liveStatus\":{\"network\":{\"ivc\":{\"ipAddress\":\"192.0.2.2\"},\"aes67\":{\"ipAddress\":\"192.0.2.3\"}}},\"settings\":{\"futureField\":true}}]";
    private const string Interfaces = "[{\"audioInterface_id\":2,\"device_id_Device\":7,\"audioInterfaceType_shortName\":\"LQ-IVC\"}]";
    private const string Ports = "[{\"gid\":\"port\",\"port_config_type\":\"IVC\",\"port_settings\":{\"ivcDirect\":{\"remoteIPAddress\":\"192.0.2.4\",\"portNumber\":6001}}}]";

    [Fact]
    public async Task IndependentClientReadsVerifiedRoutesAndRetainsNetworkAndPanelFields()
    {
        using var handler = new Handler(Response);
        using var client = new ArcadiaDeviceClient("https://arcadia.invalid", "operator", "password", handler);
        var host = await client.GetHostAsync();
        var devices = await client.GetDevicesAsync();
        var interfaces = await client.GetInterfacesAsync();
        var ports = await client.GetPortsAsync();
        var endpoints = await client.GetEndpointsAsync();
        Assert.Equal(new[] { "/auth/token", "/api/1/devices/0", "/api/1/devices", "/api/1/devices/interfaces", "/api/1/devices/interfaces/ports", "/api/1/devices/endpoints" }, handler.Paths);
        Assert.All(handler.Methods.Skip(1), method => Assert.Equal(HttpMethod.Get, method));
        Assert.Equal("admin", host.GetProperty("device_settings").GetProperty("network")[0].GetProperty("interface").GetString());
        Assert.Equal(6001, devices[0].GetProperty("device_settings").GetProperty("network")[1].GetProperty("extport").GetInt32());
        Assert.Equal("LQ-IVC", interfaces[0].GetProperty("audioInterfaceType_shortName").GetString());
        Assert.Equal(6001, ports[0].GetProperty("port_settings").GetProperty("ivcDirect").GetProperty("portNumber").GetInt32());
        Assert.Equal("192.0.2.3", endpoints[0].GetProperty("liveStatus").GetProperty("network").GetProperty("aes67").GetProperty("ipAddress").GetString());
        client.Dispose();
        Assert.True(endpoints[0].GetProperty("settings").GetProperty("futureField").GetBoolean());
    }

    [Fact]
    public async Task StaticApiUsesSameFirmwareRoutes()
    {
        using var handler = new Handler(Response);
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "password", handler);
        try
        {
            Assert.Equal(7, (await DeviceInformation.GetHostAsync()).GetProperty("device_id").GetInt32());
            Assert.Single((await DeviceInformation.GetDevicesAsync()).EnumerateArray());
            Assert.Single((await DeviceInformation.GetInterfacesAsync()).EnumerateArray());
            Assert.Single((await DeviceInformation.GetPortsAsync()).EnumerateArray());
            Assert.Single((await DeviceInformation.GetEndpointsAsync()).EnumerateArray());
            Assert.Equal(new[] { "/auth/token", "/api/1/devices/0", "/api/1/devices", "/api/1/devices/interfaces", "/api/1/devices/interfaces/ports", "/api/1/devices/endpoints" }, handler.Paths);
        }
        finally { await ArcadiaConnection.DisconnectAsync(); }
    }

    [Theory]
    [InlineData("/api/1/devices/0", "[]")]
    [InlineData("/api/1/devices", "{}")]
    [InlineData("/api/1/devices/interfaces", "[null]")]
    [InlineData("/api/1/devices/interfaces/ports", "[42]")]
    [InlineData("/api/1/devices/endpoints", "null")]
    [InlineData("/api/1/devices/endpoints", "not json")]
    public async Task MalformedResponsesFailExplicitly(string brokenPath, string response)
    {
        using var handler = new Handler(path => path == brokenPath ? response : Response(path));
        using var client = new ArcadiaDeviceClient("https://arcadia.invalid", "operator", "password", handler);
        var request = brokenPath switch
        {
            "/api/1/devices/0" => client.GetHostAsync(),
            "/api/1/devices" => client.GetDevicesAsync(),
            "/api/1/devices/interfaces" => client.GetInterfacesAsync(),
            "/api/1/devices/interfaces/ports" => client.GetPortsAsync(),
            _ => client.GetEndpointsAsync()
        };
        await Assert.ThrowsAnyAsync<JsonException>(() => request);
    }

    [Fact]
    public async Task ErrorsAndCancellationAreNotSwallowed()
    {
        using var handler = new Handler(path => path == "/auth/token" ? "{\"token\":\"token\"}" : null);
        using var client = new ArcadiaDeviceClient("https://arcadia.invalid", "operator", "password", handler);
        var error = await Assert.ThrowsAsync<ArcadiaRequestException>(() => client.GetEndpointsAsync());
        Assert.Equal(HttpStatusCode.Forbidden, error.StatusCode);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetHostAsync(cancellation.Token));
        Assert.Equal(2, handler.Paths.Count);
    }

    private static string Response(string path) => path switch
    {
        "/auth/token" => "{\"token\":\"token\"}",
        "/api/1/devices/0" => Device,
        "/api/1/devices" => "[" + Device + "]",
        "/api/1/devices/interfaces" => Interfaces,
        "/api/1/devices/interfaces/ports" => Ports,
        "/api/1/devices/endpoints" => Endpoint,
        _ => throw new InvalidOperationException("Unexpected route: " + path)
    };

    private sealed class Handler(Func<string, string?> response) : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public List<HttpMethod> Methods { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            Methods.Add(request.Method);
            var body = response(path);
            return Task.FromResult(new HttpResponseMessage(body is null ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
            { Content = new StringContent(body ?? "forbidden", Encoding.UTF8, "application/json") });
        }
    }
}
