using System.Text;
using System.Text.Json;
using AIMonitorMini.Application.Display;
using AIMonitorMini.Domain;

namespace AIMonitorMini.Application.Tests.Spec;

/// <summary>SPEC_MINI D4 (+K1): the Mini-specific rules of DisplayFrame.Build over DisplayReading.</summary>
public sealed class DisplayFrameSpecTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Bangkok = TimeSpan.FromHours(7);

    private static DisplayWindow W(string title = "Session", string subtitle = "", double? percent = 42.0,
        Severity severity = Severity.Normal, DateTimeOffset? resetsAt = null, string? locked = null) =>
        new(title, subtitle, percent, severity, resetsAt, locked, false);

    private static DisplayReading R(string id = "claude", string name = "Claude", string detail = "",
        bool stale = false, params DisplayWindow[] windows) =>
        new(id, name, "Connected", detail, windows, stale);

    private static JsonElement Build(params DisplayReading[] readings) =>
        JsonDocument.Parse(DisplayFrame.Build(readings, Now, Bangkok)).RootElement;

    private static JsonElement Provider(JsonElement root, int i = 0) => root.GetProperty("p")[i];

    private static JsonElement Window0(params DisplayWindow[] w) =>
        Provider(Build(R(windows: w))).GetProperty("w")[0];

    // ---- err ----

    [Fact]
    public void Err_IsTheDetail_WhenThereAreNoWindows()
    {
        // SPEC D4: err = Fit(Detail, 47) when Windows is empty.
        var p = Provider(Build(R(detail: "Not connected")));

        Assert.Equal("Not connected", p.GetProperty("err").GetString());
    }

    [Fact]
    public void Err_IsCutTo47Characters()
    {
        // SPEC D4: Fit(Detail, 47). 60 chars "0123456789" x6 -> first 47 chars.
        var detail = string.Concat(Enumerable.Repeat("0123456789", 6));

        var err = Provider(Build(R(detail: detail))).GetProperty("err").GetString();

        Assert.Equal(detail[..47], err);
    }

    [Fact]
    public void Err_IsAscii_Fit()
    {
        // SPEC D4 "same constants and rules as 2.0": Fit maps the middle dot to '-' and other non-ASCII to '?'.
        var err = Provider(Build(R(detail: "Token · expired é"))).GetProperty("err").GetString();

        Assert.Equal("Token - expired ?", err);
    }

    [Fact]
    public void Err_IsEmpty_WhenThereAreWindows_EvenWithADetail()
    {
        // SPEC D4/K1: err only when Windows is empty.
        var p = Provider(Build(R(detail: "Connected", windows: W())));

        Assert.Equal("", p.GetProperty("err").GetString());
    }

    [Fact]
    public void Err_IsEmpty_ForStaleReadingThatStillHasWindows()
    {
        // SPEC K1: "stale with windows -> err = \"\"".
        var p = Provider(Build(R(detail: "HTTP 500", stale: true, windows: W())));

        Assert.Equal("", p.GetProperty("err").GetString());
        Assert.True(p.GetProperty("stale").GetBoolean());
    }

    [Fact]
    public void Stale_IsFalse_ByDefault()
    {
        Assert.False(Provider(Build(R(windows: W()))).GetProperty("stale").GetBoolean());
    }

    // ---- pct ----

    [Fact]
    public void Pct_IsJsonNull_WhenPercentIsNull()
    {
        // SPEC D4: pct = null when Percent is null (never an invented 0).
        var w = Window0(W(percent: null));

        Assert.Equal(JsonValueKind.Null, w.GetProperty("pct").ValueKind);
    }

    [Theory]
    [InlineData(42.26, 42.3)] // round to 1 decimal
    [InlineData(0.04, 0.0)]
    [InlineData(12.349, 12.3)]
    [InlineData(100.0, 100.0)]
    [InlineData(7.0, 7.0)]
    [InlineData(-5.0, 0.0)] // max(0, p) first
    public void Pct_IsRoundedToOneDecimal_AndNeverNegative(double input, double expected)
    {
        // SPEC D4: pct = round(max(0, Percent), 1).
        var w = Window0(W(percent: input));

        Assert.Equal(expected, w.GetProperty("pct").GetDouble());
    }

    // ---- reset / lock / sev ----

    [Fact]
    public void Reset_IsUnixSeconds()
    {
        // SPEC D4: reset = unix seconds. Hand calc: 2026-11-26T10:30:00Z = 20783 days * 86400 + 37800 = 1795689000.
        var w = Window0(W(resetsAt: new DateTimeOffset(2026, 11, 26, 10, 30, 0, TimeSpan.Zero)));

        Assert.Equal(1_795_689_000L, w.GetProperty("reset").GetInt64());
    }

    [Fact]
    public void Reset_IsUnixSeconds_ForANonUtcOffset()
    {
        // Same instant expressed at +07:00 (17:30 local).
        var w = Window0(W(resetsAt: new DateTimeOffset(2026, 11, 26, 17, 30, 0, Bangkok)));

        Assert.Equal(1_795_689_000L, w.GetProperty("reset").GetInt64());
    }

    [Fact]
    public void Reset_IsZero_WhenThereIsNoResetTime()
    {
        Assert.Equal(0L, Window0(W(resetsAt: null)).GetProperty("reset").GetInt64());
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("Plan limit reached", "Plan limit reached")]
    [InlineData("0123456789012345678901234567890123456789", "0123456789012345678901234567890")] // 40 -> 31 chars
    public void Lock_IsFitTo31Characters_OrEmpty(string? locked, string expected)
    {
        // SPEC D4: lock = Fit(LockedReason ?? "", 31).
        Assert.Equal(expected, Window0(W(locked: locked)).GetProperty("lock").GetString());
    }

    [Theory]
    [InlineData(Severity.Normal, 0)]
    [InlineData(Severity.High, 1)]
    [InlineData(Severity.VeryHigh, 2)]
    [InlineData(Severity.Critical, 3)]
    public void Sev_IsTheNumericSeverity(Severity severity, int expected)
    {
        // Same as 2.0 (D4: "same constants and rules"); Severity enum values 0..3.
        Assert.Equal(expected, Window0(W(severity: severity)).GetProperty("sev").GetInt32());
    }

    [Fact]
    public void T_IsTheLabelRule_TitleFoldedWithAScopedSubtitle()
    {
        // SPEC D4 / 2.0 Label: "Weekly" + "Fable only" -> "Weekly Fable"; descriptive subtitles are dropped.
        Assert.Equal("Weekly Fable", Window0(W("Weekly", "Fable only")).GetProperty("t").GetString());
        Assert.Equal("Session", Window0(W("Session", "5-hour window")).GetProperty("t").GetString());
    }

    // ---- caps / size (criterion 4) ----

    [Fact]
    public void AtMostSixProviders_FirstSixKeptInOrder()
    {
        // SPEC D4: 6 providers cap.
        var readings = Enumerable.Range(0, 7).Select(i => R(id: "p" + i, name: "P" + i, windows: W())).ToArray();

        var p = Build(readings).GetProperty("p");

        Assert.Equal(6, p.GetArrayLength());
        Assert.Equal("p5", p[5].GetProperty("id").GetString());
    }

    [Fact]
    public void AtMostEightWindowsPerProvider_FirstEightKeptInOrder()
    {
        // SPEC D4: 8 windows cap.
        var windows = Enumerable.Range(0, 10).Select(i => W("Win" + i)).ToArray();

        var w = Provider(Build(R(windows: windows))).GetProperty("w");

        Assert.Equal(8, w.GetArrayLength());
        Assert.Equal("Win7", w[7].GetProperty("t").GetString());
    }

    [Fact]
    public void Line_NeverExceeds4000Bytes_IsOneAsciiLine_WithSixProvidersTimesEightWindows()
    {
        // Criterion 4 / SPEC D4: line <= 4000 bytes, ASCII; trailing windows are dropped until it fits.
        // Hand estimate: a max-size window is ~112 bytes, so 6 x 8 windows is ~5700 bytes (> 4000): the cut must act.
        var longTitle = "x".PadRight(23, 'x');
        var readings = Enumerable.Range(0, 6).Select(i => R(
            id: "provider-id-" + i, name: "Provider name " + i,
            windows: Enumerable.Range(0, 8).Select(j => W("W" + j + longTitle[1..], "", 100.0, Severity.Critical,
                new DateTimeOffset(2026, 11, 26, 10, 30, 0, TimeSpan.Zero), "L" + new string('l', 30))).ToArray())).ToArray();

        var line = DisplayFrame.Build(readings, Now, Bangkok);

        Assert.True(Encoding.UTF8.GetByteCount(line) <= 4000, $"line is {Encoding.UTF8.GetByteCount(line)} bytes");
        Assert.All(line, c => Assert.True(c < 128));
        Assert.DoesNotContain('\n', line);
        var p = JsonDocument.Parse(line).RootElement.GetProperty("p");
        Assert.Equal(6, p.GetArrayLength());
        var counts = p.EnumerateArray().Select(e => e.GetProperty("w").GetArrayLength()).Distinct().ToList();
        Assert.Single(counts); // every provider is cut to the same cap
        Assert.InRange(counts[0], 1, 7); // something was cut, something kept
        Assert.StartsWith("W0", p[0].GetProperty("w")[0].GetProperty("t").GetString()); // leading windows are the ones kept
    }

    [Fact]
    public void Line_WithoutNeedToCut_KeepsAllEightWindows()
    {
        var readings = new[] { R(windows: Enumerable.Range(0, 8).Select(i => W("Win" + i)).ToArray()) };

        Assert.Equal(8, Provider(Build(readings)).GetProperty("w").GetArrayLength());
    }
}
