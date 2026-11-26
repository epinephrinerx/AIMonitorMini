using System.Diagnostics;
using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Providers;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;
using AIMonitorMini.Infrastructure.Login;
using AIMonitorMini.Infrastructure.Providers.Agy;
using AIMonitorMini.Infrastructure.Providers.Claude;
using AIMonitorMini.Infrastructure.Providers.OpenAi;
using AIMonitorMini.Infrastructure.Providers.OpenAI;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P2;

/// <summary>
/// The only file that touches constructor signatures not fixed by SPEC K25/K27 (aligned with WO2 code).
/// </summary>
internal static class P2Adapter
{
    public static readonly DateTimeOffset Now = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);

    public const string UserProfile = @"C:\FakeUser";
    public const string CredentialPathMarker = "FAKE-CRED-DIR";

    /// <summary>Fake file system / environment: PATH directories and the set of files that "exist".</summary>
    public sealed class Env
    {
        public List<string> PathDirectories { get; } = [];

        public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Env WithFile(string path)
        {
            Files.Add(path);
            return this;
        }
    }

    public static ILoginStatusProvider CreateLoginProvider(
        Env env, IClaudeCredentialReader claude, ICodexOAuthReader codex)
        => new LoginStatusProvider(
            UserProfile,
            new FakeClock(Now),
            pathLookup: () => string.Join(Path.PathSeparator, env.PathDirectories),
            fileExists: env.Files.Contains,
            claudeCredentialReader: claude,
            codexOAuthReader: codex,
            codexExecutableLookup: () => env.PathDirectories
                .Select(d => Path.Combine(d, "codex.exe")).FirstOrDefault(env.Files.Contains));

    /// <summary>Default Codex locator (PATH + %LOCALAPPDATA%\OpenAI\Codexin) with an empty PATH.</summary>
    public static ILoginStatusProvider CreateLoginProviderWithDefaultCodexLocator(ICodexOAuthReader codex)
        => new LoginStatusProvider(
            UserProfile,
            new FakeClock(Now),
            pathLookup: () => string.Empty,
            claudeCredentialReader: new NullClaudeReader(),
            codexOAuthReader: codex);

    private sealed class NullClaudeReader : IClaudeCredentialReader
    {
        public Task<ClaudeCredentialReadResult> ReadAsync(string path, IClock clock, CancellationToken cancellationToken) =>
            Task.FromResult(ClaudeCredentialReadResult.Missing(path));
    }

    public static async Task<IReadOnlyDictionary<string, LoginStatus>> GetAll(
        ILoginStatusProvider provider, IReadOnlyDictionary<string, ProviderSnapshot>? latest = null)
    {
        object result = await provider.GetStatusesAsync(latest, CancellationToken.None);
        return result switch
        {
            IReadOnlyDictionary<string, LoginStatus> d => d,
            IEnumerable<LoginStatus> l => l.ToDictionary(s => s.ProviderId),
            _ => throw new InvalidOperationException("Unexpected GetStatusesAsync result type: " + result.GetType()),
        };
    }

    public static ILoginLauncher CreateLauncher(Action<ProcessStartInfo> start) =>
        new ConsoleLoginLauncher(info =>
        {
            start(info);
            return true;
        });

    public static IProviderQuotaClient CreateClaudeClient(IClaudeCredentialReader reader, TimeSpan? timeout = null) =>
        new ClaudeLiveQuotaClient(
            new HttpClient(new ThrowingHandler()), null, UserProfile, new FakeClock(Now), reader, timeout);

    /// <summary>Codex client with an injected credential reader and executable locator (null = no executable).</summary>
    public static IProviderQuotaClient CreateCodexClient(
        ICodexOAuthReader reader, Func<string?> executableLocator, DateTimeOffset now,
        ICodexAppServerLauncher? launcher = null) =>
        new OpenAiLiveQuotaClient(
            new FakeClock(now), @"C:\FakeUser\.codex", reader, launcher ?? new ThrowingLauncher(), executableLocator);

    /// <summary>Launcher returning a canned rate-limits JSON document (no process is started).</summary>
    public static ICodexAppServerLauncher CreateLauncherReturning(string rateLimitsJson) =>
        new CannedLauncher(rateLimitsJson);

    private sealed class CannedLauncher(string json) : ICodexAppServerLauncher
    {
        public Task<CodexAppServerResult> RunAsync(
            OpenAiCredential credential, bool includeHistory, CancellationToken cancellationToken)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            return Task.FromResult(new CodexAppServerResult(doc.RootElement.Clone(), null, null));
        }
    }

    /// <summary>
    /// SPEC K39.4 fixed AGY error texts. Looks up public const fields on AgyQuotaClient (assumed names
    /// NotInstalledMessage / TimeoutMessage / InvalidResponseMessage / RateLimitedMessage); falls back to the
    /// 2.0 literals until the constants exist.
    /// </summary>
    public static string AgyMessage(string constName, string fallback) =>
        typeof(AgyQuotaClient).GetField(constName)?.GetRawConstantValue() as string ?? fallback;

    public static IProviderQuotaClient CreateCodexClient(string codexHome, DateTimeOffset now) =>
        new OpenAiLiveQuotaClient(
            new FakeClock(now), codexHome, null, new ThrowingLauncher(), () => @"C:\FakeCodex\codex.exe");

    public static IProviderQuotaClient CreateAgyClient(IAgyUsageRunner runner) =>
        new AgyQuotaClient(runner, new FakeClock(Now));

    internal sealed class FakeClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; } = now;
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new InvalidOperationException("Network must not be used in this test.");
    }

    private sealed class ThrowingLauncher : ICodexAppServerLauncher
    {
        public Task<CodexAppServerResult> RunAsync(OpenAiCredential credential, bool includeHistory, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("codex must never be launched in tests.");
    }
}
