using System.Text.Json;
using System.Threading.Channels;
using SocketIOClient;

namespace ArcadiaAPI.Connection;

public enum ArcadiaMonitorSignal { Refresh, Reset }

/// <summary>Per-origin connection invalidations, independent of the global legacy Arcadia state.</summary>
public sealed class ArcadiaConnectionMonitor : IAsyncDisposable
{
    private readonly SocketIOClient.SocketIO socket;
    private readonly Channel<ArcadiaMonitorSignal> signals = Channel.CreateUnbounded<ArcadiaMonitorSignal>();
    private readonly object lifecycleGate = new();
    private int ready;
    private int generation;
    private int refreshPending;
    private int configurationDirty = 1;
    public bool IsReady => Volatile.Read(ref ready) != 0;
    public int Generation => Volatile.Read(ref generation);
    public bool HasConfigurationInvalidation => Volatile.Read(ref configurationDirty) != 0;
    public ChannelReader<ArcadiaMonitorSignal> Signals => signals.Reader;

    public ArcadiaConnectionMonitor(Uri origin)
    {
        socket = new SocketIOClient.SocketIO(origin, new SocketIOOptions
        {
            EIO = SocketIOClient.Common.EngineIO.V3,
            Transport = SocketIOClient.Common.TransportProtocol.WebSocket,
            Path = "/socket.io/", Reconnection = true
        });
        socket.OnDisconnected += (_, _) => Reset();
        socket.OnError += (_, _) => Reset();
        socket.OnAny(async (name, response) =>
        {
            try { await ProcessEventAsync(name, name == "init" ? default : response.GetValue<JsonElement>(0), SubscribeAsync); }
            catch { Reset(); }
        });
    }

    private Task SubscribeAsync() => socket.EmitAsync("live:update", new object[] { new Dictionary<string, string>
    {
        ["connections"] = "start", ["ports"] = "start", ["endpoints"] = "start",
        ["devices"] = "start", ["interfaces"] = "start"
    } });

    internal async Task ProcessEventAsync(string name, JsonElement payload, Func<Task> subscribe)
    {
        try
        {
            if (name == "init")
            {
                int startingGeneration;
                lock (lifecycleGate) { Reset(); startingGeneration = Generation; }
                await subscribe();
                lock (lifecycleGate)
                {
                    if (startingGeneration != Generation) return;
                    Volatile.Write(ref ready, 1);
                    InvalidateConfiguration();
                }
            }
            else if (name.StartsWith("live:", StringComparison.Ordinal))
            {
                if (HasUpdate(payload))
                {
                    if (name == "live:connections") RequestRefresh();
                    else InvalidateConfiguration();
                }
            }
            else if (name is "EndpointUpdated" or "EndpointRemoved" or "EndpointAdded" or "PortUpdated" or "PortRemoved" or "PortAdded")
                InvalidateConfiguration();
        }
        catch { Reset(); }
    }

    private static bool HasUpdate(JsonElement payload) => payload.ValueKind switch
    {
        JsonValueKind.Array => payload.EnumerateArray().Any(HasUpdate),
        JsonValueKind.Object when payload.TryGetProperty("updated", out var updated) &&
            updated.ValueKind is JsonValueKind.True or JsonValueKind.False => updated.GetBoolean(),
        _ => throw new JsonException("Invalid Arcadia live invalidation.")
    };

    public Task ConnectAsync(CancellationToken cancellationToken) => socket.ConnectAsync(cancellationToken);
    public void RequestRefresh()
    {
        if (Interlocked.Exchange(ref refreshPending, 1) == 0) signals.Writer.TryWrite(ArcadiaMonitorSignal.Refresh);
    }
    public void AcknowledgeRefresh() => Interlocked.Exchange(ref refreshPending, 0);
    public bool ConsumeConfigurationInvalidation() => Interlocked.Exchange(ref configurationDirty, 0) != 0;
    public void InvalidateConfiguration()
    {
        Interlocked.Exchange(ref configurationDirty, 1);
        RequestRefresh();
    }
    private void Reset()
    {
        lock (lifecycleGate)
        {
            Volatile.Write(ref ready, 0);
            Interlocked.Increment(ref generation);
            signals.Writer.TryWrite(ArcadiaMonitorSignal.Reset);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Reset();
        if (socket.Connected) await socket.DisconnectAsync();
        socket.Dispose();
        signals.Writer.TryComplete();
    }
}
