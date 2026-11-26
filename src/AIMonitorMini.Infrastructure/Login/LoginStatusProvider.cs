using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;
using AIMonitorMini.Infrastructure.Providers.Agy;
using AIMonitorMini.Infrastructure.Providers.Claude;
using AIMonitorMini.Infrastructure.Providers.OpenAI;
using AIMonitorMini.Infrastructure.Providers.OpenAi;

namespace AIMonitorMini.Infrastructure.Login;

/// <summary>Builds safe login status rows using read-only credential readers and injectable tool discovery.</summary>
public sealed class LoginStatusProvider : ILoginStatusProvider
{
    private readonly string _profile;
    private readonly string? _claudeConfig;
    private readonly string? _codexHome;
    private readonly IClock _clock;
    private readonly IClaudeCredentialReader _claudeReader;
    private readonly ICodexOAuthReader _codexReader;
    private readonly Func<string?> _path;
    private readonly Func<string, bool> _fileExists;
    private readonly Func<string?> _codexExecutable;

    public LoginStatusProvider(string userProfileDirectory, IClock clock,
        Func<string?>? pathLookup = null, Func<string, bool>? fileExists = null,
        string? claudeConfigDirOverride = null, string? codexHomeOverride = null,
        IClaudeCredentialReader? claudeCredentialReader = null, ICodexOAuthReader? codexOAuthReader = null,
        Func<string?>? codexExecutableLookup = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userProfileDirectory);
        _profile = userProfileDirectory;
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _path = pathLookup ?? (() => Environment.GetEnvironmentVariable("PATH"));
        _fileExists = fileExists ?? File.Exists;
        _claudeConfig = claudeConfigDirOverride;
        _codexHome = codexHomeOverride;
        _claudeReader = claudeCredentialReader ?? new ClaudeCredentialFileReader();
        _codexReader = codexOAuthReader ?? new CodexOAuthFileReader();
        _codexExecutable = codexExecutableLookup ?? (() => CodexExecutableLocator.Locate(
            (_path() ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries), _fileExists,
            Environment.GetEnvironmentVariable("LOCALAPPDATA"),
            root => Directory.Exists(root) ? Directory.EnumerateFiles(root, "codex.exe", SearchOption.AllDirectories) : [],
            path => File.GetLastWriteTimeUtc(path)));
    }

    public async Task<IReadOnlyList<LoginStatus>> GetStatusesAsync(IReadOnlyDictionary<string, ProviderSnapshot>? latest, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var claudePath = Locate("claude.exe", [Path.Combine(_profile, ".local", "bin")])
            ?? Locate("claude.cmd", [Path.Combine(_profile, ".local", "bin")]);
        var claudeCredentialPath = ClaudeCredentialPathResolver.Resolve(_claudeConfig, _profile);
        var claudeCredential = await _claudeReader.ReadAsync(claudeCredentialPath, _clock, ct).ConfigureAwait(false);
        var claudeState = claudeCredential.Status == ClaudeCredentialStatus.Found ? LoginState.SignedIn
            : claudePath is null ? LoginState.ToolMissing : claudeCredential.Status == ClaudeCredentialStatus.Expired ? LoginState.Expired : LoginState.NotSignedIn;
        var statuses = new List<LoginStatus>
        {
            new("claude", claudeState, claudeState == LoginState.ToolMissing ? "Claude Code CLI (claude) was not found." : Detail(claudeState), claudePath is null ? null : new LoginCommand(claudePath, ["auth", "login"]))
        };

        var codexPath = _codexExecutable();
        var codexCredentialPath = CodexAuthPathResolver.Resolve(_codexHome, _profile);
        var codexState = LoginState.ToolMissing;
        if (codexPath is not null)
        {
            var codexCredential = await _codexReader.ReadAsync(codexCredentialPath, _clock, ct).ConfigureAwait(false);
            codexState = codexCredential.Status switch
            {
                CodexOAuthStatus.Found => LoginState.SignedIn,
                CodexOAuthStatus.Expired => LoginState.Expired,
                _ => LoginState.NotSignedIn
            };
        }
        statuses.Add(new("openai", codexState, codexState == LoginState.ToolMissing ? "Codex CLI (codex) was not found." : Detail(codexState), codexPath is null ? null : new LoginCommand(codexPath, ["login"])));

        var agyPath = Locate("agy.exe", []);
        ProviderSnapshot? agySnapshot = null;
        latest?.TryGetValue("agy", out agySnapshot);
        var agyState = agyPath is null ? LoginState.ToolMissing : agySnapshot is null ? LoginState.Checking
            : agySnapshot.Error is not null && agySnapshot.Detection is null ? LoginState.NotSignedIn
            : agySnapshot.Ok ? LoginState.SignedIn
            : agySnapshot.Detection?.State switch
            {
                DetectionState.Connected => LoginState.SignedIn,
                DetectionState.NotConnected or DetectionState.Expired => LoginState.NotSignedIn,
                DetectionState.Limited => LoginState.Unknown,
                _ => LoginState.Unknown
            };
        var agyDetail = agyState == LoginState.ToolMissing ? "AGY CLI (agy) was not found."
            : agySnapshot?.Error is string error ? KnownAgyDetail(error) : Detail(agyState);
        statuses.Add(new("agy", agyState, agyDetail, agyPath is null ? null : new LoginCommand(agyPath, [])));
        return statuses;
    }

    private static string KnownAgyDetail(string error) =>
        error is AgyQuotaClient.ActionableError or AgyQuotaClient.NotInstalledError or AgyQuotaClient.TimeoutError or AgyQuotaClient.InvalidResponseError or AgyQuotaClient.RateLimitedError or "Refresh failed" or "Timed out" ? error : AgyQuotaClient.ActionableError;

    private string? Locate(string exe, IEnumerable<string> extra)
    {
        foreach (var directory in extra.Concat((_path() ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)).Select(d => d.Trim().Trim('"')).Where(Path.IsPathFullyQualified))
        {
            try
            {
                var candidate = Path.Combine(directory, exe);
                if (_fileExists(candidate)) return candidate;
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { }
        }
        return null;
    }

    private static string Detail(LoginState state) => state switch
    {
        LoginState.SignedIn => "Signed in",
        LoginState.NotSignedIn => "Not signed in",
        LoginState.Expired => "Login expired",
        LoginState.ToolMissing => "CLI tool was not found",
        LoginState.Checking => "Checking login",
        _ => "Could not check login"
    };
}
