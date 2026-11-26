using static AIMonitorMini.Tray.Tests.Spec.TrayAdapter;

namespace AIMonitorMini.Tray.Tests.Spec;

/// <summary>SPEC K7 (§7) + K29: 1/3/5/15 min radio (60/180/300/900 s); other values add a checked `Custom (n s)`.</summary>
public sealed class RefreshIntervalMenuSpecTests
{
    private static readonly (int Seconds, string Text)[] Standard =
        [(60, "1 min"), (180, "3 min"), (300, "5 min"), (900, "15 min")]; // SPEC K7

    [Theory]
    [InlineData(60)]
    [InlineData(180)]
    [InlineData(300)]
    [InlineData(900)]
    public void StandardValue_FourEntries_ExactlyOneChecked_NoCustom(int current)
    {
        var items = IntervalMenu(current);

        Assert.Equal(Standard, items.Select(i => (i.Seconds, i.Text)).ToArray()); // SPEC K7: 4 entries, in order
        Assert.Equal([current], items.Where(i => i.IsChecked).Select(i => i.Seconds)); // radio: only the current one
        Assert.DoesNotContain(items, i => i.Text.StartsWith("Custom", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(45)]
    [InlineData(30)]
    [InlineData(61)]
    [InlineData(1200)]
    [InlineData(86400)]
    public void NonStandardValue_AddsCheckedCustomEntry_AndNoStandardChecked(int current)
    {
        var items = IntervalMenu(current);

        Assert.Equal(5, items.Count);
        Assert.Equal(Standard, items.Take(4).Select(i => (i.Seconds, i.Text)).ToArray()); // SPEC K7: standard four first
        Assert.All(items.Take(4), i => Assert.False(i.IsChecked));
        var custom = items[4];
        Assert.Equal($"Custom ({current} s)", custom.Text); // SPEC K7: `Custom (<n> s)`
        Assert.True(custom.IsChecked);                       // SPEC K7: checked
    }
}
