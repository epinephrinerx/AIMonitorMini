using AIMonitorMini.Application.Display;
using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray.Tests.Spec.P5;

/// <summary>
/// SPEC_MINI 31.2 P5-P7 + K44.2/3/4/7/8/10: BusyPortPrompter decisions, with fake delegates and a fake
/// ILegacyMonitorProcesses. No WPF, no real process. Compiles only once the P5 API exists.
/// </summary>
public sealed class BusyPortPrompterSpecTests
{
    private const string Ellipsis = "…";
    private static readonly LegacyMonitorProcess P1 = new(1234, new DateTime(2026, 11, 26, 8, 0, 0, DateTimeKind.Utc));

    private sealed class FakeProcesses : ILegacyMonitorProcesses
    {
        public List<LegacyMonitorProcess> Running { get; set; } = [P1];
        public bool CloseResult { get; set; } = true;
        public bool ForceResult { get; set; } = true;
        public Exception? CloseThrows { get; set; }
        public int FindCalls { get; private set; }
        public List<(IReadOnlyList<LegacyMonitorProcess> Targets, TimeSpan Wait)> CloseCalls { get; } = [];
        public List<IReadOnlyList<LegacyMonitorProcess>> ForceCalls { get; } = [];

        public IReadOnlyList<LegacyMonitorProcess> Find()
        {
            FindCalls++;
            return [.. Running];
        }

        public Task<bool> RequestCloseAsync(IReadOnlyList<LegacyMonitorProcess> targets, TimeSpan wait, CancellationToken cancellationToken)
        {
            CloseCalls.Add((targets, wait));
            return CloseThrows is { } ex ? Task.FromException<bool>(ex) : Task.FromResult(CloseResult);
        }

        public bool ForceClose(IReadOnlyList<LegacyMonitorProcess> targets)
        {
            ForceCalls.Add(targets);
            return ForceResult;
        }
    }

    private readonly FakeProcesses _procs = new();
    private readonly List<IReadOnlyList<string>> _asked = [];
    private readonly List<string> _notes = [];
    private readonly List<string> _used = [];
    private readonly List<IReadOnlyCollection<string>> _searched = [];
    private int _askForce;
    private int _retry;
    private BusyPortChoice _choice = BusyPortChoice.DoNothing;
    private bool _forceAnswer = true;
    private string? _found;
    private Func<Task>? _duringAsk;
    private Func<Task>? _duringAskForce;
    private Task<BusyPortChoice>? _pendingAsk;
    private bool _feedConnectedNow;
    private bool _flashBusy;
    private BusyPortPrompter? _p;

    private BusyPortPrompter P => _p ??= new BusyPortPrompter(
        _procs,
        async ports =>
        {
            _asked.Add(ports);
            if (_pendingAsk is not null)
            {
                return await _pendingAsk;
            }

            if (_duringAsk is not null)
            {
                await _duringAsk();
            }

            return _choice;
        },
        async () =>
        {
            _askForce++;
            if (_duringAskForce is not null)
            {
                await _duringAskForce();
            }

            return _forceAnswer;
        },
        _notes.Add,
        ports =>
        {
            _searched.Add(ports);
            return _found;
        },
        _used.Add,
        () => _retry++,
        isFeedConnected: () => _feedConnectedNow,
        isFlashBusy: () => _flashBusy);

    private Task Busy(params string[] ports) => P.OnBusyPortsChangedAsync(ports, false);

    private Task Clear() => P.OnBusyPortsChangedAsync([], false);

    // ---------- when to ask ----------

    [Fact]
    public async Task No_prompt_when_no_AIUsageMonitor_process_exists() // K44.2/K44.4
    {
        _procs.Running = [];

        await Busy("COM3");

        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Prompt_when_ports_are_busy_and_a_process_exists_and_receives_the_ports() // K44.2
    {
        await Busy("COM3", "COM5");

        Assert.Equal([["COM3", "COM5"]], _asked.Select(a => a.ToList()).ToList());
    }

    [Fact]
    public async Task No_prompt_for_an_empty_set_or_when_the_feed_is_connected()
    {
        await Clear();
        await P.OnBusyPortsChangedAsync(["COM3"], true);

        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Asks_only_once_per_event_even_when_the_members_change() // P5 / K44.7
    {
        await Busy("COM3");
        await Busy("COM3");
        await Busy("COM3", "COM4");

        Assert.Single(_asked);
    }

    [Fact]
    public async Task A_new_event_after_the_set_clears_asks_again() // P5 (a non-DoNothing answer: DoNothing mutes, see K49.6)
    {
        _choice = BusyPortChoice.CloseMonitor;
        await Busy("COM3");
        await Clear();
        await Busy("COM3");

        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public async Task Feed_connected_ends_the_event_so_the_next_busy_set_asks_again() // P5
    {
        await Busy("COM3");
        await P.OnBusyPortsChangedAsync(["COM3"], true);
        await Busy("COM3");

        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public async Task Process_missing_at_first_then_present_still_asks_in_the_same_event() // K44.7: re-check without a new event
    {
        _procs.Running = [];
        await Busy("COM3");
        Assert.Empty(_asked);

        _procs.Running = [P1];
        await Busy("COM3"); // ConnectAttemptCompleted re-check

        Assert.Single(_asked);
    }

    [Fact]
    public async Task Only_one_window_at_a_time_and_nothing_is_queued() // K44.8
    {
        var gate = new TaskCompletionSource<BusyPortChoice>();
        _pendingAsk = gate.Task;

        var first = Busy("COM3");
        var second = Clear();
        var third = Busy("COM3"); // a new event while the window is still open
        await Task.WhenAny(Task.WhenAll(second, third), Task.Delay(1000)); // must not need the window to close, but do not hang if it does
        Assert.Single(_asked);

        gate.SetResult(BusyPortChoice.DoNothing);
        await Task.WhenAll(first, second, third).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Single(_asked);
    }

    // ---------- stale event / connected before acting (K44.8) ----------

    [Theory]
    [InlineData(BusyPortChoice.CloseMonitor)]
    [InlineData(BusyPortChoice.FindAnotherPort)]
    public async Task No_action_when_the_event_ended_while_the_window_was_open(BusyPortChoice choice)
    {
        _choice = choice;
        _found = "COM7";
        _duringAsk = Clear;

        await Busy("COM3");

        Assert.Empty(_procs.CloseCalls);
        Assert.Empty(_searched);
        Assert.Empty(_used);
        Assert.Equal(0, _retry);
    }

    [Theory]
    [InlineData(BusyPortChoice.CloseMonitor)]
    [InlineData(BusyPortChoice.FindAnotherPort)]
    public async Task No_action_when_the_feed_connected_while_the_window_was_open(BusyPortChoice choice)
    {
        _choice = choice;
        _found = "COM7";
        _duringAsk = () => P.OnBusyPortsChangedAsync(["COM3"], true);

        await Busy("COM3");

        Assert.Empty(_procs.CloseCalls);
        Assert.Empty(_searched);
        Assert.Empty(_used);
        Assert.Equal(0, _retry);
    }

    [Fact]
    public async Task Do_nothing_after_the_event_ended_is_still_nothing()
    {
        _choice = BusyPortChoice.DoNothing;
        _duringAsk = Clear;

        await Busy("COM3");

        Assert.Empty(_notes);
        Assert.Equal(0, _retry);
    }

    [Fact]
    public async Task Force_is_skipped_when_the_event_ended_while_the_force_window_was_open() // K44.8: "ก่อนลงมือ"
    {
        _choice = BusyPortChoice.CloseMonitor;
        _procs.CloseResult = false;
        _forceAnswer = true;
        _duringAskForce = Clear;

        await Busy("COM3");

        Assert.Empty(_procs.ForceCalls);
        Assert.Equal(0, _retry);
    }

    // ---------- Close AIMonitor (P6, K44.3/K44.4) ----------

    [Fact]
    public async Task Close_shows_the_closing_text_then_requests_close_with_10_seconds_and_the_snapshot()
    {
        _choice = BusyPortChoice.CloseMonitor;

        await Busy("COM3");

        Assert.Contains($"Closing AIMonitor{Ellipsis} You can also choose Exit in AIMonitor's tray menu.", _notes);
        var call = Assert.Single(_procs.CloseCalls);
        Assert.Equal(TimeSpan.FromSeconds(10), call.Wait);
        Assert.Equal([P1], call.Targets.ToList());
    }

    [Fact]
    public async Task Close_success_retries_now_without_force()
    {
        _choice = BusyPortChoice.CloseMonitor;
        _procs.CloseResult = true;

        await Busy("COM3");

        Assert.Equal(1, _retry);
        Assert.Equal(0, _askForce);
        Assert.Empty(_procs.ForceCalls);
    }

    [Fact]
    public async Task Close_failure_asks_to_force_then_force_closes_the_same_targets_and_retries()
    {
        _choice = BusyPortChoice.CloseMonitor;
        _procs.CloseResult = false;
        _forceAnswer = true;
        _procs.ForceResult = true;

        await Busy("COM3");

        Assert.Equal(1, _askForce);
        Assert.Equal([P1], Assert.Single(_procs.ForceCalls).ToList());
        Assert.Equal(1, _retry);
        Assert.DoesNotContain("Could not close AIMonitor.", _notes);
    }

    [Fact]
    public async Task Force_declined_does_nothing()
    {
        _choice = BusyPortChoice.CloseMonitor;
        _procs.CloseResult = false;
        _forceAnswer = false;

        await Busy("COM3");

        Assert.Equal(1, _askForce);
        Assert.Empty(_procs.ForceCalls);
        Assert.Equal(0, _retry);
        Assert.DoesNotContain("Could not close AIMonitor.", _notes); // K46: Cancel shows no balloon
    }

    [Fact]
    public async Task Force_failure_notifies_and_does_not_retry()
    {
        _choice = BusyPortChoice.CloseMonitor;
        _procs.CloseResult = false;
        _forceAnswer = true;
        _procs.ForceResult = false;

        await Busy("COM3");

        Assert.Contains("Could not close AIMonitor.", _notes);
        Assert.Equal(0, _retry);
    }

    [Fact]
    public async Task Cancelled_close_never_force_closes() // K44.4
    {
        _choice = BusyPortChoice.CloseMonitor;
        _procs.CloseThrows = new OperationCanceledException();

        try
        {
            await Busy("COM3");
        }
        catch (OperationCanceledException)
        {
            // allowed: the spec only forbids continuing to force close
        }

        Assert.Equal(0, _askForce);
        Assert.Empty(_procs.ForceCalls);
        Assert.Equal(0, _retry);
    }

    // ---------- Find another port (P6, K44.10) ----------

    [Fact]
    public async Task Find_another_port_found_saves_it_and_notifies()
    {
        _choice = BusyPortChoice.FindAnotherPort;
        _found = "COM7";

        await Busy("COM3", "COM4");

        Assert.Equal(["COM7"], _used);
        Assert.Contains("Display found on COM7. Port set to COM7.", _notes);
        var excluded = Assert.Single(_searched);
        Assert.Contains("COM3", excluded, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("COM4", excluded, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Find_another_port_not_found_notifies_and_saves_nothing()
    {
        _choice = BusyPortChoice.FindAnotherPort;
        _found = null;

        await Busy("COM3");

        Assert.Equal(["No other AIMonitor display was found."], _notes);
        Assert.Empty(_used);
    }

    // ---------- Do nothing ----------

    [Fact]
    public async Task Do_nothing_changes_nothing_and_does_not_ask_again_in_the_same_event()
    {
        _choice = BusyPortChoice.DoNothing;

        await Busy("COM3");
        await Busy("COM3");

        Assert.Single(_asked);
        Assert.Empty(_notes);
        Assert.Empty(_used);
        Assert.Empty(_procs.CloseCalls);
        Assert.Empty(_procs.ForceCalls);
        Assert.Empty(_searched);
        Assert.Equal(0, _retry);
    }

    // ---------- K44.9 / K47: flash busy, isFeedConnected ----------

    [Fact]
    public async Task No_prompt_while_flash_is_busy() // K44.9
    {
        _flashBusy = true;

        await Busy("COM3");

        Assert.Empty(_asked);
    }

    [Fact]
    public async Task No_prompt_when_isFeedConnected_reports_connected() // K47
    {
        _feedConnectedNow = true;

        await Busy("COM3");

        Assert.Empty(_asked);
    }

    [Theory]
    [InlineData(BusyPortChoice.CloseMonitor)]
    [InlineData(BusyPortChoice.FindAnotherPort)]
    public async Task No_action_when_flash_became_busy_while_the_window_was_open(BusyPortChoice choice) // K44.9
    {
        _choice = choice;
        _found = "COM7";
        _duringAsk = () => { _flashBusy = true; return Task.CompletedTask; };

        await Busy("COM3");

        Assert.Empty(_procs.CloseCalls);
        Assert.Empty(_searched);
        Assert.Empty(_used);
        Assert.Equal(0, _retry);
    }

    [Fact]
    public async Task Force_is_skipped_when_flash_became_busy_during_the_force_window() // K44.9
    {
        _choice = BusyPortChoice.CloseMonitor;
        _procs.CloseResult = false;
        _forceAnswer = true;
        _duringAskForce = () => { _flashBusy = true; return Task.CompletedTask; };

        await Busy("COM3");

        Assert.Empty(_procs.ForceCalls);
        Assert.Equal(0, _retry);
    }

    [Theory]
    [InlineData(BusyPortChoice.CloseMonitor)]
    [InlineData(BusyPortChoice.FindAnotherPort)]
    public async Task No_action_when_isFeedConnected_became_true_while_the_window_was_open(BusyPortChoice choice) // K47
    {
        _choice = choice;
        _found = "COM7";
        _duringAsk = () => { _feedConnectedNow = true; return Task.CompletedTask; };

        await Busy("COM3");

        Assert.Empty(_procs.CloseCalls);
        Assert.Empty(_searched);
        Assert.Empty(_used);
        Assert.Equal(0, _retry);
    }

    [Fact]
    public async Task Do_nothing_is_still_nothing_when_flash_became_busy() // K44.8: Do nothing excepted
    {
        _choice = BusyPortChoice.DoNothing;
        _duringAsk = () => { _flashBusy = true; return Task.CompletedTask; };

        await Busy("COM3");

        Assert.Empty(_notes);
        Assert.Equal(0, _retry);
    }

    [Fact]
    public void BusyPortChoice_has_exactly_the_three_specified_values() // K47
    {
        Assert.Equal(new[] { "CloseMonitor", "FindAnotherPort", "DoNothing" }.Order(), Enum.GetNames<BusyPortChoice>().Order());
    }

    // ---------- K49.6: mute after Do nothing ----------

    [Fact]
    public async Task After_DoNothing_a_new_event_does_not_ask_again() // K49.6
    {
        _choice = BusyPortChoice.DoNothing;
        await Busy("COM3");
        await Clear();
        await Busy("COM3");

        Assert.Single(_asked);
    }

    [Fact]
    public async Task After_DoNothing_the_prompter_asks_again_once_the_feed_reported_connected() // K49.6
    {
        _choice = BusyPortChoice.DoNothing;
        await Busy("COM3");
        await P.OnBusyPortsChangedAsync(["COM3"], true); // feed connected once
        await Clear();
        await Busy("COM3");

        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public async Task After_DoNothing_ResetMute_allows_the_next_event_to_ask() // K49.6
    {
        _choice = BusyPortChoice.DoNothing;
        await Busy("COM3");
        await Clear();
        P.ResetMute();
        await Busy("COM3");

        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public async Task A_non_DoNothing_answer_does_not_mute() // K49.6 only concerns Do nothing
    {
        _choice = BusyPortChoice.FindAnotherPort;
        _found = null;
        await Busy("COM3");
        await Clear();
        await Busy("COM3");

        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public async Task DoNothing_mutes_even_when_the_event_ended_while_the_window_was_open() // K49.6 + K44.8 (Do nothing is exempt from the stale-event skip)
    {
        _choice = BusyPortChoice.DoNothing;
        _duringAsk = Clear; // the busy set clears while ask is pending, then the user answers Do nothing

        await Busy("COM3");
        _duringAsk = null;
        await Busy("COM3"); // a new busy set appears

        Assert.Single(_asked);
    }
}
