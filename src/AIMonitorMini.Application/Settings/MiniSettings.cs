using System.Text.RegularExpressions;

namespace AIMonitorMini.Application.Settings;

public sealed record MiniSettings
{
    public const int MinRefreshIntervalSeconds = 30;
    public const int MaxRefreshIntervalSeconds = 86400;
    public const int DefaultRefreshIntervalSeconds = 180;
    public const string AutoDisplayPort = "auto";

    private static readonly Regex ComPortRegex = new(@"^COM[1-9][0-9]{0,2}\z", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public int RefreshIntervalSeconds { get; init; } = DefaultRefreshIntervalSeconds;

    public string DisplayPort { get; init; } = AutoDisplayPort;

    public bool StartWithWindows { get; init; }

    public string? LastFlashedFirmware { get; init; }

    public bool LoginPromptShown { get; init; }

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

    public MiniSettings Normalize() => this with
    {
        RefreshIntervalSeconds = ClampRefreshInterval(RefreshIntervalSeconds),
        DisplayPort = NormalizeDisplayPort(DisplayPort),
    };
}
