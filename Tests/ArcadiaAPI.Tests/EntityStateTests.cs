using ArcadiaAPI.Connection;
using ArcadiaAPI.CurrentState;
using ArcadiaAPI.DataClasses;
using ArcadiaAPI.DataFormats;
using ArcadiaAPI.Entities;
using System.Net;
using System.Text.Json;
using Connections = ArcadiaAPI.Entities.Connections;
using Endpoints = ArcadiaAPI.Endpoints;
using Ports = ArcadiaAPI.Ports;
using Keysets = ArcadiaAPI.DataClasses.Keysets;

namespace ArcadiaAPI.Tests;

/// <summary>
/// Offline regression tests for entity snapshot reconciliation, live diffs and outbound writes.
/// Payload shapes follow the firmware live events (EndpointUpdated/EndpointRemoved, LicensedPortsUsage) and REST schemas.
/// </summary>
public sealed class EntityStateTests : IAsyncLifetime
{
    private const string ChannelConfig = "[{\"id\":1,\"gid\":\"ch1\",\"label\":\"PL\",\"type\":\"partyline\"}]";
    private const string Beltpack = "[{\"gid\":\"ep\",\"id\":12,\"label\":\"BP\",\"type\":\"FSII-BP\",\"liveStatus\":{\"internalStatus\":\"online\",\"rssi\":-50}}]";
    private const string KeysetSnapshot =
        "[{\"id\":1,\"type\":\"FSII-BP\",\"label\":\"Role One\",\"settings\":{\"future\":{\"x\":[1,2]},\"keysets\":[" +
        "{\"keysetIndex\":0,\"entities\":[],\"activationState\":\"listen\",\"minimumVolume\":4,\"futureKey\":true}]}}]";

    private readonly List<ConnectionEventArgs> membership = new();
    private readonly List<ConnectionLabelArgs> labels = new();
    private RecordingHandler handler = null!;
    private Func<RecordedRequest, HttpResponseMessage> respond = _ => RecordingHandler.Json("{}");

    public async Task InitializeAsync()
    {
        State.Clear();
        ArcadiaConnection.LiveConnectionEvents.ChannelsChanged += OnChannelsChanged;
        ArcadiaConnection.LiveConnectionEvents.LabelChanged += OnLabelChanged;
        handler = new RecordingHandler(r => r.Path == "/auth/token" ? RecordingHandler.Json("{\"token\":\"test-token\"}") : respond(r));
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);
    }

    public async Task DisposeAsync()
    {
        ArcadiaConnection.LiveConnectionEvents.ChannelsChanged -= OnChannelsChanged;
        ArcadiaConnection.LiveConnectionEvents.LabelChanged -= OnLabelChanged;
        await ArcadiaConnection.DisconnectAsync();
        State.Clear();
    }

    private void OnChannelsChanged(object? sender, ConnectionEventArgs args) => membership.Add(args);
    private void OnLabelChanged(object? sender, ConnectionLabelArgs args) => labels.Add(args);

    private RecordedRequest[] Writes => handler.Requests.Where(r => r.Path != "/auth/token").ToArray();

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static string Live(string label, params (string Gid, string State)[] participants) =>
        "[{\"id\":1,\"label\":\"" + label + "\",\"type\":\"partyline\",\"participants\":[" +
        string.Join(",", participants.Select(p => $"{{\"gid\":\"{p.Gid}\",\"joinState\":\"{p.State}\"}}")) + "]}]";

    private (string, string, string)[] Events() =>
        membership.Select(e => (e.ChannelGID, e.EndpointGID, e.JoinType)).OrderBy(e => e.EndpointGID).ToArray();

    [Fact]
    public void Membership_InitialSnapshotIsBaselineWithoutEvents()
    {
        Connections.ProcessConnections(ChannelConfig);
        Connections.ProcessLiveUpdate(Live("PL", ("A", "talk"), ("B", "talk")));
        Assert.Empty(membership);
        Assert.Empty(labels);
    }

    [Fact]
    public void Membership_EqualCountReplacementReportsRemovalAndAdditionOnly()
    {
        Connections.ProcessConnections(ChannelConfig);
        Connections.ProcessLiveUpdate(Live("PL", ("A", "talk"), ("B", "talk")));
        Connections.ProcessLiveUpdate(Live("PL", ("A", "talk"), ("C", "talk")));
        Assert.Equal(new[] { ("ch1", "B", "none"), ("ch1", "C", "talk") }, Events());
    }

    [Fact]
    public void Membership_SurvivorStateChangeReplacementAndRenameEmitOnce()
    {
        Connections.ProcessConnections(ChannelConfig);
        Connections.ProcessLiveUpdate(Live("old", ("A", "talk"), ("B", "talk")));
        Connections.ProcessLiveUpdate(Live("new", ("A", "listen"), ("C", "talk")));
        Assert.Equal(new[] { ("ch1", "A", "listen"), ("ch1", "B", "none"), ("ch1", "C", "talk") }, Events());
        var label = Assert.Single(labels);
        Assert.Equal(("ch1", "old", "new"), (label.ChannelGID, label.OldLabel, label.NewLabel));

        membership.Clear();
        Connections.ProcessLiveUpdate(Live("new", ("A", "listen"), ("C", "talk")));
        Assert.Empty(membership);
        Assert.Single(labels);
    }

    [Fact]
    public void Membership_DecreaseReportsEachDepartureAndKeepsUnchangedSurvivorSilent()
    {
        Connections.ProcessConnections(ChannelConfig);
        Connections.ProcessLiveUpdate(Live("PL", ("A", "talk"), ("B", "talk"), ("C", "listen")));
        Connections.ProcessLiveUpdate(Live("PL", ("A", "talk")));
        Assert.Equal(new[] { ("ch1", "B", "none"), ("ch1", "C", "none") }, Events());
    }

    [Fact]
    public void Membership_DuplicateParticipantEntriesDoNotDuplicateEvents()
    {
        Connections.ProcessConnections(ChannelConfig);
        Connections.ProcessLiveUpdate(Live("PL", ("A", "talk")));
        Connections.ProcessLiveUpdate(Live("PL", ("A", "talk"), ("B", "talk"), ("B", "talk")));
        Assert.Equal(new[] { ("ch1", "B", "talk") }, Events());
    }

    [Fact]
    public void Membership_ChannelRemovedFromLiveSnapshotReportsNone()
    {
        Connections.ProcessConnections(ChannelConfig);
        Connections.ProcessLiveUpdate(Live("PL", ("A", "talk"), ("B", "listen")));
        Connections.ProcessLiveUpdate("[]");
        Assert.Equal(new[] { ("ch1", "A", "none"), ("ch1", "B", "none") }, Events());
        Assert.Empty(State.LiveChannels);
    }

    [Fact]
    public void Membership_MalformedParticipantThrowsWithoutMutatingBaseline()
    {
        Connections.ProcessConnections(ChannelConfig);
        Connections.ProcessLiveUpdate(Live("PL", ("A", "talk")));
        var error = Assert.Throws<JsonException>(() => Connections.ProcessLiveUpdate(
            "[{\"id\":1,\"label\":\"PL\",\"type\":\"partyline\",\"participants\":[{\"gid\":\"B\",\"joinState\":\"talk\"},{\"joinState\":\"talk\"}]}]"));
        Assert.Contains("participant 1", error.Message);
        Assert.Empty(membership);
        Assert.Equal("A", Assert.Single(State.LiveChannels[1].participants).gid);
    }

    [Fact]
    public void Membership_LiveStatusBeforeConfigurationIsRejected() =>
        Assert.Throws<InvalidOperationException>(() => Connections.ProcessLiveUpdate(Live("PL", ("A", "talk"))));

    [Fact]
    public void ConnectionSnapshot_RenameAndDeletionReconcileIndices()
    {
        Connections.ProcessConnections("[{\"id\":1,\"gid\":\"ch1\",\"label\":\"A\",\"type\":\"partyline\"},{\"id\":2,\"gid\":\"ch2\",\"label\":\"B\",\"type\":\"partyline\"}]");
        Connections.ProcessLiveUpdate("[{\"id\":2,\"label\":\"B\",\"type\":\"partyline\",\"participants\":[{\"gid\":\"X\",\"joinState\":\"talk\"}]}]");
        Connections.ProcessConnections("[{\"id\":1,\"gid\":\"ch1\",\"label\":\"A2\",\"type\":\"partyline\"}]");
        Assert.Equal("A2", Assert.Single(State.ChannelIDToName).Value);
        Assert.False(State.ChannelIDToChannel.ContainsKey(2));
        Assert.False(State.LiveChannels.ContainsKey(2));
        Assert.Equal(new[] { ("ch2", "X", "none") }, Events());
    }

    [Fact]
    public void PortSnapshot_RenameAndDeletionDropStaleIndices()
    {
        Ports.ProcessLiveUpdate("[{\"gid\":\"p1\",\"port_label\":\"Old\",\"port_id\":10,\"res\":\"/api/1/devices/1/interfaces/3/ports/10\"}," +
            "{\"gid\":\"p2\",\"port_label\":\"Gone\",\"port_id\":11,\"res\":\"/api/1/devices/1/interfaces/3/ports/11\"}]");
        Ports.ProcessLiveUpdate("[{\"gid\":\"p1\",\"port_label\":\"New\",\"port_id\":10,\"res\":\"/api/1/devices/1/interfaces/3/ports/10\"}]");
        Assert.Equal(new KeyValuePair<string, string>("New", "p1"), Assert.Single(State.PortLabelToGID));
        Assert.Equal("New", Assert.Single(State.PortGIDToLabel).Value);
        Assert.Equal("p1", Assert.Single(State.PortGIDToPort).Key);
        Assert.Equal(10, Assert.Single(State.PortGIDToID).Value);
    }

    [Fact]
    public void KeysetSnapshot_RenameAndDeletionDropStaleIndices()
    {
        KeySets.ProcessLiveUpdate("[{\"id\":1,\"type\":\"FSII-BP\",\"label\":\"Old Name\",\"settings\":{\"keysets\":[]}}," +
            "{\"id\":2,\"type\":\"FSII-BP\",\"label\":\"Gone\",\"settings\":{\"keysets\":[]}}]");
        KeySets.ProcessLiveUpdate("[{\"id\":1,\"type\":\"FSII-BP\",\"label\":\"New Name\",\"settings\":{\"keysets\":[]}}]");
        Assert.Equal(new KeyValuePair<string, int>("NewName", 1), Assert.Single(State.RoleLabelToKeysetID));
        Assert.Equal(1, Assert.Single(State.RoleIDToRole).Key);
        Assert.Equal(1, Assert.Single(State.RoleIDToSettings).Key);
    }

    [Theory]
    [InlineData(Enums.ChannelModify.join)]
    [InlineData(Enums.ChannelModify.leave)]
    public async Task ModifyChannel_PostsToCachedPortResource(Enums.ChannelModify action)
    {
        Ports.ProcessLiveUpdate("[{\"gid\":\"3.06.port\",\"port_label\":\"P1\",\"port_id\":66306,\"res\":\"/api/1/devices/1/interfaces/3/ports/66306\"}]");
        await Connections.ModifyChannel(new ChannelChanges("3.06.port", "ch1", "partyline", 1), action);
        var write = Assert.Single(Writes);
        Assert.Equal("POST", write.Method);
        Assert.Equal("/api/1/devices/1/interfaces/3/ports/66306/" + action, write.Path);
        using var body = JsonDocument.Parse(write.Body!);
        Assert.Equal("/api/1/connections/1", body.RootElement.GetProperty("target").GetString());
        Assert.Equal("3.06.port", body.RootElement.GetProperty("gid").GetString());
        Assert.Equal("ch1", body.RootElement.GetProperty("dest").GetProperty("gid").GetString());
        Assert.Equal(1, body.RootElement.GetProperty("dest").GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task ModifyChannel_UnknownPortThrowsWithoutRequest()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            Connections.ModifyChannel(new ChannelChanges("missing", "ch1", "partyline", 1), Enums.ChannelModify.join));
        Assert.Empty(Writes);
    }

    [Theory]
    [InlineData("0", "29", 0d, 29d)]
    [InlineData("-80", "12.1", -80d, 12.1d)]
    [InlineData("-24.1", "-18.1", -24.1d, -18.1d)]
    public async Task KeysetSnapshot_FractionalVolumeLimitsSurviveCopyAndKeyEdits(
        string minimum, string maximum, double expectedMinimum, double expectedMaximum)
    {
        var snapshot = KeysetSnapshot.Replace("\"minimumVolume\":4",
            "\"minimumVolume\":" + minimum + ",\"maximumVolume\":" + maximum);
        respond = _ => RecordingHandler.Json(snapshot);
        await KeySets.UpdateAsync();
        var original = State.RoleIDToRole[1];
        Assert.Equal(expectedMinimum, original.settings.keysets[0].minimumVolume);
        Assert.Equal(expectedMaximum, original.settings.keysets[0].maximumVolume);
        var copy = new KeyEntities(original);
        Assert.Equal(expectedMinimum, copy.root.settings.keysets[0].minimumVolume);
        Assert.Equal(expectedMaximum, copy.root.settings.keysets[0].maximumVolume);

        await KeySets.ModifyKeys(1, 0, null, Enums.TalkTypes.talk);
        var write = Assert.Single(Writes.Where(r => r.Method == "PUT"));
        using var body = JsonDocument.Parse(write.Body!);
        var key = body.RootElement.GetProperty("settings").GetProperty("keysets")[0];
        Assert.Equal(minimum, key.GetProperty("minimumVolume").GetRawText());
        Assert.Equal(maximum, key.GetProperty("maximumVolume").GetRawText());
        Assert.Equal("talk", key.GetProperty("activationState").GetString());
        Assert.Equal("listen", original.settings.keysets[0].activationState);
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("false", false)]
    [InlineData("true", true)]
    public async Task KeysetSnapshot_InterlockGroupAcceptsBooleanAndBinaryIntegerAndPreservesWrites(string value, bool expected)
    {
        var snapshot = KeysetSnapshot.Replace("\"keysetIndex\":0", "\"keysetIndex\":0,\"interlockGroup\":" + value);
        respond = _ => RecordingHandler.Json(snapshot);
        await KeySets.UpdateAsync();
        var original = State.RoleIDToRole[1];
        Assert.Equal(expected, original.settings.keysets[0].interlockGroup);
        Assert.Equal(expected, new KeyEntities(original).root.settings.keysets[0].interlockGroup);
        Assert.Equal(value, original.OutboundSettings!.Value.GetProperty("keysets")[0].GetProperty("interlockGroup").GetRawText());

        await KeySets.ModifyKeys(1, 0, null, Enums.TalkTypes.talk);
        var write = Assert.Single(Writes.Where(r => r.Method == "PUT"));
        using var body = JsonDocument.Parse(write.Body!);
        var key = body.RootElement.GetProperty("settings").GetProperty("keysets")[0];
        Assert.Equal(value, key.GetProperty("interlockGroup").GetRawText());
        Assert.Equal("talk", key.GetProperty("activationState").GetString());
        Assert.Equal("listen", original.settings.keysets[0].activationState);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("-1")]
    [InlineData("0.5")]
    [InlineData("\"0\"")]
    [InlineData("null")]
    public void KeysetSnapshot_InvalidInterlockGroupDoesNotMutateCache(string value)
    {
        KeySets.ProcessLiveUpdate(KeysetSnapshot);
        var before = State.RoleIDToRole[1];
        var snapshot = KeysetSnapshot.Replace("\"keysetIndex\":0", "\"keysetIndex\":0,\"interlockGroup\":" + value);
        Assert.Throws<JsonException>(() => KeySets.ProcessLiveUpdate(snapshot));
        Assert.Same(before, State.RoleIDToRole[1]);
        Assert.Same(before.settings, State.RoleIDToSettings[1]);
    }

    [Fact]
    public void KeyEntities_DeepCopyPreservesUnknownJsonAndIsIndependent()
    {
        KeySets.ProcessLiveUpdate(KeysetSnapshot);
        var original = State.RoleIDToRole[1];
        var copy = new KeyEntities(original);
        Assert.Equal("[1,2]", copy.root.settings.AdditionalProperties!["future"].GetProperty("x").GetRawText());
        Assert.True(copy.root.settings.keysets[0].AdditionalProperties!["futureKey"].GetBoolean());

        copy.root.settings.keysets[0].activationState = "talk";
        copy.root.settings.keysets[0].entities.Add(new Keysets.Entity { gid = "x", res = "/r", type = 0 });
        Assert.Equal("listen", original.settings.keysets[0].activationState);
        Assert.Empty(original.settings.keysets[0].entities);
    }

    [Fact]
    public async Task ModifyKeys_SendsOriginalSettingsWithUnknownFieldsAndOnlyTheEdit()
    {
        KeySets.ProcessLiveUpdate(KeysetSnapshot);
        await KeySets.ModifyKeys(1, 0, new Keysets.Entity { gid = "ch1", res = "/api/1/connections/1", type = 0 }, Enums.TalkTypes.talk);
        var write = Assert.Single(Writes);
        Assert.Equal("PUT", write.Method);
        Assert.Equal("/api/2/keysets/1", write.Path);
        using var body = JsonDocument.Parse(write.Body!);
        Assert.Equal("FSII-BP", body.RootElement.GetProperty("type").GetString());
        var settings = body.RootElement.GetProperty("settings");
        Assert.Equal("[1,2]", settings.GetProperty("future").GetProperty("x").GetRawText());
        var key = settings.GetProperty("keysets")[0];
        Assert.True(key.GetProperty("futureKey").GetBoolean());
        Assert.Equal(4, key.GetProperty("minimumVolume").GetInt32());
        Assert.Equal("talk", key.GetProperty("activationState").GetString());
        Assert.Equal("ch1", key.GetProperty("entities")[0].GetProperty("gid").GetString());
        Assert.False(key.TryGetProperty("maximumVolume", out _));
        Assert.False(settings.TryGetProperty("displayBrightness", out _));
    }

    [Fact]
    public async Task ModifyKeys_FailedWriteLeavesCacheUnchanged()
    {
        KeySets.ProcessLiveUpdate(KeysetSnapshot);
        var before = State.RoleIDToRole[1].OutboundSettings!.Value.GetRawText();
        respond = _ => RecordingHandler.Json("{\"message\":\"rejected\"}", HttpStatusCode.InternalServerError);
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => KeySets.ModifyKeys(1, 0, new Keysets.Entity { gid = "ch1", res = "/api/1/connections/1", type = 0 }, Enums.TalkTypes.talk));
        var role = State.RoleIDToRole[1];
        Assert.Equal(before, role.OutboundSettings!.Value.GetRawText());
        Assert.Equal("listen", role.settings.keysets[0].activationState);
        Assert.Empty(role.settings.keysets[0].entities);
        Assert.Same(role.settings, State.RoleIDToSettings[1]);
    }

    private static string FiveKeyRole(string type, int replyIndex) =>
        "[{\"id\":1,\"type\":\"" + type + "\",\"label\":\"R\",\"settings\":{\"keysets\":[" +
        string.Join(",", Enumerable.Range(0, 5).Select(i =>
            $"{{\"keysetIndex\":{i},\"entities\":[],\"activationState\":\"talk\",\"isReplyKey\":{(i == replyIndex ? "true" : "false")}}}")) +
        "]}}]";

    [Fact]
    public void AvailableKeys_NepIndexFourNonReplyRemainsAvailable()
    {
        KeySets.ProcessLiveUpdate(FiveKeyRole("NEP", replyIndex: 2));
        Assert.Equal(new[] { 0, 1, 3, 4 }, KeySets.GetAvailableKeys(1, avoidReplyKey: true));
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, KeySets.GetAvailableKeys(1, avoidReplyKey: false));
    }

    [Fact]
    public void AvailableKeys_FsiiBpKeepsLegacyIndexFourReplySlot()
    {
        KeySets.ProcessLiveUpdate(FiveKeyRole("FSII-BP", replyIndex: -1));
        Assert.Equal(new[] { 0, 1, 2, 3 }, KeySets.GetAvailableKeys(1, avoidReplyKey: true));
    }

    [Fact]
    public void ReplyKeyChanged_HonorsFlagForNonFsiiTypes()
    {
        var events = new List<KeysetEventArgs>();
        void OnReply(object? sender, KeysetEventArgs args) => events.Add(args);
        ArcadiaConnection.LiveKeysetEvents.ReplyKeyChanged += OnReply;
        try
        {
            State.RoleGIDtoKeysetID["role1"] = 1;
            KeySets.ProcessLiveUpdate(FiveKeyRole("NEP", replyIndex: 2));
            // Index 4 on NEP is an ordinary key: pointing it at the role is not a reply change.
            KeySets.ProcessLiveUpdate(FiveKeyRole("NEP", replyIndex: 2).Replace(
                "{\"keysetIndex\":4,\"entities\":[]", "{\"keysetIndex\":4,\"entities\":[{\"gid\":\"role1\"}]"));
            Assert.Empty(events);
            KeySets.ProcessLiveUpdate(FiveKeyRole("NEP", replyIndex: 2).Replace(
                "{\"keysetIndex\":2,\"entities\":[]", "{\"keysetIndex\":2,\"entities\":[{\"gid\":\"role1\"}]"));
            Assert.Equal("role1", Assert.Single(events).EndpointGID);
        }
        finally
        {
            ArcadiaConnection.LiveKeysetEvents.ReplyKeyChanged -= OnReply;
        }
    }

    [Fact]
    public async Task ResetRole_PostsVerifiedFirmwareRouteWithEmptyBody()
    {
        await KeySets.ResetRoleAsync(1);
        var write = Assert.Single(Writes);
        Assert.Equal(("POST", "/api/2/keysets/1/reset", "{}"), (write.Method, write.Path, write.Body));
    }

    [Fact]
    public void EndpointPatch_NestedScalarZeroRssiAndOfflineUpdateHealthAndPresence()
    {
        Endpoints.ProcessLiveUpdate(Beltpack);
        Assert.True(State.BeltpackStatus["ep"]);
        Endpoints.ApplyEndpointUpdates(Json("[{\"endpointId\":12,\"path\":\"liveStatus\",\"value\":{\"internalStatus\":\"offline\",\"batteryLevel\":0}}," +
            "{\"endpointId\":12,\"path\":\"liveStatus.rssi\",\"value\":0}," +
            "{\"endpointId\":12,\"path\":\"liveStatus.keyState.4.currentState\",\"value\":\"talk\"}]"));

        var live = State.EndpointGIDToJson["ep"].GetProperty("liveStatus");
        Assert.Equal(0, live.GetProperty("rssi").GetInt32());
        Assert.Equal("talk", live.GetProperty("keyState").GetProperty("4").GetProperty("currentState").GetString());
        Assert.False(State.BeltpackStatus["ep"]);
        var health = State.BeltpackHealth["ep"];
        Assert.Equal(new[] { 0 }, health.Rssi);
        Assert.False(health.IsOnline);
        Assert.Equal(0, health.BatteryLevel);
        Assert.Equal(12, health.BeltpackId);
    }

    [Fact]
    public void EndpointPatch_ScalarStatusAndLabelByGid()
    {
        Endpoints.ProcessLiveUpdate("[{\"gid\":\"ep\",\"id\":12,\"label\":\"BP\",\"type\":\"FSII-BP\",\"liveStatus\":{\"status\":\"online\"}}]");
        Endpoints.ApplyEndpointUpdates(Json("{\"gid\":\"ep\",\"path\":\"liveStatus.status\",\"value\":\"offline\"}"));
        Assert.False(State.BeltpackStatus["ep"]);
        Endpoints.ApplyEndpointUpdates(Json("{\"gid\":\"ep\",\"path\":\"label\",\"value\":\"Renamed\"}"));
        Assert.Equal("Renamed", State.EndpointGIDToLabel["ep"]);
    }

    private const string RichBeltpack =
        "[{\"gid\":\"ep\",\"id\":12,\"label\":\"BP\",\"type\":\"FSII-BP\",\"liveStatus\":{\"internalStatus\":\"online\",\"status\":\"online\"," +
        "\"rssi\":-50,\"batteryLevel\":80,\"batteryType\":\"AA\",\"batteryStatus\":2,\"frameErrorRate\":3," +
        "\"association\":{\"dpId\":7,\"dpType\":\"role\",\"dpGid\":\"role1\"}}}]";

    [Fact]
    public void EndpointPatch_FullLiveStatusReplacementRemovesOmittedFields()
    {
        Endpoints.ProcessLiveUpdate(RichBeltpack);
        Assert.True(State.BeltpackHealth.ContainsKey("role1"));
        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"liveStatus\",\"value\":{\"internalStatus\":\"online\",\"rssi\":-40}}"));

        var live = State.EndpointGIDToJson["ep"].GetProperty("liveStatus");
        Assert.Equal(new[] { "internalStatus", "rssi" }, live.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal("None", State.EndpointGIDToBeltpackID["ep"]);
        Assert.Equal("ep", Assert.Single(State.BeltpackHealth).Key);
        var health = State.BeltpackHealth["ep"];
        Assert.Null(health.BatteryLevel);
        Assert.Null(health.AABatteryRegion);
        Assert.Null(health.CFer);
        Assert.Empty(health.Fer);
        Assert.Equal(WirelessHealth.BatteryType.Unknown, health.Battery);
        Assert.Equal(new[] { -40 }, health.Rssi);
    }

    [Fact]
    public void EndpointPatch_NestedObjectLeafIsReplacedNotMerged()
    {
        Endpoints.ProcessLiveUpdate(RichBeltpack);
        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"liveStatus.association\",\"value\":{\"dpGid\":\"role2\"}}"));
        var live = State.EndpointGIDToJson["ep"].GetProperty("liveStatus");
        Assert.Equal(new[] { "dpGid" }, live.GetProperty("association").EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(80, live.GetProperty("batteryLevel").GetInt32());
        Assert.Equal("role2", State.EndpointGIDToBeltpackID["ep"]);
    }

    [Fact]
    public void EndpointPatch_NestedScalarPreservesUnrelatedSiblings()
    {
        Endpoints.ProcessLiveUpdate(RichBeltpack);
        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"liveStatus.batteryLevel\",\"value\":30}"));
        var live = State.EndpointGIDToJson["ep"].GetProperty("liveStatus");
        Assert.Equal(30, live.GetProperty("batteryLevel").GetInt32());
        Assert.Equal(-50, live.GetProperty("rssi").GetInt32());
        Assert.Equal("role1", live.GetProperty("association").GetProperty("dpGid").GetString());
        var health = State.BeltpackHealth["role1"];
        Assert.Equal(30, health.BatteryLevel);
        Assert.Equal(WirelessHealth.BatteryType.AA, health.Battery);
        Assert.Equal(2, health.AABatteryRegion);
        Assert.Equal(3, health.CFer);
        Assert.Equal("BP", State.EndpointGIDToLabel["ep"]);
    }

    [Fact]
    public void EndpointPatch_StatusFieldsAreNotSynthesized()
    {
        Endpoints.ProcessLiveUpdate(RichBeltpack);
        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"liveStatus.status\",\"value\":\"offline\"}"));
        var live = State.EndpointGIDToJson["ep"].GetProperty("liveStatus");
        Assert.Equal("online", live.GetProperty("internalStatus").GetString());
        Assert.True(State.BeltpackStatus["role1"]);

        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"liveStatus\",\"value\":{\"status\":\"offline\"}}"));
        live = State.EndpointGIDToJson["ep"].GetProperty("liveStatus");
        Assert.False(live.TryGetProperty("internalStatus", out _));
        Assert.False(State.BeltpackStatus["ep"]);

        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"liveStatus\",\"value\":{\"rssi\":-60}}"));
        Assert.False(State.BeltpackStatus.ContainsKey("ep"));
        Assert.Null(State.BeltpackHealth["ep"].IsOnline);
    }

    [Fact]
    public void EndpointPatch_PathlessObjectReplacesEndpointKeepingIdentity()
    {
        Endpoints.ProcessLiveUpdate(RichBeltpack);
        Endpoints.ApplyEndpointUpdates(Json("{\"gid\":\"ep\",\"value\":{\"label\":\"New\",\"type\":\"FSII-BP\"}}"));
        var endpoint = State.EndpointGIDToJson["ep"];
        Assert.Equal(12, endpoint.GetProperty("id").GetInt32());
        Assert.Equal("ep", endpoint.GetProperty("gid").GetString());
        Assert.False(endpoint.TryGetProperty("liveStatus", out _));
        Assert.Empty(State.BeltpackHealth);
        Assert.Empty(State.BeltpackStatus);
    }

    [Fact]
    public void Health_MissingTelemetryStaysUnknownAndLiIonMapsToLithium()
    {
        Endpoints.ProcessLiveUpdate(Beltpack);
        var health = State.BeltpackHealth["ep"];
        Assert.Null(health.BatteryLevel);
        Assert.Null(health.CFer);
        Assert.Null(health.AABatteryRegion);
        Assert.Null(health.LinkQuality);
        Assert.Equal(WirelessHealth.BatteryType.Unknown, health.Battery);
        Assert.StartsWith(",,,12,,,,", health.ToCSV());

        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"liveStatus.batteryType\",\"value\":\"Li-Ion\"}"));
        Assert.Equal(WirelessHealth.BatteryType.Lithium, State.BeltpackHealth["ep"].Battery);
    }

    [Fact]
    public void Health_UnrelatedEndpointPatchPreservesOtherHealthObjects()
    {
        Endpoints.ProcessLiveUpdate("[{\"gid\":\"ep\",\"id\":12,\"type\":\"FSII-BP\",\"liveStatus\":{\"internalStatus\":\"online\",\"rssi\":-50}}," +
            "{\"gid\":\"ep2\",\"id\":13,\"type\":\"FSII-BP\",\"liveStatus\":{\"internalStatus\":\"online\",\"rssi\":-70}}]");
        var first = State.BeltpackHealth["ep"];
        var other = State.BeltpackHealth["ep2"];

        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"liveStatus.rssi\",\"value\":-45}"));
        Assert.Same(other, State.BeltpackHealth["ep2"]);
        Assert.NotSame(first, State.BeltpackHealth["ep"]);

        Endpoints.ProcessLiveUpdate("[{\"gid\":\"ep\",\"id\":12,\"type\":\"FSII-BP\",\"liveStatus\":{\"internalStatus\":\"online\",\"rssi\":-45}}," +
            "{\"gid\":\"ep2\",\"id\":13,\"type\":\"FSII-BP\",\"liveStatus\":{\"internalStatus\":\"online\",\"rssi\":-70}}]");
        // A snapshot is a fresh observation even with identical values.
        Assert.NotSame(other, State.BeltpackHealth["ep2"]);
    }

    [Fact]
    public void Health_LabelAndSettingsPatchesKeepObservationTimeButLiveStatusRefreshesIt()
    {
        var sentinel = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Local);
        Endpoints.ProcessLiveUpdate(Beltpack);
        State.BeltpackHealth["ep"].ReceivedDateTime = sentinel;

        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"label\",\"value\":\"Renamed\"}"));
        Assert.Equal(sentinel, State.BeltpackHealth["ep"].ReceivedDateTime);

        // A settings association change moves the health key to the role GID but is still not an RF observation.
        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"settings.default_association\",\"value\":{\"gid\":\"role1\"}}"));
        Assert.False(State.BeltpackHealth.ContainsKey("ep"));
        Assert.Equal(sentinel, State.BeltpackHealth["role1"].ReceivedDateTime);
        Assert.Equal(-50, State.BeltpackHealth["role1"].Rssi[0]);

        // Same-value liveStatus patch is an observation.
        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"liveStatus.rssi\",\"value\":-50}"));
        Assert.NotEqual(sentinel, State.BeltpackHealth["role1"].ReceivedDateTime);
        Assert.Equal(DateTimeKind.Local, State.BeltpackHealth["role1"].ReceivedDateTime.Kind);
    }

    [Fact]
    public void EndpointPatch_InvalidBundleItemAppliesNothing()
    {
        Endpoints.ProcessLiveUpdate(Beltpack);
        var before = State.EndpointGIDToJson["ep"].GetRawText();
        var error = Assert.Throws<JsonException>(() => Endpoints.ApplyEndpointUpdates(Json(
            "[{\"endpointId\":12,\"path\":\"liveStatus.rssi\",\"value\":0},{\"endpointId\":999,\"path\":\"label\",\"value\":\"x\"}]")));
        Assert.Contains("item 1", error.Message);
        Assert.Equal(before, State.EndpointGIDToJson["ep"].GetRawText());
        Assert.Equal(new[] { -50 }, State.BeltpackHealth["ep"].Rssi);
    }

    [Fact]
    public void EndpointRemoved_ReconcilesRawAndDerivedState()
    {
        Endpoints.ProcessLiveUpdate(Beltpack);
        Endpoints.RemoveEndpoints(Json("{\"gids\":[\"ep\"]}"));
        Assert.Empty(State.EndpointGIDToJson);
        Assert.Empty(State.EndpointGIDToSettings);
        Assert.Empty(State.EndpointGIDToLabel);
        Assert.Empty(State.BeltpackStatus);
        Assert.Empty(State.BeltpackHealth);
    }

    [Fact]
    public void EndpointRemoved_InvalidBundleItemDeletesNothing()
    {
        Endpoints.ProcessLiveUpdate(Beltpack);
        Assert.Throws<JsonException>(() => Endpoints.RemoveEndpoints(Json("[{\"gids\":[\"ep\"]},{\"gids\":\"bad\"}]")));
        Assert.True(State.EndpointGIDToJson.ContainsKey("ep"));
        Assert.True(State.BeltpackStatus.ContainsKey("ep"));
    }

    [Fact]
    public void EndpointSnapshot_DeletionAndRenameDropStaleIndices()
    {
        Endpoints.ProcessLiveUpdate("[{\"gid\":\"ep\",\"id\":12,\"label\":\"BP\",\"type\":\"FSII-BP\",\"liveStatus\":{\"internalStatus\":\"online\"}}," +
            "{\"gid\":\"ep2\",\"id\":13,\"label\":\"Gone\",\"type\":\"FSII-BP\",\"liveStatus\":{\"internalStatus\":\"online\"}}]");
        Endpoints.ProcessLiveUpdate("[{\"gid\":\"ep\",\"id\":12,\"label\":\"BP renamed\",\"type\":\"FSII-BP\",\"liveStatus\":{\"internalStatus\":\"online\"}}]");
        Assert.Equal("BP renamed", Assert.Single(State.EndpointGIDToLabel).Value);
        Assert.Equal("ep", Assert.Single(State.EndpointGIDToJson).Key);
        Assert.Equal("ep", Assert.Single(State.BeltpackStatus).Key);
        Assert.Equal("ep", Assert.Single(State.BeltpackHealth).Key);
    }

    [Fact]
    public void License_IsTrackedSeparatelyFromPresence()
    {
        Endpoints.ProcessLiveUpdate(Beltpack);
        Assert.True(State.BeltpackStatus["ep"]);
        Assert.False(State.BeltpackLicensed.TryGetValue("ep", out var initiallyLicensed) && initiallyLicensed);

        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"liveStatus.internalStatus\",\"value\":\"offline\"}"));
        LicensedPorts.LicensedPortsUpdate("{\"licensedPorts\":[{\"ownerGid\":\"ep\"}]}");
        Assert.True(State.BeltpackLicensed["ep"]);
        Assert.False(State.BeltpackStatus["ep"]);
    }

    [Fact]
    public void License_MalformedBundleItemAppliesNothing()
    {
        LicensedPorts.LicensedPortsUpdate("[{\"licensedPorts\":[{\"ownerGid\":\"ep\"}]}]");
        var error = Assert.Throws<JsonException>(() =>
            LicensedPorts.LicensedPortsUpdate("[{\"licensedPorts\":[]},{\"licensedPorts\":[{}]}]"));
        Assert.Contains("item 1", error.Message);
        Assert.True(State.BeltpackLicensed["ep"]);
    }

    [Fact]
    public void EndpointPatch_ForeignGidInNestedSubtreeTargetsEndpointById()
    {
        Endpoints.ProcessLiveUpdate(Beltpack);
        Endpoints.ApplyEndpointUpdates(Json("{\"endpointId\":12,\"path\":\"settings.default_association\"," +
            "\"value\":{\"gid\":\"role-gid\",\"res\":\"/api/2/roles/7\"}}"));
        Assert.Equal(new[] { "ep" }, State.EndpointGIDToJson.Keys.ToArray());
        var association = State.EndpointGIDToJson["ep"].GetProperty("settings").GetProperty("default_association");
        Assert.Equal("role-gid", association.GetProperty("gid").GetString());
        Assert.Equal(-50, State.EndpointGIDToJson["ep"].GetProperty("liveStatus").GetProperty("rssi").GetInt32());

        // Same for a nested association with an unknown endpoint ID: rejected, not a phantom role endpoint.
        Assert.Throws<KeyNotFoundException>(() => Endpoints.ApplyEndpointUpdates(Json(
            "{\"endpointId\":99,\"path\":\"liveStatus.association\",\"value\":{\"gid\":\"role-gid\"}}")));
        Assert.False(State.EndpointGIDToJson.ContainsKey("role-gid"));
        Assert.Single(State.EndpointGIDToJson);
    }

    [Fact]
    public void License_UnusedSlotsAreValidAndUnallocated()
    {
        Endpoints.ProcessLiveUpdate(Beltpack);
        // liveLicenseMediator.ts creates unused slots as {id, ownerGid:""}; array holes serialize as null.
        LicensedPorts.LicensedPortsUpdate("[{\"licensedPorts\":[{\"id\":0,\"ownerGid\":\"\"},null," +
            "{\"id\":2,\"ownerGid\":\"other\"},{\"id\":3,\"ownerGid\":\"\"}]}]");
        Assert.False(State.BeltpackLicensed.TryGetValue("ep", out var epLicensed) && epLicensed);
        Assert.True(State.BeltpackLicensed["other"]);
        Assert.False(State.BeltpackLicensed.ContainsKey(""));
    }

    [Theory]
    [InlineData("{\"id\":1}")]
    [InlineData("{\"id\":1,\"ownerGid\":null}")]
    [InlineData("{\"id\":1,\"ownerGid\":7}")]
    [InlineData("\"ep\"")]
    public void License_MissingOrWrongOwnerShapeFailsWithoutCommit(string slot)
    {
        LicensedPorts.LicensedPortsUpdate("{\"licensedPorts\":[{\"id\":0,\"ownerGid\":\"ep\"}]}");
        Assert.Throws<JsonException>(() => LicensedPorts.LicensedPortsUpdate(
            "{\"licensedPorts\":[{\"id\":0,\"ownerGid\":\"\"},{\"id\":2,\"ownerGid\":\"new\"}," + slot + "]}"));
        Assert.True(State.BeltpackLicensed["ep"]);
        Assert.False(State.BeltpackLicensed.ContainsKey("new"));
    }

    [Fact]
    public async Task PortLevels_PutToSpecificPortOnOwningDevice()
    {
        const string res = "/api/1/devices/7/interfaces/2/ports/131330";
        await Ports.SetInputLevel(new InputLevel { inputGain = -6, res = res });
        await Ports.SetOutputLevel(new OutputLevel { outputGain = 3, res = res });
        Assert.Collection(Writes,
            w =>
            {
                Assert.Equal(("PUT", res), (w.Method, w.Path));
                using var body = JsonDocument.Parse(w.Body!);
                Assert.Equal(-6, body.RootElement.GetProperty("inputGain").GetInt32());
                Assert.Equal(res, body.RootElement.GetProperty("res").GetString());
                Assert.Equal(2, body.RootElement.EnumerateObject().Count());
            },
            w =>
            {
                Assert.Equal(("PUT", res), (w.Method, w.Path));
                using var body = JsonDocument.Parse(w.Body!);
                Assert.Equal(3, body.RootElement.GetProperty("outputGain").GetInt32());
                Assert.Equal(2, body.RootElement.EnumerateObject().Count());
            });
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("/api/1/devices/1/interfaces/ports", 0)]
    [InlineData("/api/1/connections/1", 0)]
    [InlineData("/api/1/devices/1/interfaces/2/ports/3", 16)]
    [InlineData("/api/1/devices/1/interfaces/2/ports/3", -46)]
    public async Task PortLevels_InvalidTargetOrGainSendsNothing(string res, int gain)
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => Ports.SetInputLevel(new InputLevel { inputGain = gain, res = res }));
        Assert.Empty(Writes);
    }
}
