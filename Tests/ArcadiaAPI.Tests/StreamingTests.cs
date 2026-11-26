using ArcadiaAPI.Connection;
using System.Text.Json;

namespace ArcadiaAPI.Tests;

public sealed class StreamingTests : IAsyncLifetime
{
    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => ArcadiaConnection.DisconnectAsync();

    [Fact]
    public async Task InitAndReconnectResubscribeAndReconcileBeforePublishing()
    {
        var handler = await InitializeRestAsync();
        var socket = new FakeLiveSocket();
        await using var stream = new ArcadiaLive(socket);
        var reconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var initCount = 0;
        EventHandler<LiveEventArgs> observed = (_, e) =>
        {
            if (e.Name == "init" && ++initCount == 2) reconnected.TrySetResult();
        };
        ArcadiaConnection.LiveEventReceived += observed;
        try
        {
            await stream.ConnectAsync(CancellationToken.None);
            Assert.Single(socket.Subscriptions);
            Assert.Equal(6, handler.Requests.Count(r => r.Method == "GET"));
            socket.Deliver("init", "{\"name\":\"reconnected\"}");
            await reconnected.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(2, socket.Subscriptions.Count);
            Assert.Equal(12, handler.Requests.Count(r => r.Method == "GET"));
            Assert.Equal("start", socket.Subscriptions[1]["rolesets"]);
            Assert.Equal("start", socket.Subscriptions[1]["roles"]);
            Assert.Equal("start", socket.Subscriptions[1]["discoveredEndpoints"]);
        }
        finally { ArcadiaConnection.LiveEventReceived -= observed; }
    }

    [Fact]
    public async Task BundledPayloadIsPublishedWithoutAddingArgumentArray()
    {
        await InitializeRestAsync();
        var socket = new FakeLiveSocket();
        await using var stream = new ArcadiaLive(socket);
        await stream.ConnectAsync(CancellationToken.None);
        var received = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<LiveEventArgs> observed = (_, e) =>
        {
            if (e.Name == "live:gpios") received.TrySetResult(e.Payload);
        };
        ArcadiaConnection.LiveEventReceived += observed;
        try
        {
            socket.Deliver("live:gpios", "[{\"updated\":true,\"gids\":[\"gpio-1\"]}]");
            var payload = await received.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(JsonValueKind.Array, payload.ValueKind);
            Assert.Equal(JsonValueKind.Object, payload[0].ValueKind);
            Assert.Equal("gpio-1", payload[0].GetProperty("gids")[0].GetString());
        }
        finally { ArcadiaConnection.LiveEventReceived -= observed; }
    }

    [Fact]
    public async Task MalformedEventRaisesErrorAndDoesNotStopLaterEvents()
    {
        await InitializeRestAsync();
        var socket = new FakeLiveSocket();
        await using var stream = new ArcadiaLive(socket);
        await stream.ConnectAsync(CancellationToken.None);
        var error = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        var later = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<Exception> onError = (_, e) => error.TrySetResult(e);
        EventHandler<LiveEventArgs> observed = (_, e) =>
        {
            if (e.Name == "DiscoveryInit") later.TrySetResult();
        };
        ArcadiaConnection.BackgroundError += onError;
        ArcadiaConnection.LiveEventReceived += observed;
        try
        {
            socket.Deliver("live:endpoints", "42");
            socket.Deliver("DiscoveryInit", "[]");
            Assert.IsType<JsonException>(await error.Task.WaitAsync(TimeSpan.FromSeconds(10)));
            await later.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            ArcadiaConnection.BackgroundError -= onError;
            ArcadiaConnection.LiveEventReceived -= observed;
        }
    }

    [Fact]
    public async Task CancellationBeforeInitCanBeDisposedWithoutLeakingSocket()
    {
        await InitializeRestAsync();
        var socket = new FakeLiveSocket { SendInit = false };
        var stream = new ArcadiaLive(socket);
        using var cancellation = new CancellationTokenSource();
        var connecting = stream.ConnectAsync(cancellation.Token);
        Assert.False(connecting.IsCompleted);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connecting);
        await stream.DisposeAsync();
        Assert.Equal(1, socket.DisconnectCount);
        Assert.True(socket.Disposed);
        Assert.Empty(socket.Subscriptions);
    }

    [Fact]
    public async Task DisposeCancelsPendingSubscriptionAndInitialization()
    {
        await InitializeRestAsync();
        var socket = new FakeLiveSocket { BlockSubscription = true };
        var stream = new ArcadiaLive(socket);
        var connecting = stream.ConnectAsync(CancellationToken.None);
        await socket.SubscriptionStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(connecting.IsCompleted);
        await stream.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connecting);
        Assert.True(socket.Disposed);
        Assert.Equal(1, socket.DisconnectCount);
    }

    private static async Task<RecordingHandler> InitializeRestAsync()
    {
        var handler = new RecordingHandler(r => RecordingHandler.Json(r.Path == "/auth/token"
            ? "{\"token\":\"test-token\"}" : "[]"));
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);
        return handler;
    }

    private sealed class FakeLiveSocket : ILiveSocket
    {
        public event Action<string, JsonElement>? Received;
        public event Action<Exception>? Error { add { } remove { } }
        internal bool SendInit { get; init; } = true;
        internal bool BlockSubscription { get; init; }
        internal TaskCompletionSource SubscriptionStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource subscriptionBlocked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal List<Dictionary<string, string>> Subscriptions { get; } = new();
        internal int DisconnectCount { get; private set; }
        internal bool Disposed { get; private set; }

        public Task ConnectAsync(CancellationToken cancellationToken)
        {
            if (SendInit) Deliver("init", "{\"name\":\"initial\"}");
            return Task.CompletedTask;
        }
        public Task SubscribeAsync(IReadOnlyDictionary<string, string> topics)
        {
            Subscriptions.Add(topics.ToDictionary(p => p.Key, p => p.Value));
            SubscriptionStarted.TrySetResult();
            return BlockSubscription ? subscriptionBlocked.Task : Task.CompletedTask;
        }
        internal void Deliver(string name, string json)
        {
            using var payload = JsonDocument.Parse(json);
            Received?.Invoke(name, payload.RootElement);
        }
        public Task DisconnectAsync() { DisconnectCount++; return Task.CompletedTask; }
        public void Dispose() => Disposed = true;
    }
}
