using AIMonitorMini.Application.Display;

namespace AIMonitorMini.Application.Flashing;

public enum PortAvailability
{
    Free,
    Busy,
    Unavailable,
    UsedByMini,
}

public sealed record PortScanEntry(BoardPort Port, PortAvailability Availability);

public sealed record PortChoice(BoardPort Port, PortAvailability? Availability)
{
    public string DisplayLabel => Availability switch
    {
        PortAvailability.Free => $"{Port.DisplayLabel} \u2014 free",
        PortAvailability.Busy => $"{Port.DisplayLabel} \u2014 in use",
        PortAvailability.Unavailable => $"{Port.DisplayLabel} \u2014 unavailable",
        PortAvailability.UsedByMini => $"{Port.DisplayLabel} \u2014 used by AIMonitor Mini",
        _ => Port.DisplayLabel,
    };
}

public sealed class PortAvailabilityScanner(
    IBoardPortFinder finder,
    ISerialDisplayPort port,
    Func<string?> miniActivePort)
{
    private readonly IBoardPortFinder _finder = finder ?? throw new ArgumentNullException(nameof(finder));
    private readonly ISerialDisplayPort _port = port ?? throw new ArgumentNullException(nameof(port));
    private readonly Func<string?> _miniActivePort = miniActivePort ?? throw new ArgumentNullException(nameof(miniActivePort));

    public bool LastListingFailed { get; private set; }

    public IReadOnlyList<PortScanEntry> Scan()
    {
        IReadOnlyList<BoardPort> ports;
        try
        {
            ports = _finder.FindPorts();
            LastListingFailed = false;
        }
        catch (Exception)
        {
            LastListingFailed = true;
            return [];
        }

        var entries = new List<PortScanEntry>(ports.Count);
        foreach (var boardPort in ports)
        {
            entries.Add(new PortScanEntry(boardPort, Check(boardPort.PortName)));
        }

        return entries;
    }

    public PortAvailability Check(string portName)
    {
        if (string.IsNullOrWhiteSpace(portName))
        {
            return PortAvailability.Unavailable;
        }

        string? activePort = null;
        try
        {
            activePort = _miniActivePort();
        }
        catch (Exception)
        {
            // Ignore active-port lookup errors and fall back to probing.
        }

        if (!string.IsNullOrWhiteSpace(activePort)
            && string.Equals(portName, activePort, StringComparison.OrdinalIgnoreCase))
        {
            return PortAvailability.UsedByMini;
        }

        return ProbeAvailability(portName);
    }

    public static BoardPort? PickBoard(IReadOnlyList<PortScanEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        foreach (var entry in entries)
        {
            if (entry.Port.IsLikelyBoard
                && entry.Availability is PortAvailability.Free or PortAvailability.UsedByMini)
            {
                return entry.Port;
            }
        }

        return null;
    }

    private PortAvailability ProbeAvailability(string portName)
    {
        ISerialDisplayConnection? connection = null;
        try
        {
            connection = _port.Open(portName);
            return PortAvailability.Free;
        }
        catch (UnauthorizedAccessException)
        {
            return PortAvailability.Busy;
        }
        catch (Exception)
        {
            return PortAvailability.Unavailable;
        }
        finally
        {
            try
            {
                connection?.Dispose();
            }
            catch (Exception)
            {
                // Ignore dispose errors on vanished devices.
            }
        }
    }
}
