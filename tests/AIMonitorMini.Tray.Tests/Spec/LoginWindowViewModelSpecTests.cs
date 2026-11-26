using AIMonitorMini.Application.Login;
using AIMonitorMini.Domain;
using static AIMonitorMini.Tray.Tests.Spec.TrayAdapter;

namespace AIMonitorMini.Tray.Tests.Spec;

/// <summary>SPEC T6 (§4), K3, K16 (§7), K29 (§17). Virtual time only: the fake IDelay advances the fake IClock.</summary>
public sealed class LoginWindowViewModelSpecTests
{
    private static readonly LoginCommand ClaudeCmd = new(@"C:\Tools\claude.exe", ["auth", "login"]);
    private static readonly LoginCommand CodexCmd = new(@"C:\Tools\codex.exe", ["login"]);

    private static LoginHarness Harness(params LoginStatus[] statuses)
    {
        var h = new LoginHarness();
        h.Provider.Statuses = statuses;
        return h;
    }

    // ---------- status texts (T6, K3) ----------

    [Theory]
    [InlineData(LoginState.SignedIn, "Signed in")]
    [InlineData(LoginState.NotSignedIn, "Not signed in")]
    [InlineData(LoginState.Expired, "Expired")]
    [InlineData(LoginState.ToolMissing, "Not installed")]
    [InlineData(LoginState.Checking, "Checking...")]
    [InlineData(LoginState.Unknown, "Couldn't check")] // SPEC K3 / K29
    public async Task StatusText_ByState(LoginState state, string text)
    {
        var h = Harness(Status("claude", state, "detail text", state == LoginState.ToolMissing ? null : ClaudeCmd));
        await h.RefreshAsync();
        Assert.Equal(text, h.RowOf("claude").StatusText); // SPEC T6
    }

    [Fact]
    public async Task Detail_IsShownFromStatus()
    {
        var h = Harness(Status("agy", LoginState.NotSignedIn, "Rate limited"));
        await h.RefreshAsync();
        Assert.Equal("Rate limited", h.RowOf("agy").Detail); // SPEC T6 "Detail"
    }

    // ---------- fixed hints (T6) ----------

    [Theory]
    [InlineData("claude", "Signs in through Claude Code. AIMonitor Mini only reads that login.")]
    [InlineData("openai", "Signs in with your ChatGPT account through Codex. AIMonitor Mini only reads that login.")]
    [InlineData("agy", "Opens AGY; sign in when it asks. AIMonitor Mini only reads that login.")]
    public async Task Hint_FixedPerProvider(string id, string hint)
    {
        var h = Harness(Status(id, LoginState.NotSignedIn, "x", ClaudeCmd));
        await h.RefreshAsync();
        Assert.Equal(hint, h.RowOf(id).Hint); // SPEC T6 exact strings
    }

    [Theory]
    [InlineData("claude", "Claude Code")]
    [InlineData("openai", "Codex")]
    [InlineData("agy", "AGY")]
    public async Task Hint_ToolMissing_IsInstallHint_AndDetailIsKept(string id, string tool)
    {
        var h = Harness(Status(id, LoginState.ToolMissing, "provider detail", null));
        await h.RefreshAsync();
        Assert.Equal($"Install {tool} and make sure it is on PATH.", h.RowOf(id).Hint); // SPEC T6 + K33.2
        Assert.Equal("provider detail", h.RowOf(id).Detail);                            // K33.2: Detail not replaced
    }

    // ---------- Log in button ----------

    [Fact]
    public async Task LogIn_Disabled_WhenLoginCommandNull_AndNeverLaunches()
    {
        var h = Harness(Status("agy", LoginState.ToolMissing, "Install agy", null));
        await h.RefreshAsync();
        Assert.False(h.RowOf("agy").CanLogIn); // SPEC T6
        await h.LogInAsync("agy");
        Assert.Empty(h.Launcher.Launched);
    }

    [Fact]
    public async Task LogIn_Enabled_WhenCommandPresent_AndLaunchesThatCommand()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "x", ClaudeCmd), Status("openai", LoginState.NotSignedIn, "y", CodexCmd));
        await h.RefreshAsync();
        Assert.True(h.RowOf("claude").CanLogIn);

        await h.LogInAsync("openai");

        Assert.Same(CodexCmd, Assert.Single(h.Launcher.Launched)); // SPEC T6/V7: that row's command, only that row
    }

    [Fact]
    public async Task LogIn_LaunchFails_ShowsCouldNotOpenTerminal_AndDoesNotPoll()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "orig", ClaudeCmd));
        await h.RefreshAsync();
        h.Launcher.Result = false;
        var callsBefore = h.Provider.Calls;

        await h.LogInAsync("claude");

        Assert.Equal("Could not open a terminal.", h.RowOf("claude").Detail); // SPEC K16
        Assert.Empty(h.Delay.Requested);                                      // SPEC K16: no 5 s checks
        Assert.Equal(callsBefore, h.Provider.Calls);
        Assert.Empty(h.Refreshed);
    }

    // ---------- polling (T6) ----------

    [Fact]
    public async Task AfterLogIn_ReChecksEvery5Seconds_AndStopsAfter10Minutes()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "x", ClaudeCmd));
        await h.RefreshAsync();
        var callsBefore = h.Provider.Calls;
        var start = h.Clock.UtcNow;

        await h.LogInAsync("claude");

        Assert.All(h.Delay.Requested, d => Assert.Equal(TimeSpan.FromSeconds(5), d)); // SPEC T6: every 5 s
        // SPEC T6: stop after 10 min = 120 intervals of 5 s (allow one either side for an inclusive/exclusive bound).
        Assert.InRange(h.Delay.Requested.Count, 119, 121);
        Assert.InRange(h.Provider.Calls - callsBefore, 119, 121);
        var elapsed = h.Clock.UtcNow - start;
        Assert.InRange(elapsed, TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(5));

        // Nothing continues after it stopped.
        var calls = h.Provider.Calls;
        await Task.Delay(100);
        Assert.Equal(calls, h.Provider.Calls);
        Assert.Empty(h.Refreshed); // never SignedIn -> no provider refresh
    }

    [Fact]
    public async Task Polling_OnSignedIn_StopsAndRefreshesThatProviderOnce()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "x", ClaudeCmd), Status("openai", LoginState.NotSignedIn, "y", CodexCmd));
        await h.RefreshAsync();
        const int signedInAfterDelay = 3;
        h.Delay.OnDelay = n =>
        {
            if (n == signedInAfterDelay)
            {
                h.Provider.Statuses = [Status("claude", LoginState.SignedIn, "ok", ClaudeCmd), Status("openai", LoginState.NotSignedIn, "y", CodexCmd)];
            }
        };

        await h.LogInAsync("claude");

        Assert.Equal(["claude"], h.Refreshed);                          // SPEC T6/K29: callback once, for that provider id
        Assert.Equal("Signed in", h.RowOf("claude").StatusText);
        Assert.InRange(h.Delay.Requested.Count, signedInAfterDelay, signedInAfterDelay + 1); // SPEC T6: polling stopped on SignedIn
        var calls = h.Provider.Calls;
        await Task.Delay(100);
        Assert.Equal(calls, h.Provider.Calls);
        Assert.Equal(["claude"], h.Refreshed);
    }

    [Fact]
    public async Task Polling_SignedInAtNextCheck_FirstPoll_RefreshesImmediately()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "x", ClaudeCmd));
        await h.RefreshAsync();
        h.Delay.OnDelay = n =>
        {
            if (n == 1) h.Provider.Statuses = [Status("claude", LoginState.SignedIn, "ok", ClaudeCmd)];
        };

        await h.LogInAsync("claude");

        Assert.Equal(["claude"], h.Refreshed); // SPEC T6: refresh that provider "immediately" when it turns SignedIn
    }

    // ---------- re-check triggers ----------

    [Fact]
    public async Task Refresh_ReChecksStatuses_AndUpdatesRows()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "x", ClaudeCmd));
        await h.RefreshAsync();
        var calls = h.Provider.Calls;
        h.Provider.Statuses = [Status("claude", LoginState.SignedIn, "ok", ClaudeCmd)];

        await h.RefreshAsync();

        Assert.Equal(calls + 1, h.Provider.Calls);                       // SPEC T6: Refresh -> re-check
        Assert.Equal("Signed in", h.RowOf("claude").StatusText);
        Assert.Empty(h.Delay.Requested);                                 // no polling without Log in
    }

    [Fact]
    public async Task Refresh_WithoutLogIn_DoesNotCallRefreshProviderCallback()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "x", ClaudeCmd));
        await h.RefreshAsync();
        h.Provider.Statuses = [Status("claude", LoginState.SignedIn, "ok", ClaudeCmd)];
        await h.RefreshAsync();
        Assert.Empty(h.Refreshed); // SPEC K31.4: Refresh without Log in -> no callback
    }

    [Fact]
    public async Task Polling_UnclickedRowTurningSignedIn_DoesNotCallCallback_ClickedRowDoes()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "x", ClaudeCmd), Status("openai", LoginState.NotSignedIn, "y", CodexCmd));
        await h.RefreshAsync();
        h.Delay.OnDelay = n =>
        {
            if (n == 2)
            {
                // codex (never clicked) turns SignedIn first; claude (clicked) is still NotSignedIn
                h.Provider.Statuses = [Status("claude", LoginState.NotSignedIn, "x", ClaudeCmd), Status("openai", LoginState.SignedIn, "ok", CodexCmd)];
            }
            else if (n == 4)
            {
                h.Provider.Statuses = [Status("claude", LoginState.SignedIn, "ok", ClaudeCmd), Status("openai", LoginState.SignedIn, "ok", CodexCmd)];
            }
        };

        await h.LogInAsync("claude");

        Assert.Equal(["claude"], h.Refreshed); // SPEC K31.4: only the row whose Log in was pressed; openai never
    }

    // ---------- K33.3 snapshots ----------

    [Fact]
    public async Task EveryCheck_PassesTheSnapshotFuncResult_IncludingPolls()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "x", ClaudeCmd));
        h.Snapshots["claude"] = new ProviderSnapshot("claude");
        await h.RefreshAsync();
        await h.LogInAsync("claude");

        Assert.True(h.Provider.LatestArgs.Count > 100);
        Assert.All(h.Provider.LatestArgs, a => Assert.Same(h.Snapshots, a)); // SPEC K33.3: every check, polls included
    }

    [Fact]
    public async Task Agy_BecomesSignedIn_ThroughSnapshots_DuringPolling_AndTriggersCallback()
    {
        var h = new LoginHarness();
        var agyCmd = new LoginCommand(@"C:\Tools\agy.exe", []);
        h.Provider.FromLatest = latest => [Status("agy", latest is not null && latest.ContainsKey("agy") ? LoginState.SignedIn : LoginState.NotSignedIn, "d", agyCmd)];
        h.Delay.OnDelay = n =>
        {
            if (n == 2) h.Snapshots["agy"] = new ProviderSnapshot("agy", configured: true);
        };
        await h.RefreshAsync();

        await h.LogInAsync("agy");

        Assert.Equal("Signed in", h.RowOf("agy").StatusText); // SPEC K33.3: AGY can change state via snapshots
        Assert.Equal(["agy"], h.Refreshed);
    }

    // ---------- K33.10 relogin, K34.3 transition ----------

    [Fact]
    public async Task LogInAgain_AfterWindowEnded_RelaunchesAndStartsNewTenMinuteWindow()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "x", ClaudeCmd));
        await h.RefreshAsync();
        await h.LogInAsync("claude");
        var firstDelays = h.Delay.Requested.Count;
        Assert.InRange(firstDelays, 119, 121);

        await h.LogInAsync("claude");

        Assert.Equal(2, h.Launcher.Launched.Count);                          // SPEC K33.10: new terminal
        Assert.InRange(h.Delay.Requested.Count - firstDelays, 119, 121);    // a fresh 10-minute window
    }

    [Fact]
    public async Task LogInAgain_AfterSignedIn_RelaunchesWithoutCallbackForUnchangedState()
    {
        var h = Harness(Status("claude", LoginState.SignedIn, "ok", ClaudeCmd));
        await h.RefreshAsync();

        await h.LogInAsync("claude");

        Assert.Single(h.Launcher.Launched);   // SPEC K27.4: SignedIn rows may still Log in
        Assert.Empty(h.Refreshed);            // SPEC K34.3: callback only on a transition to SignedIn
    }

    // ---------- K37.3: callback keyed to the state at click time ----------

    [Fact]
    public async Task FirstObservationOfSignedIn_ByPlainRefresh_FiresCallbackOnce_AndStopsPolling()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "x", ClaudeCmd));
        await h.RefreshAsync();
        h.Delay.Hold = new TaskCompletionSource(); // keep the poll loop waiting so a plain refresh is the first observer
        await h.LogInAsync("claude");
        var delaysBefore = h.Delay.Requested.Count;
        Assert.Empty(h.Refreshed);

        h.Provider.Statuses = [Status("claude", LoginState.SignedIn, "ok", ClaudeCmd)];
        await h.RefreshAsync();                                  // as Activated / the Refresh button would
        await h.RefreshAsync();                                  // and again: still exactly one callback

        Assert.Equal(["claude"], h.Refreshed);                  // SPEC K37.3
        var gate = h.Delay.Hold; h.Delay.Hold = null; gate.SetResult();
        await h.Settle();
        Assert.Equal(delaysBefore, h.Delay.Requested.Count);    // SPEC K37.3: polling for the row stopped
        Assert.Equal(["claude"], h.Refreshed);
    }

    [Fact]
    public async Task RowAlreadySignedInAtClick_NoCallback_EvenWhenLaterRefreshesSeeSignedIn()
    {
        var h = Harness(Status("claude", LoginState.SignedIn, "ok", ClaudeCmd));
        await h.RefreshAsync();
        h.Delay.Hold = new TaskCompletionSource();
        await h.LogInAsync("claude");

        await h.RefreshAsync();
        await h.RefreshAsync();
        var gate = h.Delay.Hold; h.Delay.Hold = null; gate.SetResult();
        await h.Settle();

        Assert.Empty(h.Refreshed); // SPEC K37.3 / K34.3
    }

    // ---------- K37.2 (VM side): row raises change notifications ----------

    [Fact]
    public async Task LaunchFails_RowRaisesPropertyChangedForDetail()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "orig", ClaudeCmd));
        await h.RefreshAsync();
        var changes = h.Watch("claude");
        h.Launcher.Result = false;

        await h.LogInAsync("claude");

        Assert.Equal("Could not open a terminal.", h.RowOf("claude").Detail); // SPEC K36
        Assert.Contains(changes, n => n == "Detail" || string.IsNullOrEmpty(n)); // SPEC K37.2: a window bound to the row can re-render
    }

    // ---------- K42.1 / M08: a recheck requested during a running refresh is not dropped ----------

    [Fact]
    public async Task RefreshRequestedWhileRefreshRunning_RunsAgainAfterCurrentRound()
    {
        var h = Harness(Status("claude", LoginState.NotSignedIn, "x", ClaudeCmd));
        var gate = new TaskCompletionSource();
        h.Provider.Gate = gate;
        var first = h.RefreshAsync();                       // blocks inside GetStatusesAsync
        Assert.Equal(1, h.Provider.Calls);

        h.Provider.Gate = null;
        h.Provider.Statuses = [Status("claude", LoginState.SignedIn, "ok", ClaudeCmd)];
        await h.RefreshAsync();                             // arrives while the round is running
        gate.SetResult();
        await first;

        Assert.Equal(2, h.Provider.Calls);                  // SPEC K42.1: queued recheck runs after the current round
        Assert.Equal("Signed in", h.RowOf("claude").StatusText); // and its newer result is what the row shows
    }
}
