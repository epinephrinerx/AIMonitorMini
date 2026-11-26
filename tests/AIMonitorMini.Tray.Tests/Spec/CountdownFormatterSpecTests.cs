using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray.Tests.Spec;

/// <summary>SPEC K8 (§7) + K29. r = ResetsAt - now; every unit floors.</summary>
public sealed class CountdownFormatterSpecTests
{
    private static readonly DateTimeOffset Now = TrayAdapter.Now;

    private static string? F(TimeSpan r) => CountdownFormatter.Format(Now + r, Now);

    [Theory]
    [InlineData(59, "<1m")]                                   // SPEC K8 example: 59 s -> <1m
    [InlineData(1, "<1m")]                                    // SPEC K8: r < 1 min
    [InlineData(60, "1m")]                                    // SPEC K8: r >= 1 min, floor(60 s) = 1 m
    [InlineData(90, "1m")]                                    // SPEC K8: floor
    [InlineData(45 * 60 + 59, "45m")]                         // SPEC K8 example: 45 m 59 s -> 45m
    [InlineData(59 * 60 + 59, "59m")]                         // SPEC K8: r < 1 h -> {m}m
    [InlineData(3600, "1h 00m")]                              // SPEC K8: r >= 1 h, mm two digits
    [InlineData(2 * 3600 + 5 * 60, "2h 05m")]                 // SPEC K8 example
    [InlineData(23 * 3600 + 59 * 60 + 59, "23h 59m")]         // SPEC K8 example
    [InlineData(24 * 3600, "1d 00h")]                         // SPEC K8 example: 24 h
    [InlineData(24 * 3600 + 3599, "1d 00h")]                  // SPEC K8: floor hours
    [InlineData(3 * 86400 + 4 * 3600 + 30 * 60, "3d 04h")]    // SPEC K8 example
    [InlineData(10 * 86400 + 12 * 3600, "10d 12h")]           // SPEC K8: {d}d {hh}h, d not padded
    public void Format_Examples(int seconds, string expected)
        => Assert.Equal(expected, F(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Format_SubSecondRemainder_IsLessThanOneMinute()
        => Assert.Equal("<1m", F(TimeSpan.FromMilliseconds(1))); // SPEC K8: 0 < r < 1 min

    [Fact]
    public void Format_JustUnderOneMinute_FractionalSeconds()
        => Assert.Equal("<1m", F(TimeSpan.FromSeconds(59.999))); // SPEC K8: floor, never rounds up

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-86400)]
    public void Format_NotInTheFuture_IsNow(int seconds)
        => Assert.Equal("now", F(TimeSpan.FromSeconds(seconds))); // SPEC K8: r <= 0 -> now

    [Fact]
    public void Format_NullResetsAt_IsNull()
        => Assert.Null(CountdownFormatter.Format(null, Now)); // SPEC K29: null -> null

    [Fact]
    public void Format_UsesDifferenceOnly_NotOffsetOfResetsAt()
    {
        // SPEC K8: r = ResetsAt - now; a +07:00 offset on ResetsAt is the same instant.
        var resets = (Now + TimeSpan.FromMinutes(125)).ToOffset(TimeSpan.FromHours(7));
        Assert.Equal("2h 05m", CountdownFormatter.Format(resets, Now));
    }
}
