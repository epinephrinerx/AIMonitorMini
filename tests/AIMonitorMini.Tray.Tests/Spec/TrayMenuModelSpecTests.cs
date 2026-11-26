using AIMonitorMini.Application.Display;
using static AIMonitorMini.Tray.Tests.Spec.TrayAdapter;

namespace AIMonitorMini.Tray.Tests.Spec;

/// <summary>SPEC T4 (§4), K12 (§7), K29 (§17). Lines for menu sections 1-2.</summary>
public sealed class TrayMenuModelSpecTests
{
    [Fact]
    public void ProviderHeader_ThenWindowLines_ThenDisplayLine_InOrder()
    {
        var readings = new[]
        {
            Reading("claude", "Claude", "Connected", [Win("5-hour", "5-hour window", 42, Now.AddMinutes(125)), Win("Weekly", "All models", null)]),
            Reading("openai", "Codex", "Not connected"),
        };

        var lines = Menu(readings, DisplayFeedState.Searching);

        // SPEC T4.1 (header = <Name>, then one line per window; no windows -> <Status>) then T4.2 (Display line).
        Assert.Equal(
            ["Claude", "5-hour  42%  · resets 2h 05m", "Weekly  --%", "Codex", "Not connected", "Display: Searching..."],
            lines);
    }

    [Fact]
    public void WindowLine_Format_HasTwoSpacesAroundPercent_AndMiddleDotReset()
    {
        var lines = Menu([Reading("c", "Claude", "Connected", [Win("Session", "", 7, Now.AddHours(3).AddMinutes(4))])]);
        // SPEC T4.1: `<Label>  <pct|-->%  · resets <countdown>` (two spaces before pct and before the dot).
        Assert.Equal("Session  7%  · resets 3h 04m", lines[1]);
    }

    [Fact]
    public void WindowLine_NoReset_OmitsResetsPart()
    {
        var lines = Menu([Reading("c", "Claude", "Connected", [Win("Session", "", 7, null)])]);
        Assert.Equal("Session  7%", lines[1]); // SPEC T4.1: no reset -> omitted
    }

    [Fact]
    public void WindowLine_ResetInPast_ShowsNow()
    {
        var lines = Menu([Reading("c", "Claude", "Connected", [Win("Session", "", 7, Now.AddMinutes(-5))])]);
        Assert.Equal("Session  7%  · resets now", lines[1]); // SPEC T4.1/K8: r <= 0 -> now
    }

    [Fact]
    public void WindowLine_Stale_AppendsStaleSuffix_AfterReset()
    {
        var lines = Menu([Reading("c", "Claude", "Connected", [Win("Session", "", 7, Now.AddMinutes(30))], stale: true)]);
        Assert.Equal("Session  7%  · resets 30m (stale)", lines[1]); // SPEC T4.1: stale -> " (stale)" at the end
    }

    [Fact]
    public void WindowLine_Stale_NoReset_StillGetsSuffix()
    {
        var lines = Menu([Reading("c", "Claude", "Connected", [Win("Session", "", 7, null)], stale: true)]);
        Assert.Equal("Session  7% (stale)", lines[1]); // SPEC T4.1
    }

    [Fact]
    public void NotStale_HasNoStaleSuffix()
    {
        var lines = Menu([Reading("c", "Claude", "Connected", [Win("Session", "", 7, null)], stale: false)]);
        Assert.DoesNotContain("stale", lines[1]);
    }

    [Theory]
    [InlineData(42.5, "43%")]   // SPEC K29: MidpointRounding.AwayFromZero (banker's would give 42)
    [InlineData(43.5, "44%")]
    [InlineData(0.5, "1%")]     // away from zero (banker's would give 0)
    [InlineData(0.4, "0%")]
    [InlineData(99.5, "100%")]
    [InlineData(42.49, "42%")]
    [InlineData(100, "100%")]
    [InlineData(0, "0%")]
    public void Percent_RoundsAwayFromZero_ZeroDecimals(double pct, string expected)
    {
        var lines = Menu([Reading("c", "Claude", "Connected", [Win("Session", "", pct, null)])]);
        Assert.Equal($"Session  {expected}", lines[1]);
    }

    [Fact]
    public void NullPercent_ShowsDoubleDash_NotZero()
    {
        var lines = Menu([Reading("c", "Claude", "Connected", [Win("Weekly", "", null, null)])]);
        Assert.Equal("Weekly  --%", lines[1]); // SPEC T4.1: <pct|-->%
    }

    [Theory]
    [InlineData("Weekly", "Fable only", "Weekly Fable")]            // DisplayFrame.Label rule (K29: "same rule as t")
    [InlineData("Session", "5-hour window", "Session")]             // descriptive subtitle dropped
    [InlineData("Weekly", "All models", "Weekly")]
    public void Label_UsesSameRuleAsDisplayFrameT(string title, string subtitle, string expectedLabel)
    {
        Assert.Equal(expectedLabel, DisplayFrame.Label(title, subtitle)); // anchors the oracle to the integrated rule
        var lines = Menu([Reading("c", "Claude", "Connected", [Win(title, subtitle, 10, null)])]);
        Assert.Equal($"{expectedLabel}  10%", lines[1]);
    }

    [Fact]
    public void NoWindows_ShowsStatusLine()
    {
        var lines = Menu([Reading("agy", "Antigravity", "Not connected")]);
        Assert.Equal(["Antigravity", "Not connected", "Display: Searching..."], lines); // SPEC T4.1 + T4.2
    }

    [Fact]
    public void NoReadings_OnlyDisplayLine()
        => Assert.Equal(["Display: Off"], Menu([], DisplayFeedState.Off)); // SPEC K12: Off -> Display: Off

    [Theory]
    [InlineData(DisplayFeedState.Off, null, "Display: Off")]                      // SPEC K12
    [InlineData(DisplayFeedState.Searching, null, "Display: Searching...")]       // SPEC K12
    [InlineData(DisplayFeedState.Connected, "COM5", "Display: Connected (COM5)")] // SPEC K12
    [InlineData(DisplayFeedState.Connected, "COM12", "Display: Connected (COM12)")]
    public void DisplayLine_ByState(DisplayFeedState state, string? port, string expected)
        => Assert.Equal(expected, Menu([], state, port).Last());

    [Theory]
    [InlineData(DisplayFeedState.Off)]
    [InlineData(DisplayFeedState.Searching)]
    [InlineData(DisplayFeedState.Connected)]
    public void DisplayLine_Suspended_PausedTakesPrecedenceOverEveryState(DisplayFeedState state)
        => Assert.Equal("Display: Paused (flashing)", Menu([], state, "COM5", suspended: true).Last()); // SPEC K12

    [Fact]
    public void DisplayLine_IsTheLastLine_AfterAllProviders()
    {
        var readings = new[] { Reading("a", "A", "x"), Reading("b", "B", "y") };
        var lines = Menu(readings, DisplayFeedState.Off);
        Assert.Equal(["A", "x", "B", "y", "Display: Off"], lines); // SPEC T4: provider sections (1) before Display (2)
    }
}
