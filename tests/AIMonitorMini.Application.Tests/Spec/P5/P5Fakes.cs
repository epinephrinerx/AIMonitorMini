using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Flashing;

namespace AIMonitorMini.Application.Tests.Spec.P5;

/// <summary>Behaviour of one scripted serial port for the P5 tests.</summary>
public enum P5Mode
{
    /// <summary>Open succeeds, device answers the ping with the expected pong.</summary>
    Pong,

    /// <summary>Open succeeds, device answers with something else.</summary>
    WrongReply,

    /// <summary>Open succeeds, device stays silent.</summary>
    Silent,

    /// <summary>Open throws UnauthorizedAccessException (port held by another program).</summary>
    Unauthorized,

    /// <summary>Open throws IOException (port missing / driver error).</summary>
    IoError,

    /// <summary>Open throws InvalidOperationException (any other exception).</summary>
    OtherError,
}

/// <summary>Scripted serial port. Never touches a real COM port. Thread-safe.</summary>
internal sealed class P5FakePort : ISerialDisplayPort
{
    private readonly object _gate = new();
    private readonly List<string> _names = [];
    private readonly Dictionary<string, P5Mode> _modes = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _opened = [];
    private readonly List<Connection> _connections = [];

    /// <summary>Set to make GetPortNames throw.</summary>
    public Exception? GetPortNamesThrows { get; set; }

    /// <summary>Called inside ReadLine with the connection's port name (lets a test observe the feed mid-probe).</summary>
    public Action<string>? OnRead { get; set; }

    public P5FakePort Add(string name, P5Mode mode)
    {
        lock (_gate)
        {
            _names.Add(name);
            _modes[name] = mode;
        }

        return this;
    }

    public void SetMode(string name, P5Mode mode)
    {
        lock (_gate)
        {
            _modes[name] = mode;
        }
    }

    /// <summary>Replaces the list returned by GetPortNames (order and spelling as given).</summary>
    public void SetNames(params string[] names)
    {
        lock (_gate)
        {
            _names.Clear();
            _names.AddRange(names);
            foreach (var n in names)
            {
                _modes.TryAdd(n, P5Mode.IoError);
            }
        }
    }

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

    public int OpenCount(string name)
    {
        lock (_gate)
        {
            return _opened.Count(o => string.Equals(o, name, StringComparison.OrdinalIgnoreCase));
        }
    }

    public int Created
    {
        get
        {
            lock (_gate)
            {
                return _connections.Count;
            }
        }
    }

    public int Disposed
    {
        get
        {
            lock (_gate)
            {
                return _connections.Count(c => c.IsDisposed);
            }
        }
    }

    public List<string> Written
    {
        get
        {
            lock (_gate)
            {
                return _connections.SelectMany(c => c.Lines).ToList();
            }
        }
    }

    public IReadOnlyList<string> GetPortNames()
    {
        lock (_gate)
        {
            if (GetPortNamesThrows is { } ex)
            {
                throw ex;
            }

            return [.. _names];
        }
    }

    public ISerialDisplayConnection Open(string portName)
    {
        lock (_gate)
        {
            _opened.Add(portName);
            var mode = _modes.TryGetValue(portName, out var m) ? m : P5Mode.IoError;
            switch (mode)
            {
                case P5Mode.Unauthorized:
                    throw new UnauthorizedAccessException("Access to the port is denied.");
                case P5Mode.IoError:
                    throw new IOException("The port does not exist.");
                case P5Mode.OtherError:
                    throw new InvalidOperationException("driver error");
            }

            var c = new Connection(this, portName, mode);
            _connections.Add(c);
            return c;
        }
    }

    private sealed class Connection(P5FakePort owner, string portName, P5Mode mode) : ISerialDisplayConnection
    {
        private bool _pinged;

        public bool IsDisposed { get; private set; }

        public List<string> Lines { get; } = [];

        public string PortName => portName;

        public void WriteLine(string line)
        {
            lock (owner._gate)
            {
                Lines.Add(line);
                if (line == "ping")
                {
                    _pinged = true;
                }
            }
        }

        public string? ReadLine(TimeSpan timeout)
        {
            owner.OnRead?.Invoke(portName);
            lock (owner._gate)
            {
                if (!_pinged)
                {
                    return null;
                }

                _pinged = false;
                return mode switch
                {
                    P5Mode.Pong => "pong aimonitor-cyd 1",
                    P5Mode.WrongReply => "hello world",
                    _ => null,
                };
            }
        }

        public void Dispose()
        {
            lock (owner._gate)
            {
                IsDisposed = true;
            }
        }
    }
}

internal sealed class P5FakeFinder(params BoardPort[] ports) : IBoardPortFinder
{
    public Exception? Throws { get; set; }

    public IReadOnlyList<BoardPort> FindPorts() => Throws is { } ex ? throw ex : ports;
}
