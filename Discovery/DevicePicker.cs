using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ArcadiaAPI.Discovery;

internal static class DevicePicker
{
    internal static async Task<string?> SelectAsync(TextReader input, TextWriter output,
        Func<CancellationToken, Task<IReadOnlyList<DiscoveredArcadia>>> discover, CancellationToken cancellationToken)
    {
        while (true)
        {
            output.WriteLine("Searching for Arcadias with mDNS (about 4 seconds)...");
            IReadOnlyList<DiscoveredArcadia> devices;
            try { devices = await discover(cancellationToken); }
            catch (Exception error) when (error is SocketException or NetworkInformationException or IOException or TimeoutException)
            {
                output.WriteLine($"mDNS search failed: {error.Message}");
                devices = Array.Empty<DiscoveredArcadia>();
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (devices.Count == 0) output.WriteLine("No Arcadias found. Multicast may be blocked, or the device may have a custom name.");
            else
            {
                output.WriteLine("Arcadia candidates (identified by advertised name; verify the target):");
                for (var index = 0; index < devices.Count; index++)
                    output.WriteLine($"  {index + 1}. {devices[index].Name} - {devices[index].Url}");
            }
            output.WriteLine("  M. Enter an IP address or hostname manually");
            output.WriteLine("  R. Search again");
            output.WriteLine("  Q. Quit");
            while (true)
            {
                output.Write("Select a device number, M, R, or Q: ");
                var choice = (await input.ReadLineAsync(cancellationToken))?.Trim();
                if (choice == null || choice.Equals("q", StringComparison.OrdinalIgnoreCase)) return null;
                if (choice.Equals("r", StringComparison.OrdinalIgnoreCase)) break;
                if (choice.Equals("m", StringComparison.OrdinalIgnoreCase) || choice == "0")
                {
                    while (true)
                    {
                        output.Write("IP/hostname (optional port or http(s):// URL; blank to return): ");
                        var address = await input.ReadLineAsync(cancellationToken);
                        if (address == null) return null;
                        if (string.IsNullOrWhiteSpace(address)) break;
                        if (TryNormalizeOrigin(address, out var origin)) return origin;
                        output.WriteLine("Invalid address. Use an IP or hostname, optionally with a port or HTTP(S) scheme, without a path, query or credentials.");
                    }
                    continue;
                }
                if (int.TryParse(choice, out var number) && number > 0 && number <= devices.Count)
                    return devices[number - 1].Url;
                output.WriteLine("Invalid selection.");
            }
        }
    }

    internal static bool TryNormalizeOrigin(string address, out string origin)
    {
        origin = "";
        var value = address.Trim();
        if (value.Length == 0 || value.Any(char.IsWhiteSpace) || value.Contains('\\')) return false;
        if (!value.StartsWith('[') && IPAddress.TryParse(value, out var ip))
            value = new UriBuilder("http", ip.ToString()).Uri.AbsoluteUri;
        else if (!value.Contains("://", StringComparison.Ordinal))
            value = "http://" + value;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6) ||
            uri.Port < 1 || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0)
            return false;
        origin = uri.GetLeftPart(UriPartial.Authority);
        return true;
    }
}
