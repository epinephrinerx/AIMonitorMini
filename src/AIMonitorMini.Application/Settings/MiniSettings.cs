using System.Text.RegularExpressions;
using AIMonitorMini.Application.Display;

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
    public const string DisplayConnectionCom = "com";
    public const string DisplayConnectionBridge = "bridge";

    private static readonly Regex ComPortRegex = new(@"^COM[1-9][0-9]{0,2}\z", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public int RefreshIntervalSeconds { get; init; } = DefaultRefreshIntervalSeconds;

    public string DisplayPort { get; init; } = AutoDisplayPort;

    /// <summary>R-MINI-011: <see cref="DisplayConnectionCom"/> (serial, <see cref="DisplayPort"/>) or <see cref="DisplayConnectionBridge"/> (CenterMonitor Bridge over TCP).</summary>
    public string DisplayConnection { get; init; } = DisplayConnectionCom;

    /// <summary>TCP port of the CenterMonitor Bridge on 127.0.0.1 (R-MINI-011).</summary>
    public int BridgePort { get; init; } = BridgeEndpoint.DefaultPort;

    public bool StartWithWindows { get; init; }

    public string? LastFlashedFirmware { get; init; }

    public bool LoginPromptShown { get; init; }

    /// <summary>"" keeps the board's own choice; otherwise <see cref="EspDisplayViewQuota"/> or <see cref="EspDisplayViewService"/>.</summary>
    public string EspDisplayView { get; init; } = "";

    /// <summary>"" keeps the board's own choice; otherwise <see cref="EspDisplayStyleGauge"/> or <see cref="EspDisplayStyleBar"/>.</summary>
    public string EspDisplayStyle { get; init; } = "";

    public bool UsesBridge() => string.Equals(DisplayConnection, DisplayConnectionBridge, StringComparison.Ordinal);

    /// <summary>The port name handed to the display feed: "tcp:&lt;port&gt;" for the bridge, otherwise <see cref="DisplayPort"/>.</summary>
    public string FeedPort() => UsesBridge() ? BridgeEndpoint.PortName(BridgeEndpoint.IsValidPort(BridgePort) ? BridgePort : BridgeEndpoint.DefaultPort) : DisplayPort;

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
        DisplayConnection = KeepOnly(DisplayConnection, DisplayConnectionCom, DisplayConnectionBridge) is { Length: > 0 } connection ? connection : DisplayConnectionCom,
        BridgePort = BridgeEndpoint.IsValidPort(BridgePort) ? BridgePort : BridgeEndpoint.DefaultPort,
        EspDisplayView = KeepOnly(EspDisplayView, EspDisplayViewQuota, EspDisplayViewService),
        EspDisplayStyle = KeepOnly(EspDisplayStyle, EspDisplayStyleGauge, EspDisplayStyleBar),
    };
}
