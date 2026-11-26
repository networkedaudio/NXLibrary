
using ArcadiaAPI.CurrentState;
using ArcadiaAPI.Entities;
using RestSharp;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArcadiaAPI.Connection
{
    public class ArcadiaConnection
    {
        private static readonly SemaphoreSlim Lifecycle = new(1, 1);
        private static readonly SemaphoreSlim Authentication = new(1, 1);
        internal static readonly SemaphoreSlim StateUpdates = new(1, 1);
        private static readonly JsonSerializerOptions WriteOptions = new()
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
        private static RestClient? client;
        private static string baseUrl = "";
        private static string username = "";
        private static string password = "";
        private static ArcadiaLive? live;

        public static string Token { get; private set; } = "";
        public static Events.ConnectionEvents LiveConnectionEvents = new();
        public static Events.AlertEvents LiveAlertEvents = new();
        public static Events.KeysetEvents LiveKeysetEvents = new();
        public static Events.PortEvents LivePortEvents = new();
        public static event EventHandler<Exception>? BackgroundError;
        public static event EventHandler<LiveEventArgs>? LiveEventReceived;

        public static async Task InitializeAsync(string url, string username, string password,
            CancellationToken cancellationToken = default)
        {
            await Lifecycle.WaitAsync(cancellationToken);
            try
            {
                await DisconnectCoreAsync();
                await InitializeRestAsync(url, username, password, cancellationToken: cancellationToken);
                await RefreshStateAsync(cancellationToken);
                live = new ArcadiaLive(baseUrl);
                await live.ConnectAsync(cancellationToken);
            }
            catch
            {
                await DisconnectCoreAsync();
                throw;
            }
            finally { Lifecycle.Release(); }
        }

        internal static async Task InitializeRestAsync(string url, string user, string secret,
            HttpMessageHandler? handler = null, CancellationToken cancellationToken = default)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0)
                throw new ArgumentException("Use an absolute HTTP(S) origin without a path or credentials.", nameof(url));
            ArgumentException.ThrowIfNullOrWhiteSpace(user);
            ArgumentException.ThrowIfNullOrWhiteSpace(secret);
            if (user.Contains(':')) throw new ArgumentException("Basic authentication usernames cannot contain ':'.", nameof(user));
            baseUrl = uri.GetLeftPart(UriPartial.Authority);
            username = user;
            password = secret;
            client?.Dispose();
            client = new RestClient(new RestClientOptions(baseUrl)
            {
                FollowRedirects = false,
                ConfigureMessageHandler = handler == null ? null : _ => handler
            });
            Token = "";
            await GetAccessTokenAsync(cancellationToken);
        }

        public static async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
        {
            await Authentication.WaitAsync(cancellationToken);
            try { return await AuthenticateAsync(cancellationToken); }
            finally { Authentication.Release(); }
        }

        private static async Task<string> AuthenticateAsync(CancellationToken cancellationToken)
        {
            var rest = client ?? throw new InvalidOperationException("Initialize the connection first.");
            var request = new RestRequest("auth/token", Method.Post);
            request.AddHeader("Accept", "application/json");
            request.AddHeader("Authorization", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + password)));
            var response = await rest.ExecuteAsync(request, cancellationToken);
            EnsureSuccess(response, "POST auth/token", cancellationToken);
            using var document = JsonDocument.Parse(response.Content ?? throw new JsonException("Missing authentication response."));
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("token", out var value) || value.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(value.GetString()))
                throw new JsonException("Authentication response must contain a nonempty token.");
            Token = value.GetString()!;
            return Token;
        }

        public static async Task ReconnectToArcadia(CancellationToken cancellationToken = default)
        {
            await Lifecycle.WaitAsync(cancellationToken);
            try
            {
                if (client == null) throw new InvalidOperationException("Initialize the connection first.");
                if (live != null) await live.DisposeAsync();
                live = null;
                await GetAccessTokenAsync(cancellationToken);
                await RefreshStateAsync(cancellationToken);
                live = new ArcadiaLive(baseUrl);
                await live.ConnectAsync(cancellationToken);
            }
            catch
            {
                if (live != null) await live.DisposeAsync();
                live = null;
                throw;
            }
            finally { Lifecycle.Release(); }
        }

        public static async Task DisconnectAsync()
        {
            await Lifecycle.WaitAsync();
            try { await DisconnectCoreAsync(); }
            finally { Lifecycle.Release(); }
        }

        private static async Task DisconnectCoreAsync()
        {
            try
            {
                if (live != null) await live.DisposeAsync();
            }
            finally
            {
                live = null;
                client?.Dispose();
                client = null;
                Token = "";
                username = password = baseUrl = "";
                State.Clear();
            }
        }

        public static async Task RefreshStateAsync(CancellationToken cancellationToken = default)
        {
            await StateUpdates.WaitAsync(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Connections.UpdateAsync(cancellationToken);
                await RoleSets.UpdateAsync(cancellationToken);
                await KeySets.UpdateAsync(cancellationToken);
                await Ports.UpdateAsync(cancellationToken);
                await Endpoints.UpdateAsync(cancellationToken);
            }
            finally { StateUpdates.Release(); }
        }

        internal static Task<RestResponse> Get(string path, CancellationToken cancellationToken = default) =>
            SendAsync(path, Method.Get, null, cancellationToken);
        internal static Task<RestResponse> Put(string path, object body, CancellationToken cancellationToken = default) =>
            SendAsync(path, Method.Put, body, cancellationToken);
        internal static Task<RestResponse> Post(string path, object? body = null, CancellationToken cancellationToken = default) =>
            SendAsync(path, Method.Post, body, cancellationToken);
        internal static Task<RestResponse> Delete(string path, CancellationToken cancellationToken = default) =>
            SendAsync(path, Method.Delete, null, cancellationToken);

        internal static async Task<RestResponse> SendAsync(string path, Method method, object? body,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidateResourcePath(path);
            var rest = client ?? throw new InvalidOperationException("Initialize the connection first.");
            var serializedBody = body == null ? null : JsonSerializer.Serialize(body, WriteOptions);
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var usedToken = Token;
                var request = new RestRequest(path.TrimStart('/'), method);
                request.AddHeader("Authorization", "Bearer " + usedToken);
                request.AddHeader("Accept", "application/json");
                if (serializedBody != null)
                    request.AddStringBody(serializedBody, ContentType.Json);
                var response = await rest.ExecuteAsync(request, cancellationToken);
                if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
                {
                    await Authentication.WaitAsync(cancellationToken);
                    try
                    {
                        if (Token == usedToken) await AuthenticateAsync(cancellationToken);
                    }
                    finally { Authentication.Release(); }
                    continue;
                }
                EnsureSuccess(response, $"{method} {path}", cancellationToken);
                return response;
            }
            throw new InvalidOperationException("Authentication retry exhausted.");
        }

        internal static void ValidateResourcePath(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            if (path.StartsWith("//", StringComparison.Ordinal) || path.Contains('\\') ||
                Uri.TryCreate(path, UriKind.Absolute, out _) || path.Split('?', 2)[0].Split('/').Any(p => p is ".." or "."))
                throw new ArgumentException("Use a relative API resource path.", nameof(path));
        }

        private static void EnsureSuccess(RestResponse response, string operation, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (response.IsSuccessful) return;
            // Keep response bodies out of automatic diagnostics; callers may inspect non-authentication failures explicitly.
            throw new ArcadiaRequestException($"Arcadia {operation} failed: HTTP {(int)response.StatusCode}, transport {response.ResponseStatus}.",
                response.ErrorException, response.StatusCode == 0 ? null : response.StatusCode,
                operation == "POST auth/token" ? null : response.Content, operation == "POST auth/token");
        }

        internal static void ReportBackgroundError(Exception exception)
        {
            System.Diagnostics.Trace.TraceError("Arcadia background operation failed: {0}", exception);
            Console.Error.WriteLine($"Arcadia background operation failed: {exception.Message}");
            try { BackgroundError?.Invoke(null, exception); }
            catch (Exception callbackError)
            {
                System.Diagnostics.Trace.TraceError("Arcadia error callback failed: {0}", callbackError);
                Console.Error.WriteLine($"Arcadia error callback failed: {callbackError.Message}");
            }
        }

        internal static void PublishLiveEvent(string name, JsonElement payload) =>
            LiveEventReceived?.Invoke(null, new LiveEventArgs(name, payload.Clone()));
    }

    public sealed class LiveEventArgs(string name, JsonElement payload) : EventArgs
    {
        public string Name { get; } = name;
        public JsonElement Payload { get; } = payload;
    }

    public sealed class ArcadiaRequestException : HttpRequestException
    {
        internal ArcadiaRequestException(string message, Exception? inner, HttpStatusCode? status, string? responseBody, bool isAuthenticationFailure = false)
            : base(message, inner, status)
        {
            ResponseBody = responseBody;
            IsAuthenticationFailure = isAuthenticationFailure;
        }

        public string? ResponseBody { get; }
        public bool IsAuthenticationFailure { get; }
    }
}
