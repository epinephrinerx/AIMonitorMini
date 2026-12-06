using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Tests.Spec.P5;

namespace AIMonitorMini.Application.Tests.Spec.P8;

/// <summary>R-MINI-010: scan the ports at startup and on "Refresh port list". Synthetic ports only.</summary>
public sealed class DisplayPortScannerSpecTests
{
    private readonly P5FakePort _port = new();

    [Fact]
    public void Lists_the_ports_sorted_without_blanks_or_duplicates_and_finds_the_display()
    {
        _port.Add("COM7", P5Mode.Pong).Add("COM3", P5Mode.Silent).Add("com3", P5Mode.Silent).Add(" ", P5Mode.IoError);

        var result = new DisplayPortScanner(_port).Scan([]);

        Assert.Equal(["COM3", "COM7"], result.Ports);
        Assert.Equal("COM7", result.DisplayPort);
    }

    [Fact]
    public void Excluded_and_unopenable_ports_are_skipped_and_no_display_gives_null()
    {
        _port.Add("COM3", P5Mode.Pong).Add("COM4", P5Mode.Unauthorized).Add("COM5", P5Mode.WrongReply);

        var result = new DisplayPortScanner(_port).Scan(["com3"]);

        Assert.Null(result.DisplayPort);
        Assert.DoesNotContain("COM3", _port.Opened, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(["COM3", "COM4", "COM5"], result.Ports);
    }

    [Fact]
    public void Never_throws_when_listing_ports_fails()
    {
        _port.GetPortNamesThrows = new IOException("synthetic");

        var result = new DisplayPortScanner(_port).Scan([]);

        Assert.Empty(result.Ports);
        Assert.Null(result.DisplayPort);
    }

    [Theory]
    [InlineData("COM5", "COM7", "COM7")] // fixed port moved: switch
    [InlineData("COM7", "com7", null)] // same port, any case: keep
    [InlineData("auto", "COM7", null)] // Auto is never changed
    [InlineData("AUTO", "COM7", null)]
    [InlineData("COM5", null, null)] // nothing found: keep
    [InlineData("COM5", " ", null)]
    [InlineData(null, "COM7", null)]
    public void PortToSwitchTo_only_replaces_a_fixed_port_that_differs(string? configured, string? found, string? expected) =>
        Assert.Equal(expected, DisplayPortScanner.PortToSwitchTo(configured, found));

    [Theory]
    [InlineData("COM7", "COM7", "COM7 (display)")]
    [InlineData("COM7", "com7", "COM7 (display)")]
    [InlineData("COM3", "COM7", "COM3")]
    [InlineData("COM3", null, "COM3")]
    public void PortLabel_marks_only_the_display_port(string port, string? display, string expected) =>
        Assert.Equal(expected, DisplayPortScanner.PortLabel(port, display));
}
