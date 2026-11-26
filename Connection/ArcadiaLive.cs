using System.Text.Json;
using System.Threading.Channels;

namespace ArcadiaAPI.Connection
{
    internal sealed class ArcadiaLive : IAsyncDisposable
    {
        internal static readonly IReadOnlyDictionary<string, string> Subscriptions =
            new Dictionary<string, string>
            {
                ["devices"] = "start", ["interfaces"] = "start", ["ports"] = "start",
                ["connections"] = "start", ["endpoints"] = "start", ["roles"] = "start",
                ["rolesets"] = "start", ["sessions"] = "start", ["gpios"] = "start",
                ["eventLog"] = "start", ["discoveredEndpoints"] = "start",
                ["vpl"] = "start", ["externalDevices"] = "start", ["calls"] = "start",
                ["linkgroupcapabilities"] = "start"
            };

        private readonly ILiveSocket socket;
        private readonly CancellationTokenSource shutdown = new();
        private readonly Channel<(string Name, JsonElement Payload)> events =
            Channel.CreateUnbounded<(string, JsonElement)>(new UnboundedChannelOptions { SingleReader = true });
        private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Task processing;

        internal ArcadiaLive(string url) : this(new LiveSocket(url)) { }

        internal ArcadiaLive(ILiveSocket socket)
        {
            this.socket = socket;
            socket.Error += ArcadiaConnection.ReportBackgroundError;
            socket.Received += Receive;
            processing = ProcessAsync();
        }

        internal async Task ConnectAsync(CancellationToken cancellationToken)
        {
            await socket.ConnectAsync(cancellationToken).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        }

        private void Receive(string name, JsonElement payload) => events.Writer.TryWrite((name, payload.Clone()));

        private async Task ProcessAsync()
        {
            try
            {
                await foreach (var item in events.Reader.ReadAllAsync(shutdown.Token))
                {
                    try
                    {
                        if (item.Name == "init")
                        {
                            await socket.SubscribeAsync(Subscriptions).WaitAsync(shutdown.Token);
                            await ArcadiaConnection.RefreshStateAsync(shutdown.Token);
                            ready.TrySetResult();
                        }
                        else
                        {
                            await ProcessLiveUpdate.ProcessAsync(item.Name, item.Payload, shutdown.Token);
                        }
                        ArcadiaConnection.PublishLiveEvent(item.Name, item.Payload);
                    }
                    catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { break; }
                    catch (Exception exception)
                    {
                        ready.TrySetException(exception);
                        ArcadiaConnection.ReportBackgroundError(exception);
                    }
                }
            }
            catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
        }

        public async ValueTask DisposeAsync()
        {
            shutdown.Cancel();
            ready.TrySetCanceled(shutdown.Token);
            events.Writer.TryComplete();
            try
            {
                await processing;
                await socket.DisconnectAsync();
            }
            finally
            {
                socket.Received -= Receive;
                socket.Error -= ArcadiaConnection.ReportBackgroundError;
                socket.Dispose();
                shutdown.Dispose();
            }
        }
    }
}
