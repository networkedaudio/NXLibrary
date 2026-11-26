using SocketIO.Core;
using SocketIOClient;
using System.Text.Json;

namespace ArcadiaAPI.Connection;

internal interface ILiveSocket : IDisposable
{
    event Action<string, JsonElement>? Received;
    event Action<Exception>? Error;
    Task ConnectAsync(CancellationToken cancellationToken);
    Task SubscribeAsync(IReadOnlyDictionary<string, string> topics);
    Task DisconnectAsync();
}

internal sealed class LiveSocket : ILiveSocket
{
    private readonly SocketIOClient.SocketIO socket;
    public event Action<string, JsonElement>? Received;
    public event Action<Exception>? Error;

    internal LiveSocket(string url)
    {
        socket = new SocketIOClient.SocketIO(new System.Uri(url, System.UriKind.Absolute), new SocketIOOptions
        {
            EIO = SocketIOClient.Common.EngineIO.V3,
            Transport = SocketIOClient.Common.TransportProtocol.WebSocket,
            Path = "/socket.io/",
            Reconnection = true
        });
        socket.OnError += (_, error) => Error?.Invoke(new IOException($"Socket.IO: {error}"));
        socket.OnAny((name, response) =>
        {
            try
            {
                Received?.Invoke(name, response.GetValue<JsonElement>(0).Clone());
            }
            catch (Exception exception)
            {
                Error?.Invoke(new InvalidDataException($"Invalid Socket.IO event '{name}'.", exception));
            }

            return Task.CompletedTask;
        });
    }

    public Task ConnectAsync(CancellationToken cancellationToken) => socket.ConnectAsync(cancellationToken);
    public async Task SubscribeAsync(IReadOnlyDictionary<string, string> topics)
    {
        await socket.EmitAsync("live:update", new object[] { topics });
        await socket.EmitAsync("DiscoveryInit");
    }
    public Task DisconnectAsync() => socket.Connected ? socket.DisconnectAsync() : Task.CompletedTask;
    public void Dispose() => socket.Dispose();
}
