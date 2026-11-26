using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;
using AIMonitorMini.Infrastructure.Providers.Agy;
using AIMonitorMini.Infrastructure.Providers.Claude;
using AIMonitorMini.Infrastructure.Providers.OpenAI;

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
        _codexExecutable = codexExecutableLookup ?? (() => Locate("codex.exe", []));
    }

    public async Task<IReadOnlyList<LoginStatus>> GetStatusesAsync(IReadOnlyDictionary<string, ProviderSnapshot>? latest, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var claudePath = Locate("claude.exe", [Path.Combine(_profile, ".local", "bin")])
            ?? Locate("claude.cmd", [Path.Combine(_profile, ".local", "bin")]);
        var claudeCredentialPath = ClaudeCredentialPathResolver.Resolve(_claudeConfig, _profile);
        var claudeCredential = await _claudeReader.ReadAsync(claudeCredentialPath, _clock, ct).ConfigureAwait(false);
        var claudeState = claudeCredential.Status switch
        {
            ClaudeCredentialStatus.Found => LoginState.SignedIn,
            ClaudeCredentialStatus.Expired => LoginState.Expired,
            _ => claudePath is null ? LoginState.ToolMissing : LoginState.NotSignedIn
        };
        var statuses = new List<LoginStatus>
        {
            new("claude", claudeState, Detail(claudeState), claudePath is null ? null : new LoginCommand(claudePath, ["auth", "login"]))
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
        statuses.Add(new("openai", codexState, Detail(codexState), codexPath is null ? null : new LoginCommand(codexPath, ["login"])));

        var agyPath = Locate("agy.exe", []);
        ProviderSnapshot? agySnapshot = null;
        latest?.TryGetValue("agy", out agySnapshot);
        var agyState = agyPath is null ? LoginState.ToolMissing : agySnapshot is null ? LoginState.Checking
            : agySnapshot.Error is not null && agySnapshot.Detection is null ? LoginState.NotSignedIn
            : agySnapshot.Detection?.State switch
            {
                DetectionState.Connected => LoginState.SignedIn,
                DetectionState.NotConnected or DetectionState.Expired => LoginState.NotSignedIn,
                DetectionState.Limited => LoginState.Unknown,
                _ => LoginState.Unknown
            };
        statuses.Add(new("agy", agyState, agySnapshot?.Error ?? Detail(agyState), agyPath is null ? null : new LoginCommand(agyPath, [])));
        return statuses;
    }

    private string? Locate(string exe, IEnumerable<string> extra)
    {
        foreach (var directory in extra.Concat((_path() ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)))
        {
            try
            {
                var candidate = Path.Combine(directory.Trim().Trim('"'), exe);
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
