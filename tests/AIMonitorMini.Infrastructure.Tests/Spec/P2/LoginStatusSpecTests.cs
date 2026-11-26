using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;
using AIMonitorMini.Infrastructure.Providers.Claude;
using AIMonitorMini.Infrastructure.Providers.OpenAi;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P2;

/// <summary>
/// SPEC_MINI V6 + K3 + K2 + K16 (argument sets) + V4 (ids). Credential readers and the file system are fakes.
/// Open questions: Q5 (LoginCommand when SignedIn), Q6 (AGY non-Ok snapshot with no Detection).
/// </summary>
public sealed class LoginStatusSpecTests
{
    private const string FakeToken = "sk-ant-oat01-FAKE";
    private const string FakeCodexToken = "codex-access-FAKE";
    private const string FakeEmail = "user@example.com";
    private const string ClaudeExe = @"C:\Tools\claude.exe";
    private const string CodexExe = @"C:\Tools\codex.exe";
    private const string AgyExe = @"C:\Tools\agy.exe";
    private const string ClaudeCredPath = @"C:\FakeUser\FAKE-CRED-DIR\.credentials.json";
    private const string CodexCredPath = @"C:\FakeUser\FAKE-CRED-DIR\auth.json";

    private sealed class FakeClaudeReader(Func<ClaudeCredentialReadResult> result) : IClaudeCredentialReader
    {
        public Task<ClaudeCredentialReadResult> ReadAsync(string path, IClock clock, CancellationToken cancellationToken) =>
            Task.FromResult(result());
    }

    private sealed class FakeCodexReader(Func<CodexOAuthReadResult> result) : ICodexOAuthReader
    {
        public Task<CodexOAuthReadResult> ReadAsync(string path, IClock clock, CancellationToken cancellationToken) =>
            Task.FromResult(result());
    }

    private static readonly ClaudeCredentials ClaudeCred = new(FakeToken, P2Adapter.Now.AddHours(1), "max", "tier");
    private static readonly CodexOAuthCredential CodexCred = new(FakeCodexToken, P2Adapter.Now.AddHours(1), FakeEmail, "acct-1");

    private static ClaudeCredentialReadResult ClaudeResult(ClaudeCredentialStatus s) => s switch
    {
        ClaudeCredentialStatus.Found => ClaudeCredentialReadResult.Found(ClaudeCred, ClaudeCredPath),
        ClaudeCredentialStatus.Expired => ClaudeCredentialReadResult.Expired(ClaudeCred, ClaudeCredPath),
        ClaudeCredentialStatus.Invalid => ClaudeCredentialReadResult.Invalid(ClaudeCredPath),
        _ => ClaudeCredentialReadResult.Missing(ClaudeCredPath),
    };

    private static CodexOAuthReadResult CodexResult(CodexOAuthStatus s) => s switch
    {
        CodexOAuthStatus.Found => CodexOAuthReadResult.Found(CodexCred, CodexCredPath),
        CodexOAuthStatus.Expired => CodexOAuthReadResult.Expired(CodexCred, CodexCredPath),
        CodexOAuthStatus.Invalid => CodexOAuthReadResult.Invalid(CodexCredPath),
        _ => CodexOAuthReadResult.Missing(CodexCredPath),
    };

    private static P2Adapter.Env EnvWith(params string[] files)
    {
        var env = new P2Adapter.Env();
        env.PathDirectories.Add(@"C:\Tools");
        foreach (var f in files)
        {
            env.WithFile(f);
        }

        return env;
    }

    private static Task<IReadOnlyDictionary<string, LoginStatus>> Query(
        P2Adapter.Env env,
        ClaudeCredentialStatus claude = ClaudeCredentialStatus.Missing,
        CodexOAuthStatus codex = CodexOAuthStatus.Missing,
        IReadOnlyDictionary<string, ProviderSnapshot>? latest = null) =>
        P2Adapter.GetAll(
            P2Adapter.CreateLoginProvider(
                env, new FakeClaudeReader(() => ClaudeResult(claude)), new FakeCodexReader(() => CodexResult(codex))),
            latest);

    private static IReadOnlyDictionary<string, ProviderSnapshot> Agy(ProviderSnapshot snapshot) =>
        new Dictionary<string, ProviderSnapshot> { ["agy"] = snapshot };

    private static void AssertNoSecrets(LoginStatus status)
    {
        // SPEC V6: Detail never holds a token, an email or a credential file path.
        Assert.DoesNotContain(FakeToken, status.Detail);
        Assert.DoesNotContain(FakeCodexToken, status.Detail);
        Assert.DoesNotContain(FakeEmail, status.Detail);
        Assert.DoesNotContain("sk-ant", status.Detail);
        Assert.DoesNotContain(ClaudeCredPath, status.Detail);
        Assert.DoesNotContain(CodexCredPath, status.Detail);
        Assert.DoesNotContain(P2Adapter.CredentialPathMarker, status.Detail);
        Assert.DoesNotContain(".credentials.json", status.Detail);
        Assert.DoesNotContain("auth.json", status.Detail);
    }

    // ---------------- general / V4 ----------------

    [Fact]
    public async Task Result_has_one_status_per_provider_with_V4_ids()
    {
        var all = await Query(EnvWith(ClaudeExe, CodexExe, AgyExe));

        Assert.Equal(["agy", "claude", "openai"], all.Keys.OrderBy(k => k, StringComparer.Ordinal));
        foreach (var (id, status) in all)
        {
            Assert.Equal(id, status.ProviderId);
        }
    }

    // ---------------- Claude ----------------

    [Theory]
    [InlineData(ClaudeCredentialStatus.Found, LoginState.SignedIn)]
    [InlineData(ClaudeCredentialStatus.Expired, LoginState.Expired)]
    [InlineData(ClaudeCredentialStatus.Missing, LoginState.NotSignedIn)]
    [InlineData(ClaudeCredentialStatus.Invalid, LoginState.NotSignedIn)]
    public async Task Claude_state_follows_credential_status_when_tool_present(ClaudeCredentialStatus cred, LoginState expected)
    {
        var all = await Query(EnvWith(ClaudeExe), claude: cred);

        var s = all["claude"];
        Assert.Equal(expected, s.State); // SPEC V6
        AssertNoSecrets(s);
        if (expected != LoginState.SignedIn)
        {
            // SPEC V6 + K16: LoginCommand = "<path>" auth login
            Assert.NotNull(s.LoginCommand);
            Assert.Equal(ClaudeExe, s.LoginCommand!.ExecutablePath);
            Assert.Equal(["auth", "login"], s.LoginCommand.Arguments);
        }
    }

    [Theory]
    [InlineData(ClaudeCredentialStatus.Expired)]
    [InlineData(ClaudeCredentialStatus.Missing)]
    [InlineData(ClaudeCredentialStatus.Invalid)]
    public async Task Claude_not_signed_in_and_tool_missing_is_ToolMissing(ClaudeCredentialStatus cred)
    {
        var all = await Query(EnvWith(), claude: cred);

        var s = all["claude"];
        Assert.Equal(LoginState.ToolMissing, s.State); // SPEC V6
        Assert.Null(s.LoginCommand); // SPEC V6: ToolMissing -> LoginCommand null
        Assert.Contains("claude", s.Detail, StringComparison.OrdinalIgnoreCase); // names the tool
        AssertNoSecrets(s);
    }

    [Fact]
    public async Task Claude_found_credential_is_SignedIn_even_without_the_tool()
    {
        var all = await Query(EnvWith(), claude: ClaudeCredentialStatus.Found);

        // SPEC V6: ToolMissing only applies "ถ้าไม่ใช่ SignedIn". (LoginCommand here is unspecified - Q5.)
        Assert.Equal(LoginState.SignedIn, all["claude"].State);
        AssertNoSecrets(all["claude"]);
    }

    [Theory]
    [InlineData(@"C:\Tools\claude.exe")]
    [InlineData(@"C:\Tools\claude.cmd")]
    [InlineData(@"C:\FakeUser\.local\bin\claude.exe")]
    [InlineData(@"C:\FakeUser\.local\bin\claude.cmd")]
    public async Task Claude_is_found_in_the_spec_locations(string location)
    {
        var all = await Query(EnvWith(location), claude: ClaudeCredentialStatus.Missing);

        // SPEC V6: claude.exe / claude.cmd on PATH and in %USERPROFILE%\.local\bin.
        Assert.Equal(LoginState.NotSignedIn, all["claude"].State);
        Assert.Equal(location, all["claude"].LoginCommand!.ExecutablePath, ignoreCase: true);
    }

    [Fact]
    public async Task Claude_not_found_in_unlisted_location()
    {
        var all = await Query(EnvWith(@"C:\Elsewhere\claude.exe"), claude: ClaudeCredentialStatus.Missing);

        Assert.Equal(LoginState.ToolMissing, all["claude"].State);
    }

    // ---------------- Codex ----------------

    [Theory]
    [InlineData(CodexOAuthStatus.Missing)]
    [InlineData(CodexOAuthStatus.Invalid)]
    [InlineData(CodexOAuthStatus.Expired)]
    [InlineData(CodexOAuthStatus.Found)]
    public async Task Codex_locator_missing_is_ToolMissing_regardless_of_credential(CodexOAuthStatus cred)
    {
        var all = await Query(EnvWith(), codex: cred);

        var s = all["openai"];
        Assert.Equal(LoginState.ToolMissing, s.State); // SPEC V6: locator first
        Assert.Null(s.LoginCommand);
        Assert.Contains("codex", s.Detail, StringComparison.OrdinalIgnoreCase);
        AssertNoSecrets(s);
        AssertNoForbiddenCodexWords(s.Detail);
    }

    [Theory]
    [InlineData(CodexOAuthStatus.Found, LoginState.SignedIn)]
    [InlineData(CodexOAuthStatus.Expired, LoginState.Expired)]
    [InlineData(CodexOAuthStatus.Missing, LoginState.NotSignedIn)]
    [InlineData(CodexOAuthStatus.Invalid, LoginState.NotSignedIn)]
    public async Task Codex_state_follows_credential_status_when_tool_present(CodexOAuthStatus cred, LoginState expected)
    {
        var all = await Query(EnvWith(CodexExe), codex: cred);

        var s = all["openai"];
        Assert.Equal(expected, s.State); // SPEC V6
        AssertNoSecrets(s);
        AssertNoForbiddenCodexWords(s.Detail); // SPEC K2
        if (expected != LoginState.SignedIn)
        {
            Assert.NotNull(s.LoginCommand);
            Assert.Equal(CodexExe, s.LoginCommand!.ExecutablePath);
            Assert.Equal(["login"], s.LoginCommand.Arguments); // SPEC K16
        }
    }

    private static void AssertNoForbiddenCodexWords(string text)
    {
        // SPEC K2
        Assert.DoesNotContain("API key", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Admin", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sk-", text, StringComparison.OrdinalIgnoreCase);
    }

    // ---------------- AGY (K3) ----------------

    private static ProviderSnapshot AgyOk() =>
        new("agy", configured: true,
            meters: [new Meter("quota", "pool", "Pool", "x", 10)],
            detection: new DetectionInfo("agy", DetectionState.Connected));

    private static ProviderSnapshot AgyFailed(DetectionState state, string error) =>
        new("agy", configured: false, error: error, detection: new DetectionInfo("agy", state));

    [Fact]
    public async Task Agy_tool_missing_is_ToolMissing_with_null_command_and_named_tool()
    {
        var all = await Query(EnvWith(), latest: Agy(AgyOk()));

        var s = all["agy"];
        Assert.Equal(LoginState.ToolMissing, s.State); // SPEC V6: tool check precedes snapshot
        Assert.Null(s.LoginCommand);
        Assert.Contains("agy", s.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Agy_without_snapshot_is_Checking(bool emptyDictionary)
    {
        IReadOnlyDictionary<string, ProviderSnapshot>? latest =
            emptyDictionary ? new Dictionary<string, ProviderSnapshot>() : null;

        var all = await Query(EnvWith(AgyExe), latest: latest);

        Assert.Equal(LoginState.Checking, all["agy"].State); // SPEC V6/K3
    }

    [Fact]
    public async Task Agy_snapshot_for_other_providers_only_is_still_Checking()
    {
        var latest = new Dictionary<string, ProviderSnapshot> { ["claude"] = new ProviderSnapshot("claude") };

        var all = await Query(EnvWith(AgyExe), latest: latest);

        Assert.Equal(LoginState.Checking, all["agy"].State);
    }

    [Fact]
    public async Task Agy_ok_snapshot_is_SignedIn()
    {
        var all = await Query(EnvWith(AgyExe), latest: Agy(AgyOk()));

        Assert.Equal(LoginState.SignedIn, all["agy"].State); // SPEC K3
    }

    [Fact]
    public async Task Agy_limited_is_Unknown_with_error_as_detail()
    {
        var all = await Query(EnvWith(AgyExe), latest: Agy(AgyFailed(DetectionState.Limited, "AGY usage checks are temporarily limited.")));

        var s = all["agy"];
        Assert.Equal(LoginState.Unknown, s.State); // SPEC K3
        Assert.Equal("AGY usage checks are temporarily limited.", s.Detail); // SPEC K3: Detail = Error
    }

    [Fact]
    public async Task Agy_not_connected_is_NotSignedIn_with_error_as_detail_and_login_command()
    {
        var all = await Query(EnvWith(AgyExe), latest: Agy(AgyFailed(DetectionState.NotConnected, "AGY CLI is not available or not signed in.")));

        var s = all["agy"];
        Assert.Equal(LoginState.NotSignedIn, s.State); // SPEC K3
        Assert.Equal("AGY CLI is not available or not signed in.", s.Detail);
        Assert.NotNull(s.LoginCommand);
        Assert.Equal(AgyExe, s.LoginCommand!.ExecutablePath);
        Assert.Empty(s.LoginCommand.Arguments); // SPEC K16: AGY []
    }

    [Fact]
    public async Task Agy_expired_detection_is_never_reported_as_Expired()
    {
        var all = await Query(EnvWith(AgyExe), latest: Agy(AgyFailed(DetectionState.Expired, "login expired")));

        // SPEC K3: AGY has no Expired state; an expired login shows as Not signed in.
        Assert.NotEqual(LoginState.Expired, all["agy"].State);
        Assert.Equal(LoginState.NotSignedIn, all["agy"].State);
    }

    [Fact]
    public async Task Agy_error_without_detection_is_NotSignedIn()
    {
        var all = await Query(EnvWith(AgyExe), latest: Agy(new ProviderSnapshot("agy", error: "Refresh failed")));

        // SPEC V6 "อื่น ๆ -> NotSignedIn" (Q6: K3 only defines the Detection-based cases).
        Assert.Equal(LoginState.NotSignedIn, all["agy"].State);
        Assert.Equal("Refresh failed", all["agy"].Detail);
    }

    [Fact]
    public async Task Claude_and_Codex_never_use_Unknown()
    {
        foreach (var c in Enum.GetValues<ClaudeCredentialStatus>())
        {
            foreach (var x in Enum.GetValues<CodexOAuthStatus>())
            {
                foreach (var env in new[] { EnvWith(), EnvWith(ClaudeExe, CodexExe) })
                {
                    var all = await Query(env, claude: c, codex: x);
                    // SPEC K3: "Claude/Codex ไม่ใช้ Unknown"
                    Assert.NotEqual(LoginState.Unknown, all["claude"].State);
                    Assert.NotEqual(LoginState.Unknown, all["openai"].State);
                    Assert.NotEqual(LoginState.Checking, all["claude"].State);
                }
            }
        }
    }

    [Fact]
    public async Task Provider_never_reads_with_secrets_in_any_detail()
    {
        foreach (var env in new[] { EnvWith(), EnvWith(ClaudeExe, CodexExe, AgyExe) })
        {
            foreach (var c in Enum.GetValues<ClaudeCredentialStatus>())
            {
                foreach (var x in Enum.GetValues<CodexOAuthStatus>())
                {
                    foreach (var s in (await Query(env, c, x, Agy(AgyOk()))).Values)
                    {
                        AssertNoSecrets(s);
                    }
                }
            }
        }
    }
}
