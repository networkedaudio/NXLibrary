using ArcadiaAPI.Connection;
using ArcadiaAPI.Discovery;

namespace ArcadiaAPI
{
    internal static class Program
    {
        private static async Task<int> Main(string[] args)
        {
            if (args.Contains("--help"))
            {
                Console.WriteLine("Run for a 4-second mDNS search and device picker (with manual IP/hostname entry). Set ARCADIA_URL to skip discovery. Set ARCADIA_USERNAME and ARCADIA_PASSWORD for unattended login; otherwise missing credentials are prompted (both when username is missing). Press Ctrl+C to disconnect. No controls are executed by this monitor.");
                return 0;
            }

            using var shutdown = new CancellationTokenSource();
            ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; shutdown.Cancel(); };
            Console.CancelKeyPress += cancel;
            try
            {
                var configuredUrl = Environment.GetEnvironmentVariable("ARCADIA_URL");
                string? url;
                if (!string.IsNullOrWhiteSpace(configuredUrl))
                {
                    if (!DevicePicker.TryNormalizeOrigin(configuredUrl, out var origin))
                        throw new ArgumentException("ARCADIA_URL must be an HTTP(S) origin, IP address or hostname without a path or credentials.");
                    url = origin;
                }
                else
                {
                    url = await DevicePicker.SelectAsync(Console.In, Console.Out, ArcadiaDiscovery.FindAsync, shutdown.Token);
                    if (url == null) return 0;
                }
                Console.WriteLine($"Selected {url}");
                var (username, password) = await GetCredentialsAsync(
                    Environment.GetEnvironmentVariable("ARCADIA_USERNAME"),
                    Environment.GetEnvironmentVariable("ARCADIA_PASSWORD"), PromptCredentialAsync, shutdown.Token);
                await ArcadiaConnection.InitializeAsync(url, username, password, shutdown.Token);
                Console.WriteLine("Connected. Choose information from the menu; press Q or Ctrl+C to disconnect.");
                await InformationMenu.RunAsync(Console.In, Console.Out, shutdown.Token);
                return 0;
            }
            catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { return 0; }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
            finally
            {
                Console.CancelKeyPress -= cancel;
                await ArcadiaConnection.DisconnectAsync();
            }
        }

        internal static async Task<(string Username, string Password)> GetCredentialsAsync(
            string? username, string? password,
            Func<bool, CancellationToken, Task<string?>> prompt, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(username))
            {
                username = await prompt(false, cancellationToken);
                if (username == null)
                    throw new InvalidOperationException("A username is required to connect.");
                if (string.IsNullOrWhiteSpace(username)) username = "admin";
                password = null;
            }
            if (string.IsNullOrEmpty(password))
                password = await prompt(true, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(password))
                throw new InvalidOperationException("A password is required to connect.");
            return (username, password);
        }

        private static async Task<string?> PromptCredentialAsync(bool password, CancellationToken cancellationToken)
        {
            Console.Write(password ? "Password: " : "Username [admin]: ");
            if (!password || Console.IsInputRedirected)
                return await Console.In.ReadLineAsync(cancellationToken);

            var value = new System.Text.StringBuilder();
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Console.KeyAvailable)
                {
                    await Task.Delay(30, cancellationToken);
                    continue;
                }
                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter)
                {
                    Console.WriteLine();
                    return value.ToString();
                }
                if (key.Key == ConsoleKey.Backspace)
                {
                    if (value.Length > 0) value.Length--;
                }
                else if (!char.IsControl(key.KeyChar)) value.Append(key.KeyChar);
            }
        }
    }
}
