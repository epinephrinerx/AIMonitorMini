using AIMonitorMini.Application.Settings;

namespace AIMonitorMini.Application.Tests.Spec.P6;

/// <summary>SPEC_MINI 32.1 S1-S2: EspDisplayView / EspDisplayStyle on MiniSettings. Compiles only once WO1's P6 API exists.</summary>
public sealed class MiniSettingsEspDisplaySpecTests
{
    [Fact]
    public void Defaults_are_empty_strings() // S1: "" = keep the board's choice
    {
        var s = new MiniSettings();

        Assert.Equal("", s.EspDisplayView);
        Assert.Equal("", s.EspDisplayStyle);
    }

    [Fact]
    public void Constants_have_the_spec_values() // S1
    {
        Assert.Equal("quota", MiniSettings.EspDisplayViewQuota);
        Assert.Equal("service", MiniSettings.EspDisplayViewService);
        Assert.Equal("gauge", MiniSettings.EspDisplayStyleGauge);
        Assert.Equal("bar", MiniSettings.EspDisplayStyleBar);
    }

    [Theory]
    [InlineData("quota")]
    [InlineData("service")]
    [InlineData("")]
    public void Normalize_keeps_the_exact_view_values(string view) // S2
    {
        Assert.Equal(view, new MiniSettings { EspDisplayView = view }.Normalize().EspDisplayView);
    }

    [Theory]
    [InlineData("gauge")]
    [InlineData("bar")]
    [InlineData("")]
    public void Normalize_keeps_the_exact_style_values(string style) // S2
    {
        Assert.Equal(style, new MiniSettings { EspDisplayStyle = style }.Normalize().EspDisplayStyle);
    }

    [Theory]
    [InlineData("Quota")]
    [InlineData("QUOTA")]
    [InlineData("Service")]
    [InlineData(" quota")]
    [InlineData("quota ")]
    [InlineData("bar")] // a style value is not a valid view
    [InlineData("pages")]
    [InlineData(null)]
    public void Normalize_turns_everything_else_into_empty_for_view(string? view) // S2: ordinal, case-sensitive
    {
        Assert.Equal("", new MiniSettings { EspDisplayView = view! }.Normalize().EspDisplayView);
    }

    [Theory]
    [InlineData("Gauge")]
    [InlineData("BAR")]
    [InlineData(" gauge")]
    [InlineData("bar\n")]
    [InlineData("quota")] // a view value is not a valid style
    [InlineData("circle")]
    [InlineData(null)]
    public void Normalize_turns_everything_else_into_empty_for_style(string? style) // S2
    {
        Assert.Equal("", new MiniSettings { EspDisplayStyle = style! }.Normalize().EspDisplayStyle);
    }

    [Fact]
    public void Normalize_keeps_view_and_style_independently_and_leaves_other_fields_alone() // S2
    {
        var n = new MiniSettings { EspDisplayView = "service", EspDisplayStyle = "nope", DisplayPort = "COM5", RefreshIntervalSeconds = 300 }.Normalize();

        Assert.Equal("service", n.EspDisplayView);
        Assert.Equal("", n.EspDisplayStyle);
        Assert.Equal("COM5", n.DisplayPort);
        Assert.Equal(300, n.RefreshIntervalSeconds);
    }
}
