using System.Text.RegularExpressions;

namespace AIMonitorMini.Application.Flashing;

public sealed record BoardPort(string PortName, string Description, bool IsLikelyBoard)
{
    public string DisplayLabel => IsLikelyBoard
        ? $"{PortName} \u2014 {Description} (ESP32 board?)"
        : $"{PortName} \u2014 {Description}";
}

public sealed record PnpPortRecord(string? Name, string? PnpDeviceId);

public sealed record BoardPortSelectionResult(
    IReadOnlyList<BoardPort> Ports,
    BoardPort? SelectedPort,
    string? WarningMessage);

public interface IBoardPortFinder
{
    IReadOnlyList<BoardPort> FindPorts();
}

public static partial class BoardPortClassifier
{
    public const string NoBoardFoundMessage =
        "No ESP32 board found. Check the USB cable and the CH340/CP210x driver.";

    public const string MultipleBoardsWarningMessage =
        "More than one possible board found. Check the port.";

    private static readonly string[] KnownVidPids =
    [
        "VID_1A86&PID_7523",
        "VID_1A86&PID_55D4",
        "VID_10C4&PID_EA60",
    ];

    public static BoardPortSelectionResult Classify(IEnumerable<PnpPortRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);

        var ports = new List<BoardPort>();
        var seenPorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var record in records)
        {
            if (string.IsNullOrWhiteSpace(record.Name))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(record.PnpDeviceId) &&
                record.PnpDeviceId.Contains("BTHENUM", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var match = ComPortRegex().Match(record.Name);
            if (!match.Success)
            {
                continue;
            }

            var portName = $"COM{match.Groups[1].Value}";
            if (!seenPorts.Add(portName))
            {
                continue;
            }

            var description = ComPortRegex().Replace(record.Name.Trim(), string.Empty);
            var isLikely = IsLikelyBoardPnpId(record.PnpDeviceId);
            ports.Add(new BoardPort(portName, description, isLikely));
        }

        ports.Sort((a, b) => ExtractPortNumber(a.PortName).CompareTo(ExtractPortNumber(b.PortName)));

        var likelyBoards = ports.Where(p => p.IsLikelyBoard).ToList();
        BoardPort? selected = likelyBoards.Count > 0 ? likelyBoards[0] : null;
        string? warning = likelyBoards.Count switch
        {
            0 => NoBoardFoundMessage,
            > 1 => MultipleBoardsWarningMessage,
            _ => null,
        };

        return new BoardPortSelectionResult(ports, selected, warning);
    }

    private static bool IsLikelyBoardPnpId(string? pnpDeviceId)
    {
        if (string.IsNullOrEmpty(pnpDeviceId))
        {
            return false;
        }

        foreach (var vidPid in KnownVidPids)
        {
            if (pnpDeviceId.Contains(vidPid, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static int ExtractPortNumber(string portName)
    {
        return int.TryParse(portName.AsSpan(3), out var num) ? num : int.MaxValue;
    }

    [GeneratedRegex(@"\s*\(COM(\d+)\)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ComPortRegex();
}
