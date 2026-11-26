using AIMonitorMini.Application.Display;
using static AIMonitorMini.Tray.Tests.Spec.TrayAdapter;

namespace AIMonitorMini.Tray.Tests.Spec;

/// <summary>SPEC T3 (§4), K29: `AIMonitor Mini · <display state>`, at most 63 characters.</summary>
public sealed class TooltipTextSpecTests
{
    private const string Prefix = "AIMonitor Mini · ";

    [Theory]
    [InlineData(DisplayFeedState.Off, null, false)]
    [InlineData(DisplayFeedState.Searching, null, false)]
    [InlineData(DisplayFeedState.Connected, "COM5", false)]
    [InlineData(DisplayFeedState.Connected, "COM5", true)]
    public void Tooltip_HasExactPrefix_AndIsAtMost63(DisplayFeedState s, string? port, bool suspended)
    {
        var text = Tooltip(s, port, suspended);
        Assert.StartsWith(Prefix, text, StringComparison.Ordinal); // SPEC T3 exact prefix (middle dot U+00B7, single spaces)
        Assert.True(text.Length <= 63);                            // SPEC T3
        Assert.True(text.Length > Prefix.Length);                  // some display state follows
    }

    // ASSUMED (see open questions): <display state> = the Display line text without the "Display: " prefix.
    [Theory]
    [InlineData(DisplayFeedState.Off, null, false, "Off")]
    [InlineData(DisplayFeedState.Searching, null, false, "Searching...")]
    [InlineData(DisplayFeedState.Connected, "COM5", false, "Connected (COM5)")]
    [InlineData(DisplayFeedState.Connected, "COM5", true, "Paused (flashing)")] // K12 precedence
    public void Tooltip_DisplayStateText(DisplayFeedState s, string? port, bool suspended, string state)
        => Assert.Equal(Prefix + state, Tooltip(s, port, suspended));

    [Fact]
    public void Tooltip_VeryLongPort_IsTruncatedTo63_KeepingPrefix()
    {
        var text = Tooltip(DisplayFeedState.Connected, "COM" + new string('9', 200));
        Assert.StartsWith(Prefix, text, StringComparison.Ordinal);
        Assert.True(text.Length <= 63); // SPEC K29: truncated to <= 63 characters
    }
}
