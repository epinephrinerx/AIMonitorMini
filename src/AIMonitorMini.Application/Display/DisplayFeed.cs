// Ported from AIMonitor 2.0 src/AIMonitor.Application/Display/DisplayFeed.cs
using AIMonitorMini.Application.Time;

namespace AIMonitorMini.Application.Display;

/// <summary>Where the feed stands, for diagnostics and tests.</summary>
public enum DisplayFeedState
{
    /// <summary>Switched off in Settings: no port is open or probed.</summary>
    Off,

    /// <summary>Switched on but no display answered yet; the feed retries every <see cref="DisplayFeed.RetryInterval"/>.</summary>
    Searching,

    /// <summary>A display answered the handshake and receives frames.</summary>
    Connected,
}

public sealed class BusyPortsEventArgs(IReadOnlyList<string> ports) : EventArgs
{
    public IReadOnlyList<string> Ports { get; } = ports;
}

/// <summary>
/// Keeps an ESP32 desk display fed with the latest quota frame over USB serial (R-022).
/// <list type="bullet">
/// <item>Only talks to a port whose device answers <c>ping</c> with <c>pong aimonitor-cyd 1</c>, so frames never go to
/// some other serial device.</item>
/// <item>Sends a new frame as soon as one is published, and resends the latest one every
/// <see cref="HeartbeatInterval"/> so the display can tell a quiet PC from a gone one. Each send rebuilds the frame
/// for the current instant, so the display's clock never steps back.</item>
/// <item>A pulled cable or busy port closes the connection quietly and retries later; nothing is thrown to callers.</item>
/// </list>
/// All port I/O happens on one background loop (<see cref="Start"/>); <see cref="Configure"/> and
/// <see cref="Publish"/> only record state and wake it.
/// </summary>
public sealed class DisplayFeed : IDisplayFeedControl, IDisposable
{
    public const string AutoPort = "auto";
    public const string PingLine = "ping";
    public const string ExpectedPong = "pong aimonitor-cyd 1";

    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(15);

    /// <summary>Serial ports wait <see cref="RetryInterval"/>; the CenterMonitor Bridge (R-MINI-011) is retried sooner.</summary>
    public static TimeSpan RetryDelay(string? portSetting) =>
        BridgeEndpoint.TryParse(portSetting, out _) ? BridgeEndpoint.RetryInterval : RetryInterval;
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromMilliseconds(1500);

    /// <summary>Lines read while waiting for the pong; the board may print its boot banner or an earlier "ok" first.</summary>
    private const int MaxProbeLines = 6;

    private static readonly TimeSpan LoopTick = TimeSpan.FromSeconds(1);

    private readonly ISerialDisplayPort _port;
    private readonly IClock _clock;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _wake = new(0, int.MaxValue);
    private readonly CancellationTokenSource _stop = new();
    private readonly List<TaskCompletionSource> _suspendWaiters = [];
    private readonly Queue<object> _pendingEvents = new();

    // Shared with callers; guarded by _gate.
    private bool _enabled;
    private string _portSetting = AutoPort;
    private Func<DateTimeOffset, string>? _frame;
    private bool _frameDirty;
    private DisplayFeedState _state = DisplayFeedState.Off;
    private string? _connectedPort;
    private string? _probingPort;
    private IReadOnlyList<string> _busyPorts = [];
    private int _suspendDepth;

    private ISerialDisplayConnection? _connection;
    private string? _connectionSetting;
    private int _activeSteps;
    private long _attemptEpoch;
    private DateTimeOffset _nextAttempt = DateTimeOffset.MinValue;
    private DateTimeOffset? _lastSent;

    private Task? _loop;
    private bool _disposed;

    public DisplayFeed(ISerialDisplayPort port, IClock clock)
    {
        _port = port ?? throw new ArgumentNullException(nameof(port));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public DisplayFeedState State
    {
        get
        {
            lock (_gate)
            {
                return _state;
            }
        }
    }

    public event EventHandler<BusyPortsEventArgs>? BusyPortsChanged;

    public event EventHandler? ConnectAttemptCompleted;

    /// <summary>The port the display answered on, while <see cref="State"/> is <see cref="DisplayFeedState.Connected"/>.</summary>
    public string? ConnectedPort
    {
        get
        {
            lock (_gate)
            {
                return _connectedPort;
            }
        }
    }

    /// <summary>The port currently connected or being probed; null when idle.</summary>
    public string? ActivePort
    {
        get
        {
            lock (_gate)
            {
                return _connectedPort ?? _probingPort;
            }
        }
    }

    /// <summary>Ports that threw <see cref="UnauthorizedAccessException"/> on <c>Open</c> in the latest completed connect attempt.</summary>
    public IReadOnlyList<string> BusyPorts
    {
        get
        {
            lock (_gate)
            {
                return _busyPorts;
            }
        }
    }

    public bool IsSuspended
    {
        get
        {
            lock (_gate)
            {
                return _suspendDepth > 0;
            }
        }
    }

    /// <summary>
    /// Applies the Settings choice. <paramref name="portName"/> is a port such as "COM5" or <see cref="AutoPort"/>
    /// to try every port. A change of port drops the current connection and searches again straight away.
    /// </summary>
    public void Configure(bool enabled, string? portName)
    {
        var port = string.IsNullOrWhiteSpace(portName) ? AutoPort : portName.Trim();
        bool suspended;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (_enabled == enabled && string.Equals(_portSetting, port, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _enabled = enabled;
            _portSetting = port;
            _attemptEpoch++;
            _attemptEpoch++;
            _nextAttempt = DateTimeOffset.MinValue;
            suspended = _suspendDepth > 0;
            EnqueueBusyPortsChangedLocked([]);
        }

        if (!suspended)
        {
            Wake();
        }
    }

    /// <summary>Clears the retry wait and wakes the background loop without changing settings.</summary>
    public void RetryNow()
    {
        bool suspended;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _attemptEpoch++;
            _nextAttempt = DateTimeOffset.MinValue;
            suspended = _suspendDepth > 0;
        }

        if (!suspended)
        {
            Wake();
        }
    }

    /// <summary>
    /// Replaces the frame to send. <paramref name="frame"/> builds the JSON line for a given instant; it is called on
    /// every send, including heartbeats.
    /// </summary>
    public void Publish(Func<DateTimeOffset, string> frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        bool suspended;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _frame = frame;
            _frameDirty = true;
            suspended = _suspendDepth > 0;
        }

        if (!suspended)
        {
            Wake();
        }
    }

    /// <summary>
    /// Pauses sending and closes any open serial port, resolving once <see cref="State"/> is <see cref="DisplayFeedState.Off"/>.
    /// Nested calls increment a depth counter; each call must be paired with <see cref="Resume"/>.
    /// </summary>
    public Task SuspendAsync(CancellationToken cancellationToken = default)
    {
        TaskCompletionSource? waiter = null;
        lock (_gate)
        {
            _suspendDepth++;
            if (_disposed || (_state == DisplayFeedState.Off && _connection is null && _activeSteps == 0))
            {
                if (!_disposed)
                {
                    // Wake outside lock below
                }
                else
                {
                    return cancellationToken.IsCancellationRequested
                        ? Task.FromCanceled(cancellationToken)
                        : Task.CompletedTask;
                }
            }
            else
            {
                waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _suspendWaiters.Add(waiter);
            }
        }

        Wake();
        if (waiter is null)
        {
            return cancellationToken.IsCancellationRequested
                ? Task.FromCanceled(cancellationToken)
                : Task.CompletedTask;
        }

        if (!cancellationToken.CanBeCanceled)
        {
            return waiter.Task;
        }

        var registration = cancellationToken.Register(static state =>
        {
            var (feed, tcs, token) = ((DisplayFeed, TaskCompletionSource, CancellationToken))state!;
            lock (feed._gate)
            {
                feed._suspendWaiters.Remove(tcs);
            }

            tcs.TrySetCanceled(token);
        }, (this, waiter, cancellationToken));

        return AwaitSuspendWaiterAsync(waiter.Task, registration);
    }

    private static async Task AwaitSuspendWaiterAsync(Task task, CancellationTokenRegistration registration)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        finally
        {
            await registration.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Decrements the suspend depth and resumes searching/sending when depth reaches zero.
    /// </summary>
    public void Resume()
    {
        bool shouldWake = false;
        List<TaskCompletionSource>? waiters = null;
        lock (_gate)
        {
            if (_disposed || _suspendDepth == 0)
            {
                return;
            }

            _suspendDepth--;
            if (_suspendDepth == 0)
            {
                _nextAttempt = DateTimeOffset.MinValue;
                shouldWake = true;
                if (_suspendWaiters.Count > 0)
                {
                    waiters = [.. _suspendWaiters];
                    _suspendWaiters.Clear();
                }
            }
        }

        if (waiters is not null)
        {
            foreach (var waiter in waiters)
            {
                waiter.TrySetResult();
            }
        }

        if (shouldWake)
        {
            Wake();
        }
    }

    /// <summary>Starts the background loop. Calling it again does nothing.</summary>
    public void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _loop ??= Task.Run(() => RunAsync(_stop.Token));
        }
    }

    /// <summary>
    /// One pass of the loop: connect when needed, then send a frame if one is new or a heartbeat is due. Public so
    /// tests can drive the feed deterministically; production code calls <see cref="Start"/> instead.
    /// </summary>
    public void Step()
    {
        lock (_gate)
        {
            _activeSteps++;
        }

        try
        {
            StepCore();
        }
        finally
        {
            lock (_gate)
            {
                _activeSteps--;
            }
        }
    }

    private void StepCore()
    {
        bool enabled;
        bool suspended;
        string portSetting;
        Func<DateTimeOffset, string>? frame;
        bool dirty;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            enabled = _enabled;
            suspended = _suspendDepth > 0;
            portSetting = _portSetting;
            frame = _frame;
            dirty = _frameDirty;
        }

        DrainPendingEvents();

        if (suspended)
        {
            CloseConnection(DisplayFeedState.Off);
            DrainPendingEvents();
            CompleteSuspendWaiters();
            return;
        }

        var now = _clock.UtcNow;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            enabled = _enabled;
            suspended = _suspendDepth > 0;
            portSetting = _portSetting;
        }

        DrainPendingEvents();

        if (suspended)
        {
            CloseConnection(DisplayFeedState.Off);
            DrainPendingEvents();
            CompleteSuspendWaiters();
            return;
        }

        if (!enabled)
        {
            CloseConnection(DisplayFeedState.Off);
            DrainPendingEvents();
            return;
        }

        bool needsDisconnectForPortChange;
        bool needsConnect;
        lock (_gate)
        {
            needsDisconnectForPortChange = _connection is not null
                && !string.Equals(_connectionSetting, portSetting, StringComparison.OrdinalIgnoreCase);
            needsConnect = _connection is null;
        }

        if (needsDisconnectForPortChange)
        {
            CloseConnection(DisplayFeedState.Searching);
            DrainPendingEvents();
            needsConnect = true;
        }

        if (needsConnect)
        {
            DateTimeOffset nextAttempt;
            long attemptEpoch;
            lock (_gate)
            {
                nextAttempt = _nextAttempt;
                attemptEpoch = _attemptEpoch;
                _state = DisplayFeedState.Searching;
            }

            if (now < nextAttempt)
            {
                return;
            }

            var connection = TryConnect(portSetting, out var busyPorts);
            if (connection is null)
            {
                bool isSuspended;
                lock (_gate)
                {
                    if (_attemptEpoch == attemptEpoch)
                    {
                        _nextAttempt = now + RetryDelay(portSetting);
                    }

                    var stillValid = !_disposed
                        && _suspendDepth == 0
                        && _enabled
                        && string.Equals(_portSetting, portSetting, StringComparison.OrdinalIgnoreCase);

                    if (stillValid)
                    {
                        EnqueueBusyPortsChangedLocked(busyPorts);
                    }
                    else if (_suspendDepth > 0 || !_enabled || _disposed)
                    {
                        _state = DisplayFeedState.Off;
                        EnqueueBusyPortsChangedLocked([]);
                    }

                    EnqueueConnectAttemptCompletedLocked();
                    isSuspended = _suspendDepth > 0;
                }

                DrainPendingEvents();

                if (isSuspended)
                {
                    CompleteSuspendWaiters();
                }

                return;
            }

            bool rejected;
            lock (_gate)
            {
                rejected = _disposed || _suspendDepth > 0 || !_enabled;
                if (!rejected)
                {
                    _connection = connection;
                    _connectionSetting = portSetting;
                    _lastSent = null;
                    _state = DisplayFeedState.Connected;
                    _connectedPort = connection.PortName;
                }

                EnqueueBusyPortsChangedLocked([]);
                EnqueueConnectAttemptCompletedLocked();
            }

            DrainPendingEvents();

            if (rejected)
            {
                SafeDispose(connection);
                CloseConnection(DisplayFeedState.Off);
                DrainPendingEvents();
                CompleteSuspendWaiters();
                return;
            }
        }

        if (frame is null)
        {
            return;
        }

        if (!dirty && _lastSent is DateTimeOffset last && now - last < HeartbeatInterval)
        {
            return;
        }

        string line;
        try
        {
            line = frame(now);
        }
        catch (Exception)
        {
            // A frame that cannot be built is skipped; the connection itself is fine.
            return;
        }

        ISerialDisplayConnection? conn;
        lock (_gate)
        {
            if (_disposed || _suspendDepth > 0)
            {
                return;
            }

            conn = _connection;
        }

        if (conn is null)
        {
            return;
        }

        try
        {
            conn.WriteLine(line);
            _lastSent = now;
            lock (_gate)
            {
                if (ReferenceEquals(_frame, frame))
                {
                    _frameDirty = false;
                }
            }
        }
        catch (Exception)
        {
            // Cable pulled, port taken or driver gone: drop it and look again later.
            CloseConnection(DisplayFeedState.Searching);
            DrainPendingEvents();
            lock (_gate)
            {
                _nextAttempt = now + RetryDelay(portSetting);
            }
        }
    }

    private ISerialDisplayConnection? TryConnect(string portSetting, out IReadOnlyList<string> busyPorts)
    {
        IReadOnlyList<string> candidates;
        if (string.Equals(portSetting, AutoPort, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                candidates = _port.GetPortNames();
            }
            catch (Exception)
            {
                busyPorts = [];
                return null;
            }
        }
        else
        {
            candidates = [portSetting];
        }

        List<string>? busy = null;
        foreach (var name in candidates)
        {
            lock (_gate)
            {
                if (_disposed || _suspendDepth > 0)
                {
                    busyPorts = [];
                    return null;
                }

                _probingPort = name;
            }

            ISerialDisplayConnection? connection = null;
            try
            {
                try
                {
                    connection = _port.Open(name);
                }
                catch (UnauthorizedAccessException)
                {
                    busy ??= [];
                    if (!busy.Contains(name, StringComparer.OrdinalIgnoreCase))
                    {
                        busy.Add(name);
                    }

                    continue;
                }

                connection.WriteLine(PingLine);
                for (var i = 0; i < MaxProbeLines; i++)
                {
                    var reply = connection.ReadLine(ProbeTimeout);
                    if (reply is null)
                    {
                        break;
                    }

                    if (string.Equals(reply.Trim(), ExpectedPong, StringComparison.Ordinal))
                    {
                        busyPorts = [];
                        return connection;
                    }
                }
            }
            catch (Exception)
            {
                // Missing, busy or unrelated device: try the next one.
            }
            finally
            {
                lock (_gate)
                {
                    _probingPort = null;
                }
            }

            SafeDispose(connection);
        }

        busyPorts = busy is { Count: > 0 } ? busy.ToArray() : [];
        return null;
    }

    private void CloseConnection(DisplayFeedState state)
    {
        ISerialDisplayConnection? conn;
        lock (_gate)
        {
            conn = _connection;
            _connection = null;
            _connectionSetting = null;
            _state = state;
            _connectedPort = null;
            EnqueueBusyPortsChangedLocked([]);
        }

        SafeDispose(conn);
    }

    private void EnqueueBusyPortsChangedLocked(IReadOnlyList<string> next)
    {
        var changed = SetBusyPortsLocked(next);
        if (changed is not null)
        {
            _pendingEvents.Enqueue(changed);
        }
    }

    private void EnqueueConnectAttemptCompletedLocked()
    {
        _pendingEvents.Enqueue(EventArgs.Empty);
    }

    private bool _draining;

    private void DrainPendingEvents()
    {
        lock (_gate)
        {
            if (_draining)
            {
                return;
            }

            _draining = true;
        }

        var ownsDrain = true;
        try
        {
            while (true)
            {
                List<object>? pending = null;
                lock (_gate)
                {
                    if (_pendingEvents.Count == 0)
                    {
                        _draining = false;
                        ownsDrain = false;
                        return;
                    }

                    pending = [.. _pendingEvents];
                    _pendingEvents.Clear();
                }

                foreach (var item in pending)
                {
                    switch (item)
                    {
                        case IReadOnlyList<string> busyPorts:
                            RaiseBusyPortsChanged(busyPorts);
                            break;
                        case EventArgs:
                            RaiseConnectAttemptCompleted();
                            break;
                    }
                }
            }
        }
        finally
        {
            if (ownsDrain)
            {
                lock (_gate)
                {
                    _draining = false;
                }
            }
        }
    }

    private IReadOnlyList<string>? SetBusyPortsLocked(IReadOnlyList<string> next)
    {
        if (ArePortSetsEqual(_busyPorts, next))
        {
            return null;
        }

        _busyPorts = next;
        return next;
    }

    private static bool ArePortSetsEqual(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (a.Count == 0 && b.Count == 0)
        {
            return true;
        }

        var setA = new HashSet<string>(a, StringComparer.OrdinalIgnoreCase);
        var setB = new HashSet<string>(b, StringComparer.OrdinalIgnoreCase);
        return setA.SetEquals(setB);
    }

    private void RaiseBusyPortsChanged(IReadOnlyList<string> ports)
    {
        var handler = BusyPortsChanged;
        if (handler is null)
        {
            return;
        }

        foreach (EventHandler<BusyPortsEventArgs> subscriber in handler.GetInvocationList())
        {
            try
            {
                subscriber(this, new BusyPortsEventArgs(ports));
            }
            catch (Exception)
            {
                // Swallow subscriber exceptions so the feed loop never dies.
            }
        }
    }

    private void RaiseConnectAttemptCompleted()
    {
        var handler = ConnectAttemptCompleted;
        if (handler is null)
        {
            return;
        }

        foreach (EventHandler subscriber in handler.GetInvocationList())
        {
            try
            {
                subscriber(this, EventArgs.Empty);
            }
            catch (Exception)
            {
                // Swallow subscriber exceptions so the feed loop never dies.
            }
        }
    }

    private void CompleteSuspendWaiters()
    {
        List<TaskCompletionSource>? waiters = null;
        lock (_gate)
        {
            if ((_disposed || _connection is null) && _suspendWaiters.Count > 0)
            {
                waiters = [.. _suspendWaiters];
                _suspendWaiters.Clear();
            }
        }

        if (waiters is not null)
        {
            foreach (var waiter in waiters)
            {
                waiter.TrySetResult();
            }
        }
    }

    private static void SafeDispose(IDisposable? disposable)
    {
        try
        {
            disposable?.Dispose();
        }
        catch (Exception)
        {
            // Closing a port whose device vanished can throw; nothing else to do.
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                Step();
            }
            catch (Exception)
            {
                // The loop must outlive any single failure.
            }

            try
            {
                await _wake.WaitAsync(LoopTick, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (ObjectDisposedException)
        {
            // Disposed while a caller was still publishing.
        }
    }

    public void Dispose()
    {
        Task? loop;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            loop = _loop;
        }

        _stop.Cancel();
        try
        {
            loop?.Wait(TimeSpan.FromSeconds(3));
        }
        catch (Exception)
        {
            // Shutting down regardless.
        }

        CloseConnection(DisplayFeedState.Off);
        DrainPendingEvents();
        CompleteSuspendWaiters();
        _stop.Dispose();
        _wake.Dispose();
    }
}
