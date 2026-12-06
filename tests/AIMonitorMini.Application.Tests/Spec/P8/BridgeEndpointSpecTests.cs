using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Settings;

namespace AIMonitorMini.Application.Tests.Spec.P8;

/// <summary>R-MINI-011: the CenterMonitor Bridge seen as the feed port "tcp:&lt;port&gt;".</summary>
public sealed class BridgeEndpointSpecTests
{
    [Theory]
    [InlineData("tcp:7782", 7782)]
    [InlineData("TCP:1", 1)]
    [InlineData("tcp:65535", 65535)]
    public void TryParse_accepts_tcp_and_a_valid_port(string name, int expected)
    {
        Assert.True(BridgeEndpoint.TryParse(name, out var port));
        Assert.Equal(expected, port);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("COM7")]
    [InlineData("auto")]
    [InlineData("tcp:")]
    [InlineData("tcp:0")]
    [InlineData("tcp:65536")]
    [InlineData("tcp:123456")]
    [InlineData("tcp:-1")]
    [InlineData("tcp: 7782")]
    [InlineData("tcp:77a2")]
    [InlineData("tcp:localhost:7782")]
    public void TryParse_rejects_anything_else(string? name) => Assert.False(BridgeEndpoint.TryParse(name, out _));

    [Theory]
    [InlineData("7782", 7782)]
    [InlineData(" 7781 ", 7781)]
    [InlineData("65535", 65535)]
    [InlineData("1", 1)]
    public void ParsePortText_accepts_a_typed_port(string text, int expected) => Assert.Equal(expected, BridgeEndpoint.ParsePortText(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("-5")]
    [InlineData("+5")]
    [InlineData("7 782")]
    [InlineData("abc")]
    public void ParsePortText_rejects_bad_input(string? text) => Assert.Null(BridgeEndpoint.ParsePortText(text));

    [Fact]
    public void PortName_and_DisplayName()
    {
        Assert.Equal("tcp:7782", BridgeEndpoint.PortName(7782));
        Assert.Throws<ArgumentOutOfRangeException>(() => BridgeEndpoint.PortName(0));
        Assert.Equal("CenterMonitor Bridge (127.0.0.1:7782)", BridgeEndpoint.DisplayName("tcp:7782"));
        Assert.Equal("COM7", BridgeEndpoint.DisplayName("COM7"));
        Assert.Equal("", BridgeEndpoint.DisplayName(null));
    }

    [Fact]
    public void The_bridge_is_retried_every_3_seconds_and_serial_keeps_15()
    {
        Assert.Equal(TimeSpan.FromSeconds(3), DisplayFeed.RetryDelay("tcp:7782"));
        Assert.InRange(BridgeEndpoint.RetryInterval, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5));
        Assert.Equal(DisplayFeed.RetryInterval, DisplayFeed.RetryDelay("COM7"));
        Assert.Equal(DisplayFeed.RetryInterval, DisplayFeed.RetryDelay("auto"));
    }

    [Fact]
    public void Settings_default_to_COM_direct_and_bridge_port_7782()
    {
        var settings = new MiniSettings();

        Assert.Equal(MiniSettings.DisplayConnectionCom, settings.DisplayConnection);
        Assert.Equal(7782, settings.BridgePort);
        Assert.False(settings.UsesBridge());
        Assert.Equal("auto", settings.FeedPort());
    }

    [Fact]
    public void Bridge_mode_feeds_the_tcp_port_and_keeps_the_COM_choice()
    {
        var settings = new MiniSettings { DisplayPort = "COM7", DisplayConnection = MiniSettings.DisplayConnectionBridge, BridgePort = 7790 }.Normalize();

        Assert.True(settings.UsesBridge());
        Assert.Equal("tcp:7790", settings.FeedPort());
        Assert.Equal("COM7", settings.DisplayPort);
        Assert.Equal("COM7", (settings with { DisplayConnection = MiniSettings.DisplayConnectionCom }).FeedPort());
    }

    [Theory]
    [InlineData("tcp", 7782, "com", 7782)]
    [InlineData("BRIDGE", 7782, "com", 7782)]
    [InlineData("", 7782, "com", 7782)]
    [InlineData("bridge", 0, "bridge", 7782)]
    [InlineData("bridge", 70000, "bridge", 7782)]
    [InlineData("bridge", 7781, "bridge", 7781)]
    public void Normalize_repairs_unknown_modes_and_ports(string mode, int port, string expectedMode, int expectedPort)
    {
        var settings = new MiniSettings { DisplayConnection = mode, BridgePort = port }.Normalize();

        Assert.Equal(expectedMode, settings.DisplayConnection);
        Assert.Equal(expectedPort, settings.BridgePort);
    }
}
