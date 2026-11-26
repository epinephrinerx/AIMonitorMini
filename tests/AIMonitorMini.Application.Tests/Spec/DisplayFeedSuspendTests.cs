using AIMonitorMini.Application.Display;

namespace AIMonitorMini.Application.Tests.Spec;

/// <summary>
/// SPEC_MINI D1 + K10: DisplayFeed.SuspendAsync / Resume. The feed is driven with the public Step() so the tests are
/// deterministic (no background loop). SuspendAsync is awaited together with a Step() because the spec only says it
/// "resolves once the port is really closed" (see open question Q1).
/// </summary>
public sealed class DisplayFeedSuspendTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);
    private const string Pong = DisplayFeed.ExpectedPong;

    private readonly SpecFakeClock _clock = new(Start);
    private readonly SpecFakePort _port = new();

    private DisplayFeed CreateFeed() => new(_port, _clock);

    private static string A(DateTimeOffset now) => "A@" + now.ToUnixTimeSeconds();

    private static string B(DateTimeOffset now) => "B@" + now.ToUnixTimeSeconds();

    private static void ConnectOn(DisplayFeed feed, string port = "COM5")
    {
        feed.Configure(true, port);
        feed.Publish(A);
        feed.Step();
    }

    private static async Task SuspendAndPump(DisplayFeed feed)
    {
        var task = feed.SuspendAsync(CancellationToken.None);
        feed.Step();
        await task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task SuspendAsync_ClosesThePort_AndStateIsOff()
    {
        // SPEC D1: "close the port and resolve when the port is actually closed (State = Off)".
        var device = _port.Add("COM5", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed);
        Assert.Equal(DisplayFeedState.Connected, feed.State);
        Assert.Equal(1, device.OpenConnections);

        await SuspendAndPump(feed);

        Assert.Equal(DisplayFeedState.Off, feed.State);
        Assert.Equal(0, device.OpenConnections); // one connection was opened, zero remain
        Assert.Equal(1, device.Disposals);
        Assert.Null(feed.ConnectedPort);
    }

    [Fact]
    public async Task WhileSuspended_NoPortIsOpened_NoFrameIsSent_EvenAfterMinutes()
    {
        // SPEC D1: "stop sending, close the port".
        var device = _port.Add("COM5", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed);
        await SuspendAndPump(feed);
        var opensBefore = _port.Opened.Count; // 1 (the initial connect)
        var framesBefore = device.Frames.Count; // 1 (A@t0)

        for (var s = 1; s <= 120; s += 5)
        {
            _clock.UtcNow = Start.AddSeconds(s);
            feed.Publish(B);
            feed.Step();
        }

        Assert.Equal(1, opensBefore);
        Assert.Equal(opensBefore, _port.Opened.Count);
        Assert.Equal(framesBefore, device.Frames.Count);
        Assert.Equal(DisplayFeedState.Off, feed.State);
    }

    [Fact]
    public async Task Configure_DuringSuspend_IsRememberedButDoesNotOpenThePort()
    {
        // SPEC D1: "Configure during suspend: remember the value, do not open the port".
        _port.Add("COM5", Pong);
        _port.Add("COM7", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed, "COM5");
        await SuspendAndPump(feed);

        feed.Configure(true, "COM7");
        feed.Step();

        Assert.Equal(["COM5"], _port.Opened);
        Assert.Equal(DisplayFeedState.Off, feed.State);

        // ...and the remembered value is used on resume.
        feed.Resume();
        feed.Step();
        Assert.Equal(["COM5", "COM7"], _port.Opened);
        Assert.Equal("COM7", feed.ConnectedPort);
    }

    [Fact]
    public async Task Configure_SeveralTimesDuringSuspend_LastWins()
    {
        // SPEC K10: "Configure several times during suspend -> last value wins, used when depth returns to 0".
        _port.Add("COM5", Pong);
        _port.Add("COM7", Pong);
        _port.Add("COM9", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed, "COM5");
        await SuspendAndPump(feed);

        feed.Configure(true, "COM7");
        feed.Configure(true, "COM9");
        feed.Resume();
        feed.Step();

        Assert.Equal(["COM5", "COM9"], _port.Opened); // COM7 was never opened
        Assert.Equal("COM9", feed.ConnectedPort);
    }

    [Fact]
    public async Task Configure_DisabledDuringSuspend_StaysOffAfterResume()
    {
        // SPEC K10: last Configure wins, including enabled=false.
        _port.Add("COM5", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed);
        await SuspendAndPump(feed);

        feed.Configure(false, "COM5");
        feed.Resume();
        feed.Step();

        Assert.Equal(["COM5"], _port.Opened);
        Assert.Equal(DisplayFeedState.Off, feed.State);
    }

    [Fact]
    public async Task Resume_WithoutConfigure_ReturnsToTheSettingsBeforeSuspend()
    {
        // SPEC D1: "Resume goes back to the enabled/port values from before suspend".
        var device = _port.Add("COM5", Pong);
        _port.Add("COM3", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed, "COM5");
        await SuspendAndPump(feed);

        feed.Resume();
        feed.Step();

        Assert.Equal(["COM5", "COM5"], _port.Opened);
        Assert.Equal(DisplayFeedState.Connected, feed.State);
        Assert.Equal("COM5", feed.ConnectedPort);
        Assert.Equal(2, device.ConnectionsOpened);
    }

    [Fact]
    public async Task Resume_StartsSearchingImmediately_WithoutWaitingForTheRetryInterval()
    {
        // SPEC D1: "Resume ... starts searching again at once". Setup: an earlier failed attempt at t0 would block
        // the next attempt until t0 + 15 s (RetryInterval); resume at the same instant must not wait for it.
        using var feed = CreateFeed();
        feed.Configure(true, "COM5"); // no device yet -> open throws -> Searching, next attempt in 15 s
        feed.Publish(A);
        feed.Step();
        Assert.Equal(DisplayFeedState.Searching, feed.State);
        var device = _port.Add("COM5", Pong);

        await SuspendAndPump(feed);
        feed.Resume();
        feed.Step(); // same clock instant

        Assert.Equal(DisplayFeedState.Connected, feed.State);
        Assert.Single(device.Frames);
    }

    [Fact]
    public async Task Publish_DuringSuspend_IsRemembered_AndSentOnceRightAfterReconnect()
    {
        // SPEC D1/K10: "Publish keeps the latest frame and sends it right after reconnect, once".
        var device = _port.Add("COM5", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed);
        await SuspendAndPump(feed);

        _clock.UtcNow = Start.AddSeconds(10);
        feed.Publish(B);
        feed.Step();
        Assert.Equal([A(Start)], device.Frames); // nothing sent while suspended

        _clock.UtcNow = Start.AddSeconds(20);
        feed.Resume();
        feed.Step(); // reconnect + send
        feed.Step(); // same instant again: must not resend

        Assert.Equal([A(Start), B(Start.AddSeconds(20))], device.Frames);
    }

    [Fact]
    public async Task AfterReconnect_TheLatestFrameIsSentExactlyOnce_ThenHeartbeatContinuesOnTheOldSchedule()
    {
        // SPEC K10: "after reconnect send the latest frame once, then heartbeat on the normal interval".
        // SPEC D1: heartbeat stays 30 s.
        var device = _port.Add("COM5", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed);
        await SuspendAndPump(feed);

        feed.Resume();
        feed.Step();
        Assert.Equal([A(Start), A(Start)], device.Frames);

        feed.Step();
        Assert.Equal(2, device.Frames.Count);

        _clock.UtcNow = Start.AddSeconds(29);
        feed.Step();
        Assert.Equal(2, device.Frames.Count);

        _clock.UtcNow = Start.AddSeconds(30);
        feed.Step();
        Assert.Equal([A(Start), A(Start), A(Start.AddSeconds(30))], device.Frames);
    }

    [Fact]
    public async Task NestedSuspend_NeedsTwoResumes()
    {
        // SPEC D1: "Suspend twice -> Resume twice (depth counter)".
        _port.Add("COM5", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed);
        await SuspendAndPump(feed);
        await SuspendAndPump(feed);

        feed.Resume();
        feed.Step();
        Assert.Equal(DisplayFeedState.Off, feed.State); // depth 1: still suspended
        Assert.Single(_port.Opened);

        feed.Resume();
        feed.Step();
        Assert.Equal(DisplayFeedState.Connected, feed.State); // depth 0: back
        Assert.Equal(2, _port.Opened.Count);
    }

    [Fact]
    public void Resume_AtDepthZero_IsANoOp_AndDoesNotThrow()
    {
        // SPEC K10: "Resume at depth 0 does nothing and does not throw".
        var device = _port.Add("COM5", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed);

        feed.Resume();
        feed.Step();

        Assert.Equal(DisplayFeedState.Connected, feed.State);
        Assert.Single(_port.Opened);
        Assert.Equal(1, device.OpenConnections);
        Assert.Equal([A(Start)], device.Frames);
    }

    [Fact]
    public async Task ExtraResume_DoesNotMakeTheDepthNegative()
    {
        // SPEC K10: Resume at depth 0 is ignored, so a later Suspend must still suspend (depth 1, not 0).
        var device = _port.Add("COM5", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed);
        await SuspendAndPump(feed);
        feed.Resume();
        feed.Resume(); // extra, at depth 0

        await SuspendAndPump(feed);

        Assert.Equal(DisplayFeedState.Off, feed.State);
        Assert.Equal(0, device.OpenConnections);
    }

    [Fact]
    public async Task Cancelled_SuspendAsync_Throws_ButTheDepthStillCounts()
    {
        // SPEC K10: "cancelled while waiting -> throws OperationCanceledException, depth still counted; the caller
        // must Resume itself". No Step() is run before the cancel, so the wait is still pending (see Q1).
        _port.Add("COM5", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed);
        using var cts = new CancellationTokenSource();

        var pending = feed.SuspendAsync(cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);

        // Depth is 1: a second suspend plus ONE resume must leave the feed suspended.
        await SuspendAndPump(feed);
        feed.Resume();
        feed.Step();
        Assert.Equal(DisplayFeedState.Off, feed.State);

        // The second Resume balances the cancelled call.
        feed.Resume();
        feed.Step();
        Assert.Equal(DisplayFeedState.Connected, feed.State);
    }

    [Fact]
    public async Task SuspendAsync_OnAFeedThatIsAlreadyOff_CompletesImmediately_WithoutAStep()
    {
        // SPEC K20: "already-Off feed -> completes immediately".
        using var feed = CreateFeed(); // never configured -> Off
        await feed.SuspendAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(DisplayFeedState.Off, feed.State);
    }

    [Fact]
    public async Task SuspendAsync_OnADisposedFeed_CompletesImmediately_WithoutThrowing()
    {
        // SPEC K20: "disposed feed -> completes immediately".
        var feed = CreateFeed();
        feed.Dispose();
        await feed.SuspendAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Cancelled_SuspendAsync_StillStopsTheFeed()
    {
        // SPEC K10: depth was increased before awaiting, so the feed is suspended even though the call threw.
        var device = _port.Add("COM5", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed);
        using var cts = new CancellationTokenSource();
        var pending = feed.SuspendAsync(cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);

        feed.Step();

        Assert.Equal(DisplayFeedState.Off, feed.State);
        Assert.Equal(0, device.OpenConnections);
    }

    [Fact]
    public async Task Dispose_DuringSuspend_CompletesThePendingWait_WithoutThrowing()
    {
        // SPEC K10: "Dispose during suspend -> the pending task finishes normally".
        _port.Add("COM5", Pong);
        var feed = CreateFeed();
        ConnectOn(feed);
        var pending = feed.SuspendAsync(CancellationToken.None); // no Step: still waiting

        feed.Dispose();

        await pending.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(pending.IsCompletedSuccessfully);
        Assert.Equal(DisplayFeedState.Off, feed.State);
    }

    [Fact]
    public async Task AfterDispose_ResumeAndConfigure_DoNothing_WhileSuspended()
    {
        // SPEC K10: "Resume/Configure after Dispose do nothing" (and do not throw). Observed through Step().
        _port.Add("COM5", Pong);
        var other = _port.Add("COM7", Pong);
        var feed = CreateFeed();
        ConnectOn(feed);
        await SuspendAndPump(feed);
        feed.Dispose();
        var opens = _port.Opened.Count;

        var error = Record.Exception(() =>
        {
            feed.Resume();
            feed.Configure(true, "COM7");
            feed.Publish(B);
            feed.Step();
        });

        Assert.Null(error);
        Assert.Equal(opens, _port.Opened.Count);
        Assert.Equal(0, other.ConnectionsOpened);
        Assert.Equal(DisplayFeedState.Off, feed.State);
        Assert.Null(feed.ConnectedPort);
    }

    [Fact]
    public void AfterDispose_ConfigureAndPublish_DoNothing_WhenNotSuspended()
    {
        // SPEC K10 (stronger variant: no suspend depth to hide behind): a connected feed is disposed, then
        // Configure to another port + Publish + Step must open nothing and send nothing.
        var first = _port.Add("COM5", Pong);
        var second = _port.Add("COM7", Pong);
        var feed = CreateFeed();
        ConnectOn(feed, "COM5");
        feed.Dispose();
        Assert.Equal(0, first.OpenConnections); // Dispose closed the connection
        var opens = _port.Opened.Count; // 1

        feed.Configure(true, "COM7");
        feed.Publish(B);
        _clock.UtcNow = Start.AddSeconds(100);
        feed.Step();

        Assert.Equal(1, opens);
        Assert.Equal(opens, _port.Opened.Count);
        Assert.Equal(0, second.ConnectionsOpened);
        Assert.Equal([A(Start)], first.Frames);
        Assert.Equal(DisplayFeedState.Off, feed.State);
    }

    [Fact]
    public async Task Methods_AreSafeToCallConcurrently_WithOneBackgroundLoop()
    {
        // SPEC K10 + K28: Configure/Publish/SuspendAsync/Resume/Dispose may be called from any thread concurrently with
        // ONE loop (Start). Step() is a single-threaded test driver and is NOT called here. Asserts: no exception, no
        // deadlock (bounded), at most one connection open at a time, balanced Resume -> Connected with exactly one
        // open connection, and 0 open after Dispose.
        var device = _port.Add("COM5", Pong);
        var feed = CreateFeed();
        feed.Start();
        feed.Configure(true, "COM5");
        feed.Publish(A);

        var suspends = 0;
        var maxOpen = 0;
        using var stop = new CancellationTokenSource();
        var sampler = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                maxOpen = Math.Max(maxOpen, device.OpenConnections);
                _ = feed.State;
                _ = feed.ConnectedPort;
            }
        });

        var workers = Enumerable.Range(0, 6).Select(w => Task.Run(async () =>
        {
            for (var n = 0; n < 150; n++)
            {
                switch ((n + w) % 6)
                {
                    case 0:
                        feed.Configure(true, n % 2 == 0 ? "COM5" : "auto");
                        break;
                    case 1:
                        feed.Publish(B);
                        break;
                    case 2:
                        Interlocked.Increment(ref suspends);
                        using (var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(20)))
                        {
                            try
                            {
                                await feed.SuspendAsync(cts.Token);
                            }
                            catch (OperationCanceledException)
                            {
                                // allowed: depth still counts
                            }
                        }

                        break;
                    case 3:
                        feed.Resume();
                        break;
                    case 4:
                        _clock.UtcNow = _clock.UtcNow.AddSeconds(1);
                        feed.Publish(A);
                        break;
                    default:
                        _ = feed.State;
                        break;
                }
            }
        })).ToArray();

        await Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(60)); // no exception, no deadlock

        // Balance every Suspend that was ever issued (extra Resumes at depth 0 are no-ops, K10), then re-enable.
        for (var i = 0; i < suspends + 1; i++)
        {
            feed.Resume();
        }

        feed.Configure(true, "COM5");
        feed.Publish(now => "final@" + now.ToUnixTimeSeconds());
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (feed.State != DisplayFeedState.Connected && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10); // the single background loop does the connecting
        }

        Assert.Equal(DisplayFeedState.Connected, feed.State);
        Assert.Equal("COM5", feed.ConnectedPort);
        Assert.Equal(1, device.OpenConnections);

        feed.Dispose();
        stop.Cancel();
        await sampler.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(maxOpen <= 1, $"{maxOpen} connections were open at once");
        Assert.Equal(0, device.OpenConnections);
        Assert.Equal(DisplayFeedState.Off, feed.State);
    }

    [Fact]
    public void Heartbeat_IsResentEveryThirtySeconds_AndNeverLessOftenThanEverySixtySeconds()
    {
        // SPEC D1: heartbeat 30 s unchanged. R-MINI-001 (understanding): "heartbeat at least every 60 s".
        var device = _port.Add("COM5", Pong);
        using var feed = CreateFeed();
        ConnectOn(feed);

        _clock.UtcNow = Start.AddSeconds(29);
        feed.Step();
        Assert.Single(device.Frames);

        var sendTimes = new List<int> { 0 };
        var count = 1;
        for (var s = 1; s <= 180; s++)
        {
            _clock.UtcNow = Start.AddSeconds(s);
            feed.Step();
            if (device.Frames.Count > count)
            {
                count = device.Frames.Count;
                sendTimes.Add(s);
            }
        }

        Assert.Equal([0, 30, 60, 90, 120, 150, 180], sendTimes); // 30 s cadence by hand: 0 + 30k
        Assert.All(sendTimes.Zip(sendTimes.Skip(1), (x, y) => y - x), gap => Assert.True(gap <= 60));
    }
}
