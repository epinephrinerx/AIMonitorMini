using AIMonitorMini.Application.Display;

namespace AIMonitorMini.Application.Tests.Spec;

/// <summary>
/// SPEC_MINI K22.1 / K22.2 / K23.2 / K26.1 regressions for DisplayFeed (reviewer repros and probe limits).
/// </summary>
public sealed class DisplayFeedRegressionTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);
    private const string Pong = DisplayFeed.ExpectedPong;

    private static string A(DateTimeOffset now) => "A@" + now.ToUnixTimeSeconds();

    // ---- K22.1: Suspend arriving while a Step is already running ----

    [Fact]
    public async Task SuspendIssuedInsideARunningStep_StopsTheStep_NoPortOpened_NoFrameSent()
    {
        // SPEC K22.1 (Reviewer1 repro): Step has already read enabled=true when SuspendAsync arrives (injected via the
        // clock's first read). Step must re-check the depth before opening a port; SuspendAsync must not finish
        // before the port is really closed.
        var clock = new SpecHookClock(Start);
        var port = new SpecFakePort();
        var device = port.Add("COM5", Pong);
        using var feed = new DisplayFeed(port, clock);
        Task? suspend = null;
        clock.OnFirstRead = () => suspend = feed.SuspendAsync(CancellationToken.None);
        feed.Configure(true, "COM5");
        feed.Publish(A);

        feed.Step();

        Assert.NotNull(suspend);
        Assert.Empty(port.Opened); // 0 port opens
        Assert.Empty(device.Frames); // no frame while suspended
        Assert.NotEqual(DisplayFeedState.Connected, feed.State);
        if (suspend!.IsCompleted)
        {
            Assert.Equal(0, device.OpenConnections); // K22.1: may only be done once nothing is open
        }

        feed.Step(); // let the loop observe the suspend
        await suspend.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, device.OpenConnections);
        Assert.Empty(device.Frames);
        Assert.Equal(DisplayFeedState.Off, feed.State);
    }

    // ---- K22.2: Resume completes pending waiters ----

    [Fact]
    public async Task Resume_BeforeAnyStep_CompletesThePendingSuspendTask_Successfully()
    {
        // SPEC K22.2: "Resume bringing depth to 0 -> every pending waiter completes successfully".
        var clock = new SpecFakeClock(Start);
        var port = new SpecFakePort();
        port.Add("COM5", Pong);
        using var feed = new DisplayFeed(port, clock);
        feed.Configure(true, "COM5");
        feed.Publish(A);
        feed.Step();
        Assert.Equal(DisplayFeedState.Connected, feed.State);

        var suspend = feed.SuspendAsync(CancellationToken.None); // no Step: still pending
        feed.Resume();

        await suspend.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(suspend.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task CancelledWaiter_DoesNotLinger_ResumeAndDisposeStayFast()
    {
        // SPEC K22.2: "a cancelled waiter is removed at once" - observable as: no hang, no late exception, and the
        // feed works normally afterwards.
        var clock = new SpecFakeClock(Start);
        var port = new SpecFakePort();
        var device = port.Add("COM5", Pong);
        var feed = new DisplayFeed(port, clock);
        feed.Configure(true, "COM5");
        feed.Publish(A);
        feed.Step();
        using var cts = new CancellationTokenSource();

        var cancelled = feed.SuspendAsync(cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.True(cancelled.IsCanceled);

        feed.Resume(); // depth: 1 -> 0
        feed.Step();
        Assert.Equal(DisplayFeedState.Connected, feed.State);
        Assert.True(cancelled.IsCanceled); // still cancelled, not flipped by Resume
        Assert.Equal(1, device.OpenConnections);

        var dispose = Task.Run(feed.Dispose);
        await dispose.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, device.OpenConnections);
    }

    // ---- K23.2: Dispose while a probe is in flight ----

    [Fact]
    public async Task DisposeDuringProbe_NeverLeavesAConnectionOpen_AndNeverBecomesConnected()
    {
        // SPEC K23.2 (Reviewer2 repro): Auto mode, 4 ports; the first three do not answer within the probe, the
        // fourth answers pong. Suspend, then Dispose while the first probe is still blocked in ReadLine. After
        // Dispose returns and the probe would have finished, nothing may be open and nothing connected or sent.
        var clock = new SpecFakeClock(Start);
        var port = new SpecFakePort { ReadGate = new ManualResetEventSlim(false) };
        var silent = new[] { port.Add("COM1"), port.Add("COM2"), port.Add("COM3") };
        var answering = port.Add("COM4", Pong);
        var feed = new DisplayFeed(port, clock);
        feed.Publish(A);
        feed.Start();
        feed.Configure(true, "auto");
        Assert.True(port.ReadEntered.Wait(TimeSpan.FromSeconds(5)), "the first probe never started");

        var sawConnected = false;
        using var stop = new CancellationTokenSource();
        var sampler = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                if (feed.State == DisplayFeedState.Connected)
                {
                    sawConnected = true;
                }
            }
        });

        var suspend = feed.SuspendAsync(CancellationToken.None);
        var dispose = Task.Run(feed.Dispose);
        await Task.Delay(100);
        port.ReadGate.Set(); // the blocked probe now finishes (silent device -> null), next candidates follow
        await dispose.WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(500); // "after the probe would have finished"
        stop.Cancel();
        await sampler.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.All(silent, d => Assert.Equal(0, d.OpenConnections));
        Assert.Equal(0, answering.OpenConnections);
        Assert.Empty(answering.Frames);
        Assert.False(sawConnected);
        Assert.NotEqual(DisplayFeedState.Connected, feed.State);
        await suspend.WaitAsync(TimeSpan.FromSeconds(5)); // waiter finishes once nothing is open
    }

    // ---- K26.1: probe limits ----

    [Theory]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(6, true)] // pong on line 6 connects (SPEC D1: reads <= 6 lines)
    [InlineData(7, false)] // pong on line 7 is never read
    public void Probe_ReadsAtMostSixLines(int pongLine, bool connects)
    {
        var clock = new SpecFakeClock(Start);
        var port = new SpecFakePort();
        var replies = Enumerable.Range(1, pongLine - 1).Select(i => "noise " + i).Append(Pong).ToArray();
        var device = port.Add("COM5", replies);
        using var feed = new DisplayFeed(port, clock);
        feed.Configure(true, "COM5");
        feed.Publish(A);

        feed.Step();

        Assert.Equal(connects ? DisplayFeedState.Connected : DisplayFeedState.Searching, feed.State);
        Assert.Equal(connects ? 1 : 0, device.OpenConnections);
        Assert.Equal(connects ? 1 : 0, device.Frames.Count);
        Assert.Equal(Math.Min(pongLine, 6), device.ReadTimeouts.Count); // exactly as many reads as lines consumed
    }

    [Fact]
    public void Probe_WaitsOneAndAHalfSecondsPerLine()
    {
        // SPEC D1: probe 1.5 s. Every ReadLine during the handshake is asked to wait 1500 ms.
        var clock = new SpecFakeClock(Start);
        var port = new SpecFakePort();
        var silent = port.Add("COM4"); // probed first (insertion order), never answers
        var talking = port.Add("COM5", "a", "b", Pong);
        using var feed = new DisplayFeed(port, clock);
        feed.Configure(true, "auto");
        feed.Publish(A);

        feed.Step();

        Assert.NotEmpty(silent.ReadTimeouts);
        Assert.Equal(3, talking.ReadTimeouts.Count);
        Assert.All(silent.ReadTimeouts.Concat(talking.ReadTimeouts), t => Assert.Equal(TimeSpan.FromMilliseconds(1500), t));
    }
}
