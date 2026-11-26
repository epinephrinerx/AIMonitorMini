using AIMonitorMini.Application.Display;

namespace AIMonitorMini.Application.Tests.Spec.P5;

/// <summary>SPEC_MINI 31.2 P4 + K44.10: FreePortSearch.FindDisplay(exclude). Fake port only; nothing real is opened.</summary>
public sealed class FreePortSearchSpecTests
{
    private readonly P5FakePort _port = new();

    private FreePortSearch Search() => new(_port);

    [Fact]
    public void Returns_the_first_port_that_answers_pong() // P4
    {
        _port.Add("COM3", P5Mode.Pong).Add("COM4", P5Mode.Pong);

        Assert.Equal("COM3", Search().FindDisplay([]));
    }

    [Fact]
    public void First_pong_wins_and_later_ports_are_not_opened() // P4: "คืนพอร์ตแรกที่ตอบ"
    {
        _port.Add("COM3", P5Mode.Pong).Add("COM4", P5Mode.Pong);

        Search().FindDisplay([]);

        Assert.Equal(["COM3"], _port.Opened);
    }

    [Fact]
    public void A_non_pong_reply_is_skipped()
    {
        _port.Add("COM3", P5Mode.WrongReply).Add("COM4", P5Mode.Silent).Add("COM5", P5Mode.Pong);

        Assert.Equal("COM5", Search().FindDisplay([]));
    }

    [Fact]
    public void Ports_that_cannot_be_opened_are_skipped()
    {
        _port.Add("COM3", P5Mode.Unauthorized).Add("COM4", P5Mode.IoError).Add("COM5", P5Mode.Pong);

        Assert.Equal("COM5", Search().FindDisplay([]));
    }

    [Fact]
    public void Excluded_ports_are_never_opened_case_insensitively() // P4 + K44.10
    {
        _port.Add("COM3", P5Mode.Pong).Add("COM5", P5Mode.Pong);

        var found = Search().FindDisplay(["com3"]);

        Assert.Equal("COM5", found);
        Assert.Equal(0, _port.OpenCount("COM3"));
    }

    [Fact]
    public void Returns_null_when_the_only_display_is_excluded()
    {
        _port.Add("COM3", P5Mode.Pong);

        Assert.Null(Search().FindDisplay(["COM3"]));
        Assert.Empty(_port.Opened);
    }

    [Fact]
    public void Returns_null_when_no_port_answers()
    {
        _port.Add("COM3", P5Mode.Silent).Add("COM4", P5Mode.WrongReply);

        Assert.Null(Search().FindDisplay([]));
    }

    [Fact]
    public void Returns_null_with_no_ports_at_all()
    {
        Assert.Null(Search().FindDisplay([]));
    }

    [Fact]
    public void Every_connection_it_opened_is_disposed_including_the_winner() // P4: "ปิด connection ทุกตัว"
    {
        _port.Add("COM3", P5Mode.WrongReply).Add("COM4", P5Mode.Silent).Add("COM5", P5Mode.Pong).Add("COM6", P5Mode.Pong);

        Search().FindDisplay([]);

        Assert.Equal(3, _port.Created); // COM3, COM4, COM5; COM6 never opened
        Assert.Equal(_port.Created, _port.Disposed);
    }

    [Fact]
    public void Pings_with_the_same_line_as_the_feed_and_writes_nothing_else() // P4: "ping แบบเดียวกับ DisplayFeed"
    {
        _port.Add("COM3", P5Mode.Pong);

        Search().FindDisplay([]);

        Assert.Equal(["ping"], _port.Written);
    }

    [Fact]
    public void Never_throws_when_listing_ports_fails() // P4: "ไม่โยน"
    {
        _port.GetPortNamesThrows = new IOException("boom");

        Assert.Null(Search().FindDisplay([]));
    }

    [Fact]
    public void Never_throws_when_open_throws_unexpected_exceptions()
    {
        _port.Add("COM3", P5Mode.OtherError).Add("COM4", P5Mode.Pong);

        Assert.Equal("COM4", Search().FindDisplay([]));
    }
}
