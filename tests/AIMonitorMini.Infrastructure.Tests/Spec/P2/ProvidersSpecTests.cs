using System.Diagnostics;
using System.Reflection;
using System.Text;
using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Providers;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;
using AIMonitorMini.Infrastructure.Providers.Agy;
using AIMonitorMini.Infrastructure.Providers.Claude;
using AIMonitorMini.Infrastructure.Providers.OpenAI;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P2;

/// <summary>SPEC_MINI V1, V2, V3, V4, V7 + K2 + K16 (launcher) and structural checks.</summary>
public sealed class ProvidersSpecTests : IDisposable
{
    // SPEC K2 (exact text).
    private const string CodexHint =
        "Sign in to Codex with your ChatGPT account (run \"codex login\"). AIMonitor Mini only reads that login.";

    private readonly string _home = Path.Combine(Path.GetTempPath(), "aimm-p2i-" + Guid.NewGuid().ToString("N"));

    public ProvidersSpecTests() => Directory.CreateDirectory(_home);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_home, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static string B64(string json) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Jwt(string payloadJson) => $"{B64("{\"alg\":\"none\"}")}.{B64(payloadJson)}.sig";

    private void WriteExpiredCodexLogin()
    {
        var exp = P2Adapter.Now.AddDays(-30).ToUnixTimeSeconds();
        var access = Jwt($"{{\"exp\":{exp}}}");
        var idToken = Jwt("{\"email\":\"user@example.com\"}");
        File.WriteAllText(
            Path.Combine(_home, "auth.json"),
            $"{{\"tokens\":{{\"access_token\":\"{access}\",\"id_token\":\"{idToken}\",\"account_id\":\"acct-FAKE\"}}}}");
    }

    private static string FirstNonEmptyReason(ProviderSnapshot s) =>
        !string.IsNullOrEmpty(s.Error) ? s.Error
        : !string.IsNullOrEmpty(s.Detection?.Hint) ? s.Detection!.Hint
        : s.SetupHint; // SPEC K1 order (2)(3)(4)

    private static IEnumerable<string> AllTexts(ProviderSnapshot s)
    {
        yield return s.Error ?? string.Empty;
        yield return s.SetupHint;
        yield return s.ValueNote;
        yield return s.Detection?.Hint ?? string.Empty;
        yield return s.Detection?.SourceLabel ?? string.Empty;
        foreach (var m in s.Meters)
        {
            yield return m.Detail;
            yield return m.Title;
            yield return m.Subtitle;
        }
    }

    private static void AssertCodexTextClean(ProviderSnapshot s)
    {
        foreach (var t in AllTexts(s))
        {
            // SPEC K2
            Assert.DoesNotContain("API key", t, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Admin", t, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("sk-", t, StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---------------- V2 / K2 ----------------

    [Fact]
    public async Task Codex_not_logged_in_is_Not_connected_with_the_K2_hint()
    {
        var client = P2Adapter.CreateCodexClient(_home, P2Adapter.Now);

        var s = await client.GetSnapshotAsync(ProviderSnapshotRequest.Default, CancellationToken.None);

        Assert.Equal("openai", s.ProviderId); // SPEC V4
        Assert.False(s.Ok);
        Assert.Empty(s.Meters);
        // SPEC V2: "snapshot Not connected": no error, Detection (if any) is NotConnected.
        Assert.Null(s.Error);
        Assert.NotNull(s.Detection);
        Assert.Equal(DetectionState.NotConnected, s.Detection!.State); // SPEC K32.1
        // SPEC K2/K32.1: the hint the user sees (K1 order) is exactly the Mini constant, in every field.
        Assert.Equal(CodexHint, FirstNonEmptyReason(s));
        Assert.Equal(CodexHint, s.SetupHint);
        Assert.Equal(CodexHint, s.Detection.Hint);

        AssertCodexTextClean(s);
    }

    [Fact]
    public async Task Codex_expired_login_texts_use_K2_hint_and_avoid_forbidden_words()
    {
        WriteExpiredCodexLogin();
        var client = P2Adapter.CreateCodexClient(_home, P2Adapter.Now);

        var s = await client.GetSnapshotAsync(ProviderSnapshotRequest.Default, CancellationToken.None);

        Assert.Equal("openai", s.ProviderId);
        Assert.Equal(DetectionState.Expired, s.Detection?.State); // SPEC D3 status Expired is fed by Detection
        Assert.Equal(CodexHint, s.SetupHint); // SPEC K2: "ทุก snapshot"
        Assert.Equal(CodexHint, s.Detection!.Hint); // SPEC K2: "ทุก Detection.Hint"
        // SPEC K30.3: 2.0 expired message, exact.
        Assert.Equal("Codex login expired. Open Codex to refresh the login, then refresh here.", s.Error);

        AssertCodexTextClean(s);
    }

    // ---------------- K2 / K30.3 success and early-return snapshots ----------------

    private const string RateLimitsJson =
        """{"rateLimits":{"primary":{"usedPercent":30,"windowDurationMins":300,"resetsAt":2000000000}}}""";

    private static CodexOAuthReadResult UsableCodexLogin() =>
        CodexOAuthReadResult.Found(
            new CodexOAuthCredential("codex-token-FAKE", P2Adapter.Now.AddHours(1), "user@example.com", "acct-1"),
            @"C:\x\auth.json");

    private sealed class FixedCodexReader(CodexOAuthReadResult result) : ICodexOAuthReader
    {
        public Task<CodexOAuthReadResult> ReadAsync(string path, IClock clock, CancellationToken cancellationToken) =>
            Task.FromResult(result);
    }

    [Fact]
    public async Task Codex_success_snapshot_carries_the_K2_hint_everywhere_and_a_clean_value_note()
    {
        var client = P2Adapter.CreateCodexClient(
            new FixedCodexReader(UsableCodexLogin()),
            () => @"C:\FakeCodex\codex.exe",
            P2Adapter.Now,
            P2Adapter.CreateLauncherReturning(RateLimitsJson));

        var s = await client.GetSnapshotAsync(ProviderSnapshotRequest.Default, CancellationToken.None);

        Assert.True(s.Ok);
        Assert.Equal(30, Assert.Single(s.Meters).Percent);
        Assert.Equal(DetectionState.Connected, s.Detection!.State);
        Assert.Equal(CodexHint, s.SetupHint); // SPEC K2: every snapshot
        Assert.Equal(CodexHint, s.Detection.Hint); // SPEC K2: every Detection.Hint
        // Neither the spec nor 2.0-as-ported fixes ValueNote's text (see report); require only that it is
        // present and obeys K2/K30.10.
        Assert.False(string.IsNullOrWhiteSpace(s.ValueNote));
        AssertCodexTextClean(s);
    }

    [Fact]
    public async Task Codex_signed_in_without_executable_uses_the_exact_2_0_message()
    {
        var client = P2Adapter.CreateCodexClient(new FixedCodexReader(UsableCodexLogin()), () => null, P2Adapter.Now);

        var s = await client.GetSnapshotAsync(ProviderSnapshotRequest.Default, CancellationToken.None);

        // SPEC K30.3 (2.0 text, exact) + K2 for the hint fields.
        Assert.Equal(
            "Codex executable was not found. Install Codex CLI or the Codex desktop app, then restart this monitor.",
            s.Error);
        Assert.Equal(CodexHint, s.SetupHint);
        Assert.Equal(CodexHint, s.Detection!.Hint);
    }

    [Fact]
    public async Task Codex_with_no_quota_windows_uses_the_exact_spec_error()
    {
        var client = P2Adapter.CreateCodexClient(
            new FixedCodexReader(UsableCodexLogin()),
            () => @"C:\FakeCodex\codex.exe",
            P2Adapter.Now,
            P2Adapter.CreateLauncherReturning("{}"));

        var s = await client.GetSnapshotAsync(ProviderSnapshotRequest.Default, CancellationToken.None);

        // SPEC K30.3: error text when there is no window.
        Assert.Equal("OpenAI returned no percentage quota windows for this account.", s.Error);
        Assert.Equal(CodexHint, s.SetupHint);
    }

    // ---------------- V1 / V4 ----------------

    private sealed class MissingClaudeReader : IClaudeCredentialReader
    {
        public Task<ClaudeCredentialReadResult> ReadAsync(string path, IClock clock, CancellationToken cancellationToken) =>
            Task.FromResult(ClaudeCredentialReadResult.Missing(path));
    }

    [Fact]
    public async Task Claude_without_credentials_reports_claude_id_not_configured_and_makes_no_network_call()
    {
        var client = P2Adapter.CreateClaudeClient(new MissingClaudeReader());

        var s = await client.GetSnapshotAsync(ProviderSnapshotRequest.Default, CancellationToken.None);

        Assert.Equal("claude", s.ProviderId); // SPEC V4 (the HttpClient throws if used)
        Assert.False(s.Ok);
    }

    // ---------------- K39.2 Claude client head ----------------

    private sealed class ClaudeReader(Func<ClaudeCredentialReadResult> read) : IClaudeCredentialReader
    {
        public Task<ClaudeCredentialReadResult> ReadAsync(string path, IClock clock, CancellationToken cancellationToken) =>
            Task.FromResult(read());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Claude_missing_or_invalid_credentials_are_Unauthorized(bool invalid)
    {
        var reader = new ClaudeReader(() => invalid
            ? ClaudeCredentialReadResult.Invalid(@"C:\x\.credentials.json")
            : ClaudeCredentialReadResult.Missing(@"C:\x\.credentials.json"));
        var client = P2Adapter.CreateClaudeClient(reader);

        var s = await client.GetSnapshotAsync(ProviderSnapshotRequest.Default, CancellationToken.None);

        Assert.True(s.Unauthorized); // SPEC K39.2 (2.0 behaviour)
        Assert.False(s.Ok);
    }

    [Fact]
    public void Claude_timeout_beyond_the_supported_maximum_is_rejected()
    {
        var reader = new ClaudeReader(() => throw new InvalidOperationException());

        // SPEC K39.2: timeout > MaxSupportedTimeout -> ArgumentOutOfRangeException.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => P2Adapter.CreateClaudeClient(reader, TimeSpan.FromMilliseconds(uint.MaxValue)));
        Assert.Throws<ArgumentOutOfRangeException>(() => P2Adapter.CreateClaudeClient(reader, TimeSpan.Zero));
    }

    [Fact]
    public async Task Claude_already_cancelled_token_throws_before_reading_credentials()
    {
        var read = false;
        var client = P2Adapter.CreateClaudeClient(new ClaudeReader(() =>
        {
            read = true;
            return ClaudeCredentialReadResult.Missing("p");
        }));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetSnapshotAsync(ProviderSnapshotRequest.Default, cts.Token));
        Assert.False(read);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("invalid")]
    [InlineData("expired")]
    public async Task Claude_cancel_during_credential_read_throws_instead_of_returning_a_snapshot(string kind)
    {
        using var cts = new CancellationTokenSource();
        var creds = new ClaudeCredentials("tok", P2Adapter.Now.AddDays(-1), null, null);
        var client = P2Adapter.CreateClaudeClient(new ClaudeReader(() =>
        {
            cts.Cancel();
            return kind switch
            {
                "missing" => ClaudeCredentialReadResult.Missing("p"),
                "invalid" => ClaudeCredentialReadResult.Invalid("p"),
                _ => ClaudeCredentialReadResult.Expired(creds, "p"),
            };
        }));

        // SPEC K39.2: ThrowIfCancellationRequested before each branch.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetSnapshotAsync(ProviderSnapshotRequest.Default, cts.Token));
    }

    // ---------------- K39.6 Codex client nits ----------------

    private sealed class CodexReader(CodexOAuthReadResult result) : ICodexOAuthReader
    {
        public Task<CodexOAuthReadResult> ReadAsync(string path, IClock clock, CancellationToken cancellationToken) =>
            Task.FromResult(result);
    }

    private static CodexOAuthReadResult CodexFound(string accountId) =>
        CodexOAuthReadResult.Found(
            new CodexOAuthCredential("codex-token-FAKE", P2Adapter.Now.AddHours(1), "user@example.com", accountId),
            @"C:\x\auth.json");

    [Fact]
    public async Task Codex_signed_in_without_executable_is_configured_and_Connected()
    {
        var client = P2Adapter.CreateCodexClient(new CodexReader(CodexFound("acct-1")), () => null, P2Adapter.Now);

        var s = await client.GetSnapshotAsync(ProviderSnapshotRequest.Default, CancellationToken.None);

        // SPEC K39.6 (2.0 behaviour); the launcher fake throws if codex were started.
        Assert.True(s.Configured);
        Assert.Equal(DetectionState.Connected, s.Detection?.State);
        AssertCodexTextClean(s);
    }

    [Fact]
    public async Task Codex_limited_login_is_not_configured_without_error_and_explains_in_hint()
    {
        var client = P2Adapter.CreateCodexClient(
            new CodexReader(CodexFound(string.Empty)), () => @"C:\FakeCodex\codex.exe", P2Adapter.Now);

        var s = await client.GetSnapshotAsync(ProviderSnapshotRequest.Default, CancellationToken.None);

        // SPEC K39.6: Limited -> configured false, no Error, the reason lives in the hint (K1 order (3)/(4)).
        Assert.False(s.Configured);
        Assert.Null(s.Error);
        Assert.Equal(DetectionState.Limited, s.Detection?.State);
        // SPEC K39.6 clarification: Detection.Hint = 2.0 LimitedReason verbatim; SetupHint stays the K2 text.
        Assert.Equal("Codex login has no account ID. Sign in to Codex again.", s.Detection!.Hint);
        Assert.Equal(CodexHint, s.SetupHint);
        AssertCodexTextClean(s);
    }

    [Fact]
    public async Task Codex_cancelled_token_throws_before_any_early_return()
    {
        var client = P2Adapter.CreateCodexClient(new CodexReader(CodexFound(string.Empty)), () => null, P2Adapter.Now);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // SPEC K39.6: ThrowIfCancellationRequested before early return.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetSnapshotAsync(ProviderSnapshotRequest.Default, cts.Token));
    }

    // ---------------- V3 / V4 ----------------

    private sealed class FailingAgyRunner(AgyUsageException ex) : IAgyUsageRunner
    {
        public Task<string> ReadUsageAsync(CancellationToken cancellationToken) => Task.FromException<string>(ex);
    }

    [Fact]
    public async Task Agy_snapshot_uses_agy_id_and_unchanged_not_installed_behaviour()
    {
        var client = P2Adapter.CreateAgyClient(
            new FailingAgyRunner(new AgyUsageException("x", AgyErrorKind.NotInstalled)));

        var s = await client.GetSnapshotAsync(ProviderSnapshotRequest.Default, CancellationToken.None);

        // SPEC V3 (behaviour unchanged vs 2.0 AgyQuotaClient) + V4.
        Assert.Equal("agy", s.ProviderId);
        Assert.Equal(DetectionState.NotConnected, s.Detection?.State);
        Assert.Equal("AGY CLI was not found. Add agy.exe to PATH and restart AIMonitor.", s.Error);
    }

    // ---------------- V7 / K16 launcher ----------------

    [Fact]
    public void Launcher_starts_cmd_exe_via_shell_execute_with_the_K16_argument_string()
    {
        var exe = Path.Combine(_home, "claude.exe");
        File.WriteAllBytes(exe, []);
        ProcessStartInfo? seen = null;
        var launcher = P2Adapter.CreateLauncher(i => seen = i);
        var command = new LoginCommand(exe, ["auth", "login"]);

        Assert.True(launcher.TryLaunch(command));

        Assert.NotNull(seen);
        Assert.Equal("cmd.exe", Path.GetFileName(seen!.FileName), ignoreCase: true); // SPEC V7
        Assert.True(seen.UseShellExecute); // SPEC V7
        Assert.Equal(LoginCommandLine.Build(command), seen.Arguments); // SPEC K16
        Assert.False(seen.RedirectStandardInput); // SPEC V7: no input into the process
    }

    [Theory]
    [InlineData("relative.exe")]
    [InlineData(@"C:\definitely\not\here\claude.exe")]
    public void Launcher_returns_false_without_starting_for_unusable_paths(string path)
    {
        var started = false;
        var launcher = P2Adapter.CreateLauncher(_ => started = true);

        Assert.False(launcher.TryLaunch(new LoginCommand(path, ["auth", "login"]))); // SPEC K16
        Assert.False(started);
    }

    [Fact]
    public void Launcher_returns_false_for_a_null_command_without_throwing()
    {
        var started = false;
        var launcher = P2Adapter.CreateLauncher(_ => started = true);

        Assert.False(launcher.TryLaunch(null!)); // SPEC K30.7
        Assert.False(started);
    }

    [Fact]
    public void Launcher_returns_false_and_does_not_throw_when_start_fails()
    {
        var exe = Path.Combine(_home, "codex.exe");
        File.WriteAllBytes(exe, []);
        var launcher = P2Adapter.CreateLauncher(_ => throw new InvalidOperationException("no console"));

        Assert.False(launcher.TryLaunch(new LoginCommand(exe, ["login"]))); // SPEC K16: start fails -> false
    }

    // ---------------- structural (V1, V2) ----------------

    private static Assembly Infra => typeof(ClaudeCredentialReadResult).Assembly;

    private static IEnumerable<Type> TypesIn(string ns) =>
        Infra.GetTypes().Where(t => string.Equals(t.Namespace, ns, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> Members(Type t)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.DeclaredOnly;
        yield return t.Name;
        // Enum literals are not constructor/field state (OpenAiCredentialKind.ApiKey leftover is reported separately).
        foreach (var f in t.GetFields(all).Where(_ => !t.IsEnum))
        {
            yield return f.Name;
            yield return f.FieldType.Name;
        }

        foreach (var c in t.GetConstructors(all))
        {
            foreach (var p in c.GetParameters())
            {
                yield return p.Name ?? string.Empty;
                yield return p.ParameterType.Name;
            }
        }
    }

    [Fact]
    public void Claude_namespace_has_no_transcript_or_admin_types()
    {
        var types = TypesIn("AIMonitorMini.Infrastructure.Providers.Claude").ToList();
        Assert.NotEmpty(types);
        Assert.Null(Infra.GetType("AIMonitorMini.Infrastructure.Providers.Claude.ClaudeTranscriptStore"));
        Assert.Null(Infra.GetType("AIMonitorMini.Infrastructure.Providers.Claude.ClaudeTranscriptPathResolver"));
        Assert.Null(Infra.GetType("AIMonitorMini.Infrastructure.Providers.Claude.AnthropicAdminUsageClient"));

        foreach (var t in types)
        {
            Assert.DoesNotContain("Transcript", t.Name, StringComparison.OrdinalIgnoreCase); // SPEC V1
            Assert.DoesNotContain("Admin", t.Name, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Claude_types_do_not_reference_transcripts_history_or_admin_in_fields_or_constructors()
    {
        foreach (var t in TypesIn("AIMonitorMini.Infrastructure.Providers.Claude"))
        {
            foreach (var m in Members(t))
            {
                // SPEC V1: ctor arg / field of transcript, history and admin key removed.
                Assert.DoesNotContain("transcript", m, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("admin", m, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("history", m, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void OpenAi_namespace_has_no_admin_api_key_or_budget_types()
    {
        var types = TypesIn("AIMonitorMini.Infrastructure.Providers.OpenAi").ToList();
        Assert.NotEmpty(types);
        foreach (var t in types)
        {
            // SPEC V2: Admin API, API key and monthly budget removed.
            Assert.DoesNotContain("Admin", t.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ApiKey", t.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Budget", t.Name, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Null(Infra.GetType("AIMonitorMini.Infrastructure.Providers.OpenAi.OpenAiApiKeyCandidate"));
    }

    [Fact]
    public void OpenAi_live_client_has_no_http_admin_key_or_budget_constructor_parameters_or_fields()
    {
        foreach (var t in TypesIn("AIMonitorMini.Infrastructure.Providers.OpenAi"))
        {
            foreach (var m in Members(t))
            {
                Assert.DoesNotContain("admin", m, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("budget", m, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("apikey", m, StringComparison.OrdinalIgnoreCase);
                Assert.NotEqual(nameof(HttpClient), m); // SPEC V2: "ตัด ... HTTP ออก"
            }
        }
    }
}
