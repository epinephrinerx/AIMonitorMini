using System.Text.RegularExpressions;

namespace AIMonitorMini.Application.Settings;

public sealed record MiniSettings
{
    public const int MinRefreshIntervalSeconds = 30;
    public const int MaxRefreshIntervalSeconds = 86400;
    public const int DefaultRefreshIntervalSeconds = 180;
    public const string AutoDisplayPort = "auto";
    public const string EspDisplayViewQuota = "quota";
    public const string EspDisplayViewService = "service";
    public const string EspDisplayStyleGauge = "gauge";
    public const string EspDisplayStyleBar = "bar";

    private static readonly Regex ComPortRegex = new(@"^COM[1-9][0-9]{0,2}\z", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public int RefreshIntervalSeconds { get; init; } = DefaultRefreshIntervalSeconds;

    public string DisplayPort { get; init; } = AutoDisplayPort;

    public bool StartWithWindows { get; init; }

    public string? LastFlashedFirmware { get; init; }

    public bool LoginPromptShown { get; init; }

    /// <summary>"" keeps the board's own choice; otherwise <see cref="EspDisplayViewQuota"/> or <see cref="EspDisplayViewService"/>.</summary>
    public string EspDisplayView { get; init; } = "";

    /// <summary>"" keeps the board's own choice; otherwise <see cref="EspDisplayStyleGauge"/> or <see cref="EspDisplayStyleBar"/>.</summary>
    public string EspDisplayStyle { get; init; } = "";

    public static int ClampRefreshInterval(int seconds) =>
        Math.Clamp(seconds, MinRefreshIntervalSeconds, MaxRefreshIntervalSeconds);

    public static string NormalizeDisplayPort(string? port)
    {
        if (string.IsNullOrWhiteSpace(port))
        {
            return AutoDisplayPort;
        }

        var trimmed = port.Trim();
        if (string.Equals(trimmed, AutoDisplayPort, StringComparison.OrdinalIgnoreCase))
        {
            return AutoDisplayPort;
        }

        return ComPortRegex.IsMatch(trimmed) ? trimmed.ToUpperInvariant() : AutoDisplayPort;
    }

    private static string KeepOnly(string? value, string first, string second) =>
        string.Equals(value, first, StringComparison.Ordinal) || string.Equals(value, second, StringComparison.Ordinal)
            ? value!
            : "";

    public MiniSettings Normalize() => this with
    {
        RefreshIntervalSeconds = ClampRefreshInterval(RefreshIntervalSeconds),
        DisplayPort = NormalizeDisplayPort(DisplayPort),
        EspDisplayView = KeepOnly(EspDisplayView, EspDisplayViewQuota, EspDisplayViewService),
        EspDisplayStyle = KeepOnly(EspDisplayStyle, EspDisplayStyleGauge, EspDisplayStyleBar),
    };
}
