using ArcadiaAPI.Connection;
using System.Text.Json;

namespace ArcadiaAPI.Tests;

public sealed class ConnectionMonitorTests
{
    private static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static List<ArcadiaMonitorSignal> Drain(ArcadiaConnectionMonitor monitor)
    {
        var signals = new List<ArcadiaMonitorSignal>();
        while (monitor.Signals.TryRead(out var signal))
        {
            signals.Add(signal);
            if (signal == ArcadiaMonitorSignal.Refresh) monitor.AcknowledgeRefresh();
        }
        return signals;
    }

    [Fact]
    public async Task InitResubscribesResetsAndRequestsFreshSnapshot()
    {
        await using var monitor = new ArcadiaConnectionMonitor(new Uri("https://arcadia.invalid"));
        var subscriptions = 0;
        Task Subscribe() { subscriptions++; return Task.CompletedTask; }
        await monitor.ProcessEventAsync("init", default, Subscribe);
        Assert.True(monitor.IsReady);
        Assert.Equal(new[] { ArcadiaMonitorSignal.Reset, ArcadiaMonitorSignal.Refresh }, Drain(monitor));
        var generation = monitor.Generation;
        await monitor.ProcessEventAsync("init", default, Subscribe);
        Assert.Equal(2, subscriptions);
        Assert.True(monitor.Generation > generation);
        Assert.Equal(new[] { ArcadiaMonitorSignal.Reset, ArcadiaMonitorSignal.Refresh }, Drain(monitor));
    }

    [Fact]
    public async Task BundledInvalidationsAreCoalescedButResetIsNeverDropped()
    {
        await using var monitor = new ArcadiaConnectionMonitor(new Uri("https://arcadia.invalid"));
        await monitor.ProcessEventAsync("init", default, () => Task.CompletedTask);
        Drain(monitor);
        await monitor.ProcessEventAsync("live:connections", Json("[{\"updated\":false},{\"updated\":true}]"), () => Task.CompletedTask);
        await monitor.ProcessEventAsync("live:connections", Json("{\"updated\":true}"), () => Task.CompletedTask);
        await monitor.ProcessEventAsync("live:connections", Json("42"), () => Task.CompletedTask);
        Assert.False(monitor.IsReady);
        Assert.Equal(new[] { ArcadiaMonitorSignal.Refresh, ArcadiaMonitorSignal.Reset }, Drain(monitor));
    }

    [Fact]
    public async Task FalseInvalidationsDoNotRequestSnapshot()
    {
        await using var monitor = new ArcadiaConnectionMonitor(new Uri("https://arcadia.invalid"));
        await monitor.ProcessEventAsync("init", default, () => Task.CompletedTask);
        Drain(monitor);
        await monitor.ProcessEventAsync("live:connections", Json("[{\"updated\":false}]"), () => Task.CompletedTask);
        Assert.Empty(Drain(monitor));
        Assert.True(monitor.IsReady);
    }

    [Fact]
    public async Task DisconnectDuringSubscriptionCannotReopenStaleGeneration()
    {
        await using var monitor = new ArcadiaConnectionMonitor(new Uri("https://arcadia.invalid"));
        var subscription = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var init = monitor.ProcessEventAsync("init", default, () => subscription.Task);
        Assert.False(monitor.IsReady);
        await monitor.ProcessEventAsync("live:connections", Json("null"), () => Task.CompletedTask);
        subscription.SetResult();
        await init;
        Assert.False(monitor.IsReady);
        Assert.Equal(new[] { ArcadiaMonitorSignal.Reset, ArcadiaMonitorSignal.Reset }, Drain(monitor));
    }

    [Fact]
    public async Task SubscriptionFailureLeavesStateUnknown()
    {
        await using var monitor = new ArcadiaConnectionMonitor(new Uri("https://arcadia.invalid"));
        await monitor.ProcessEventAsync("init", default, () => Task.FromException(new IOException("offline")));
        Assert.False(monitor.IsReady);
        Assert.Equal(new[] { ArcadiaMonitorSignal.Reset, ArcadiaMonitorSignal.Reset }, Drain(monitor));
    }

    [Fact]
    public async Task MembershipChangesDoNotInvalidateCachedIdentityMetadata()
    {
        await using var monitor = new ArcadiaConnectionMonitor(new Uri("https://arcadia.invalid"));
        await monitor.ProcessEventAsync("init", default, () => Task.CompletedTask);
        Assert.True(monitor.ConsumeConfigurationInvalidation());
        Drain(monitor);
        await monitor.ProcessEventAsync("live:connections", Json("{\"updated\":true}"), () => Task.CompletedTask);
        Assert.False(monitor.ConsumeConfigurationInvalidation());
        Drain(monitor);
        await monitor.ProcessEventAsync("live:endpoints", Json("{\"updated\":true}"), () => Task.CompletedTask);
        Assert.True(monitor.ConsumeConfigurationInvalidation());
    }

    [Fact]
    public async Task CachedMonitoringFetchesOnlyMetadataThenOneMembershipEndpointPerUpdate()
    {
        var handler = new RecordingHandler(request => RecordingHandler.Json(request.Path == "/auth/token" ? "{\"token\":\"test\"}" : "[]"));
        using var client = new ArcadiaDeviceClient("https://arcadia.invalid", "user", "password", handler);
        await client.GetListenConfigurationAsync();
        await client.GetConnectionStatusAsync();
        await client.GetConnectionStatusAsync();
        Assert.Equal(new[]
        {
            "/auth/token", "/api/2/devices/interfaces/ports", "/api/1/connections", "/api/1/devices/endpoints",
            "/api/2/connections/liveStatus", "/api/2/connections/liveStatus"
        }, handler.Requests.Select(request => request.Path));
    }
}
