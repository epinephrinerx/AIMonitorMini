using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Providers;
using AIMonitorMini.Application.Settings;

namespace AIMonitorMini.Application.Tests.Spec;

/// <summary>SPEC_MINI section 1 (dependency direction), 2.2 (trimmed request), D5 (defaults).</summary>
public sealed class LayeringAndTrimTests
{
    [Fact]
    public void ApplicationAssembly_DoesNotReferenceWpfWinFormsOrSerialPorts()
    {
        // SPEC section 1: "Application must not reference WPF/WinForms/System.IO.Ports".
        var forbidden = new[] { "PresentationFramework", "PresentationCore", "WindowsBase", "System.Windows.Forms", "System.IO.Ports" };

        var referenced = typeof(DisplayFeed).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert.Empty(referenced.Intersect(forbidden, StringComparer.OrdinalIgnoreCase));
        Assert.DoesNotContain(referenced, n => n.StartsWith("AIMonitorMini.Infrastructure", StringComparison.Ordinal));
        Assert.DoesNotContain(referenced, n => n.StartsWith("AIMonitorMini.Tray", StringComparison.Ordinal));
    }

    [Fact]
    public void ProviderSnapshotRequest_KeepsOnlyDisabledProvidersAndOnlyProviderId()
    {
        // SPEC 2.2: "cut HistoryDays/Metric/IncludeHistory; keep only DisabledProviders and OnlyProviderId".
        var names = typeof(ProviderSnapshotRequest)
            .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Select(p => p.Name)
            .Order()
            .ToList();

        Assert.Equal(["DisabledProviders", "OnlyProviderId"], names);
    }

    [Fact]
    public void MiniSettings_Defaults()
    {
        // SPEC D5: 180, "auto", false, null, false.
        var s = new MiniSettings();

        Assert.Equal(180, s.RefreshIntervalSeconds);
        Assert.Equal("auto", s.DisplayPort);
        Assert.False(s.StartWithWindows);
        Assert.Null(s.LastFlashedFirmware);
        Assert.False(s.LoginPromptShown);
    }
}
