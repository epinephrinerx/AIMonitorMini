using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Time;

namespace AIMonitorMini.Application.Tests.Spec;

/// <summary>Settable clock for spec tests; never reads the wall clock.</summary>
internal sealed class SpecFakeClock(DateTimeOffset utcNow) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = utcNow;
}

/// <summary>
/// Scripted serial port for spec tests. Each port has a device that answers <c>ping</c> with the configured reply
/// lines. Everything written is recorded per device.
/// </summary>
internal sealed class SpecFakePort : ISerialDisplayPort
{
    private readonly Dictionary<string, Device> _devices = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Opened { get; } = [];

    public Device Add(string portName, params string[] replies)
    {
        var device = new Device(portName, replies);
        _devices[portName] = device;
        return device;
    }

    public IReadOnlyList<string> GetPortNames() => _devices.Keys.ToList();

    public ISerialDisplayConnection Open(string portName)
    {
        Opened.Add(portName);
        if (!_devices.TryGetValue(portName, out var device))
        {
            throw new IOException($"The port '{portName}' does not exist.");
        }

        var connection = new Connection(device);
        device.Connections.Add(connection);
        return connection;
    }

    internal sealed class Device(string portName, IReadOnlyList<string> replies)
    {
        public string PortName { get; } = portName;

        public IReadOnlyList<string> Replies { get; } = replies;

        public List<Connection> Connections { get; } = [];

        /// <summary>Every line written over all connections, handshake included.</summary>
        public List<string> Written { get; } = [];

        /// <summary>Frames only: lines written other than the handshake ping.</summary>
        public List<string> Frames => Written.Where(static l => l != DisplayFeed.PingLine).ToList();

        public int OpenConnections => Connections.Count(static c => !c.Disposed);

        public int Disposals => Connections.Count(static c => c.Disposed);
    }

    internal sealed class Connection(Device device) : ISerialDisplayConnection
    {
        private readonly Queue<string> _pending = new();

        public bool Disposed { get; private set; }

        public string PortName => device.PortName;

        public void WriteLine(string line)
        {
            ObjectDisposedException.ThrowIf(Disposed, this);
            device.Written.Add(line);
            if (line == DisplayFeed.PingLine)
            {
                foreach (var reply in device.Replies)
                {
                    _pending.Enqueue(reply);
                }
            }
        }

        public string? ReadLine(TimeSpan timeout) => _pending.Count > 0 ? _pending.Dequeue() : null;

        public void Dispose() => Disposed = true;
    }
}
