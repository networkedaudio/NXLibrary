using ArcadiaAPI.Discovery;
using System.Net.Sockets;
using Zeroconf;

namespace ArcadiaAPI.Tests;

public sealed class DiscoveryTests
{
    [Fact]
    public void DiscoveryFiltersOtherProductsAndDeduplicatesHttpAndHttps()
    {
        var devices = ArcadiaDiscovery.FromHosts([
            Host("CC-NEP-09ZYF019", "192.0.2.10", Service("_http._tcp.local.", 80), Service("_https._tcp.local.", 443)),
            Host("CC-NEP-09ZYF019", "192.0.2.10", Service("_http._tcp.local.", 80)),
            Host("Office printer", "192.0.2.11", Service("_http._tcp.local.", 80)),
            Host("CC-LQ-100", "192.0.2.12", Service("_http._tcp.local.", 80)),
            Host("CC-TCVR-100", "192.0.2.13", Service("_http._tcp.local.", 80)),
            Host("Arcadia Stage", "192.0.2.14", Service("_https._tcp.local.", 8443))
        ]);
        Assert.Equal(2, devices.Count);
        Assert.Equal("Arcadia Stage", devices[0].Name);
        Assert.Equal("https://192.0.2.14:8443", devices[0].Url);
        Assert.Equal("http://192.0.2.10", devices[1].Url);
    }

    [Theory]
    [InlineData("CC_ARC123", "Custom._https._tcp.local.")]
    [InlineData("cc_arc123.local", "Custom._https._tcp.local.")]
    [InlineData("Custom host", "CC_ARC123._https._tcp.local.")]
    public void DiscoveryRecognizesObservedArcadiaHttpsAdvertisements(string name, string instance)
    {
        var device = Assert.Single(ArcadiaDiscovery.FromHosts([
            Host(name, "192.0.2.30", Service("_cc-hn-ivr._udp.local.", 6001),
                Service("_https._tcp.local.", 443, instance))
        ]));
        Assert.Equal(name, device.Name);
        Assert.Equal("https://192.0.2.30", device.Url);
    }

    [Fact]
    public void DiscoveryDoesNotUseHelixnetUdpPortAsRestEndpoint()
    {
        Assert.Empty(ArcadiaDiscovery.FromHosts([
            Host("CC_ARC123", "192.0.2.30", Service("_cc-hn-ivr._udp.local.", 6001))
        ]));
    }

    [Fact]
    public void DiscoveryUsesServiceInstanceNameAndAdvertisedPort()
    {
        var device = Assert.Single(ArcadiaDiscovery.FromHosts([
            Host("Custom host", "192.0.2.20", Service("_http._tcp.local.", 8080, "CC-NEP-123._http._tcp.local."))
        ]));
        Assert.Equal("http://192.0.2.20:8080", device.Url);
        Assert.Equal("Custom host", device.Name);
    }

    [Fact]
    public void DiscoveryRejectsExpiredUnsupportedAndInvalidAdvertisements()
    {
        var hosts = new[]
        {
            Host("CC-NEP-1", "192.0.2.1", Service("_http._tcp.local.", 80, ttl: 0)),
            Host("CC-NEP-2", "192.0.2.2", Service("_http._tcp.local.", 0)),
            Host("CC-NEP-3", "invalid", Service("_http._tcp.local.", 80)),
            Host("CC-NEP-4", "192.0.2.4", Service("_ssh._tcp.local.", 22))
        };
        Assert.Empty(ArcadiaDiscovery.FromHosts(hosts));
    }

    [Fact]
    public void DiscoveryFiltersIpv6Addresses()
    {
        Assert.Empty(ArcadiaDiscovery.FromHosts([
            Host("CC-NEP-1", "2001:db8::1", Service("_http._tcp.local.", 8080))
        ]));
    }

    [Theory]
    [InlineData("Avalon Stage", "Custom._http._tcp.local.")]
    [InlineData("Custom host", "CC-AVALON-123._http._tcp.local.")]
    [InlineData("CC-AVL-5006F02F", "Custom._http._tcp.local.")]
    [InlineData("Custom host", "cc-avl-5006f02f._http._tcp.local.")]
    [InlineData("CC-ATL-123", "Custom._http._tcp.local.")]
    [InlineData("Custom host", "cc-atl-123._http._tcp.local.")]
    [InlineData("CC-ARC-123", "Custom._http._tcp.local.")]
    [InlineData("Custom host", "cc-arc-123._http._tcp.local.")]
    public void DiscoveryRecognizesArcadiaAvalonAndAtlasNames(string name, string instance)
    {
        var device = Assert.Single(ArcadiaDiscovery.FromHosts([
            Host(name, "192.0.2.40", Service("_http._tcp.local.", 8080, instance))
        ]));
        Assert.Equal(name, device.Name);
        Assert.Equal("192.0.2.40", device.Address);
        Assert.Equal("http://192.0.2.40:8080", device.Url);
    }

    [Theory]
    [InlineData("192.0.2.10", "http://192.0.2.10")]
    [InlineData(" arcadia.local ", "http://arcadia.local")]
    [InlineData("arcadia.local:8080", "http://arcadia.local:8080")]
    [InlineData("https://arcadia.local:8443/", "https://arcadia.local:8443")]
    [InlineData("2001:db8::1", "http://[2001:db8::1]")]
    [InlineData("[2001:db8::1]:8080", "http://[2001:db8::1]:8080")]
    public void ManualAddressAcceptsHostIpPortAndScheme(string value, string expected)
    {
        Assert.True(DevicePicker.TryNormalizeOrigin(value, out var origin));
        Assert.Equal(expected, origin);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("host name")]
    [InlineData("https://user:pass@arcadia.local")]
    [InlineData("https://arcadia.local/path")]
    [InlineData("https://arcadia.local?query=true")]
    [InlineData("https://arcadia.local/#fragment")]
    [InlineData("ftp://arcadia.local")]
    [InlineData("arcadia.local:99999")]
    [InlineData("arcadia.local:0")]
    [InlineData("host\\path")]
    public void ManualAddressRejectsInvalidOrNonOriginValues(string value)
    {
        Assert.False(DevicePicker.TryNormalizeOrigin(value, out var origin));
        Assert.Empty(origin);
    }

    [Fact]
    public async Task PickerListsDevicesAndChoosesNumberWithoutConnecting()
    {
        using var output = new StringWriter();
        using var input = new StringReader("9\ninvalid\n2\n");
        var url = await DevicePicker.SelectAsync(input, output, _ => Task.FromResult<IReadOnlyList<DiscoveredArcadia>>([
            new("CC-NEP-1", "192.0.2.1", "http://192.0.2.1"),
            new("CC-NEP-2", "192.0.2.2", "http://192.0.2.2")]), CancellationToken.None);
        Assert.Equal("http://192.0.2.2", url);
        Assert.Contains("1. CC-NEP-1", output.ToString());
        Assert.Contains("2. CC-NEP-2", output.ToString());
        Assert.Contains("Invalid selection.", output.ToString());
    }

    [Fact]
    public async Task PickerOffersManualEntryWhenNoDevicesRespond()
    {
        using var output = new StringWriter();
        using var input = new StringReader("m\nnot a host\nhttps://arcadia.local:8443\n");
        var url = await DevicePicker.SelectAsync(input, output, Empty, CancellationToken.None);
        Assert.Equal("https://arcadia.local:8443", url);
        Assert.Contains("No Arcadias found.", output.ToString());
        Assert.Contains("Invalid address.", output.ToString());
    }

    [Theory]
    [InlineData("q\n")]
    [InlineData("")]
    [InlineData("m\n")]
    public async Task PickerCanQuitOrHandleEndOfInput(string text)
    {
        using var input = new StringReader(text);
        using var output = new StringWriter();
        Assert.Null(await DevicePicker.SelectAsync(input, output, Empty, CancellationToken.None));
    }

    [Fact]
    public async Task PickerCanReturnFromManualEntryAndRescan()
    {
        var scans = 0;
        using var input = new StringReader("m\n\nr\n1\n");
        using var output = new StringWriter();
        var url = await DevicePicker.SelectAsync(input, output, _ =>
        {
            scans++;
            return Task.FromResult<IReadOnlyList<DiscoveredArcadia>>(scans == 1 ? [] : [new("CC-NEP-1", "192.0.2.1", "http://192.0.2.1")]);
        }, CancellationToken.None);
        Assert.Equal(2, scans);
        Assert.Equal("http://192.0.2.1", url);
    }

    [Fact]
    public async Task PickerReportsDiscoveryFailureAndAllowsManualAddress()
    {
        using var input = new StringReader("m\n192.0.2.20\n");
        using var output = new StringWriter();
        var url = await DevicePicker.SelectAsync(input, output,
            _ => throw new SocketException((int)SocketError.NetworkDown), CancellationToken.None);
        Assert.Equal("http://192.0.2.20", url);
        Assert.Contains("mDNS search failed:", output.ToString());
    }

    [Fact]
    public async Task PickerPropagatesCancellationInsteadOfOfferingFallback()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        using var output = new StringWriter();
        using var input = new StringReader("m\n192.0.2.1\n");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DevicePicker.SelectAsync(input, output,
            ct => Task.FromCanceled<IReadOnlyList<DiscoveredArcadia>>(ct), cancelled.Token));
        Assert.DoesNotContain("mDNS search failed", output.ToString());
    }

    private static Task<IReadOnlyList<DiscoveredArcadia>> Empty(CancellationToken _) => Task.FromResult<IReadOnlyList<DiscoveredArcadia>>([]);

    private static IZeroconfHost Host(string name, string address, params IService[] services) => new FakeHost(name, address, services);
    private static IService Service(string name, int port, string? instance = null, int ttl = 120) => new FakeService(name, port, instance ?? name, ttl);

    private sealed class FakeHost(string name, string address, IService[] services) : IZeroconfHost
    {
        public string DisplayName => name;
        public string Id => name;
        public string IPAddress => address;
        public IReadOnlyList<string> IPAddresses => [address];
        public IReadOnlyDictionary<string, IService> Services => services.ToDictionary(s => s.Name);
    }

    private sealed class FakeService(string name, int port, string instance, int ttl) : IService
    {
        public string Name => name;
        public string ServiceName => instance;
        public int Port => port;
        public int Ttl => ttl;
        public IReadOnlyList<IReadOnlyDictionary<string, string>> Properties => [];
    }
}
