using System.Globalization;

namespace AIMonitorMini.Application.Display;

/// <summary>
/// CenterMonitor Bridge over local TCP (R-MINI-011). The feed sees the bridge as one more "port" named
/// <c>tcp:&lt;port&gt;</c>; the connection always goes to 127.0.0.1, never to another host.
/// </summary>
public static class BridgeEndpoint
{
    public const string Prefix = "tcp:";
    public const int DefaultPort = 7782;
    public const int MinPort = 1;
    public const int MaxPort = 65535;

    /// <summary>How soon the feed tries the bridge again after it refused, closed or did not answer.</summary>
    public static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(3);

    public static bool IsValidPort(int port) => port is >= MinPort and <= MaxPort;

    /// <summary>The port a person typed (digits only, 1-65535, surrounding spaces ignored), otherwise null.</summary>
    public static int? ParsePortText(string? text)
    {
        var trimmed = text?.Trim() ?? "";
        return trimmed.Length is > 0 and <= 5 && trimmed.All(char.IsAsciiDigit)
            && int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && IsValidPort(port)
            ? port
            : null;
    }

    /// <summary>The feed port name for <paramref name="port"/>, e.g. "tcp:7782".</summary>
    public static string PortName(int port) =>
        IsValidPort(port)
            ? Prefix + port.ToString(CultureInfo.InvariantCulture)
            : throw new ArgumentOutOfRangeException(nameof(port), port, "TCP port must be 1-65535.");

    /// <summary>True when <paramref name="portName"/> names the bridge ("tcp:" followed by a valid port number).</summary>
    public static bool TryParse(string? portName, out int port)
    {
        port = 0;
        if (portName is null || !portName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var digits = portName.AsSpan(Prefix.Length);
        if (digits.IsEmpty || digits.Length > 5)
        {
            return false;
        }

        foreach (var c in digits)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out port) && IsValidPort(port);
    }

    /// <summary>The text a person reads for a feed port: "CenterMonitor Bridge (127.0.0.1:7782)" or the COM name.</summary>
    public static string DisplayName(string? portName) =>
        TryParse(portName, out var port) ? $"CenterMonitor Bridge (127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)})" : portName ?? "";
}
