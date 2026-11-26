using System.Management;
using AIMonitorMini.Application.Flashing;

namespace AIMonitorMini.Infrastructure.Flashing;

public sealed class WmiBoardPortFinder : IBoardPortFinder
{
    public IReadOnlyList<BoardPort> FindPorts()
    {
        var records = new List<PnpPortRecord>();
        using var searcher = new ManagementObjectSearcher(
            "SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'");

        foreach (var obj in searcher.Get())
        {
            var name = obj["Name"]?.ToString();
            var pnpDeviceId = obj["PNPDeviceID"]?.ToString();
            records.Add(new PnpPortRecord(name, pnpDeviceId));
        }

        return BoardPortClassifier.Classify(records).Ports;
    }
}
