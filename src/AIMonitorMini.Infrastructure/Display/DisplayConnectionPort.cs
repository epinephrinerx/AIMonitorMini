using System.Net;
using System.Net.Sockets;
using System.Text;
using AIMonitorMini.Application.Display;

namespace AIMonitorMini.Infrastructure.Display;

/// <summary>
/// Serial ports plus the CenterMonitor Bridge (R-MINI-011): a port named "tcp:&lt;port&gt;" opens a TCP connection to
/// 127.0.0.1 only; every other name goes to <see cref="SerialPortDisplayPort"/>. The bridge is never listed by
/// <see cref="GetPortNames"/>, so Auto and the port scans stay serial-only.
/// </summary>
public sealed class DisplayConnectionPort(ISerialDisplayPort serial) : ISerialDisplayPort
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(1);

    private readonly ISerialDisplayPort _serial = serial ?? throw new ArgumentNullException(nameof(serial));

    public DisplayConnectionPort()
        : this(new SerialPortDisplayPort())
    {
    }

    public IReadOnlyList<string> GetPortNames() => _serial.GetPortNames();

    public ISerialDisplayConnection Open(string portName) =>
        BridgeEndpoint.TryParse(portName, out var port) ? OpenBridge(portName, port) : _serial.Open(portName);

    private static ISerialDisplayConnection OpenBridge(string portName, int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            using var timeout = new CancellationTokenSource(ConnectTimeout);
            socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), timeout.Token).AsTask().GetAwaiter().GetResult();
            socket.SendTimeout = (int)WriteTimeout.TotalMilliseconds;
            return new BridgeConnection(portName, socket);
        }
        catch (OperationCanceledException ex)
        {
            socket.Dispose();
            throw new IOException($"CenterMonitor Bridge did not accept a connection on 127.0.0.1:{port}.", ex);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>One TCP connection to the bridge: UTF-8 lines ending in "\n", replies read from the same socket.</summary>
    internal sealed class BridgeConnection(string portName, Socket socket) : ISerialDisplayConnection
    {
        private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);
        private readonly List<byte> _pending = [];
        private readonly byte[] _buffer = new byte[1024];

        public string PortName { get; } = portName;

        public void WriteLine(string line)
        {
            // Like the serial port: replies nobody waited for ("ok" after frames) are dropped before the next line.
            DiscardInput();
            socket.Send(Utf8.GetBytes(line + "\n"));
        }

        public string? ReadLine(TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                if (TryTakeLine(out var line))
                {
                    return line;
                }

                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero || !socket.Poll((int)Math.Max(1, remaining.TotalMicroseconds), SelectMode.SelectRead))
                {
                    return null;
                }

                var read = socket.Receive(_buffer);
                if (read == 0)
                {
                    throw new IOException("CenterMonitor Bridge closed the connection.");
                }

                _pending.AddRange(_buffer.AsSpan(0, read));
            }
        }

        public void Dispose()
        {
            try
            {
                socket.Shutdown(SocketShutdown.Both);
            }
            catch (Exception)
            {
                // Already closed by the bridge.
            }

            socket.Dispose();
        }

        private void DiscardInput()
        {
            _pending.Clear();
            while (socket.Poll(0, SelectMode.SelectRead))
            {
                if (socket.Available == 0)
                {
                    throw new IOException("CenterMonitor Bridge closed the connection.");
                }

                _ = socket.Receive(_buffer);
            }
        }

        private bool TryTakeLine(out string line)
        {
            var end = _pending.IndexOf((byte)'\n');
            if (end < 0)
            {
                line = "";
                return false;
            }

            line = Utf8.GetString(_pending.GetRange(0, end).ToArray()).TrimEnd('\r');
            _pending.RemoveRange(0, end + 1);
            return true;
        }
    }
}
