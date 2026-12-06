using System.Net;
using System.Net.Sockets;
using System.Text;
using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Settings;
using AIMonitorMini.Infrastructure.Display;
using AIMonitorMini.Infrastructure.Settings;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P8;

/// <summary>R-MINI-011: TCP to a synthetic bridge on 127.0.0.1 (a TcpListener in the test). No COM port is opened.</summary>
public sealed class BridgeConnectionSpecTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly ThrowingSerial _serial = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aimm-p8-" + Guid.NewGuid().ToString("N"));

    public BridgeConnectionSpecTests() => _listener.Start();

    private int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public void Dispose()
    {
        _listener.Stop();
        _listener.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { /* best effort */ }
    }

    [Fact]
    public void Ping_goes_out_as_a_utf8_line_and_the_pong_line_comes_back_without_CR()
    {
        using var connection = new DisplayConnectionPort(_serial).Open(BridgeEndpoint.PortName(Port));
        using var server = _listener.AcceptTcpClient();
        var stream = server.GetStream();

        connection.WriteLine("ping");
        Assert.Equal("ping\n", ReadExactly(stream, 5));
        stream.Write("pong aimonitor-cyd 1\r\n"u8);

        Assert.Equal("pong aimonitor-cyd 1", connection.ReadLine(Wait));
        Assert.Equal("tcp:" + Port, connection.PortName);
        Assert.Empty(_serial.Opened);
    }

    [Fact]
    public void Replies_split_across_packets_and_several_in_one_packet_are_cut_at_newline()
    {
        using var connection = new DisplayConnectionPort(_serial).Open(BridgeEndpoint.PortName(Port));
        using var server = _listener.AcceptTcpClient();
        var stream = server.GetStream();

        stream.Write("po"u8);
        stream.Flush();
        Thread.Sleep(50);
        stream.Write("ng aimonitor-cyd 1\r\nok\r\nerr bad\n"u8);

        Assert.Equal("pong aimonitor-cyd 1", connection.ReadLine(Wait));
        Assert.Equal("ok", connection.ReadLine(Wait));
        Assert.Equal("err bad", connection.ReadLine(Wait));
    }

    [Fact]
    public void Utf8_text_survives_both_ways()
    {
        using var connection = new DisplayConnectionPort(_serial).Open(BridgeEndpoint.PortName(Port));
        using var server = _listener.AcceptTcpClient();
        var stream = server.GetStream();
        var line = "{\"n\":\"โควตา\"}";

        connection.WriteLine(line);
        var expected = Encoding.UTF8.GetBytes(line + "\n");
        Assert.Equal(line + "\n", ReadExactly(stream, expected.Length));
        stream.Write(Encoding.UTF8.GetBytes("ไทย\r\n"));
        Assert.Equal("ไทย", connection.ReadLine(Wait));
    }

    [Fact]
    public void Silence_returns_null_after_the_timeout()
    {
        using var connection = new DisplayConnectionPort(_serial).Open(BridgeEndpoint.PortName(Port));
        using var server = _listener.AcceptTcpClient();

        Assert.Null(connection.ReadLine(TimeSpan.FromMilliseconds(200)));
    }

    [Fact]
    public void Unread_replies_are_dropped_before_the_next_line_like_serial()
    {
        using var connection = new DisplayConnectionPort(_serial).Open(BridgeEndpoint.PortName(Port));
        using var server = _listener.AcceptTcpClient();
        var stream = server.GetStream();
        stream.Write("ok\r\nok\r\n"u8);
        Thread.Sleep(100);

        connection.WriteLine("ping");
        Assert.Equal("ping\n", ReadExactly(stream, 5));
        stream.Write("pong aimonitor-cyd 1\r\n"u8);

        Assert.Equal("pong aimonitor-cyd 1", connection.ReadLine(Wait));
    }

    [Fact]
    public void A_closed_bridge_makes_the_next_read_or_write_throw()
    {
        var connection = new DisplayConnectionPort(_serial).Open(BridgeEndpoint.PortName(Port));
        using (var server = _listener.AcceptTcpClient())
        {
            server.Client.Shutdown(SocketShutdown.Both);
        }

        Thread.Sleep(100);
        Assert.ThrowsAny<IOException>(() => connection.ReadLine(Wait));
        Assert.ThrowsAny<Exception>(() => connection.WriteLine("ping"));
        connection.Dispose();
    }

    [Fact]
    public void Nothing_listening_throws_and_never_falls_back_to_serial()
    {
        var port = Port;
        _listener.Stop();

        Assert.ThrowsAny<Exception>(() => new DisplayConnectionPort(_serial).Open(BridgeEndpoint.PortName(port)));
        Assert.Empty(_serial.Opened);
    }

    [Fact]
    public void Serial_names_still_go_to_the_serial_port_and_the_bridge_is_never_listed()
    {
        var port = new DisplayConnectionPort(_serial);

        Assert.Equal(["COM3"], port.GetPortNames());
        Assert.Throws<IOException>(() => port.Open("COM3"));
        Assert.Equal(["COM3"], _serial.Opened);
    }

    [Fact]
    public void Connection_mode_and_bridge_port_survive_save_and_load()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "settings.json");
        new JsonSettingsStore(file).Save(new MiniSettings { DisplayConnection = MiniSettings.DisplayConnectionBridge, BridgePort = 7790, DisplayPort = "COM7" });

        var loaded = new JsonSettingsStore(file).Load();

        Assert.True(loaded.UsesBridge());
        Assert.Equal(7790, loaded.BridgePort);
        Assert.Equal("COM7", loaded.DisplayPort);
        var json = File.ReadAllText(file);
        Assert.DoesNotContain("feedPort", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("usesBridge", json, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("{\"displayPort\":\"COM5\"}", "com", 7782)]
    [InlineData("{\"displayConnection\":\"bridge\",\"bridgePort\":0}", "bridge", 7782)]
    [InlineData("{\"displayConnection\":\"bridge\",\"bridgePort\":70000}", "bridge", 7782)]
    [InlineData("{\"displayConnection\":\"bridge\",\"bridgePort\":\"7790\"}", "bridge", 7782)]
    [InlineData("{\"displayConnection\":\"socket\",\"bridgePort\":7790}", "com", 7790)]
    public void Old_or_bad_files_load_safely(string json, string mode, int port)
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "settings.json");
        File.WriteAllText(file, json);

        var loaded = new JsonSettingsStore(file).Load();

        Assert.Equal(mode, loaded.DisplayConnection);
        Assert.Equal(port, loaded.BridgePort);
    }

    private static string ReadExactly(NetworkStream stream, int count)
    {
        stream.ReadTimeout = (int)Wait.TotalMilliseconds;
        var buffer = new byte[count];
        stream.ReadExactly(buffer);
        return Encoding.UTF8.GetString(buffer);
    }

    private sealed class ThrowingSerial : ISerialDisplayPort
    {
        public List<string> Opened { get; } = [];

        public IReadOnlyList<string> GetPortNames() => ["COM3"];

        public ISerialDisplayConnection Open(string portName)
        {
            Opened.Add(portName);
            throw new IOException("synthetic: no serial port in tests");
        }
    }
}
