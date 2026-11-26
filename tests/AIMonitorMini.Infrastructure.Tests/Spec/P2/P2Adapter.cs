using System.Diagnostics;
using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Providers;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;
using AIMonitorMini.Infrastructure.Login;
using AIMonitorMini.Infrastructure.Providers.Agy;
using AIMonitorMini.Infrastructure.Providers.Claude;
using AIMonitorMini.Infrastructure.Providers.OpenAi;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P2;

/// <summary>
/// THE ONLY FILE that touches API names/signatures not fixed by SPEC K25. Everything marked ASSUMED below must be
/// aligned with the real code after merge; the tests themselves only use this adapter.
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

    // ASSUMED: LoginStatusProvider(IClock, IClaudeCredentialReader, ICodexOAuthReader, string userProfileDirectory,
    //          IEnumerable<string> pathDirectories, string? localAppData, Func<string,bool> fileExists)
    // and it implements ILoginStatusProvider.
    public static ILoginStatusProvider CreateLoginProvider(
        Env env, IClaudeCredentialReader claude, ICodexOAuthReader codex)
        => new LoginStatusProvider(
            new FakeClock(Now), claude, codex, UserProfile, env.PathDirectories.ToArray(),
            @"C:\FakeUser\AppData\Local", env.Files.Contains);

    // ASSUMED: GetStatusesAsync returns either IReadOnlyList<LoginStatus>/IEnumerable<LoginStatus> or a dictionary
    // keyed by provider id; both are accepted.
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

    // ASSUMED: ConsoleLoginLauncher(Action<ProcessStartInfo> start) - production starts Process; a throwing
    // delegate means "start failed". Implements ILoginLauncher.
    public static ILoginLauncher CreateLauncher(Action<ProcessStartInfo> start) => new ConsoleLoginLauncher(start);

    // ASSUMED: ClaudeLiveQuotaClient(HttpClient, string? claudeConfigDirOverride, string userProfileDirectory,
    //          IClock, IClaudeCredentialReader?) - 2.0 ctor minus transcript/history/admin parameters.
    public static IProviderQuotaClient CreateClaudeClient(IClaudeCredentialReader reader) =>
        new ClaudeLiveQuotaClient(
            new HttpClient(new ThrowingHandler()), null, UserProfile, new FakeClock(Now), reader);

    // ASSUMED: OpenAiLiveQuotaClient(string userProfileDirectory, IClock, string? codexHomeOverride,
    //          ICodexAppServerLauncher? launcher) - 2.0 ctor minus HttpClient/admin/budget/env-reader parameters.
    public static IProviderQuotaClient CreateCodexClient(string codexHome, DateTimeOffset now) =>
        new OpenAiLiveQuotaClient(codexHome, new FakeClock(now), codexHome, new ThrowingLauncher());

    // ASSUMED: AgyQuotaClient(IAgyUsageRunner, IClock) unchanged (V3), runner throws AgyUsageException.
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

    // ASSUMED: ICodexAppServerLauncher.RunAsync(OpenAiCredential, CancellationToken) (2.0 had an includeHistory flag).
    private sealed class ThrowingLauncher : ICodexAppServerLauncher
    {
        public Task<CodexAppServerResult> RunAsync(OpenAiCredential credential, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("codex must never be launched in tests.");
    }
}
