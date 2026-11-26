using AIMonitorMini.Application.Providers;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;
using AIMonitorMini.Infrastructure.Providers.OpenAi;

namespace AIMonitorMini.Infrastructure.Providers.OpenAI;

/// <summary>Reads the Codex ChatGPT OAuth login and requests quota through Codex App Server.</summary>
public sealed class OpenAiLiveQuotaClient : IProviderQuotaClient
{
    public const string SetupHint = "Sign in to Codex with your ChatGPT account (run \"codex login\"). AIMonitor Mini only reads that login.";
    private const string ExpiredMessage = "Codex login expired or was rejected. Open Codex to refresh the login, then refresh here.";
    private readonly IClock _clock;
    private readonly ICodexOAuthReader _reader;
    private readonly ICodexAppServerLauncher _launcher;
    private readonly string? _authPath;
    private readonly Func<string?> _executableLocator;
    private readonly string _userProfileDirectory;

    public OpenAiLiveQuotaClient(IClock clock, string? codexHome = null, ICodexOAuthReader? oauthReader = null,
        ICodexAppServerLauncher? appServerLauncher = null, Func<string?>? executableLocator = null, string? userProfileDirectory = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _reader = oauthReader ?? new CodexOAuthFileReader();
        _launcher = appServerLauncher ?? new CodexAppServerLauncher(executableLocator: executableLocator);
        _executableLocator = executableLocator ?? CodexExecutableLocator.LocateOnThisMachine;
        _userProfileDirectory = userProfileDirectory ?? Environment.GetEnvironmentVariable("USERPROFILE") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _authPath = CodexAuthPathResolver.Resolve(codexHome, _userProfileDirectory);
    }

    public async Task<ProviderSnapshot> GetSnapshotAsync(ProviderSnapshotRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var exe = _executableLocator();
        var path = _authPath!;
        var read = await _reader.ReadAsync(path, _clock, cancellationToken).ConfigureAwait(false);
        var hint = SetupHint;
        if (read.Status is CodexOAuthStatus.Missing or CodexOAuthStatus.Invalid)
            return new("openai", false, error: "No Codex ChatGPT login found. Run codex login, then refresh.", setupHint: hint,
                detection: new DetectionInfo("openai", DetectionState.NotConnected, hint: hint));
        if (read.Status == CodexOAuthStatus.Expired)
            return new("openai", true, unauthorized: true, error: ExpiredMessage, setupHint: hint,
                detection: new DetectionInfo("openai", DetectionState.Expired, hint: hint));
        var credential = read.Credential!;
        var detection = new DetectionInfo("openai", credential.IsUsageCapable ? DetectionState.Connected : DetectionState.Limited,
            sourceId: "codex", sourceLabel: "Codex ChatGPT login", account: credential.Account, hint: hint);
        if (exe is null) return new("openai", false, error: "Codex executable was not found. Install Codex CLI or the Codex desktop app, then restart this monitor.", detection: new DetectionInfo("openai", DetectionState.NotConnected, hint: hint), setupHint: hint);
        if (!credential.IsUsageCapable)
            return new("openai", true, error: credential.LimitedReason, setupHint: hint, detection: detection);
        try
        {
            var raw = await _launcher.RunAsync(new OpenAiCredential(OpenAiCredentialKind.OAuth, credential.AccessToken,
                credential.Account, credential.AccountId, credential.ExpiresAtUtc, usageCapable: credential.IsUsageCapable,
                limitedReason: credential.LimitedReason), false, cancellationToken).ConfigureAwait(false);
            var meters = CodexQuotaMapper.Meters(raw.RateLimits);
            if (meters.Count == 0) return new("openai", true, error: "OpenAI returned no percentage quota windows for this account.", setupHint: hint, detection: detection);
            return new("openai", true, meters: meters, fetchedAt: _clock.UtcNow,
                setupHint: hint, valueNote: "Codex quota windows reported by the ChatGPT account.", detection: detection);
        }
        catch (OperationCanceledException) { throw; }
        catch (CodexAppServerException ex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new("openai", true, error: ex.Message, unauthorized: ex.Unauthorized, setupHint: hint, detection: detection);
        }
    }
}
