// Ported from AIMonitor 2.0 tests/AIMonitor.Infrastructure.Tests/Providers/OpenAi/OpenAiLiveQuotaClientTests.cs
using System.Text;
using System.Text.Json;
using AIMonitorMini.Application.Providers;
using AIMonitorMini.Domain;
using AIMonitorMini.Infrastructure.Providers.OpenAi;
using AIMonitorMini.Infrastructure.Providers.OpenAI;

namespace AIMonitorMini.Infrastructure.Tests.Ported;

/// <summary>
/// End-to-end tests for <see cref="OpenAiLiveQuotaClient"/> using a hand-written fake
/// <see cref="ICodexAppServerLauncher"/> and synthetic auth files under a unique temp directory.
/// </summary>
[Trait("Category", "Contract")]
public sealed class OpenAiLiveQuotaClientTests : IDisposable
{
    private static readonly DateTimeOffset FixedNow = new(2026, 3, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "aimonitor-openai-live-tests-" + Guid.NewGuid().ToString("N"));

    private readonly FakeClock _clock = new(FixedNow);

    public OpenAiLiveQuotaClientTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private string AuthPath => Path.Combine(_directory, "auth.json");

    private static string Jwt(Dictionary<string, object?> claims)
    {
        var json = JsonSerializer.Serialize(claims);
        var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        return $"header.{payload}.signature";
    }

    private void WriteOAuthAuth(string accountId, double? expEpochSeconds = null)
    {
        var claims = new Dictionary<string, object?>
        {
            ["https://api.openai.com/auth"] = new Dictionary<string, object?> { ["chatgpt_account_id"] = accountId },
        };
        if (expEpochSeconds is double exp)
        {
            claims["exp"] = exp;
        }

        var tokens = new Dictionary<string, object?>
        {
            ["access_token"] = Jwt(claims),
            ["account_id"] = accountId,
        };
        File.WriteAllText(AuthPath, JsonSerializer.Serialize(new Dictionary<string, object?> { ["tokens"] = tokens }));
    }

    private sealed class FakeCodexAppServerLauncher(
        Func<OpenAiCredential, bool, CancellationToken, Task<CodexAppServerResult>> handler) : ICodexAppServerLauncher
    {
        public int CallCount { get; private set; }

        public Task<CodexAppServerResult> RunAsync(OpenAiCredential credential, bool includeHistory, CancellationToken cancellationToken)
        {
            CallCount++;
            return handler(credential, includeHistory, cancellationToken);
        }
    }

    private OpenAiLiveQuotaClient CreateClient(
        ICodexAppServerLauncher? codexLauncher = null,
        Func<string?>? executableLocator = null) =>
        new(
            _clock,
            codexHome: _directory,
            appServerLauncher: codexLauncher,
            executableLocator: executableLocator ?? (() => "codex.exe"),
            userProfileDirectory: _directory);

    [Fact]
    public async Task GetSnapshotAsync_ValidCodexOAuth_ReturnsMeters()
    {
        WriteOAuthAuth("acct-1");
        using var rateLimitsDoc = JsonDocument.Parse(
            """{"rateLimits":{"primary":{"usedPercent":30,"windowDurationMins":300,"resetsAt":2000000000}}}""");
        var launcher = new FakeCodexAppServerLauncher((_, _, _) =>
            Task.FromResult(new CodexAppServerResult(rateLimitsDoc.RootElement.Clone(), null, null)));

        var client = CreateClient(codexLauncher: launcher);
        var snapshot = await client.GetSnapshotAsync(new ProviderSnapshotRequest(), CancellationToken.None);

        Assert.True(snapshot.Configured);
        Assert.Null(snapshot.Error);
        var meter = Assert.Single(snapshot.Meters);
        Assert.Equal(30, meter.Percent);
        Assert.Equal(1, launcher.CallCount);
    }

    [Fact]
    public async Task GetSnapshotAsync_ExpiredCodexOAuth_ReturnsUnauthorizedErrorWithoutCallingLauncher()
    {
        WriteOAuthAuth("acct-1", expEpochSeconds: FixedNow.AddMinutes(-5).ToUnixTimeSeconds());
        var launcher = new FakeCodexAppServerLauncher((_, _, _) =>
            throw new InvalidOperationException("launcher should not be called for expired OAuth"));

        var client = CreateClient(codexLauncher: launcher);
        var snapshot = await client.GetSnapshotAsync(new ProviderSnapshotRequest(), CancellationToken.None);

        Assert.True(snapshot.Configured);
        Assert.True(snapshot.Unauthorized);
        Assert.Contains("expired", snapshot.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(DetectionState.Expired, snapshot.Detection?.State);
        Assert.Equal(0, launcher.CallCount);
    }

    [Fact]
    public async Task GetSnapshotAsync_CodexLoginMissingAccountId_ReturnsLimitedWithoutCallingLauncher()
    {
        var tokens = new Dictionary<string, object?> { ["access_token"] = Jwt(new Dictionary<string, object?>()) };
        File.WriteAllText(AuthPath, JsonSerializer.Serialize(new Dictionary<string, object?> { ["tokens"] = tokens }));
        var launcher = new FakeCodexAppServerLauncher((_, _, _) =>
            throw new InvalidOperationException("launcher should not be called without account_id"));

        var client = CreateClient(codexLauncher: launcher);
        var snapshot = await client.GetSnapshotAsync(new ProviderSnapshotRequest(), CancellationToken.None);

        Assert.False(snapshot.Configured);
        Assert.Null(snapshot.Error);
        Assert.Equal(DetectionState.Limited, snapshot.Detection?.State);
        Assert.Equal(0, launcher.CallCount);
    }

    [Fact]
    public async Task GetSnapshotAsync_CodexLauncherThrowsUnauthorized_ReturnsUnauthorizedErrorSnapshot()
    {
        WriteOAuthAuth("acct-1");
        var launcher = new FakeCodexAppServerLauncher((_, _, _) =>
            throw new CodexAppServerException("Codex login expired or was rejected.", unauthorized: true));

        var client = CreateClient(codexLauncher: launcher);
        var snapshot = await client.GetSnapshotAsync(new ProviderSnapshotRequest(), CancellationToken.None);

        Assert.True(snapshot.Configured);
        Assert.True(snapshot.Unauthorized);
        Assert.Equal("Codex login expired or was rejected.", snapshot.Error);
    }

    [Fact]
    public async Task GetSnapshotAsync_CodexReturnsNoQuotaWindows_ReturnsError()
    {
        WriteOAuthAuth("acct-1");
        using var rateLimitsDoc = JsonDocument.Parse("{}");
        var launcher = new FakeCodexAppServerLauncher((_, _, _) =>
            Task.FromResult(new CodexAppServerResult(rateLimitsDoc.RootElement.Clone(), null, null)));

        var client = CreateClient(codexLauncher: launcher);
        var snapshot = await client.GetSnapshotAsync(new ProviderSnapshotRequest(), CancellationToken.None);

        Assert.Equal("OpenAI returned no percentage quota windows for this account.", snapshot.Error);
        Assert.Empty(snapshot.Meters);
    }

    [Fact]
    public async Task GetSnapshotAsync_NoCredentialAtAll_ReturnsNotConnectedWithNullError()
    {
        var client = CreateClient();
        var snapshot = await client.GetSnapshotAsync(new ProviderSnapshotRequest(), CancellationToken.None);

        Assert.False(snapshot.Configured);
        Assert.Null(snapshot.Error);
        Assert.Equal(DetectionState.NotConnected, snapshot.Detection?.State);
        Assert.Equal(OpenAiLiveQuotaClient.SetupHint, snapshot.SetupHint);
    }

    [Fact]
    public async Task GetSnapshotAsync_AlreadyCancelled_ThrowsWithoutCallingLauncher()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var launcher = new FakeCodexAppServerLauncher((_, _, _) =>
            throw new InvalidOperationException("launcher should not be called when already cancelled"));
        var client = CreateClient(codexLauncher: launcher);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetSnapshotAsync(new ProviderSnapshotRequest(), cts.Token));
        Assert.Equal(0, launcher.CallCount);
    }
}
