using ArcadiaAPI.Connection;
using ArcadiaAPI.Features;
using System.Text.Json;

namespace ArcadiaAPI;

internal static class InformationMenu
{
    private static readonly JsonSerializerOptions DisplayOptions = new() { WriteIndented = true };

    internal static async Task RunAsync(TextReader input, TextWriter output, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.WriteLine();
            output.WriteLine("Arcadia information (read-only; live updates continue)");
            output.WriteLine("  1. Host identity and firmware versions");
            output.WriteLine("  2. Devices and live status");
            output.WriteLine("  3. Channels / connections");
            output.WriteLine("  4. Rolesets");
            output.WriteLine("  5. Keysets and role settings");
            output.WriteLine("  6. Interface ports");
            output.WriteLine("  7. Discovered endpoints");
            output.WriteLine("  8. Device capabilities");
            output.WriteLine("  9. Link-group capabilities and limits");
            output.WriteLine(" 10. API version");
            output.WriteLine(" 11. Audio interfaces");
            output.WriteLine("  Q. Disconnect and quit");
            output.Write("Select information: ");
            var choice = (await input.ReadLineAsync(cancellationToken))?.Trim();
            if (choice == null || choice.Equals("q", StringComparison.OrdinalIgnoreCase)) return;

            try
            {
                Task<JsonElement>? request = choice switch
                {
                    "1" => CapabilityDiscovery.GetHostIdentityAsync(cancellationToken),
                    "2" => CapabilityDiscovery.GetLocalDeviceIdentitiesAsync(cancellationToken),
                    "3" => ReadAsync("api/1/connections", cancellationToken),
                    "4" => ReadAsync("api/2/rolesets", cancellationToken),
                    "5" => ReadAsync("api/2/keysets", cancellationToken),
                    "6" => ReadAsync("api/1/devices/interfaces/ports", cancellationToken),
                    "7" => ReadAsync("api/1/devices/endpoints", cancellationToken),
                    "8" => CapabilityDiscovery.GetDevicesAsync(cancellationToken: cancellationToken),
                    "9" => CapabilityDiscovery.GetLinkGroupAsync(cancellationToken),
                    "10" => CapabilityDiscovery.GetApiVersionAsync(cancellationToken),
                    "11" => DeviceInformation.GetInterfacesAsync(cancellationToken),
                    _ => null
                };
                if (request == null)
                {
                    output.WriteLine("Invalid selection. Choose 1-11 or Q.");
                    continue;
                }
                var result = await request;
                output.WriteLine(JsonSerializer.Serialize(result, DisplayOptions));
            }
            catch (Exception error) when (error is HttpRequestException or JsonException or InvalidDataException)
            {
                output.WriteLine($"Unable to read device information: {error.Message}");
            }
        }
    }

    private static Task<JsonElement> ReadAsync(string path, CancellationToken cancellationToken) =>
        FeatureRequest.JsonAsync(ArcadiaConnection.Get(path, cancellationToken));
}
