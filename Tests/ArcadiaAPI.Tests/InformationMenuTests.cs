using ArcadiaAPI.Connection;
using System.Net;

namespace ArcadiaAPI.Tests;

public sealed class InformationMenuTests : IAsyncLifetime
{
    private readonly RecordingHandler handler = new(request => RecordingHandler.Json(
        request.Path == "/auth/token" ? "{\"token\":\"test-token\"}" : request.Path == "/api/1/devices/interfaces"
            ? "[{\"device\":\"Arcadia\",\"count\":2}]" : "{\"device\":\"Arcadia\",\"count\":2}"));

    public async Task InitializeAsync() =>
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", handler);

    public Task DisposeAsync() => ArcadiaConnection.DisconnectAsync();

    [Theory]
    [InlineData("1", "/api/1/devices/0")]
    [InlineData("2", "/api/1/devices")]
    [InlineData("3", "/api/1/connections")]
    [InlineData("4", "/api/2/rolesets")]
    [InlineData("5", "/api/2/keysets")]
    [InlineData("6", "/api/1/devices/interfaces/ports")]
    [InlineData("7", "/api/1/devices/endpoints")]
    [InlineData("8", "/api/1/capabilities/devices")]
    [InlineData("9", "/api/1/capabilities/linkgroup")]
    [InlineData("10", "/api/version")]
    [InlineData("11", "/api/1/devices/interfaces")]
    public async Task SelectionFetchesReadOnlyInformationAndPrintsIndentedJson(string choice, string path)
    {
        using var input = new StringReader(choice + "\nq\n");
        using var output = new StringWriter();
        await InformationMenu.RunAsync(input, output, CancellationToken.None);
        var request = Assert.Single(handler.Requests.Where(r => r.Path != "/auth/token"));
        Assert.Equal("GET", request.Method);
        Assert.Equal(path, request.Path);
        Assert.Contains("\"device\": \"Arcadia\",", output.ToString());
        Assert.Contains("\"count\": 2", output.ToString());
        Assert.DoesNotContain("test-token", output.ToString());
    }

    [Theory]
    [InlineData("Q\n")]
    [InlineData("")]
    public async Task QuitAndEndOfInputDoNotRequestInformation(string choices)
    {
        using var input = new StringReader(choices);
        using var output = new StringWriter();
        await InformationMenu.RunAsync(input, output, CancellationToken.None);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task InvalidSelectionRepromptsAndAllowsMultipleReads()
    {
        using var input = new StringReader("invalid\n0\n1\n10\nq\n");
        using var output = new StringWriter();
        await InformationMenu.RunAsync(input, output, CancellationToken.None);
        Assert.Equal(new[] { "/api/1/devices/0", "/api/version" },
            handler.Requests.Skip(1).Select(r => r.Path));
        Assert.All(handler.Requests.Skip(1), r => Assert.Equal("GET", r.Method));
        Assert.Contains("Invalid selection.", output.ToString());
    }

    [Theory]
    [InlineData(404, "{\"message\":\"unsupported\"}")]
    [InlineData(403, "{\"message\":\"forbidden\"}")]
    [InlineData(200, "not JSON")]
    public async Task FailedReadIsReportedAndMenuRemainsUsable(int status, string content)
    {
        var failing = new RecordingHandler(request => request.Path == "/auth/token"
            ? RecordingHandler.Json("{\"token\":\"test-token\"}")
            : request.Path == "/api/1/devices/0"
                ? RecordingHandler.Json(content, (HttpStatusCode)status)
                : RecordingHandler.Json("{\"apiVersion\":1}"));
        await ArcadiaConnection.InitializeRestAsync("https://arcadia.invalid", "operator", "test-password", failing);
        using var input = new StringReader("1\n10\nq\n");
        using var output = new StringWriter();
        await InformationMenu.RunAsync(input, output, CancellationToken.None);
        Assert.Contains("Unable to read device information:", output.ToString());
        Assert.Contains("\"apiVersion\": 1", output.ToString());
        Assert.Equal(3, failing.Requests.Count);
    }

    [Fact]
    public async Task CancellationPropagatesWithoutSendingRequest()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var input = new StringReader("1\n");
        using var output = new StringWriter();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            InformationMenu.RunAsync(input, output, cancellation.Token));
        Assert.Single(handler.Requests);
    }
}
