using AIMonitorMini.Application.Flashing;

namespace AIMonitorMini.Application.Tests.Spec.P5;

/// <summary>
/// SPEC_MINI 31.3 F8 + K44.5/K44.11: PortAvailabilityScanner.Scan and PickBoard. Fake finder and fake port only.
/// </summary>
public sealed class PortAvailabilityScannerSpecTests
{
    private static BoardPort Board(string name, bool likely = true) => new(name, "USB Serial", likely);

    private readonly P5FakePort _port = new();

    private PortAvailabilityScanner Scanner(P5FakeFinder finder, string? mini = null) => new(finder, _port, () => mini);

    private static PortAvailability Of(IReadOnlyList<PortScanEntry> entries, string name) =>
        entries.Single(e => e.Port.PortName == name).Availability;

    [Fact]
    public void Classifies_free_busy_unavailable_and_used_by_mini() // F8 + K44.5
    {
        _port.Add("COM3", P5Mode.Pong).Add("COM4", P5Mode.Unauthorized).Add("COM5", P5Mode.IoError).Add("COM6", P5Mode.Pong);
        var finder = new P5FakeFinder(Board("COM3"), Board("COM4"), Board("COM5"), Board("COM6"));

        var entries = Scanner(finder, mini: "COM6").Scan();

        Assert.Equal(4, entries.Count);
        Assert.Equal(PortAvailability.Free, Of(entries, "COM3"));
        Assert.Equal(PortAvailability.Busy, Of(entries, "COM4"));
        Assert.Equal(PortAvailability.Unavailable, Of(entries, "COM5"));
        Assert.Equal(PortAvailability.UsedByMini, Of(entries, "COM6"));
    }

    [Fact]
    public void Any_other_exception_is_unavailable_not_busy() // K44.5
    {
        _port.Add("COM3", P5Mode.OtherError);

        var entries = Scanner(new P5FakeFinder(Board("COM3"))).Scan();

        Assert.Equal(PortAvailability.Unavailable, Of(entries, "COM3"));
    }

    [Fact]
    public void Mini_port_match_ignores_case_and_the_port_is_not_opened() // F8: "ไม่สนตัวพิมพ์", Mini releases it itself
    {
        _port.Add("COM6", P5Mode.Pong);

        var entries = Scanner(new P5FakeFinder(Board("COM6")), mini: "com6").Scan();

        Assert.Equal(PortAvailability.UsedByMini, Of(entries, "COM6"));
        Assert.Equal(0, _port.OpenCount("COM6"));
    }

    [Fact]
    public void Probe_that_was_opened_is_disposed_and_nothing_is_written() // F8: close at once, no ping
    {
        _port.Add("COM3", P5Mode.Pong).Add("COM4", P5Mode.Pong);

        Scanner(new P5FakeFinder(Board("COM3"), Board("COM4"))).Scan();

        Assert.Equal(2, _port.Created);
        Assert.Equal(2, _port.Disposed);
        Assert.Empty(_port.Written);
    }

    [Fact]
    public void Entries_keep_the_finder_order_and_ports()
    {
        _port.Add("COM9", P5Mode.Pong).Add("COM3", P5Mode.Pong);
        var a = Board("COM9");
        var b = Board("COM3", likely: false);

        var entries = Scanner(new P5FakeFinder(a, b)).Scan();

        Assert.Equal([a, b], entries.Select(e => e.Port).ToList());
    }

    [Fact]
    public void Finder_that_throws_gives_an_empty_list_and_scan_does_not_throw() // F8
    {
        var entries = Scanner(new P5FakeFinder { Throws = new InvalidOperationException("wmi") }).Scan();

        Assert.Empty(entries);
    }

    [Fact]
    public void No_ports_gives_an_empty_list()
    {
        Assert.Empty(Scanner(new P5FakeFinder()).Scan());
    }

    [Fact]
    public void Mini_connected_port_is_read_on_each_scan_not_captured_once() // K44.11: delegate, e.g. feed.ActivePort
    {
        _port.Add("COM6", P5Mode.Pong);
        string? mini = null;
        var scanner = new PortAvailabilityScanner(new P5FakeFinder(Board("COM6")), _port, () => mini);

        Assert.Equal(PortAvailability.Free, Of(scanner.Scan(), "COM6"));
        mini = "COM6";
        Assert.Equal(PortAvailability.UsedByMini, Of(scanner.Scan(), "COM6"));
    }

    // ---------- PickBoard (F8) ----------

    private static PortScanEntry E(string name, bool likely, PortAvailability a) => new(Board(name, likely), a);

    [Fact]
    public void PickBoard_returns_the_first_likely_board_that_is_free()
    {
        var picked = PortAvailabilityScanner.PickBoard([
            E("COM3", false, PortAvailability.Free),
            E("COM4", true, PortAvailability.Free),
            E("COM5", true, PortAvailability.Free)]);

        Assert.Equal("COM4", picked?.PortName);
    }

    [Fact]
    public void PickBoard_accepts_UsedByMini_for_a_likely_board()
    {
        var picked = PortAvailabilityScanner.PickBoard([E("COM6", true, PortAvailability.UsedByMini)]);

        Assert.Equal("COM6", picked?.PortName);
    }

    [Theory]
    [InlineData(PortAvailability.Busy)]
    [InlineData(PortAvailability.Unavailable)]
    public void PickBoard_skips_busy_and_unavailable_boards(PortAvailability bad)
    {
        var picked = PortAvailabilityScanner.PickBoard([
            E("COM3", true, bad),
            E("COM4", true, PortAvailability.Free)]);

        Assert.Equal("COM4", picked?.PortName);
    }

    [Fact]
    public void PickBoard_returns_null_when_no_likely_board_is_usable()
    {
        Assert.Null(PortAvailabilityScanner.PickBoard([
            E("COM3", false, PortAvailability.Free),
            E("COM4", true, PortAvailability.Busy),
            E("COM5", true, PortAvailability.Unavailable)]));
    }

    [Fact]
    public void PickBoard_returns_null_for_an_empty_list()
    {
        Assert.Null(PortAvailabilityScanner.PickBoard([]));
    }

    [Fact]
    public void PickBoard_takes_the_first_in_list_order_between_free_and_used_by_mini()
    {
        var picked = PortAvailabilityScanner.PickBoard([
            E("COM8", true, PortAvailability.UsedByMini),
            E("COM3", true, PortAvailability.Free)]);

        Assert.Equal("COM8", picked?.PortName); // "พอร์ตแรก" in list order, not preferring Free
    }
}
