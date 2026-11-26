using AIMonitorMini.Application.Flashing;

namespace AIMonitorMini.Application.Tests.Spec.Flashing;

/// <summary>SPEC F3, K5, K14 (R-MINI-002 criteria 5, 6, 7; R-MINI-001 criterion 14 for feed resume).</summary>
public sealed class FirmwareFlasherTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private static void AssertBalanced(FlashApi.Harness h)
    {
        // SPEC K5.4: Resume in finally for every outcome.
        Assert.Equal(h.Feed.SuspendCalls, h.Feed.ResumeCalls);
        Assert.Equal("resume", h.T.Names[^1]);
    }

    [Fact]
    public async Task Success_order_suspend_run_open_ping_close_resume() // SPEC F3 / K5 / criterion 6
    {
        var h = new FlashApi.Harness();
        var (result, _) = await h.FlashAsync("COM7");

        Assert.Equal(FlashResult.Succeeded, result);
        var n = h.T.Names.Where(x => x is "suspend" or "esptool" or "open:COM7" or "ping" or "close" or "resume").ToList();
        Assert.Equal(["suspend", "esptool", "open:COM7", "ping", "close", "resume"], n);
        Assert.Equal(1, h.Feed.SuspendCalls);
        Assert.Equal(1, h.Feed.ResumeCalls);
        Assert.Equal(1, h.Port.Disposed);
    }

    [Fact]
    public async Task Runner_receives_esptool_path_port_and_bin() // SPEC F2/F3
    {
        var h = new FlashApi.Harness();
        await h.FlashAsync("COM7", @"C:\fw\x.bin");
        var call = Assert.Single(h.Runner.Calls);
        Assert.Equal(h.EsptoolPath, call.EsptoolPath);
        Assert.Equal("COM7", call.Port);
        Assert.Equal(@"C:\fw\x.bin", call.Bin);
    }

    [Fact]
    public async Task Verify_uses_the_flashed_port_only() // SPEC K5: flashed port, not the feed's port
    {
        var h = new FlashApi.Harness(); // settings DisplayPort is COM3
        h.Port.OpenFailures = 2;
        await h.FlashAsync("COM9");
        Assert.NotEmpty(h.Port.OpenAttempts);
        Assert.All(h.Port.OpenAttempts, p => Assert.Equal("COM9", p));
    }

    [Fact]
    public async Task Succeeded_saves_last_flashed_firmware_and_keeps_other_settings() // SPEC F3
    {
        var h = new FlashApi.Harness();
        await h.FlashAsync(version: "v0.3.0");
        var saved = Assert.Single(h.Settings.Saved);
        Assert.Equal("v0.3.0", saved.LastFlashedFirmware);
        Assert.Equal(300, saved.RefreshIntervalSeconds);
        Assert.Equal("COM3", saved.DisplayPort);
        Assert.True(saved.StartWithWindows);
        Assert.True(saved.LoginPromptShown);
    }

    [Fact]
    public async Task No_pong_gives_flashed_no_reply_and_does_not_save() // SPEC F3 / K14
    {
        var h = new FlashApi.Harness { };
        h.Port.PongOnPing = null;
        var (result, message) = await h.FlashAsync();

        Assert.Equal(FlashResult.FlashedNoReply, result);
        Assert.Equal(FlashApi.NoReplyText, message);
        Assert.Empty(h.Settings.Saved);
        AssertBalanced(h);
        Assert.True(h.Port.Disposed >= 1);
        Assert.True(h.T.IndexOf("close") < h.T.IndexOf("resume")); // K5.4 close verify port before Resume
    }

    [Fact]
    public async Task Verify_waits_15_seconds_and_pings_every_second() // SPEC K5.3
    {
        var h = new FlashApi.Harness();
        h.Port.PongOnPing = null;
        await h.FlashAsync();

        var start = h.T.TimesOf("esptool-done")[0];
        var end = h.T.TimesOf("close")[0];
        Assert.InRange(end - start, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(16));
        var pings = h.T.TimesOf("ping");
        Assert.InRange(pings.Count, 15, 16);
        for (var i = 1; i < pings.Count; i++)
        {
            Assert.Equal(Second, pings[i] - pings[i - 1]);
        }
    }

    [Fact]
    public async Task Pong_on_third_ping_succeeds_and_stops_pinging() // SPEC F3
    {
        var h = new FlashApi.Harness();
        h.Port.PongOnPing = 3;
        var (result, _) = await h.FlashAsync();
        Assert.Equal(FlashResult.Succeeded, result);
        Assert.Equal(3, h.Port.Pings);
    }

    [Fact]
    public async Task Boot_noise_before_pong_is_skipped() // SPEC K5.3 "read lines until pong"
    {
        var h = new FlashApi.Harness();
        h.Port.Preamble = ["ets Jun  8 2016", "rst:0x1 (POWERON_RESET)", "AIMonitor CYD ready"];
        var (result, _) = await h.FlashAsync();
        Assert.Equal(FlashResult.Succeeded, result);
    }

    [Fact]
    public async Task Wrong_protocol_version_pong_is_not_accepted() // SPEC K5.3 exact "pong aimonitor-cyd 1"
    {
        var h = new FlashApi.Harness();
        h.Port.PongLine = "pong aimonitor-cyd 2";
        h.Port.PongOnPing = 1;
        var (result, _) = await h.FlashAsync();
        Assert.Equal(FlashResult.FlashedNoReply, result);
    }

    [Fact]
    public async Task Open_retries_every_second_until_it_opens() // SPEC K5.3
    {
        var h = new FlashApi.Harness();
        h.Port.OpenFailures = 4;
        var (result, _) = await h.FlashAsync();

        Assert.Equal(FlashResult.Succeeded, result);
        Assert.Equal(5, h.Port.OpenAttempts.Count);
        var at = h.T.TimesOf("open-attempt");
        for (var i = 1; i < at.Count; i++)
        {
            Assert.Equal(Second, at[i] - at[i - 1]);
        }
    }

    [Fact]
    public async Task Port_never_opens_within_budget_gives_no_reply() // SPEC K5.3
    {
        var h = new FlashApi.Harness();
        h.Port.OpenFailures = int.MaxValue;
        var (result, _) = await h.FlashAsync();

        Assert.Equal(FlashResult.FlashedNoReply, result);
        Assert.InRange(h.Port.OpenAttempts.Count, 15, 16);
        Assert.Equal(0, h.Port.Pings);
        AssertBalanced(h);
        var start = h.T.TimesOf("esptool-done")[0];
        var last = h.T.TimesOf("open-attempt")[^1];
        Assert.InRange(last - start, TimeSpan.FromSeconds(14), TimeSpan.FromSeconds(16));
    }

    // ---------- suspend failures (K5.1) ----------

    [Fact]
    public async Task Suspend_throws_gives_failed_and_esptool_not_run() // SPEC K5.1
    {
        var h = new FlashApi.Harness();
        h.Feed.Mode = SuspendMode.Throw;
        var (result, message) = await h.FlashAsync();

        Assert.Equal(FlashResult.Failed, result);
        Assert.Equal(FlashApi.SuspendFailedText, message);
        Assert.Empty(h.Runner.Calls);
        Assert.Empty(h.Port.OpenAttempts);
        Assert.Equal(1, h.Feed.ResumeCalls); // K5.4 "รวมกรณี 1"
        AssertBalanced(h);
    }

    [Theory(Timeout = 20000)] // guard: a flasher that waits in real time must fail, not hang the run
    [InlineData(SuspendMode.HangIgnoringToken)]
    [InlineData(SuspendMode.HangHonoringToken)]
    public async Task Suspend_hang_times_out_after_15_seconds(SuspendMode mode) // SPEC K5.1
    {
        var h = new FlashApi.Harness();
        h.Feed.Mode = mode;
        var (result, message) = await h.FlashAsync();

        Assert.Equal(FlashResult.Failed, result);
        Assert.Equal(FlashApi.SuspendFailedText, message);
        Assert.Empty(h.Runner.Calls);
        Assert.Equal(TimeSpan.FromSeconds(15), h.T.UtcNow - h.T.Start); // K22.6: 15 s budget, no more virtual time spent
        Assert.Equal(1, h.Feed.ResumeCalls);
    }

    // ---------- esptool outcomes (K14) ----------

    [Fact]
    public async Task Runner_reports_missing_executable() // SPEC K14
    {
        var h = new FlashApi.Harness();
        h.Runner.Script = (_, _) => new EsptoolRunResult(-1, "", ExecutableMissing: true);
        var (result, message) = await h.FlashAsync();
        Assert.Equal(FlashResult.Failed, result);
        Assert.Equal(FlashApi.MissingText, message);
        Assert.Empty(h.Port.OpenAttempts);
        Assert.Empty(h.Settings.Saved);
        AssertBalanced(h);
    }

    [Fact]
    public async Task Start_failure() // SPEC K14
    {
        var h = new FlashApi.Harness();
        h.Runner.Script = (_, _) => new EsptoolRunResult(-1, "", StartFailed: true);
        var (result, message) = await h.FlashAsync();
        Assert.Equal(FlashResult.Failed, result);
        Assert.Equal(FlashApi.StartFailedText, message);
        Assert.Empty(h.Port.OpenAttempts);
        AssertBalanced(h);
    }

    [Fact]
    public async Task Timeout_180s() // SPEC K14 (the 180 s kill itself is the runner's job, see report)
    {
        var h = new FlashApi.Harness();
        h.Runner.Script = (_, _) => new EsptoolRunResult(-1, "partial log", TimedOut: true);
        var (result, message) = await h.FlashAsync();
        Assert.Equal(FlashResult.TimedOut, result);
        Assert.Equal(FlashApi.TimedOutText, message);
        Assert.Empty(h.Port.OpenAttempts); // no verify unless exit 0
        Assert.Empty(h.Settings.Saved);
        AssertBalanced(h);
    }

    [Theory]
    [InlineData("A fatal error occurred: could not open port 'COM7'")]
    [InlineData("A FATAL ERROR: COULD NOT OPEN PORT 'COM7'")] // case-insensitive
    [InlineData("serial.serialutil.SerialException: PermissionError(13, 'Access denied')")]
    [InlineData("permissionerror(13)")]
    [InlineData("OSError: Access is denied.")]
    [InlineData("ACCESS IS DENIED")]
    public async Task Port_busy_substrings_case_insensitive(string log) // SPEC K14
    {
        var h = new FlashApi.Harness();
        h.Runner.Script = (_, _) => new EsptoolRunResult(2, log);
        var (result, message) = await h.FlashAsync();
        Assert.Equal(FlashResult.PortBusy, result);
        Assert.Equal(FlashApi.PortBusyText, message);
        Assert.Empty(h.Port.OpenAttempts);
        Assert.Empty(h.Settings.Saved);
        AssertBalanced(h);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(-1073741510)]
    public async Task Nonzero_exit_other_reason_is_failed_with_code(int code) // SPEC K14
    {
        var h = new FlashApi.Harness();
        h.Runner.Script = (_, _) => new EsptoolRunResult(code, "A fatal error occurred: Failed to connect to ESP32");
        var (result, message) = await h.FlashAsync();
        Assert.Equal(FlashResult.Failed, result);
        Assert.Equal($"esptool exited with code {code}.", message);
        Assert.Empty(h.Port.OpenAttempts);
        Assert.Empty(h.Settings.Saved);
        AssertBalanced(h);
    }

    [Fact]
    public async Task Exit_zero_with_permission_text_is_not_port_busy() // SPEC K14: PortBusy only for exit != 0
    {
        var h = new FlashApi.Harness();
        h.Runner.Script = (_, _) => new EsptoolRunResult(0, "warning: PermissionError ignored");
        var (result, _) = await h.FlashAsync();
        Assert.Equal(FlashResult.Succeeded, result);
    }

    [Fact]
    public async Task Esptool_runs_while_feed_is_suspended() // SPEC K5 / criterion 6
    {
        var h = new FlashApi.Harness();
        await h.FlashAsync();
        Assert.True(h.T.IndexOf("suspend") < h.T.IndexOf("esptool"));
        Assert.True(h.T.IndexOf("esptool-done") < h.T.IndexOf("resume"));
    }

    [Fact]
    public async Task Esptool_file_missing_is_checked_before_suspend() // SPEC K24.6 / K14
    {
        var h = new FlashApi.Harness { EsptoolPath = FlashApi.Harness.MissingEsptoolPath };
        var (result, message) = await h.FlashAsync();
        Assert.Equal(FlashResult.Failed, result);
        Assert.Equal(FlashApi.MissingText, message);
        Assert.Equal(0, h.Feed.SuspendCalls); // no SuspendAsync / Resume at all
        Assert.Equal(0, h.Feed.ResumeCalls);
        Assert.Empty(h.Runner.Calls);
        Assert.Empty(h.Port.OpenAttempts);
    }

    [Fact]
    public async Task Cancel_during_esptool_resumes_and_throws() // SPEC K24.8
    {
        var h = new FlashApi.Harness();
        using var cts = new CancellationTokenSource();
        h.Runner.Script = (_, _) =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.FlashAsync(ct: cts.Token));
        Assert.Equal(1, h.Feed.SuspendCalls);
        Assert.Equal(1, h.Feed.ResumeCalls);
        Assert.Empty(h.Settings.Saved);
    }

    [Fact]
    public async Task Cancel_during_verify_resumes_and_throws() // SPEC K24.8
    {
        var h = new FlashApi.Harness();
        using var cts = new CancellationTokenSource();
        h.Port.OpenFailures = int.MaxValue;
        h.Runner.Script = (_, _) =>
        {
            cts.Cancel();
            return new EsptoolRunResult(0, "ok");
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.FlashAsync(ct: cts.Token));
        Assert.Equal(1, h.Feed.SuspendCalls);
        Assert.Equal(1, h.Feed.ResumeCalls);
    }

    [Fact]
    public async Task Cancel_while_pinging_closes_verify_port_before_resume() // SPEC K35.8
    {
        var h = new FlashApi.Harness();
        using var cts = new CancellationTokenSource();
        h.Port.PongOnPing = null;
        h.Port.OnPing = n => { if (n == 2) { cts.Cancel(); } };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.FlashAsync(ct: cts.Token));
        Assert.Equal(1, h.Port.Disposed);
        Assert.True(h.T.IndexOf("close") >= 0 && h.T.IndexOf("close") < h.T.IndexOf("resume"));
        Assert.Equal(1, h.Feed.ResumeCalls);
        Assert.Empty(h.Settings.Saved);
    }

    [Fact]
    public async Task Cancel_right_after_pong_does_not_report_success_or_save() // SPEC K38.3 / K24.8
    {
        var h = new FlashApi.Harness();
        using var cts = new CancellationTokenSource();
        h.Port.PongOnPing = 1;
        h.Port.OnPing = _ => cts.Cancel(); // the pong is already queued when the token is cancelled
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.FlashAsync(ct: cts.Token));
        Assert.Empty(h.Settings.Saved);
        Assert.Equal(1, h.Feed.SuspendCalls);
        Assert.Equal(1, h.Feed.ResumeCalls);
        Assert.Equal(1, h.Port.Disposed);
        Assert.True(h.T.IndexOf("close") < h.T.IndexOf("resume"));
    }

    [Fact]
    public async Task Cancel_when_pong_arrives_exactly_at_the_15s_deadline_is_cancellation_not_no_reply() // SPEC K40.5
    {
        var h = new FlashApi.Harness();
        using var cts = new CancellationTokenSource();
        h.Port.PongOnPing = null;
        h.Port.PongAt = TimeSpan.FromSeconds(15); // verify starts at virtual t=0, deadline = t=15
        h.Port.OnPong = () => cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.FlashAsync(ct: cts.Token));
        Assert.Empty(h.Settings.Saved);
        Assert.Equal(1, h.Feed.ResumeCalls);
        Assert.Equal(1, h.Port.Disposed);
        Assert.True(h.T.IndexOf("close") < h.T.IndexOf("resume"));
    }

    [Fact]
    public async Task Cancel_during_verify_while_read_throws_a_non_cancellation_exception_is_still_cancellation() // SPEC K40.5
    {
        var h = new FlashApi.Harness();
        using var cts = new CancellationTokenSource();
        h.Port.ThrowOnRead = true; // IOException from ReadLine
        h.Port.OnRead = () => cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.FlashAsync(ct: cts.Token));
        Assert.Empty(h.Settings.Saved);
        Assert.Equal(1, h.Feed.ResumeCalls);
        Assert.Equal(1, h.Port.Disposed);
        Assert.True(h.T.IndexOf("close") < h.T.IndexOf("resume"));
    }

    [Fact]
    public async Task Pong_exactly_at_deadline_without_cancel_is_not_a_crash() // SPEC K5.3 sanity for the PongAt fake (either outcome is a result, never an exception)
    {
        var h = new FlashApi.Harness();
        h.Port.PongOnPing = null;
        h.Port.PongAt = TimeSpan.FromSeconds(15);
        var (result, _) = await h.FlashAsync();
        Assert.True(result is FlashResult.Succeeded or FlashResult.FlashedNoReply);
        Assert.Equal(1, h.Feed.ResumeCalls);
    }
}
