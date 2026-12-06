namespace AIMonitorMini.Application.Display;

/// <summary>The serial ports present and the one where the display answered, if any (R-MINI-010).</summary>
public sealed record DisplayPortScanResult(IReadOnlyList<string> Ports, string? DisplayPort);

/// <summary>
/// One probe pass over the serial ports to find the display (R-MINI-010): runs when the app starts and when the user
/// picks "Refresh port list". Ports that cannot be opened (missing, or held by another program) are skipped.
/// </summary>
public sealed class DisplayPortScanner
{
    private readonly ISerialDisplayPort _port;
    private readonly FreePortSearch _search;

    public DisplayPortScanner(ISerialDisplayPort port)
    {
        _port = port ?? throw new ArgumentNullException(nameof(port));
        _search = new FreePortSearch(port);
    }

    /// <summary>Lists the ports and pings every port not in <paramref name="exclude"/>. Never throws.</summary>
    public DisplayPortScanResult Scan(IReadOnlyCollection<string> exclude)
    {
        ArgumentNullException.ThrowIfNull(exclude);

        IReadOnlyList<string> names;
        try
        {
            names = _port.GetPortNames()
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception)
        {
            names = [];
        }

        return new DisplayPortScanResult(names, _search.FindDisplay(exclude));
    }

    /// <summary>
    /// The port the settings should switch to after a scan, or <see langword="null"/> to keep the current one:
    /// only a fixed port that differs from where the display answered is replaced. Auto is never changed.
    /// </summary>
    public static string? PortToSwitchTo(string? configuredPort, string? displayPort)
    {
        if (string.IsNullOrWhiteSpace(displayPort) || string.IsNullOrWhiteSpace(configuredPort))
        {
            return null;
        }

        if (string.Equals(configuredPort.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return string.Equals(configuredPort.Trim(), displayPort.Trim(), StringComparison.OrdinalIgnoreCase)
            ? null
            : displayPort.Trim();
    }

    /// <summary>Menu label of one port: the name, plus " (display)" where the display was found.</summary>
    public static string PortLabel(string portName, string? displayPort) =>
        string.Equals(portName, displayPort, StringComparison.OrdinalIgnoreCase) ? portName + " (display)" : portName;
}
