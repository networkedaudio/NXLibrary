namespace ArcadiaAPI.Tests;

public sealed class CredentialTests
{
    [Fact]
    public async Task ConfiguredCredentialsDoNotPrompt()
    {
        var credentials = await Program.GetCredentialsAsync("operator", "configured-secret",
            (_, _) => throw new InvalidOperationException("Unexpected prompt"), CancellationToken.None);
        Assert.Equal(("operator", "configured-secret"), credentials);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task MissingUsernamePromptsForBothAndDiscardsConfiguredPassword(string? username)
    {
        var prompts = new List<bool>();
        var credentials = await Program.GetCredentialsAsync(username, "old-secret", (password, _) =>
        {
            prompts.Add(password);
            return Task.FromResult<string?>(password ? " new-secret " : "operator");
        }, CancellationToken.None);
        Assert.Equal(("operator", " new-secret "), credentials);
        Assert.Equal(new[] { false, true }, prompts);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task MissingPasswordPromptsOnlyForPassword(string? password)
    {
        var prompts = new List<bool>();
        var credentials = await Program.GetCredentialsAsync("operator", password, (secret, _) =>
        {
            prompts.Add(secret);
            return Task.FromResult<string?>("prompted-secret");
        }, CancellationToken.None);
        Assert.Equal(("operator", "prompted-secret"), credentials);
        Assert.Equal(new[] { true }, prompts);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task BlankPromptedUsernameDefaultsToAdmin(string username)
    {
        var prompts = new List<bool>();
        var credentials = await Program.GetCredentialsAsync(null, "old-secret", (password, _) =>
        {
            prompts.Add(password);
            return Task.FromResult<string?>(password ? "prompted-secret" : username);
        }, CancellationToken.None);
        Assert.Equal(("admin", "prompted-secret"), credentials);
        Assert.Equal(new[] { false, true }, prompts);
    }

    [Theory]
    [InlineData(null)]
    public async Task MissingPromptedUsernameFailsBeforeAskingForPassword(string? username)
    {
        var prompts = new List<bool>();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Program.GetCredentialsAsync(null, null, (password, _) =>
            {
                prompts.Add(password);
                return Task.FromResult(username);
            }, CancellationToken.None));
        Assert.Equal("A username is required to connect.", error.Message);
        Assert.Equal(new[] { false }, prompts);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task MissingPromptedPasswordFailsExplicitly(string? password)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Program.GetCredentialsAsync("operator", null, (_, _) => Task.FromResult(password), CancellationToken.None));
        Assert.Equal("A password is required to connect.", error.Message);
    }

    [Fact]
    public async Task CancellationDoesNotPrompt()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Program.GetCredentialsAsync(null, null,
            (_, _) => throw new InvalidOperationException("Unexpected prompt"), cancellation.Token));
    }

    [Fact]
    public async Task CancellationDuringPromptPropagates()
    {
        using var cancellation = new CancellationTokenSource();
        var prompts = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Program.GetCredentialsAsync(null, null, (_, token) =>
        {
            prompts++;
            Assert.Equal(cancellation.Token, token);
            cancellation.Cancel();
            return Task.FromCanceled<string?>(token);
        }, cancellation.Token));
        Assert.Equal(1, prompts);
    }
}
