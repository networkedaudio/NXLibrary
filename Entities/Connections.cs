using ArcadiaAPI.CurrentState;
using ArcadiaAPI.DataFormats;
using ArcadiaAPI.DataClasses;
using System.Text.Json;
using ArcadiaAPI.Connection;

namespace ArcadiaAPI.Entities
{
    public class Connections
    {
        public static async Task UpdateAsync(CancellationToken cancellationToken = default)
        {
            // Membership events need the channel GID from the configuration snapshot.
            var settings = await ArcadiaConnection.Get("api/1/connections", cancellationToken);
            ProcessConnections(settings.Content!);
            var live = await ArcadiaConnection.Get("api/2/connections/liveStatus", cancellationToken);
            ProcessLiveUpdate(live.Content!);
        }

        internal static void ProcessConnections(string json)
        {
            var channels = JsonSerializer.Deserialize<List<Channel>>(json)
                ?? throw new JsonException("Expected a connections array.");
            var ids = channels.Select(c => c.id).ToHashSet();
            foreach (var removed in State.LiveChannels.Values.Where(c => !ids.Contains(c.id)))
            {
                if (removed.label != "*CALLHELP*")
                    foreach (var participant in Participants(removed).Values)
                        AnnounceChanges(removed.id, participant.gid, "none");
                State.LiveChannels.TryRemove(removed.id, out _);
            }
            State.Reconcile(State.ChannelIDToChannel, channels.Select(c => KeyValuePair.Create(c.id, c)));
            State.Reconcile(State.ChannelIDToName, channels.Where(c => c.label != null)
                .Select(c => KeyValuePair.Create(c.id, c.label)));
        }

        internal static void ProcessLiveUpdate(string json)
        {
            var snapshot = JsonSerializer.Deserialize<List<DataClasses.Connections.Root>>(json)
                ?? throw new JsonException("Expected a live connections array.");
            // Validate every partyline before diffing so malformed members are not silently dropped.
            var partylines = snapshot.Where(c => c?.type == "partyline").ToList();
            foreach (var channel in partylines)
            {
                if (channel.id <= 0) throw new JsonException("Every partyline requires a positive ID.");
                if (channel.participants == null) throw new JsonException($"Partyline {channel.id} requires a participants array.");
                for (var index = 0; index < channel.participants.Count; index++)
                    if (channel.participants[index] == null || string.IsNullOrWhiteSpace(channel.participants[index].gid))
                        throw new JsonException($"Partyline {channel.id} participant {index} requires a GID.");
            }
            if (partylines.Select(c => c.id).Distinct().Count() != partylines.Count)
                throw new JsonException("Duplicate partyline IDs in live snapshot.");
            var channels = partylines.ToDictionary(c => c.id);
            if (channels.Values.Any(c => c.label != "*CALLHELP*" && !State.ChannelIDToChannel.ContainsKey(c.id)))
                throw new InvalidOperationException("Connection configuration must be loaded before live membership.");
            foreach (var channel in channels.Values)
            {
                State.LiveChannels.TryGetValue(channel.id, out var old);
                var before = Participants(old);
                var after = Participants(channel);
                if (channel.label == "*CALLHELP*")
                {
                    foreach (var participant in after.Values.Where(p => !before.ContainsKey(p.gid)))
                    {
                        var gid = ResolveEndpoint(participant.gid);
                        if (State.BeltpackGIDToLabel.ContainsKey(gid))
                            ArcadiaConnection.LiveAlertEvents.OnAlertReceived(new AlertEventArgs
                            { EndpointGID = gid, AlertTime = DateTime.Now });
                    }
                    continue;
                }

                if (old != null && old.label != channel.label)
                    ArcadiaConnection.LiveConnectionEvents.OnLabelChanged(new ConnectionLabelArgs
                    {
                        ChannelGID = ChannelGid(channel.id), OldLabel = old.label, NewLabel = channel.label
                    });

                // Initial snapshots establish a baseline, not a burst of join events.
                if (old != null)
                {
                    foreach (var participant in before.Values.Where(p => !after.ContainsKey(p.gid)))
                        AnnounceChanges(channel.id, participant.gid, "none");
                    foreach (var participant in after.Values)
                        if (!before.TryGetValue(participant.gid, out var previous) || previous.joinState != participant.joinState)
                            AnnounceChanges(channel.id, participant.gid, participant.joinState);
                }
            }
            foreach (var removed in State.LiveChannels.Values.Where(c => !channels.ContainsKey(c.id) && c.label != "*CALLHELP*"))
                foreach (var participant in Participants(removed).Values)
                    AnnounceChanges(removed.id, participant.gid, "none");

            State.Reconcile(State.LiveChannels, channels);
            State.Reconcile(State.ChannelIDToName, channels.Values.Where(c => c.label != "*CALLHELP*" && c.label != null)
                .Select(c => KeyValuePair.Create(c.id, c.label)));
        }

        private static Dictionary<string, DataClasses.Connections.Participant> Participants(DataClasses.Connections.Root? channel)
        {
            return (channel?.participants ?? new()).GroupBy(p => p.gid).ToDictionary(g => g.Key, g => g.Last());
        }

        private static string ResolveEndpoint(string gid) =>
            State.EndpointGIDToBeltpackID.TryGetValue(gid, out var role) && role != "None" ? role : gid;

        private static string ChannelGid(int id) => State.ChannelIDToChannel.TryGetValue(id, out var channel)
            ? channel.gid : throw new InvalidOperationException($"Missing configuration for channel {id}.");

        private static void AnnounceChanges(int id, string participant, string state)
        {
            ArcadiaConnection.LiveConnectionEvents.OnChannelsChanged(new ConnectionEventArgs
            {
                ChannelGID = ChannelGid(id), EndpointGID = ResolveEndpoint(participant),
                JoinType = state, JoinTime = DateTime.Now
            });
        }

        public static async Task ModifyChannel(ChannelChanges channelChanges, Enums.ChannelModify channelModify)
        {
            ArgumentNullException.ThrowIfNull(channelChanges);
            if (channelChanges.root?.dest == null || string.IsNullOrWhiteSpace(channelChanges.root.gid) ||
                string.IsNullOrWhiteSpace(channelChanges.root.dest.gid) || channelChanges.root.dest.id <= 0 ||
                string.IsNullOrWhiteSpace(channelChanges.root.dest.type) || string.IsNullOrWhiteSpace(channelChanges.root.target))
                throw new ArgumentException("A member GID and complete connection destination are required.", nameof(channelChanges));
            if (!Enum.IsDefined(channelModify)) throw new ArgumentOutOfRangeException(nameof(channelModify));
            if (!State.PortGIDToPort.TryGetValue(channelChanges.root.gid, out var port))
                throw new KeyNotFoundException($"Unknown port GID: {channelChanges.root.gid}.");
            if (string.IsNullOrWhiteSpace(port.res) || !port.res.StartsWith("/api/", StringComparison.Ordinal))
                throw new InvalidOperationException("The port has no valid API resource path.");
            await ArcadiaConnection.Post(port.res.TrimEnd('/') + "/" + channelModify, channelChanges.root);
        }

        public static async Task ModifyChannelLabel(string channelID, string newLabel)
        {
            if (!int.TryParse(channelID, out var id) || id <= 0) throw new ArgumentException("A positive channel ID is required.", nameof(channelID));
            ArgumentException.ThrowIfNullOrWhiteSpace(newLabel);
            await ArcadiaConnection.Put("api/1/connections/" + id, new LabelChange { label = newLabel });
        }
    }
}
