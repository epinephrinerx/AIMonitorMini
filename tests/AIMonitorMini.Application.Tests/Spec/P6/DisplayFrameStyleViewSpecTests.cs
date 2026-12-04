using System.Text.Json;
using AIMonitorMini.Application.Display;
using AIMonitorMini.Domain;

namespace AIMonitorMini.Application.Tests.Spec.P6;

/// <summary>
/// SPEC_MINI 32.2 S4-S7: DisplayFrame.Build(readings, now, utcOffset, view, style). Synthetic readings only.
/// Compiles only once WO1's P6 overload exists.
/// </summary>
public sealed class DisplayFrameStyleViewSpecTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Bangkok = TimeSpan.FromHours(7);

    private static DisplayReading Reading(string id = "claude", int windows = 2) =>
        new(id, "Svc " + id, "Connected", "", Enumerable.Range(0, windows)
            .Select(i => new DisplayWindow("Window " + i, "sub", 10.0 * (i + 1), Severity.Normal, null, null, false)).ToList(), false);

    private static string Build(string? view, string? style, params DisplayReading[] readings) =>
        DisplayFrame.Build(readings, Now, Bangkok, view, style);

    private static List<string> TopLevelNames(string line)
    {
        using var doc = JsonDocument.Parse(line);
        return doc.RootElement.EnumerateObject().Select(p => p.Name).ToList();
    }

    [Fact]
    public void Style_then_view_are_written_after_tz_and_before_p() // S5
    {
        var line = Build("service", "bar", Reading());

        Assert.Equal(["v", "now", "tz", "style", "view", "p"], TopLevelNames(line));
        using var doc = JsonDocument.Parse(line);
        Assert.Equal("bar", doc.RootElement.GetProperty("style").GetString());
        Assert.Equal("service", doc.RootElement.GetProperty("view").GetString());
    }

    [Theory]
    [InlineData("quota", "gauge")]
    [InlineData("quota", "bar")]
    [InlineData("quota", "")]
    [InlineData("service", "gauge")]
    [InlineData("service", "bar")]
    [InlineData("service", "")]
    [InlineData("", "gauge")]
    [InlineData("", "bar")]
    [InlineData("", "")]
    public void All_nine_view_style_combinations(string view, string style) // S5
    {
        var names = TopLevelNames(Build(view, style, Reading()));

        var expected = new List<string> { "v", "now", "tz" };
        if (style != "") expected.Add("style");
        if (view != "") expected.Add("view");
        expected.Add("p");
        Assert.Equal(expected, names);
        using var doc = JsonDocument.Parse(Build(view, style, Reading()));
        if (style != "") Assert.Equal(style, doc.RootElement.GetProperty("style").GetString());
        if (view != "") Assert.Equal(view, doc.RootElement.GetProperty("view").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Quota")]
    [InlineData("QUOTA")]
    [InlineData(" quota")]
    [InlineData("gauge")] // a style value is not a view
    [InlineData("pages")]
    public void Unknown_view_is_omitted_not_null_and_not_empty(string? view) // S5
    {
        var line = Build(view, "bar", Reading());

        Assert.DoesNotContain("\"view\"", line);
        Assert.Equal(["v", "now", "tz", "style", "p"], TopLevelNames(line));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Gauge")]
    [InlineData("BAR")]
    [InlineData("bar ")]
    [InlineData("quota")] // a view value is not a style
    [InlineData("circle")]
    public void Unknown_style_is_omitted_not_null_and_not_empty(string? style) // S5
    {
        var line = Build("quota", style, Reading());

        Assert.DoesNotContain("\"style\"", line);
        Assert.Equal(["v", "now", "tz", "view", "p"], TopLevelNames(line));
    }

    [Fact]
    public void Omitted_fields_never_appear_as_null_or_empty_strings() // S5
    {
        var line = Build("", null, Reading());

        Assert.DoesNotContain("null", line);
        Assert.DoesNotContain("\"style\"", line);
        Assert.DoesNotContain("\"view\"", line);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 4)]
    public void Three_argument_overload_is_byte_identical_to_five_arguments_with_empty_values(int providers, int windows) // S6
    {
        var readings = Enumerable.Range(0, providers).Select(i => Reading("svc" + i, windows)).ToList();

        var legacy = DisplayFrame.Build(readings, Now, Bangkok);
        var five = DisplayFrame.Build(readings, Now, Bangkok, "", "");

        Assert.Equal(legacy, five);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(legacy), System.Text.Encoding.UTF8.GetBytes(five));
        Assert.DoesNotContain("\"style\"", legacy);
        Assert.DoesNotContain("\"view\"", legacy);
    }

    [Fact]
    public void Three_argument_overload_equals_five_arguments_with_null_values() // S6 / S5: null counts as not chosen
    {
        var readings = new[] { Reading() };

        Assert.Equal(DisplayFrame.Build(readings, Now, Bangkok), DisplayFrame.Build(readings, Now, Bangkok, null, null));
    }

    [Fact]
    public void Providers_are_unchanged_by_the_new_fields() // S4/S5: only two top-level fields are added
    {
        var readings = new[] { Reading("a", 2), Reading("b", 1) };
        using var plain = JsonDocument.Parse(DisplayFrame.Build(readings, Now, Bangkok));
        using var styled = JsonDocument.Parse(DisplayFrame.Build(readings, Now, Bangkok, "service", "gauge"));

        Assert.Equal(plain.RootElement.GetProperty("p").GetRawText(), styled.RootElement.GetProperty("p").GetRawText());
        Assert.Equal(plain.RootElement.GetProperty("tz").GetInt32(), styled.RootElement.GetProperty("tz").GetInt32());
    }

    [Fact]
    public void Line_with_the_fields_still_fits_MaxLineLength_with_huge_readings() // S7
    {
        // 6 providers x 8 windows with long text: the old rule trims windows until the line fits; the new fields count too.
        var big = Enumerable.Range(0, 6).Select(i => new DisplayReading(
            new string('i', 40) + i, new string('n', 60), "Connected", new string('d', 200),
            Enumerable.Range(0, 20).Select(w => new DisplayWindow(new string('t', 80), new string('s', 80), 99.0, Severity.Normal, Now.AddHours(w), new string('l', 80), false)).ToList(),
            false)).ToList();

        var line = DisplayFrame.Build(big, Now, Bangkok, "service", "gauge");

        Assert.True(line.Length <= DisplayFrame.MaxLineLength, $"length {line.Length}");
        using var doc = JsonDocument.Parse(line);
        Assert.Equal("gauge", doc.RootElement.GetProperty("style").GetString());
        Assert.Equal("service", doc.RootElement.GetProperty("view").GetString());
        Assert.Equal(6, doc.RootElement.GetProperty("p").GetArrayLength());
    }

    [Fact]
    public void The_new_fields_count_toward_the_line_length_at_every_size() // S7: sweep text sizes so some size lands on the boundary
    {
        for (var textLength = 1; textLength <= 120; textLength++)
        {
            var readings = Enumerable.Range(0, 6).Select(i => new DisplayReading(
                "svc" + i, "Service", "Connected", "",
                Enumerable.Range(0, DisplayFrame.MaxWindows).Select(w => new DisplayWindow(
                    new string('t', textLength), new string('s', textLength), 50.0, Severity.Normal, Now, new string('l', textLength), false)).ToList(),
                false)).ToList();

            var styled = DisplayFrame.Build(readings, Now, Bangkok, "service", "gauge");

            Assert.True(styled.Length <= DisplayFrame.MaxLineLength, $"text length {textLength}: line is {styled.Length}");
            using var doc = JsonDocument.Parse(styled);
            Assert.Equal("service", doc.RootElement.GetProperty("view").GetString());
        }
    }
}
