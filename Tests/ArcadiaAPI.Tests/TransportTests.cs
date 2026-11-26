using ArcadiaAPI.Connection;
using ArcadiaAPI.CurrentState;
using RestSharp;
using System.Net;
using System.Text;
using System.Text.Json;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ArcadiaAPI.Tests;

public sealed class TransportTests : IAsyncLifetime
{
    public Task InitializeAsync() { State.Clear(); return Task.CompletedTask; }
    public Task DisposeAsync() => ArcadiaConnection.DisconnectAsync();

    [Fact]
    public async Task LoginUsesJsonTokenAndEncodesSpecialCredentials()
    {
        var handler = new RecordingHandler(_ => RecordingHandler.Json("{\"token\":\"test-token\"}"));
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid/", "operator", "p&+=\u00e9", handler);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Equal("/auth/token", request.Path);
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("operator:p&+=\u00e9")), request.Authorization);
        Assert.Equal("test-token", ArcadiaConnection.Token);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("null")]
    [InlineData("{\"token\":null}")]
    [InlineData("{\"token\":42}")]
    [InlineData("{\"token\":\"\"}")]
    [InlineData("<html>login failed</html>")]
    public async Task InvalidLoginPayloadIsNotAcceptedAsToken(string payload)
    {
        var handler = new RecordingHandler(_ => RecordingHandler.Json(payload));
        await Assert.ThrowsAnyAsync<JsonException>(() => ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler));
        Assert.Empty(ArcadiaConnection.Token);
    }

    [Fact]
    public async Task UnauthorizedRefreshesOnceAndRetriesOriginalBody()
    {
        var loginCount = 0;
        var handler = new RecordingHandler(request =>
        {
            if (request.Path == "/auth/token") return RecordingHandler.Json($"{{\"token\":\"token-{++loginCount}\"}}");
            return request.Authorization == "Bearer token-1"
                ? RecordingHandler.Json("{}", HttpStatusCode.Unauthorized)
                : RecordingHandler.Json("{}", HttpStatusCode.NoContent);
        });
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);
        await ArcadiaConnection.Put("api/2/keysets/4", new { settings = new { portInputGain = -3 } });
        Assert.Equal(2, loginCount);
        var writes = handler.Requests.Where(r => r.Method == "PUT").ToArray();
        Assert.Equal(2, writes.Length);
        Assert.Equal(writes[0].Body, writes[1].Body);
        Assert.Equal("Bearer token-2", writes[1].Authorization);
        using var body = JsonDocument.Parse(writes[1].Body!);
        Assert.Equal(-3, body.RootElement.GetProperty("settings").GetProperty("portInputGain").GetInt32());
    }

    [Fact]
    public async Task RepeatedUnauthorizedDoesNotLoop()
    {
        var handler = new RecordingHandler(r => r.Path == "/auth/token"
            ? RecordingHandler.Json("{\"token\":\"test-token\"}")
            : RecordingHandler.Json("{}", HttpStatusCode.Unauthorized));
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);
        var error = await Assert.ThrowsAsync<ArcadiaRequestException>(() => ArcadiaConnection.Get("api/2/keysets"));
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.Equal(4, handler.Requests.Count);
    }

    [Theory]
    [InlineData(403)]
    [InlineData(409)]
    [InlineData(500)]
    public async Task FailedWriteThrowsWithoutRetry(int status)
    {
        var handler = new RecordingHandler(r => r.Path == "/auth/token"
            ? RecordingHandler.Json("{\"token\":\"test-token\"}")
            : RecordingHandler.Json("{\"message\":\"rejected\"}", (HttpStatusCode)status));
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);
        var error = await Assert.ThrowsAsync<ArcadiaRequestException>(() => ArcadiaConnection.Post("api/2/rolesets/3/clone", new { label = "copy" }));
        Assert.Equal((HttpStatusCode)status, error.StatusCode);
        Assert.Equal("{\"message\":\"rejected\"}", error.ResponseBody);
        Assert.DoesNotContain("rejected", error.ToString());
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task AuthenticationFailureNeverExposesResponseBody()
    {
        var handler = new RecordingHandler(_ => RecordingHandler.Json("{\"message\":\"private login response\"}", HttpStatusCode.Unauthorized));
        var error = await Assert.ThrowsAsync<ArcadiaRequestException>(() =>
            ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler));
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.Null(error.ResponseBody);
        Assert.DoesNotContain("private login response", error.ToString());
        Assert.Empty(ArcadiaConnection.Token);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task WritesOmitNullPropertiesWithoutEditingJsonText()
    {
        var handler = new RecordingHandler(r => RecordingHandler.Json(r.Path == "/auth/token" ? "{\"token\":\"test-token\"}" : "{}"));
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);
        await ArcadiaConnection.Put("api/2/keysets/3", new { gid = (string?)null, label = "literal \"gid\":null," });
        using var body = JsonDocument.Parse(handler.Requests.Last().Body!);
        Assert.False(body.RootElement.TryGetProperty("gid", out _));
        Assert.Equal("literal \"gid\":null,", body.RootElement.GetProperty("label").GetString());
    }

    [Theory]
    [InlineData("https://elsewhere.invalid/api")]
    [InlineData("//elsewhere.invalid/api")]
    [InlineData("api/../auth/token")]
    [InlineData("api\\keysets")]
    public void ResourcePathsCannotRedirectBearerCredentials(string path) =>
        Assert.Throws<ArgumentException>(() => ArcadiaConnection.ValidateResourcePath(path));

    [Fact]
    public async Task PreCancelledRequestDoesNotReachServer()
    {
        var handler = new RecordingHandler(_ => RecordingHandler.Json("{\"token\":\"test-token\"}"));
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ArcadiaConnection.Get("api/2/keysets", cancelled.Token));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task CancellationReachesInFlightRequestWithoutRetry()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = 0;
        var handler = new AsyncHandler(async (request, ct) =>
        {
            if (request.RequestUri!.AbsolutePath == "/auth/token") return RecordingHandler.Json("{\"token\":\"test-token\"}");
            Interlocked.Increment(ref requests);
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("An infinite request must finish by cancellation.");
        });
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);
        using var cancellation = new CancellationTokenSource();
        var pending = ArcadiaConnection.Get("api/2/keysets", cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(pending.IsCompleted);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task AmbiguousTransportFailureDoesNotReplayWrite()
    {
        var handler = new RecordingHandler(r => r.Path == "/auth/token"
            ? RecordingHandler.Json("{\"token\":\"test-token\"}")
            : throw new IOException("Connection interrupted after sending write."));
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);
        var error = await Assert.ThrowsAsync<ArcadiaRequestException>(() =>
            ArcadiaConnection.Post("api/2/rolesets", new { name = "operator", label = "Operator", addressable = true }));
        Assert.Null(error.StatusCode);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("POST", handler.Requests.Last().Method);
        Assert.Contains("api/2/rolesets", error.Message);
    }

    [Theory]
    [InlineData("{\"updated\":true}", true)]
    [InlineData("[{\"updated\":false},{\"updated\":true}]", true)]
    [InlineData("{\"updated\":false,\"other\":true}", false)]
    [InlineData("{\"label\":\"updated true\"}", false)]
    public void InvalidationChecksBooleanFieldRatherThanSubstrings(string json, bool expected)
    {
        using var document = JsonDocument.Parse(json);
        Assert.Equal(expected, ProcessLiveUpdate.HasUpdate(document.RootElement));
    }

    [Fact]
    public void SubscriptionIncludesEveryCachedResourceAndSeparateRoleTopics()
    {
        foreach (var topic in new[] { "connections", "endpoints", "ports", "roles", "rolesets", "sessions", "devices" })
            Assert.Equal("start", ArcadiaLive.Subscriptions[topic]);
    }

    [Fact]
    public async Task AuthenticationRetryUsesBodyCapturedBeforeCallerMutation()
    {
        var body = new Dictionary<string, string> { ["label"] = "original" };
        var login = 0;
        var handler = new RecordingHandler(r =>
        {
            if (r.Path == "/auth/token") return RecordingHandler.Json($"{{\"token\":\"token-{++login}\"}}");
            if (r.Authorization == "Bearer token-1")
            {
                body["label"] = "mutated";
                return RecordingHandler.Json("{}", HttpStatusCode.Unauthorized);
            }
            return RecordingHandler.Json("{}");
        });
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);
        await ArcadiaConnection.Put("api/2/rolesets/4", body);
        var writes = handler.Requests.Where(r => r.Method == "PUT").ToArray();
        Assert.Equal(2, writes.Length);
        Assert.Equal(writes[0].Body, writes[1].Body);
        using var sent = JsonDocument.Parse(writes[1].Body!);
        Assert.Equal("original", sent.RootElement.GetProperty("label").GetString());
    }

    [Fact]
    public async Task ConcurrentUnauthorizedRequestsShareOneReauthentication()
    {
        const int count = 8;
        var oldRequests = 0;
        var logins = 0;
        var retried = 0;
        var allOldRequests = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new AsyncHandler(async (request, ct) =>
        {
            if (request.RequestUri!.AbsolutePath == "/auth/token")
                return RecordingHandler.Json($"{{\"token\":\"token-{Interlocked.Increment(ref logins)}\"}}");
            if (request.Headers.Authorization?.Parameter == "token-1")
            {
                if (Interlocked.Increment(ref oldRequests) == count) allOldRequests.TrySetResult();
                await allOldRequests.Task.WaitAsync(ct);
                return RecordingHandler.Json("{}", HttpStatusCode.Unauthorized);
            }
            Interlocked.Increment(ref retried);
            return RecordingHandler.Json("[]");
        });
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);
        await Task.WhenAll(Enumerable.Range(0, count).Select(_ => ArcadiaConnection.Get("api/2/keysets"))).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(count, oldRequests);
        Assert.Equal(count, retried);
        Assert.Equal(2, logins);
    }

    private sealed class AsyncHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request, cancellationToken);
    }
}

internal sealed record RecordedRequest(string Method, string Path, string? Body, string? Authorization);

internal sealed class RecordingHandler(Func<RecordedRequest, HttpResponseMessage> respond) : HttpMessageHandler
{
    internal List<RecordedRequest> Requests { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var recorded = new RecordedRequest(request.Method.Method, request.RequestUri!.PathAndQuery,
            request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken), request.Headers.Authorization?.ToString());
        Requests.Add(recorded);
        return respond(recorded);
    }

    internal static HttpResponseMessage Json(string content, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };
}
