using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Time;

namespace AIMonitorMini.Application.Tests.Spec;

/// <summary>Settable clock for spec tests; never reads the wall clock.</summary>
internal sealed class SpecFakeClock(DateTimeOffset utcNow) : IClock
{
    private long _ticks = utcNow.UtcTicks;

    public DateTimeOffset UtcNow
    {
        get => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);
        set => Interlocked.Exchange(ref _ticks, value.UtcTicks);
    }
}

/// <summary>Clock that runs a callback on its first read (used to inject a call in the middle of Step()).</summary>
internal sealed class SpecHookClock(DateTimeOffset utcNow) : IClock
{
    private int _reads;

    public Action? OnFirstRead { get; set; }

    public DateTimeOffset UtcNow
    {
        get
        {
            if (Interlocked.Increment(ref _reads) == 1)
            {
                OnFirstRead?.Invoke();
            }

            return utcNow;
        }
    }
}

/// <summary>
/// Scripted, thread-safe serial port for spec tests. Each port has a device that answers <c>ping</c> with the
/// configured reply lines. Everything written is recorded per device, as are the read timeouts requested.
/// </summary>
internal sealed class SpecFakePort : ISerialDisplayPort
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Device> _devices = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _opened = [];

    /// <summary>Port names passed to Open, in order.</summary>
    public List<string> Opened
    {
        get
        {
            lock (_gate)
            {
                return [.. _opened];
            }
        }
    }

    /// <summary>Set while a read should block (simulates a device that is slow to answer).</summary>
    public ManualResetEventSlim? ReadGate { get; set; }

    /// <summary>Signalled when any read starts waiting on <see cref="ReadGate"/>.</summary>
    public ManualResetEventSlim ReadEntered { get; } = new(false);

    public Device Add(string portName, params string[] replies)
    {
        lock (_gate)
        {
            var device = new Device(this, portName, replies);
            _devices[portName] = device;
            return device;
        }
    }

    public IReadOnlyList<string> GetPortNames()
    {
        lock (_gate)
        {
            return _devices.Keys.ToList();
        }
    }

    public ISerialDisplayConnection Open(string portName)
    {
        lock (_gate)
        {
            _opened.Add(portName);
            if (!_devices.TryGetValue(portName, out var device))
            {
                throw new IOException($"The port '{portName}' does not exist.");
            }

            var connection = new Connection(device);
            device.Connections.Add(connection);
            return connection;
        }
    }

    internal sealed class Device(SpecFakePort owner, string portName, IReadOnlyList<string> replies)
    {
        public SpecFakePort Owner { get; } = owner;

        public string PortName { get; } = portName;

        public IReadOnlyList<string> Replies { get; } = replies;

        internal List<Connection> Connections { get; } = [];

        internal List<string> WrittenLines { get; } = [];

        internal List<TimeSpan> Timeouts { get; } = [];

        /// <summary>Every line written over all connections, handshake included.</summary>
        public List<string> Written
        {
            get
            {
                lock (Owner._gate)
                {
                    return [.. WrittenLines];
                }
            }
        }

        /// <summary>Frames only: lines written other than the handshake ping.</summary>
        public List<string> Frames => Written.Where(static l => l != DisplayFeed.PingLine).ToList();

        /// <summary>Timeouts passed to every ReadLine call.</summary>
        public List<TimeSpan> ReadTimeouts
        {
            get
            {
                lock (Owner._gate)
                {
                    return [.. Timeouts];
                }
            }
        }

        public int ConnectionsOpened
        {
            get
            {
                lock (Owner._gate)
                {
                    return Connections.Count;
                }
            }
        }

        public int OpenConnections
        {
            get
            {
                lock (Owner._gate)
                {
                    return Connections.Count(static c => !c.Disposed);
                }
            }
        }

        public int Disposals
        {
            get
            {
                lock (Owner._gate)
                {
                    return Connections.Count(static c => c.Disposed);
                }
            }
        }
    }

    internal sealed class Connection(Device device) : ISerialDisplayConnection
    {
        private readonly Queue<string> _pending = new();

        public bool Disposed { get; private set; }

        public string PortName => device.PortName;

        public void WriteLine(string line)
        {
            lock (device.Owner._gate)
            {
                ObjectDisposedException.ThrowIf(Disposed, this);
                device.WrittenLines.Add(line);
                if (line == DisplayFeed.PingLine)
                {
                    foreach (var reply in device.Replies)
                    {
                        _pending.Enqueue(reply);
                    }
                }
            }
        }

        public string? ReadLine(TimeSpan timeout)
        {
            lock (device.Owner._gate)
            {
                device.Timeouts.Add(timeout);
            }

            var gate = device.Owner.ReadGate;
            if (gate is not null)
            {
                device.Owner.ReadEntered.Set();
                gate.Wait(TimeSpan.FromSeconds(10));
            }

            lock (device.Owner._gate)
            {
                return _pending.Count > 0 ? _pending.Dequeue() : null;
            }
        }

        public void Dispose()
        {
            lock (device.Owner._gate)
            {
                Disposed = true;
            }
        }
    }
}
