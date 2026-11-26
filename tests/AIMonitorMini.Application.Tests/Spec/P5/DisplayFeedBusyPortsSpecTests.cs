using AIMonitorMini.Application.Display;

namespace AIMonitorMini.Application.Tests.Spec.P5;

/// <summary>
/// SPEC_MINI 31.2 P2 + K44.5/K44.6/K44.7/K44.11: DisplayFeed.BusyPorts, BusyPortsChanged, ConnectAttemptCompleted,
/// RetryNow and ActivePort. Driven with the public Step() and a fake clock: no real ports, no background loop.
/// Compiles only once WO1's P5 API exists.
/// </summary>
public sealed class DisplayFeedBusyPortsSpecTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);

    private readonly SpecFakeClock _clock = new(Start);
    private readonly P5FakePort _port = new();
    private readonly List<IReadOnlyList<string>> _events = [];
    private int _attempts;

    private DisplayFeed Create(bool listen = true)
    {
        var feed = new DisplayFeed(_port, _clock);
        if (listen)
        {
            feed.BusyPortsChanged += (_, e) => _events.Add(e.Ports);
            feed.ConnectAttemptCompleted += (_, _) => _attempts++;
        }

        return feed;
    }

    private void Later(double seconds) => _clock.UtcNow = _clock.UtcNow.AddSeconds(seconds);

    private void PastRetry() => Later(DisplayFeed.RetryInterval.TotalSeconds + 1);

    private static void AssertSet(IEnumerable<string> expected, IEnumerable<string> actual) =>
        Assert.Equal(expected.Select(s => s.ToUpperInvariant()).Order(), actual.Select(s => s.ToUpperInvariant()).Order());

    [Fact]
    public void Unauthorized_on_Open_marks_the_port_busy_and_raises_the_event() // P2, K44.5
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");

        feed.Step();

        AssertSet(["COM3"], feed.BusyPorts);
        var e = Assert.Single(_events);
        AssertSet(["COM3"], e);
        Assert.NotEqual(DisplayFeedState.Connected, feed.State);
    }

    [Theory]
    [InlineData(P5Mode.IoError)]
    [InlineData(P5Mode.OtherError)]
    [InlineData(P5Mode.Silent)]
    [InlineData(P5Mode.WrongReply)]
    public void Other_failures_are_not_busy(P5Mode mode) // K44.5: busy = UnauthorizedAccessException only
    {
        _port.Add("COM3", mode);
        using var feed = Create();
        feed.Configure(true, "auto");

        feed.Step();

        Assert.Empty(feed.BusyPorts);
        Assert.Empty(_events);
    }

    [Fact]
    public void One_summary_per_attempt_with_all_busy_ports_and_without_the_others() // K44.6
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        _port.Add("COM4", P5Mode.IoError);
        _port.Add("COM5", P5Mode.Unauthorized);
        _port.Add("COM6", P5Mode.Silent);
        using var feed = Create();
        feed.Configure(true, "auto");

        feed.Step();

        var e = Assert.Single(_events); // one event for the whole attempt, not one per port
        AssertSet(["COM3", "COM5"], e);
        AssertSet(["COM3", "COM5"], feed.BusyPorts);
    }

    [Fact]
    public void A_specific_port_setting_that_is_busy_is_reported() // P2: the fixed port is the only candidate
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "COM3");

        feed.Step();

        AssertSet(["COM3"], feed.BusyPorts);
    }

    [Fact]
    public void An_attempt_that_ends_connected_has_an_empty_set_and_never_reports_busy() // K44.6, P2 "ว่างเมื่อ Connected"
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        _port.Add("COM5", P5Mode.Pong);
        using var feed = Create();
        feed.Configure(true, "auto");

        feed.Step(); // COM3 is busy, COM5 answers: the attempt ends connected

        Assert.Equal(DisplayFeedState.Connected, feed.State);
        Assert.Equal(1, _port.OpenCount("COM3")); // the busy port really was probed in this attempt (not vacuous)
        Assert.Equal(1, _port.OpenCount("COM5"));
        Assert.Empty(feed.BusyPorts);
        Assert.DoesNotContain(_events, e => e.Count > 0);
    }

    [Fact]
    public void Connecting_after_a_busy_attempt_raises_an_empty_event() // K44.6
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");
        feed.Step();
        Assert.Single(_events);

        _port.SetMode("COM3", P5Mode.Pong);
        PastRetry();
        feed.Step();

        Assert.Equal(DisplayFeedState.Connected, feed.State);
        Assert.Empty(feed.BusyPorts);
        Assert.Equal(2, _events.Count);
        Assert.Empty(_events[1]);
    }

    [Fact]
    public void Configure_to_another_port_clears_the_set() // K44.6 (checked after the next Step; see report)
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        _port.Add("COM9", P5Mode.IoError);
        using var feed = Create();
        feed.Configure(true, "COM3");
        feed.Step();
        AssertSet(["COM3"], feed.BusyPorts);

        feed.Configure(true, "COM9");
        PastRetry();
        feed.Step();

        Assert.Empty(feed.BusyPorts);
        Assert.Equal(2, _events.Count);
        Assert.Empty(_events[^1]);
    }

    [Fact]
    public void Configure_to_another_port_clears_BusyPorts_immediately_before_any_Step() // K44.6 (event may wait for the loop)
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        _port.Add("COM9", P5Mode.IoError);
        using var feed = Create();
        feed.Configure(true, "COM3");
        feed.Step();
        AssertSet(["COM3"], feed.BusyPorts);

        feed.Configure(true, "COM9");

        Assert.Empty(feed.BusyPorts);
    }

    [Fact]
    public void Disabling_clears_BusyPorts_immediately_before_any_Step() // K44.6
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");
        feed.Step();
        AssertSet(["COM3"], feed.BusyPorts);

        feed.Configure(false, "auto");

        Assert.Empty(feed.BusyPorts);
    }

    [Fact]
    public void Disabling_the_feed_clears_the_set() // K44.6
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");
        feed.Step();
        AssertSet(["COM3"], feed.BusyPorts);

        feed.Configure(false, "auto");
        feed.Step();

        Assert.Empty(feed.BusyPorts);
        Assert.Equal(2, _events.Count);
        Assert.Empty(_events[^1]);
    }

    [Fact]
    public async Task SuspendAsync_clears_the_set() // K44.6
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");
        feed.Step();
        AssertSet(["COM3"], feed.BusyPorts);

        var task = feed.SuspendAsync(CancellationToken.None);
        feed.Step();
        await task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Empty(feed.BusyPorts);
        Assert.Equal(2, _events.Count);
        Assert.Empty(_events[^1]);
    }

    [Fact]
    public void GetPortNames_failure_clears_the_set() // K44.6
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");
        feed.Step();
        AssertSet(["COM3"], feed.BusyPorts);

        _port.GetPortNamesThrows = new IOException("enumeration failed");
        PastRetry();
        feed.Step();

        Assert.Empty(feed.BusyPorts);
        Assert.Equal(2, _events.Count);
        Assert.Empty(_events[^1]);
    }

    [Fact]
    public void Dispose_clears_the_set() // K44.6
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        var feed = Create();
        feed.Configure(true, "auto");
        feed.Step();
        AssertSet(["COM3"], feed.BusyPorts);

        feed.Dispose();

        Assert.Empty(feed.BusyPorts);
    }

    [Fact]
    public void Same_set_on_the_next_attempts_does_not_raise_again() // P2
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");
        feed.Step();

        PastRetry();
        feed.Step();
        PastRetry();
        feed.Step();

        Assert.Single(_events);
        Assert.Equal(3, _attempts); // the attempts did happen
    }

    [Fact]
    public void Same_set_in_another_order_or_case_does_not_raise_again() // P2: "ไม่สนลำดับและตัวพิมพ์"
    {
        _port.SetNames("COM3", "COM4");
        _port.SetMode("COM3", P5Mode.Unauthorized);
        _port.SetMode("COM4", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");
        feed.Step();
        Assert.Single(_events);

        _port.SetNames("com4", "com3"); // same ports, different order and case
        PastRetry();
        feed.Step();

        Assert.Single(_events);
        AssertSet(["COM3", "COM4"], feed.BusyPorts);
    }

    [Fact]
    public void A_different_set_raises_again() // P2: "ยิงเมื่อชุด busy เปลี่ยน"
    {
        _port.SetNames("COM3", "COM4");
        _port.SetMode("COM3", P5Mode.Unauthorized);
        _port.SetMode("COM4", P5Mode.IoError);
        using var feed = Create();
        feed.Configure(true, "auto");
        feed.Step();

        _port.SetMode("COM4", P5Mode.Unauthorized);
        PastRetry();
        feed.Step();

        Assert.Equal(2, _events.Count);
        AssertSet(["COM3", "COM4"], _events[1]);
    }

    [Fact]
    public void ConnectAttemptCompleted_fires_after_every_attempt_and_not_between_them() // K44.7
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");

        feed.Step();
        Assert.Equal(1, _attempts);

        Later(1); // inside RetryInterval: no attempt
        feed.Step();
        Assert.Equal(1, _attempts);

        Later(DisplayFeed.RetryInterval.TotalSeconds);
        feed.Step();
        Assert.Equal(2, _attempts);
    }

    [Fact]
    public void ConnectAttemptCompleted_fires_for_a_successful_attempt_too() // K44.7: "หลังทุกรอบ"
    {
        _port.Add("COM5", P5Mode.Pong);
        using var feed = Create();
        feed.Configure(true, "auto");

        feed.Step();

        Assert.Equal(DisplayFeedState.Connected, feed.State);
        Assert.Equal(1, _attempts);
    }

    [Fact]
    public void BusyPorts_is_already_current_when_ConnectAttemptCompleted_fires() // K44.6/K44.7
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create(listen: false);
        IReadOnlyList<string>? seen = null;
        feed.ConnectAttemptCompleted += (_, _) => seen = feed.BusyPorts;
        feed.Configure(true, "auto");

        feed.Step();

        Assert.NotNull(seen);
        AssertSet(["COM3"], seen!);
    }

    [Fact]
    public void RetryNow_makes_the_next_step_attempt_before_RetryInterval() // P2
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");
        feed.Step();
        Assert.Equal(1, _port.OpenCount("COM3"));

        Later(1);
        feed.Step();
        Assert.Equal(1, _port.OpenCount("COM3")); // still waiting for RetryInterval

        feed.RetryNow();
        feed.Step();

        Assert.Equal(2, _port.OpenCount("COM3"));
        Assert.Equal(2, _attempts);
    }

    [Fact]
    public void RetryNow_does_not_change_the_setting() // P2: "ไม่เปลี่ยน setting"
    {
        _port.Add("COM5", P5Mode.Pong);
        using var feed = Create();
        feed.Configure(false, "COM5");
        feed.Step();

        feed.RetryNow();
        feed.Step();

        Assert.Equal(DisplayFeedState.Off, feed.State); // still disabled
        Assert.Empty(_port.Opened);
    }

    [Fact]
    public void RetryNow_lets_a_freed_port_connect() // R-MINI-004 flow: close the other app, then retry at once
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");
        feed.Step();

        _port.SetMode("COM3", P5Mode.Pong);
        feed.RetryNow();
        feed.Step();

        Assert.Equal(DisplayFeedState.Connected, feed.State);
        Assert.Equal("COM3", feed.ConnectedPort);
    }

    [Fact]
    public void ActivePort_is_null_before_connecting_and_the_port_when_connected() // K44.11
    {
        _port.Add("COM5", P5Mode.Pong);
        using var feed = Create();
        Assert.Null(feed.ActivePort);

        feed.Configure(true, "auto");
        feed.Step();

        Assert.Equal("COM5", feed.ActivePort);
    }

    [Fact]
    public void ActivePort_is_the_port_being_probed_during_the_attempt() // K44.11: "หรือพอร์ตที่กำลังเปิด/probe"
    {
        _port.Add("COM5", P5Mode.Pong);
        using var feed = Create();
        string? duringProbe = null;
        _port.OnRead = _ => duringProbe = feed.ActivePort;
        feed.Configure(true, "auto");

        feed.Step();

        Assert.Equal("COM5", duringProbe);
    }

    [Fact]
    public async Task ActivePort_is_null_again_after_suspend() // K44.11
    {
        _port.Add("COM5", P5Mode.Pong);
        using var feed = Create();
        feed.Configure(true, "auto");
        feed.Step();
        Assert.Equal("COM5", feed.ActivePort);

        var task = feed.SuspendAsync(CancellationToken.None);
        feed.Step();
        await task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Null(feed.ActivePort);
    }

    [Fact]
    public void ActivePort_is_null_after_a_failed_attempt() // K44.11: "null เมื่อไม่มี"
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");

        feed.Step();

        Assert.Null(feed.ActivePort);
    }

    [Fact]
    public void A_throwing_BusyPortsChanged_handler_does_not_break_the_feed() // P2: "handler โยน → กลืน"
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create(listen: false);
        feed.BusyPortsChanged += (_, _) => throw new InvalidOperationException("boom");
        feed.ConnectAttemptCompleted += (_, _) => _attempts++;
        feed.Configure(true, "auto");

        feed.Step(); // must not throw

        Assert.Equal(1, _attempts); // later notifications still run
        _port.SetMode("COM3", P5Mode.Pong);
        feed.RetryNow();
        feed.Step();
        Assert.Equal(DisplayFeedState.Connected, feed.State); // the loop is still alive
    }

    [Fact]
    public void A_throwing_ConnectAttemptCompleted_handler_does_not_break_the_feed() // K44.7 + P2 handler rule
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create(listen: false);
        feed.ConnectAttemptCompleted += (_, _) => throw new InvalidOperationException("boom");
        feed.Configure(true, "auto");

        feed.Step(); // must not throw

        _port.SetMode("COM3", P5Mode.Pong);
        feed.RetryNow();
        feed.Step();
        Assert.Equal(DisplayFeedState.Connected, feed.State);
    }

    [Fact]
    public void Retry_cadence_is_unchanged() // P2: "พฤติกรรมเดิมคงไว้"
    {
        _port.Add("COM3", P5Mode.Unauthorized);
        using var feed = Create();
        feed.Configure(true, "auto");

        feed.Step();
        Later(DisplayFeed.RetryInterval.TotalSeconds - 1);
        feed.Step();
        Assert.Equal(1, _port.OpenCount("COM3"));
        Later(1);
        feed.Step();

        Assert.Equal(2, _port.OpenCount("COM3"));
    }
}
