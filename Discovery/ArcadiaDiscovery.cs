using System.Net;
using Zeroconf;

namespace ArcadiaAPI.Discovery;

public sealed record DiscoveredArcadia(string Name, string Address, string Url);

public static class ArcadiaDiscovery
{
    internal static readonly TimeSpan ScanTime = TimeSpan.FromSeconds(4);
    internal static readonly string[] ServiceTypes = ["_http._tcp.local.", "_https._tcp.local."];

    public static Task<IReadOnlyList<DiscoveredArcadia>> FindAsync(CancellationToken cancellationToken = default) =>
        FindAsync(cancellationToken, null);

    public static async Task<IReadOnlyList<DiscoveredArcadia>> FindAsync(CancellationToken cancellationToken,
        System.Net.NetworkInformation.NetworkInterface[]? interfaces)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            var hosts = await ZeroconfResolver.ResolveAsync(ServiceTypes, scanTime: ScanTime, retries: 1,
                cancellationToken: timeout.Token, netInterfacesToSendRequestOn: interfaces).WaitAsync(timeout.Token);
            return FromHosts(hosts);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("mDNS discovery did not finish within six seconds. You can enter a device address manually.");
        }
    }

    internal static IReadOnlyList<DiscoveredArcadia> FromHosts(IEnumerable<IZeroconfHost> hosts)
    {
        var devices = new List<DiscoveredArcadia>();
        foreach (var host in hosts)
        {
            foreach (var service in host.Services.Values)
            {
                var type = service.Name.TrimEnd('.');
                var scheme = type.Equals("_http._tcp.local", StringComparison.OrdinalIgnoreCase) ? "http" :
                    type.Equals("_https._tcp.local", StringComparison.OrdinalIgnoreCase) ? "https" : null;
                if (scheme == null || service.Port is < 1 or > 65535 || service.Ttl <= 0) continue;
                if (!IsArcadiaName(host.DisplayName) && !IsArcadiaName(service.ServiceName)) continue;
                foreach (var address in host.IPAddresses)
                {
                    if (!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                    var url = new UriBuilder(scheme, ip.ToString(), service.Port).Uri.GetLeftPart(UriPartial.Authority);
                    devices.Add(new DiscoveredArcadia(host.DisplayName, ip.ToString(), url));
                }
            }
        }
        // HTTP is the prototype's default; retain HTTPS when it is the only advertised web service.
        return devices.GroupBy(d => d.Address, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(d => d.Url.StartsWith("https:", StringComparison.OrdinalIgnoreCase)).ThenBy(d => d.Url, StringComparer.Ordinal).First())
            .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.Address, StringComparer.Ordinal).ToArray();
    }

    private static bool IsArcadiaName(string name) =>
        name.StartsWith("CC-ARC", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("CC_ARC", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("CC-AVL", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("CC-ATL", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("CC-NEP-", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Arcadia", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Avalon", StringComparison.OrdinalIgnoreCase);
}
