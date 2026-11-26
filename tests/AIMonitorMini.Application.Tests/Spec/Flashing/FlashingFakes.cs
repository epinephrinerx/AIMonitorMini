using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Flashing;
using AIMonitorMini.Application.Settings;
using AIMonitorMini.Application.Time;

namespace AIMonitorMini.Application.Tests.Spec.Flashing;

// Aligned to WO1's public API (p4-integ). Interface members mirror IDelay, IDisplayFeedControl and IEsptoolRunner.

/// <summary>Virtual time shared by clock, delay and serial fakes. Nothing here waits in real time.</summary>
internal sealed class Timeline : IClock, IDelay
{
    private readonly object _gate = new();
    public DateTimeOffset Start { get; } = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    public DateTimeOffset UtcNow { get; private set; } = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    public List<(TimeSpan At, string Name)> Events { get; } = [];

    public void Advance(TimeSpan span)
    {
        lock (_gate) { UtcNow += span; }
    }

    public void Log(string name)
    {
        lock (_gate) { Events.Add((UtcNow - Start, name)); }
    }

    public async Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        Advance(delay);
    }

    public IReadOnlyList<string> Names => Events.Select(e => e.Name).ToList();
    public IReadOnlyList<TimeSpan> TimesOf(string name) => Events.Where(e => e.Name == name).Select(e => e.At).ToList();
    public int IndexOf(string name) => Names.ToList().IndexOf(name);
}

public enum SuspendMode { Normal, Throw, HangIgnoringToken, HangHonoringToken }

internal sealed class FakeFeed(Timeline t) : IDisplayFeedControl
{
    public SuspendMode Mode { get; set; } = SuspendMode.Normal;
    public int SuspendCalls { get; private set; }
    public int ResumeCalls { get; private set; }

    public Task SuspendAsync(CancellationToken cancellationToken = default)
    {
        SuspendCalls++;
        t.Log("suspend");
        switch (Mode)
        {
            case SuspendMode.Throw:
                return Task.FromException(new InvalidOperationException("boom"));
            case SuspendMode.HangIgnoringToken:
                return new TaskCompletionSource().Task;
            case SuspendMode.HangHonoringToken:
                var tcs = new TaskCompletionSource();
                cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
                return tcs.Task;
            default:
                return Task.CompletedTask;
        }
    }

    public void Resume()
    {
        ResumeCalls++;
        t.Log("resume");
    }
}

internal sealed class FakeRunner(Timeline t) : IEsptoolRunner
{
    public Func<string, string, EsptoolRunResult> Script { get; set; } =
        (_, _) => new EsptoolRunResult(0, "Hash of data verified.");

    public List<(string EsptoolPath, string Port, string Bin)> Calls { get; } = [];

    public Task<EsptoolRunResult> RunAsync(
        string esptoolPath, string portName, string binPath, Action<int>? onProgress = null,
        Action<string>? onLogLine = null, CancellationToken cancellationToken = default)
    {
        t.Log("esptool");
        Calls.Add((esptoolPath, portName, binPath));
        var result = Script(portName, binPath);
        t.Log("esptool-done");
        return Task.FromResult(result);
    }
}

internal sealed class FakeSettings : ISettingsStore
{
    public MiniSettings Current { get; set; } = new()
    {
        RefreshIntervalSeconds = 300,
        DisplayPort = "COM3",
        StartWithWindows = true,
        LoginPromptShown = true,
        LastFlashedFirmware = "v0.1.0",
    };

    public List<MiniSettings> Saved { get; } = [];
    public MiniSettings Load() => Current;

    public bool Save(MiniSettings settings)
    {
        Saved.Add(settings);
        Current = settings;
        return true;
    }
}

/// <summary>Serial port whose single device answers per the script; every call is time-stamped on the timeline.</summary>
internal sealed class FakeVerifyPort(Timeline t) : ISerialDisplayPort
{
    /// <summary>Open throws for this many attempts before succeeding (int.MaxValue = never opens).</summary>
    public int OpenFailures { get; set; }

    /// <summary>1-based ping number that gets the answer; null = never answers.</summary>
    public int? PongOnPing { get; set; } = 1;

    public Action<int>? OnPing { get; set; }

    /// <summary>Virtual offset from the timeline start at which the board answers (delivered by the ReadLine that crosses it).</summary>
    public TimeSpan? PongAt { get; set; }

    public Action? OnPong { get; set; }
    public Action? OnRead { get; set; }

    /// <summary>When true every ReadLine runs OnRead and then throws an IOException (cable pulled).</summary>
    public bool ThrowOnRead { get; set; }

    public string PongLine { get; set; } = "pong aimonitor-cyd 1";
    public string[] Preamble { get; set; } = [];
    public List<string> OpenAttempts { get; } = [];
    public int Pings { get; private set; }
    public int Disposed { get; private set; }

    public IReadOnlyList<string> GetPortNames() => [];

    public ISerialDisplayConnection Open(string portName)
    {
        OpenAttempts.Add(portName);
        t.Log("open-attempt");
        if (OpenAttempts.Count <= OpenFailures)
        {
            throw new IOException("port busy");
        }

        t.Log("open:" + portName);
        return new Conn(this, portName, t);
    }

    private sealed class Conn(FakeVerifyPort owner, string name, Timeline t) : ISerialDisplayConnection
    {
        private readonly Queue<string> _queue = new(owner.Preamble);
        public string PortName => name;

        public void WriteLine(string line)
        {
            if (line != "ping") { t.Log("write:" + line); return; }
            owner.Pings++;
            t.Log("ping");
            owner.OnPing?.Invoke(owner.Pings);
            if (owner.PongOnPing == owner.Pings) { _queue.Enqueue(owner.PongLine); }
        }

        private bool _pongDelivered;

        public string? ReadLine(TimeSpan timeout)
        {
            owner.OnRead?.Invoke();
            if (owner.ThrowOnRead) { throw new IOException("cable pulled"); }
            if (_queue.Count > 0) { return _queue.Dequeue(); }
            if (owner.PongAt is { } at && !_pongDelivered && (t.UtcNow - t.Start) + timeout >= at)
            {
                _pongDelivered = true;
                t.Advance(at - (t.UtcNow - t.Start)); // the answer arrives exactly at "at"
                owner.OnPong?.Invoke();
                return owner.PongLine;
            }

            t.Advance(timeout);
            return null;
        }

        public void Dispose()
        {
            owner.Disposed++;
            t.Log("close");
        }
    }
}
