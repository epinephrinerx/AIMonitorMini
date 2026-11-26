// Ported from AIMonitor 2.0 src/AIMonitor.Infrastructure/Providers/OpenAi/OpenAiLiveQuotaClient.cs
using AIMonitorMini.Application.Providers;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;
using AIMonitorMini.Infrastructure.Providers.OpenAI;

namespace AIMonitorMini.Infrastructure.Providers.OpenAi;

/// <summary>
/// Application's <see cref="IProviderQuotaClient"/> port for OpenAI. Reads the Codex ChatGPT
/// OAuth login and requests quota through the isolated App Server (<see cref="ICodexAppServerLauncher"/>).
/// </summary>
public sealed class OpenAiLiveQuotaClient : IProviderQuotaClient
{
    public const string ProviderId = "openai";

    public const string SetupHint =
        "Sign in to Codex with your ChatGPT account (run \"codex login\"). AIMonitor Mini only reads that login.";

    private const string CodexValueNote = "Codex quota windows reported by the ChatGPT account.";

    private const string NoQuotaWindowsError = "OpenAI returned no percentage quota windows for this account.";

    private const string CodexExpiredMessage =
        "Codex login expired. Open Codex to refresh the login, then refresh here.";

    private const string CodexNotFoundMessage =
        "Codex executable was not found. Install Codex CLI or the Codex desktop app, then restart this monitor.";

    private readonly IClock _clock;
    private readonly ICodexOAuthReader _reader;
    private readonly ICodexAppServerLauncher _codexLauncher;
    private readonly string? _authPath;
    private readonly Func<string?> _executableLocator;
    private readonly string _userProfileDirectory;

    public OpenAiLiveQuotaClient(
        IClock clock,
        string? codexHome = null,
        ICodexOAuthReader? oauthReader = null,
        ICodexAppServerLauncher? appServerLauncher = null,
        Func<string?>? executableLocator = null,
        string? userProfileDirectory = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _reader = oauthReader ?? new CodexOAuthFileReader();
        _codexLauncher = appServerLauncher ?? new CodexAppServerLauncher(executableLocator: executableLocator);
        _executableLocator = executableLocator ?? CodexExecutableLocator.LocateOnThisMachine;
        _userProfileDirectory = userProfileDirectory
            ?? Environment.GetEnvironmentVariable("USERPROFILE")
            ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _authPath = CodexAuthPathResolver.Resolve(codexHome, _userProfileDirectory);
    }

    public async Task<ProviderSnapshot> GetSnapshotAsync(ProviderSnapshotRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Checked before any file or process access so an already-cancelled call touches neither.
        cancellationToken.ThrowIfCancellationRequested();

        var exe = _executableLocator();
        var read = await _reader.ReadAsync(_authPath!, _clock, cancellationToken).ConfigureAwait(false);

        if (read.Status is CodexOAuthStatus.Missing or CodexOAuthStatus.Invalid)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new ProviderSnapshot(
                ProviderId,
                configured: false,
                error: null,
                setupHint: SetupHint,
                detection: new DetectionInfo(ProviderId, DetectionState.NotConnected, hint: SetupHint));
        }

        if (read.Status == CodexOAuthStatus.Expired)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new ProviderSnapshot(
                ProviderId,
                configured: true,
                unauthorized: true,
                error: CodexExpiredMessage,
                setupHint: SetupHint,
                detection: new DetectionInfo(ProviderId, DetectionState.Expired, hint: SetupHint));
        }

        var credential = read.Credential!;
        var detection = new DetectionInfo(
            ProviderId,
            credential.IsUsageCapable ? DetectionState.Connected : DetectionState.Limited,
            sourceId: "codex",
            sourceLabel: "Codex ChatGPT login",
            account: credential.Account,
            hint: credential.IsUsageCapable ? SetupHint : credential.LimitedReason ?? SetupHint);

        if (!credential.IsUsageCapable)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new ProviderSnapshot(
                ProviderId,
                configured: false,
                error: null,
                setupHint: SetupHint,
                detection: detection);
        }

        if (exe is null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new ProviderSnapshot(
                ProviderId,
                configured: true,
                error: CodexNotFoundMessage,
                detection: detection,
                setupHint: SetupHint);
        }

        try
        {
            var result = await _codexLauncher
                .RunAsync(
                    new OpenAiCredential(
                        OpenAiCredentialKind.OAuth,
                        credential.AccessToken,
                        credential.Account,
                        credential.AccountId,
                        credential.ExpiresAtUtc,
                        usageCapable: credential.IsUsageCapable,
                        limitedReason: credential.LimitedReason ?? string.Empty),
                    includeHistory: false,
                    cancellationToken)
                .ConfigureAwait(false);

            var meters = CodexQuotaMapper.Meters(result.RateLimits);
            return new ProviderSnapshot(
                ProviderId,
                configured: true,
                meters: meters,
                error: meters.Count == 0 ? NoQuotaWindowsError : null,
                fetchedAt: _clock.UtcNow,
                detection: detection,
                setupHint: SetupHint,
                valueNote: CodexValueNote);
        }
        catch (CodexAppServerException ex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new ProviderSnapshot(
                ProviderId,
                configured: true,
                unauthorized: ex.Unauthorized,
                error: ex.Message,
                detection: detection,
                setupHint: SetupHint);
        }
    }
}
